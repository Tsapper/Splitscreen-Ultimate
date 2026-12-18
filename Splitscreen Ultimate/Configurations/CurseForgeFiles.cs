using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Splitscreen_Ultimate.Configurations;

internal sealed record CursePackFile(PackDownload Download, Uri Website, bool Required);

internal sealed class CurseForgeFiles(PackHttp http, string key)
{
    private const int BatchSize = 50;

    public async Task<IReadOnlyList<CursePackFile>> Resolve(CurseReference[] references, CancellationToken cancellation)
    {
        var files = await GetRecords("/mods/files", references.Select(file => file.FileId), ids => new { fileIds = ids }, cancellation);
        var projects = await GetRecords("/mods", references.Where(file => files.ContainsKey(file.FileId)).Select(file => file.ProjectId),
            ids => new { modIds = ids }, cancellation);
        var resolved = new List<CursePackFile>();
        foreach (var reference in references) {
            if (!files.TryGetValue(reference.FileId, out var file) || !projects.TryGetValue(reference.ProjectId, out var project)) {
                if (reference.Required) throw new IOException($"CurseForge could not resolve required project {reference.ProjectId}, file {reference.FileId}.");
                continue;
            }
            if (file.GetProperty("modId").GetInt32() != reference.ProjectId)
                throw new InvalidDataException($"CurseForge file {reference.FileId} does not belong to project {reference.ProjectId}.");
            resolved.Add(CreateFile(reference, file, project));
        }
        return resolved;
    }

    private async Task<Dictionary<int, JsonElement>> GetRecords(
        string resource, IEnumerable<int> ids, Func<int[], object> body, CancellationToken cancellation)
    {
        var records = new Dictionary<int, JsonElement>();
        foreach (var batch in ids.Distinct().Chunk(BatchSize)) {
            using var response = await http.GetJson(PackHttp.CurseForgeApi + resource, cancellation, key, body: body(batch));
            foreach (var record in response!.RootElement.GetProperty("data").EnumerateArray()) {
                int id = record.GetProperty("id").GetInt32();
                if (batch.Contains(id)) records.Add(id, record.Clone());
            }
        }
        return records;
    }

    private static CursePackFile CreateFile(CurseReference reference, JsonElement file, JsonElement project)
    {
        string fileName = PackPaths.FileName(file.Text("fileName"));
        string folder = project.GetProperty("classId").GetInt32() switch {
            6 => "mods",
            12 => "resourcepacks",
            6552 => "shaderpacks",
            6945 => "datapacks",
            17 => "saves",
            _ => throw new InvalidDataException($"Unsupported CurseForge file category for {fileName}.")
        };
        string site = project.GetProperty("links").Text("websiteUrl");
        if (!Uri.TryCreate(site, UriKind.Absolute, out var website) || website.Scheme != "https" || !website.IsDefaultPort ||
            website.UserInfo.Length != 0 || website.IdnHost is not ("www.curseforge.com" or "curseforge.com"))
            throw new InvalidDataException("CurseForge returned an invalid project link.");
        long size = file.GetProperty("fileLength").GetInt64();
        if (size < 0 || size > 16L * 1024 * 1024 * 1024) throw new InvalidDataException($"Invalid CurseForge file size: {fileName}");
        var hashes = new Dictionary<string, string>();
        foreach (var hash in file.GetProperty("hashes").EnumerateArray()) {
            switch (hash.GetProperty("algo").GetInt32()) {
                case 1: hashes["sha1"] = PackHttp.CheckedHash(hash.Text("value"), 40); break;
                case 2: hashes["md5"] = PackHttp.CheckedHash(hash.Text("value"), 32); break;
            }
        }
        string? url = file.OptionalText("downloadUrl");
        var download = new PackDownload(folder + "/" + fileName, size, hashes,
            string.IsNullOrEmpty(url) ? [] : [PackHttp.DownloadUri(url)]);
        var link = new Uri(website.AbsoluteUri.TrimEnd('/') + $"/files/{reference.FileId}");
        return new CursePackFile(download, link, reference.Required);
    }

    public async Task<PackDownload?> SameFileOnModrinth(PackDownload file, CancellationToken cancellation)
    {
        if (!file.Hashes.TryGetValue("sha1", out string? sha1)) return null;
        try {
            using var match = await http.GetJson($"{PackHttp.ModrinthApi}/version_file/{sha1.ToLowerInvariant()}?algorithm=sha1", cancellation, missingAllowed: true);
            if (match == null) return null;
            foreach (var candidate in match.RootElement.GetProperty("files").EnumerateArray()) {
                var candidateHashes = candidate.GetProperty("hashes");
                if (!string.Equals(candidateHashes.OptionalText("sha1"), sha1, StringComparison.OrdinalIgnoreCase) ||
                    candidate.GetProperty("size").GetInt64() != file.Size) continue;
                return file with { Urls = [PackHttp.DownloadUri(candidate.Text("url"))] };
            }
            return null;
        } catch (System.Net.Http.HttpRequestException) {
            return null;
        } catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) {
            return null;
        }
    }
}
