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

    private static string Platform(MinecraftTarget target) => target.Loader == ModLoader.Fabric ? "fabric" : "neoforge";
    public string FirstPartyJar(string id, MinecraftTarget target) => bundledDirectory == null
        ? WorkspaceJar(id, target)
        : Path.Combine(bundledDirectory, target.GameVersion, Platform(target), id + ".jar");

    public string WorkspaceJar(string id, MinecraftTarget target) => IsFirstParty(id)
        ? Path.Combine(workspace!, id, "build", "targets", target.GameVersion, Platform(target), "runtime", id + ".jar")
        : throw new ArgumentException($"No workspace build for {id}.", nameof(id));

    public async Task<string> Stage(string id, MinecraftTarget target, string staging, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var profile = target.Profile;
        bool bundledApi = target.Loader == ModLoader.Fabric && id == profile.FabricApiId && profile.FabricApiRelease == null;
        if (IsFirstParty(id) || bundledApi) {
            string source = bundledApi
                ? bundledDirectory != null
                    ? Path.Combine(bundledDirectory, target.GameVersion, Platform(target), "fabric.jar")
                    : Path.Combine(workspace!, Controller, "build", "targets", target.GameVersion, Platform(target), "dependencies", "fabric.jar")
                : FirstPartyJar(id, target);
            if (!File.Exists(source))
                throw new FileNotFoundException(IsBundled ? $"The installed release is missing {id} for {target.Display}. Reinstall Splitscreen Ultimate."
                    : $"Build the {target.Display} mods with gradlew.bat '-PtargetMinecraft={target.GameVersion}' build. Missing {Path.GetFileName(source)}.");
            string destination = Path.Combine(staging, Path.GetFileName(source));
            using var input = File.OpenRead(source);
            using var output = new FileStream(destination, FileMode.CreateNew);
            await input.CopyToAsync(output, cancellation);
            return destination;
        }

        string? release = (id, target.Loader) switch {
            (Architectury, ModLoader.Fabric) => profile.ArchitecturyFabricRelease,
            (Architectury, ModLoader.NeoForge) => profile.ArchitecturyNeoForgeRelease,
            (FabricApi, ModLoader.Fabric) => profile.FabricApiRelease,
            _ => null
        };
        if (release == null) throw new InvalidOperationException($"No pinned {target.Display} release for {id}.");
        using var version = await http.GetJson($"{PackHttp.ModrinthApi}/version/{release}", cancellation);
        var files = version!.RootElement.GetProperty("files").EnumerateArray().ToArray();
        if (files.Length == 0) throw new IOException($"The pinned Modrinth release for {id} has no files.");
        var primary = files.FirstOrDefault(file => file.TryGetProperty("primary", out var selected) && selected.GetBoolean());
        var download = PackHttp.ModrinthFile(primary.ValueKind == System.Text.Json.JsonValueKind.Undefined ? files[0] : primary);
        string path = Path.Combine(staging, Path.GetFileName(download.Path));
        if (!await http.Download(download, path, cancellation))
            throw new IOException($"Could not download and verify {id} for {target.Display}.");
        return path;
    }
}
