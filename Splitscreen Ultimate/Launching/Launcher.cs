using Splitscreen_Ultimate.Sessions;
using Splitscreen_Ultimate.Configurations;
using CmlLib.Core;
using CmlLib.Core.Auth;
using CmlLib.Core.Installer.NeoForge;
using CmlLib.Core.Installer.NeoForge.Installers;
using CmlLib.Core.ProcessBuilder;
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace Splitscreen_Ultimate.Launching;

public sealed class Launcher
{
    public static bool Smoke => Environment.GetCommandLineArgs().Contains("--prototype-smoke-test");
    public static string? SmokeArchive => Environment.GetCommandLineArgs()
        .FirstOrDefault(argument => argument.StartsWith("--smoke-modpack=", StringComparison.Ordinal))?["--smoke-modpack=".Length..];
    private readonly SemaphoreSlim installLock = new(1);
    private readonly HttpClient http = new();
    private readonly string? workspace = FindWorkspace();
    public string DataDirectory => workspace == null
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SplitscreenUltimateData")
        : Path.Combine(workspace, "Splitscreen Ultimate");
    public string MinecraftDirectory => Path.Combine(DataDirectory, "minecraft");
    public string InstanceDirectory => Smoke ? Path.Combine(MinecraftDirectory, "smoke") : MinecraftDirectory;
    private static string? FindWorkspace()
    {
        if (Directory.Exists(Path.Combine(AppContext.BaseDirectory, "bundled-mods"))) return null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (Directory.Exists(Path.Combine(dir.FullName, "simple_controller_support")) &&
                Directory.Exists(Path.Combine(dir.FullName, "splitscreen_ultimate"))) return dir.FullName;
        return null;
    }
    private MinecraftPath Paths(string gameDirectory) => new(gameDirectory) {
        Library = Path.Combine(MinecraftDirectory, "libraries"), Versions = Path.Combine(MinecraftDirectory, "versions"),
        Assets = Path.Combine(MinecraftDirectory, "assets"), Runtime = Path.Combine(MinecraftDirectory, "runtime")
    };

    public async Task<PreparedLaunch> Prepare(MinecraftConfiguration configuration, CancellationToken cancellation)
    {
        var target = configuration.Target;
        target.Validate();
        string gameDir = configuration.GameDirectory(InstanceDirectory);
        Directory.CreateDirectory(gameDir);
        var artifacts = new RequiredModArtifacts(workspace, PackHttp.Shared,
            workspace == null ? Path.Combine(AppContext.BaseDirectory, "bundled-mods") : null);
        if (!artifacts.IsBundled && configuration.Pack == null && target == MinecraftTarget.Default &&
            target.Profile.ArchitecturyApi != null)
            StageDefaultDevelopmentMods(gameDir, target, artifacts);
        else
            await Task.Run(() => new RequiredMods(artifacts, replaceFirstParty: configuration.Pack == null)
                .Prepare(gameDir, target, cancellation), cancellation);
        StageOptions(gameDir);

        var installer = new MinecraftLauncher(Paths(MinecraftDirectory));
        string id;
        if (target.Loader == ModLoader.Fabric) {
            id = $"fabric-loader-{target.LoaderVersion}-{target.GameVersion}";
            string directory = Path.Combine(installer.MinecraftPath.Versions, id);
            string versionFile = Path.Combine(directory, id + ".json");
            bool exists = File.Exists(versionFile);
            string profile = exists
                ? await File.ReadAllTextAsync(versionFile, cancellation)
                : await http.GetStringAsync(
                    $"https://meta.fabricmc.net/v2/versions/loader/{target.GameVersion}/{target.LoaderVersion}/profile/json", cancellation);
            var metadata = JsonNode.Parse(profile)!.AsObject();
            if (metadata["id"]?.GetValue<string>() != id)
                throw new InvalidDataException("Fabric loader profile has a different ID than requested.");
            if (!exists || metadata["javaVersion"]?["component"]?.GetValue<string>() != target.Profile.JavaComponent ||
                metadata["javaVersion"]?["majorVersion"]?.GetValue<int>() != target.Profile.Java) {
                metadata["javaVersion"] = new JsonObject {
                    ["component"] = target.Profile.JavaComponent, ["majorVersion"] = target.Profile.Java
                };
                Directory.CreateDirectory(directory);
                string temporary = versionFile + ".tmp";
                try {
                    await File.WriteAllTextAsync(temporary, metadata.ToJsonString(), cancellation);
                    File.Move(temporary, versionFile, overwrite: exists);
                } finally {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }
            }
        } else {
            id = await new NeoForgeInstaller(installer).Install(target.GameVersion, target.LoaderVersion,
                new NeoForgeInstallOptions { SkipIfAlreadyInstalled = true, CancellationToken = cancellation });
        }
        await installer.InstallAsync(id, cancellation);
        return new PreparedLaunch(configuration, gameDir, id);
    }

