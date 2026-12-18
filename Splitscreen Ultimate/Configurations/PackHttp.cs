using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Splitscreen_Ultimate.Configurations;

internal sealed class PackHttp(HttpClient client)
{
    private static readonly HttpClient SharedClient = new(new HttpClientHandler { AllowAutoRedirect = false });
    public static PackHttp Shared { get; } = new(SharedClient);
    public const string ModrinthApi = "https://api.modrinth.com/v2";
    public const string CurseForgeApi = "https://api.curseforge.com/v1";

    public async Task<JsonDocument?> GetJson(string url, CancellationToken cancellation, string? curseForgeKey = null,
        bool missingAllowed = false, object? body = null)
    {
        var uri = new Uri(url);
        using var request = Request(uri, body == null ? HttpMethod.Get : HttpMethod.Post);
        if (body != null) request.Content = JsonContent.Create(body);
        if (curseForgeKey != null) {
            if (uri.Scheme != "https" || uri.IdnHost != "api.curseforge.com" || !uri.IsDefaultPort)
                throw new InvalidOperationException("CurseForge credentials are only used with the official API.");
            request.Headers.Add("x-api-key", curseForgeKey.Trim());
        }
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
        if (missingAllowed && response.StatusCode == HttpStatusCode.NotFound) return null;
        if (curseForgeKey != null && response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new IOException("CurseForge denied API access. Check the approved SPLITSCREEN_CURSEFORGE_API_KEY.");
        response.EnsureSuccessStatusCode();
        using var buffer = new MemoryStream();
        using var content = await response.Content.ReadAsStreamAsync(cancellation);
        await CopyBounded(content, buffer, 16 * 1024 * 1024, cancellation);
        buffer.Position = 0;
        return await JsonDocument.ParseAsync(buffer, cancellationToken: cancellation);
    }

    public async Task<bool> Download(PackDownload file, string destination, CancellationToken cancellation)
    {
        if (File.Exists(destination)) throw new IOException($"A file already occupies {file.Path}.");
        foreach (var url in file.Urls) {
            bool verified = false;
            bool created = false;
            try {
                using var response = await OpenDownload(url, cancellation);
                if (response.Content.Headers.ContentLength is long length && length != file.Size) continue;
                using var input = await response.Content.ReadAsStreamAsync(cancellation);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                created = true;
                verified = await CopyVerified(input, output, file, cancellation);
                if (verified) return true;
            } catch (Exception e) when (e is HttpRequestException or HttpIOException) {
                // A mirror can be unavailable. Try the next URL.
            } catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) {
                // A request can time out independently of the import.
            } finally {
                if (created && !verified) File.Delete(destination);
            }
        }
        return false;
    }

    public static async Task<bool> CopyLocal(string source, string destination, PackDownload file, CancellationToken cancellation)
    {
        if (file.Hashes.Count == 0 || !File.Exists(source)) return false;
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != file.Size) return false;
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        bool verified = false;
        bool created = false;
        try {
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            created = true;
            verified = await CopyVerified(input, output, file, cancellation);
            return verified;
        } finally {
            if (created && !verified) File.Delete(destination);
        }
    }

    private static async Task<bool> CopyVerified(Stream input, Stream output, PackDownload file, CancellationToken cancellation)
    {
        var hashes = file.Hashes.Select(pair => (Expected: pair.Value, Digest: IncrementalHash.CreateHash(new HashAlgorithmName(pair.Key.ToUpperInvariant())))).ToArray();
        try {
            byte[] buffer = new byte[81920];
            long total = 0;
            int count;
            while ((count = await input.ReadAsync(buffer, cancellation)) != 0) {
                total += count;
                if (total > file.Size) return false;
                foreach (var hash in hashes) hash.Digest.AppendData(buffer, 0, count);
                await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
            }
            return total == file.Size && hashes.All(hash =>
                Convert.ToHexString(hash.Digest.GetHashAndReset()).Equals(hash.Expected, StringComparison.OrdinalIgnoreCase));
        } finally {
            foreach (var hash in hashes) hash.Digest.Dispose();
        }
    }

    public static async Task<long> CopyBounded(Stream input, Stream output, long limit, CancellationToken cancellation)
    {
        byte[] buffer = new byte[81920];
        long total = 0;
        int count;
        while ((count = await input.ReadAsync(buffer, cancellation)) != 0) {
            total += count;
            if (total > limit) throw new InvalidDataException("The file exceeded its declared or allowed size.");
            await output.WriteAsync(buffer.AsMemory(0, count), cancellation);
        }
        return total;
    }

    private async Task<HttpResponseMessage> OpenDownload(Uri url, CancellationToken cancellation)
    {
        for (int redirects = 0; redirects <= 5; redirects++) {
            using var request = Request(url, HttpMethod.Get);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellation);
            if ((int)response.StatusCode is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } location) {
                response.Dispose();
                url = DownloadUri(new Uri(url, location).AbsoluteUri);
                continue;
            }
            if (response.IsSuccessStatusCode) return response;
            response.Dispose();
            throw new HttpRequestException($"Download failed with HTTP {(int)response.StatusCode}.");
        }
        throw new HttpRequestException("Too many download redirects.");
    }

    private static HttpRequestMessage Request(Uri url, HttpMethod method)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.UserAgent.ParseAdd("Tsapper-SplitscreenUltimate/1.0");
        return request;
    }

    public static Uri DownloadUri(string? value)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var url) || url.Scheme != "https" ||
            !url.IsDefaultPort || url.UserInfo.Length != 0 || !AllowedDownloadHost(url.IdnHost))
            throw new InvalidDataException($"Unsupported modpack download URL: {value}");
        return url;
    }

    private static bool AllowedDownloadHost(string host) => host is "cdn.modrinth.com" or "github.com" or
        "raw.githubusercontent.com" or "objects.githubusercontent.com" or "release-assets.githubusercontent.com" or
        "gitlab.com" or "forgecdn.net" || host.EndsWith(".forgecdn.net", StringComparison.Ordinal);

    public static string CheckedHash(string hash, int length) => hash.Length == length && hash.All(Uri.IsHexDigit)
        ? hash : throw new InvalidDataException("The modpack contains an invalid file hash.");

    public static PackDownload ModrinthFile(JsonElement file, string? target = null) => new(
        target ?? "mods/" + PackPaths.FileName(file.Text("filename")), file.GetProperty("size").GetInt64(),
        new Dictionary<string, string> { ["sha512"] = CheckedHash(file.GetProperty("hashes").Text("sha512"), 128) },
        [DownloadUri(file.Text("url"))]);
}
