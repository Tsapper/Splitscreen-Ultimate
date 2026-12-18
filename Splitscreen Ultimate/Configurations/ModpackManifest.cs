using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.Json;

namespace Splitscreen_Ultimate.Configurations;

internal sealed record PackPreview(string ArchivePath, PackOrigin Origin, MinecraftTarget Target);
internal sealed record PackDownload(string Path, long Size, IReadOnlyDictionary<string, string> Hashes, Uri[] Urls);
internal sealed record CurseReference(int ProjectId, int FileId, bool Required);
internal sealed record PackOverride(string Path, ZipArchiveEntry Entry);

internal sealed record ModpackManifest(PackPreview Preview, PackDownload[] Files, CurseReference[] References, PackOverride[][] Layers)
{
    private const long MaximumFileBytes = 16L * 1024 * 1024 * 1024;
    private const int MaximumEntries = 100_000;
    private const int MaximumManifestBytes = 4 * 1024 * 1024;

    public static PackPreview Inspect(string path)
    {
        using var archive = ZipFile.OpenRead(path);
        return Read(path, archive).Preview;
    }

    public static ModpackManifest Read(string path, ZipArchive archive)
    {
        bool modrinth = Path.GetExtension(path).Equals(".mrpack", StringComparison.OrdinalIgnoreCase);
        if (!modrinth && !Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Choose a CurseForge .zip or Modrinth .mrpack.");
        if (archive.Entries.Count > MaximumEntries)
            throw new InvalidDataException("The modpack contains too many archive entries.");

        string filename = modrinth ? "modrinth.index.json" : "manifest.json";
        var entries = archive.Entries.Where(e => e.FullName.Equals(filename, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length != 1 || entries[0].Length > MaximumManifestBytes || PackPaths.IsLink(entries[0]))
            throw new InvalidDataException($"The archive must contain one valid {filename} at its root.");
        try {
            using var stream = entries[0].Open();
            byte[] content = new byte[(int)entries[0].Length];
            stream.ReadExactly(content);
            if (stream.ReadByte() != -1) throw new InvalidDataException($"Invalid length for {filename}.");
            using var json = JsonDocument.Parse(content);
            return modrinth ? ReadModrinth(path, archive, json.RootElement) : ReadCurseForge(path, archive, json.RootElement);
        } catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException or FormatException) {
            throw new InvalidDataException($"Invalid {filename}: {e.Message}", e);
        }
    }

    private static ModpackManifest ReadModrinth(string path, ZipArchive archive, JsonElement manifest)
    {
        if (manifest.GetProperty("formatVersion").GetInt32() != 1 || manifest.Text("game") != "minecraft")
            throw new InvalidDataException("Unsupported Modrinth modpack format or game.");

        var dependencies = manifest.GetProperty("dependencies");
        string game = dependencies.Text("minecraft");
        var loaders = dependencies.EnumerateObject().Where(p => p.Name != "minecraft").ToArray();
        if (loaders.Length != 1)
            throw new InvalidDataException("The modpack must select a single Fabric or NeoForge loader.");
        var target = new MinecraftTarget(game, Loader(loaders[0].Name), loaders[0].Value.GetString() ?? "");
        target.Validate(allowOlderFabric: true);

        var downloads = new List<PackDownload>();
        foreach (var file in manifest.GetProperty("files").EnumerateArray()) {
            string destination = PackPaths.RelativeFile(file.Text("path"));
            string? client = file.TryGetProperty("env", out var env) ? env.OptionalText("client") : null;
            if (client == "unsupported") continue;
            if (client is not (null or "required" or "optional")) throw new InvalidDataException($"Invalid client environment for {destination}.");
            long size = file.GetProperty("fileSize").GetInt64();
            if (size < 0 || size > MaximumFileBytes) throw new InvalidDataException($"Invalid download size for {destination}.");
            var hashes = file.GetProperty("hashes");
            var urls = file.GetProperty("downloads").EnumerateArray().Select(value => PackHttp.DownloadUri(value.GetString())).ToArray();
            if (urls.Length == 0) throw new InvalidDataException($"No download URLs for {destination}.");
            downloads.Add(new PackDownload(destination, size, new Dictionary<string, string> {
                ["sha1"] = PackHttp.CheckedHash(hashes.Text("sha1"), 40),
                ["sha512"] = PackHttp.CheckedHash(hashes.Text("sha512"), 128)
            }, urls));
        }
        PackPaths.CheckCollisions(downloads.Select(file => file.Path));
        return new ModpackManifest(CreatePreview(path, PackSource.Modrinth, manifest, "versionId", target),
            downloads.ToArray(), [], [ReadLayer(archive, "overrides"), ReadLayer(archive, "client-overrides")]);
    }

    private static ModpackManifest ReadCurseForge(string path, ZipArchive archive, JsonElement manifest)
    {
        if (manifest.GetProperty("manifestVersion").GetInt32() != 1 || manifest.Text("manifestType") != "minecraftModpack")
            throw new InvalidDataException("Unsupported CurseForge modpack format.");

        var minecraft = manifest.GetProperty("minecraft");
        var loaders = minecraft.GetProperty("modLoaders").EnumerateArray().ToArray();
        var primary = loaders.Where(loader => loader.TryGetProperty("primary", out var value) && value.GetBoolean()).ToArray();
        if (primary.Length == 0 && loaders.Length == 1) primary = loaders;
        if (primary.Length != 1) throw new InvalidDataException("The modpack must select a single primary Fabric or NeoForge loader.");
        string id = primary[0].Text("id");
        int split = id.IndexOf('-');
        if (split < 1) throw new InvalidDataException($"Unsupported loader: {id}");
        var target = new MinecraftTarget(minecraft.Text("version"), Loader(id[..split]), id[(split + 1)..]);
        target.Validate(allowOlderFabric: true);

        var references = manifest.GetProperty("files").EnumerateArray().Select(file => new CurseReference(
            file.GetProperty("projectID").GetInt32(), file.GetProperty("fileID").GetInt32(),
            !file.TryGetProperty("required", out var required) || required.GetBoolean())).ToArray();
        if (references.Any(file => file.ProjectId <= 0 || file.FileId <= 0) ||
            references.Select(file => (file.ProjectId, file.FileId)).Distinct().Count() != references.Length)
            throw new InvalidDataException("The CurseForge pack contains invalid or duplicate file references.");
        string overrides = manifest.OptionalText("overrides") ?? "overrides";
        return new ModpackManifest(CreatePreview(path, PackSource.CurseForge, manifest, "version", target),
            [], references, overrides.Length == 0 ? [] : [ReadLayer(archive, PackPaths.RelativeFile(overrides.TrimEnd('/')))]);
    }

    public static PackOverride[] ReadLayer(ZipArchive archive, string directory)
    {
        if (archive.Entries.Count > MaximumEntries) throw new InvalidDataException("The archive contains too many entries.");
        string prefix = directory.Length == 0 ? "" : directory + "/";
        var files = new List<PackOverride>();
        var directories = new List<string>();
        long totalBytes = 0;
        foreach (var entry in archive.Entries) {
            string path = entry.FullName.Replace('\\', '/');
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || path.Length == prefix.Length) continue;
            string stripped = path[prefix.Length..];
            if (PackPaths.IsLink(entry)) throw new InvalidDataException($"The modpack contains a link: {entry.FullName}");
            string relative = PackPaths.RelativeFile(stripped.EndsWith('/') ? stripped[..^1] : stripped);
            if (stripped.EndsWith('/')) { directories.Add(relative); continue; }
            if (entry.Length > MaximumFileBytes - totalBytes) throw new InvalidDataException("The modpack overrides are too large.");
            totalBytes += entry.Length;
            files.Add(new PackOverride(relative, entry));
        }
        PackPaths.CheckCollisions(files.Select(file => file.Path), directories);
        return files.ToArray();
    }

    private static PackPreview CreatePreview(string path, PackSource source, JsonElement manifest, string releaseField, MinecraftTarget target)
    {
        string name = manifest.Text("name").Trim();
        if (name.Length == 0 || name.Any(char.IsControl)) throw new InvalidDataException("The modpack has an invalid name.");
        return new PackPreview(path, new PackOrigin(source, name, manifest.OptionalText(releaseField) ?? ""), target);
    }

    private static ModLoader Loader(string name) => name switch {
        "fabric-loader" or "fabric" => ModLoader.Fabric,
        "neoforge" => ModLoader.NeoForge,
        _ => throw new InvalidDataException($"Unsupported loader {name}. Only Fabric and NeoForge are supported.")
    };
}

internal static class PackJson
{
    public static string Text(this JsonElement value, string key) =>
        value.GetProperty(key).GetString() ?? throw new InvalidDataException($"Missing {key}.");

    public static string? OptionalText(this JsonElement value, string key) =>
        value.TryGetProperty(key, out var field) ? field.GetString() : null;
}