    public async Task<Process> Launch(PlayerInstance instance, PreparedLaunch prepared, string session, int port, CancellationToken cancellation)
    {
        string gameDir = prepared.GameDirectory;
        var profile = instance.Profile ?? throw new InvalidOperationException("Choose a profile before launching Minecraft.");
        string settings = Path.Combine(Smoke ? InstanceDirectory : DataDirectory, "profiles", profile.Id.ToString("N"));
        Directory.CreateDirectory(settings);
        var launcher = new MinecraftLauncher(Paths(gameDir));
        var properties = new[] { $"-Dsplitscreen.session={session}", $"-Dsplitscreen.instance={instance.Id}",
            $"-Dsplitscreen.slot={instance.Slot}", $"-Dsplitscreen.role={(instance.Slot == 1 ? "main" : "guest")}",
            $"-Dsplitscreen.port={port}", $"-Dsplitscreen.token={instance.Token}", $"-Dsplitscreen.controller={instance.Route}",
            $"-Dsplitscreen.profileDirectory={settings}",
            $"-Dsimple_controller_support.configFile={Path.Combine(settings, "controller.json")}",
            $"-Dsimple_controller_support.controllerOnly={instance.Slot > 1}" };
        if (Smoke) {
            properties = properties.Append("-Dsplitscreen.smoke=true").ToArray();
            if (prepared.Configuration.Pack != null) properties = properties.Append("-Dsplitscreen.smoke.pack=true").ToArray();
            else if (Environment.GetCommandLineArgs().Contains("--smoke-play")) {
                properties = properties.Append("-Dsplitscreen.smoke.play=true").ToArray();
                if (instance.Slot == 1 && Environment.GetCommandLineArgs().Contains("--smoke-play-history"))
                    properties = properties.Append("-Dsplitscreen.smoke.play.history=true").ToArray();
            }
        }

        Process process;
        // Process preparation also updates CmlLib's shared version metadata.
        await installLock.WaitAsync(cancellation);
        try
        {
            cancellation.ThrowIfCancellationRequested();
            process = await launcher.CreateProcessAsync(prepared.VersionId, new MLaunchOption {
                Session = MSession.CreateOfflineSession(profile.Name), MaximumRamMb = prepared.Configuration.MaximumRamMb,
                ScreenWidth = 960, ScreenHeight = 540, FullScreen = false,
                ExtraJvmArguments = properties.Select(p => new MArgument(p))
            });
        }
        finally { installLock.Release(); }
        cancellation.ThrowIfCancellationRequested();
        process.StartInfo.WorkingDirectory = gameDir;
        process.StartInfo.RedirectStandardOutput = process.StartInfo.RedirectStandardError = true;
        process.StartInfo.UseShellExecute = false;
        process.StartInfo.Environment.Remove(ModpackImporter.CurseForgeKeyVariable);
        string logs = Path.Combine(DataDirectory, Smoke ? "minecraft/smoke/launcher-logs" : "launcher-logs", session);
        Directory.CreateDirectory(logs);
        var log = new StreamWriter(Path.Combine(logs, $"player{instance.Slot}-{instance.Id}.log"), false) { AutoFlush = true };
        object logLock = new();
        void Log(string? value) { if (value != null) lock (logLock) { try { log.WriteLine(value); } catch (ObjectDisposedException) { } } }
        process.OutputDataReceived += (_, e) => Log(e.Data); process.ErrorDataReceived += (_, e) => Log(e.Data);
        process.EnableRaisingEvents = true;
        process.Exited += (_, _) => { lock (logLock) log.Dispose(); };
        bool started = false;
        try {
            cancellation.ThrowIfCancellationRequested();
            started = process.Start();
            if (!started) throw new InvalidOperationException("Minecraft did not start.");
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            return process;
        }
        catch {
            if (started && !process.HasExited) process.Kill(true);
            log.Dispose();
            process.Dispose();
            throw;
        }
    }
    private static void StageDefaultDevelopmentMods(string gameDir, MinecraftTarget target, RequiredModArtifacts artifacts)
    {
        string cache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".gradle", "caches", "modules-2", "files-2.1");
        string Cached(string group, string artifact, string version) {
            string root = Path.Combine(cache, group, artifact, version);
            return (Directory.Exists(root) ? Directory.EnumerateFiles(root, artifact + "-" + version + ".jar", SearchOption.AllDirectories).FirstOrDefault() : null)
                ?? throw new FileNotFoundException($"Missing cached {artifact} {version}; build the Fabric mods first.");
        }
        string[] jars = {
            artifacts.WorkspaceJar(RequiredModArtifacts.Controller, target),
            artifacts.WorkspaceJar(RequiredModArtifacts.Splitscreen, target),
            Cached("dev.architectury", "architectury-fabric", target.Profile.ArchitecturyApi!),
            Cached("net.fabricmc.fabric-api", "fabric-api", target.Profile.FabricApi) };
        foreach (string jar in jars) if (!File.Exists(jar)) throw new FileNotFoundException("Build the prototype first: " + jar);
        string mods = Path.Combine(gameDir, "mods"); Directory.CreateDirectory(mods);
        string[] managed = { RequiredModArtifacts.Controller, RequiredModArtifacts.Splitscreen,
            RequiredModArtifacts.Architectury, target.Profile.FabricApiId };
        foreach (string old in Directory.EnumerateFiles(mods, "*.jar")) {
            using var zip = ZipFile.OpenRead(old); var metadata = zip.GetEntry("fabric.mod.json"); if (metadata == null) continue;
            using var reader = new StreamReader(metadata.Open());
            string? id = JsonNode.Parse(reader.ReadToEnd())?["id"]?.GetValue<string>();
            if (id != null && managed.Contains(id)) { reader.Dispose(); zip.Dispose(); File.Delete(old); }
        }
        foreach (string jar in jars) File.Copy(jar, Path.Combine(mods, Path.GetFileName(jar)), true);
    }

    private static void StageOptions(string gameDir)
    {
        string options = Path.Combine(gameDir, "options.txt");
        var settings = File.Exists(options) ? File.ReadAllLines(options) : Array.Empty<string>();
        if (Smoke) {
            settings = settings.Where(l => !l.StartsWith("renderDistance:") && !l.StartsWith("simulationDistance:") && !l.StartsWith("maxFps:"))
                .Concat(new[] { "renderDistance:4", "simulationDistance:5", "maxFps:30" }).ToArray();
        }
        File.WriteAllLines(options, settings.Where(l => !l.StartsWith("fullscreen:") &&
            !l.StartsWith("onboardAccessibility:") && !l.StartsWith("tutorialStep:"))
            .Append("fullscreen:false").Append("onboardAccessibility:false").Append("tutorialStep:none"));
    }
}
