using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Splitscreen_Ultimate.Configurations;

namespace Splitscreen_Ultimate.Launching;

internal sealed class RequiredModArtifacts(string? workspace, PackHttp http, string? bundledDirectory = null)
{
    public const string Controller = "simple_controller_support";
    public const string Splitscreen = "splitscreen_ultimate";
    public const string Architectury = "architectury";
    public const string FabricApi = "fabric-api";
    public bool IsBundled => bundledDirectory != null;

    public static bool IsFirstParty(string id) => id is Controller or Splitscreen;

    public string FirstPartyJar(string id, ModLoader loader) => bundledDirectory == null
        ? WorkspaceJar(id, loader)
        : Path.Combine(bundledDirectory, loader == ModLoader.Fabric ? "fabric" : "neoforge", id + ".jar");

    public string WorkspaceJar(string id, ModLoader loader)
    {
        string version = id switch {
            Controller => "1.1.0",
            Splitscreen => "1.0.0",
            _ => throw new ArgumentException($"No workspace build for {id}.", nameof(id))
        };
        string platform = loader == ModLoader.Fabric ? "fabric" : "neoforge";
        return Path.Combine(workspace!, id, platform, "build", "libs", $"{id}-{platform}-{version}.jar");
    }

    public async Task<string> Stage(string id, ModLoader loader, string staging, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (IsFirstParty(id)) {
            string source = FirstPartyJar(id, loader);
            if (!File.Exists(source))
                throw new FileNotFoundException(IsBundled ? $"The installed release is missing {id} for {loader}. Reinstall Splitscreen Ultimate."
                    : $"Build the {loader} mod in {id} with gradlew.bat build. Missing {Path.GetFileName(source)}.");
            string destination = Path.Combine(staging, Path.GetFileName(source));
            using var input = File.OpenRead(source);
            using var output = new FileStream(destination, FileMode.CreateNew);
            await input.CopyToAsync(output, cancellation);
            return destination;
        }

        string release = (id, loader) switch {
            (Architectury, ModLoader.Fabric) => "Pzc2FP5K",    // Architectury API 13.0.11, Fabric
            (Architectury, ModLoader.NeoForge) => "1IiqEQGl",  // Architectury API 13.0.11, NeoForge
            (FabricApi, ModLoader.Fabric) => "Mys3P7lK",       // Fabric API 0.116.17+1.21.1
            _ => throw new InvalidOperationException($"No pinned {loader} release for {id}.")
        };
        using var version = await http.GetJson($"{PackHttp.ModrinthApi}/version/{release}", cancellation);
        var files = version!.RootElement.GetProperty("files").EnumerateArray().ToArray();
        if (files.Length == 0) throw new IOException($"The pinned Modrinth release for {id} has no files.");
        var primary = files.FirstOrDefault(file => file.TryGetProperty("primary", out var selected) && selected.GetBoolean());
        var download = PackHttp.ModrinthFile(primary.ValueKind == System.Text.Json.JsonValueKind.Undefined ? files[0] : primary);
        string path = Path.Combine(staging, Path.GetFileName(download.Path));
        if (!await http.Download(download, path, cancellation))
            throw new IOException($"Could not download and verify {id} for {loader}.");
        return path;
    }
}
