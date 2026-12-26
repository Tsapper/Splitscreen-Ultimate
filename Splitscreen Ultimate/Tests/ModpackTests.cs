using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Splitscreen_Ultimate.Configurations;
using Splitscreen_Ultimate.Launching;
using Splitscreen_Ultimate.Sessions;

internal static class ModpackTests
{
    private static readonly byte[] ExactDownload = Encoding.UTF8.GetBytes("the exact mod file");
    private static readonly string Sha1 = Convert.ToHexString(SHA1.HashData(ExactDownload));
    private static readonly string Sha512 = Convert.ToHexString(SHA512.HashData(ExactDownload));
    private static readonly IProgress<string> Progress = new Progress<string>();

    public static async Task Run(Action<bool, string> check)
    {
        string root = Path.Combine(Path.GetTempPath(), "splitscreen-modpacks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try {
            await Modrinth(root, check);
            await FabricLoaders(check);
            await CurseForge(root, check);
            await Preflight(root, check);
            await BundledUpdates(root, check);
            Console.WriteLine("Passed: Modrinth and CurseForge import, manual recovery, rollback, loader checks, non-destructive mod repair and bundled updates for both loaders.");
        } finally {
            Directory.Delete(root, true);
        }
    }

    private static async Task FabricLoaders(Action<bool, string> check)
    {
        using var client = new HttpClient(new TestHandler(_ => new HttpResponseMessage {
            Content = new StringContent("""[{"version":"0.20.10"},{"version":"0.19.4"},{"version":"0.20.1"},{"version":"invalid"}]""")
        }));
        var releases = await MinecraftVersions.FetchFabricLoaders(new PackHttp(client));
        foreach (var target in MinecraftVersions.Supported.Where(target => target.Loader == ModLoader.Fabric)) {
            var versions = MinecraftVersions.FabricLoaders(target.Profile, releases);
            check(versions.SequenceEqual(["0.19.5", "0.20.0", "0.20.1", "0.20.10"]),
                "Fabric choices merge local and online versions in numeric order, starting at the minimum");
        }
    }

    private static async Task BundledUpdates(string root, Action<bool, string> check)
    {
        string bundle = Path.Combine(root, "bundled-mods");
        using var client = new HttpClient(new TestHandler(_ => throw new InvalidOperationException("Unexpected download")));
        var artifacts = new RequiredModArtifacts(null, new PackHttp(client), bundle);
        var prepare = new RequiredMods(artifacts);
        foreach (var loader in new[] { ModLoader.Fabric, ModLoader.NeoForge }) {
            string game = Path.Combine(root, $"packaged-{loader}");
            string mods = Path.Combine(game, "mods");
            string controller = Path.Combine(mods, "simple_controller_support.jar");
            string splitscreen = Path.Combine(mods, "old-splitscreen.jar");
            string architecture = Path.Combine(mods, "pack-architectury.jar");
            var target = loader == ModLoader.Fabric ? MinecraftTarget.Default : new MinecraftTarget("1.21.1", loader, "21.1.248");
            string bundledController = artifacts.FirstPartyJar(RequiredModArtifacts.Controller, target);
            string bundledSplitscreen = artifacts.FirstPartyJar(RequiredModArtifacts.Splitscreen, target);
            if (loader == ModLoader.Fabric) {
                FabricJar(controller, RequiredModArtifacts.Controller, "1.1.0");
                FabricJar(splitscreen, RequiredModArtifacts.Splitscreen, "1.0.0", 2);
                FabricJar(architecture, RequiredModArtifacts.Architectury, "13.0.12");
                FabricJar(Path.Combine(mods, "pack-fabric-api.jar"), RequiredModArtifacts.FabricApi, "0.116.17+1.21.1");
                FabricJar(bundledController, RequiredModArtifacts.Controller, "1.1.0", dependencies: new { minecraft = "~1.21.1" });
                FabricJar(bundledSplitscreen, RequiredModArtifacts.Splitscreen, "1.0.0", 2);
            } else {
                NeoJar(controller, RequiredModArtifacts.Controller, "1.1.0");
                NeoJar(splitscreen, RequiredModArtifacts.Splitscreen, "1.0.0", 2);
                NeoJar(architecture, RequiredModArtifacts.Architectury, "13.0.12");
                NeoJar(bundledController, RequiredModArtifacts.Controller, "1.2.0");
                NeoJar(bundledSplitscreen, RequiredModArtifacts.Splitscreen, "1.0.0", 2);
            }
            string save = Path.Combine(game, "saves", "world.dat");
            Directory.CreateDirectory(Path.GetDirectoryName(save)!);
            File.WriteAllText(save, "world data");
            byte[] oldController = File.ReadAllBytes(controller);
            byte[] oldSplitscreen = File.ReadAllBytes(splitscreen);
            byte[] oldArchitecture = File.ReadAllBytes(architecture);
            await Expect<InvalidDataException>(() => prepare.Prepare(game, target, default), $"IPC version {SessionRules.ProtocolVersion}");
            check(File.ReadAllBytes(controller).SequenceEqual(oldController) && File.ReadAllBytes(splitscreen).SequenceEqual(oldSplitscreen),
                $"{loader} invalid bundled mod leaves both installed mods intact");
            if (loader == ModLoader.Fabric) FabricJar(bundledSplitscreen, RequiredModArtifacts.Splitscreen, "1.0.0", SessionRules.ProtocolVersion);
            else NeoJar(bundledSplitscreen, RequiredModArtifacts.Splitscreen, "1.0.0", SessionRules.ProtocolVersion);
            await prepare.Prepare(game, target, default);
            check(File.ReadAllBytes(controller).SequenceEqual(File.ReadAllBytes(bundledController)) &&
                File.ReadAllBytes(Path.Combine(mods, "splitscreen_ultimate.jar")).SequenceEqual(File.ReadAllBytes(bundledSplitscreen)) && !File.Exists(splitscreen),
                $"{loader} replaces both first-party mods with the bundled bytes, including unchanged version numbers");
            check(File.ReadAllBytes(architecture).SequenceEqual(oldArchitecture) && File.ReadAllText(save) == "world data",
                $"{loader} update preserves imported dependencies and world data");
            string backups = Path.Combine(game, "splitscreen-mod-backups");
            check(Directory.GetFiles(backups, "*.jar", SearchOption.AllDirectories).Length == 2, "Previous mod files are preserved outside the active mods directory");
            await prepare.Prepare(game, target, default);
            check(Directory.GetFiles(backups, "*.jar", SearchOption.AllDirectories).Length == 2, "Unchanged bundled mods are not replaced again");
        }
        var legacy = new MinecraftTarget("1.16.1", ModLoader.Fabric, "0.19.5");
        legacy.Validate();
        check(MinecraftVersions.Supported.Contains(legacy) &&
            MinecraftVersions.Supported.Count(target => target.GameVersion == "1.16.1") == 1 &&
            legacy.Profile.Java == 17, "Catalog lists the Fabric-only legacy target and its Java requirement");
        string legacyLibrary = Path.Combine(root, "legacy-library.json");
        var created = new ConfigurationStore(legacyLibrary).Save(null, "Legacy Minecraft", 2048, legacy);
        check(new ConfigurationStore(legacyLibrary).Configurations.Any(configuration =>
            configuration.Id == created.Id && configuration.Target == legacy), "A new legacy plain instance keeps its Minecraft and loader selection");
        await Expect<InvalidDataException>(() => Task.Run(() =>
            (legacy with { Loader = ModLoader.NeoForge, LoaderVersion = "21.1.248" }).Validate()), "unsupported");
        string legacyGame = Path.Combine(root, "packaged-legacy");
        FabricJar(artifacts.FirstPartyJar(RequiredModArtifacts.Controller, legacy), RequiredModArtifacts.Controller, "1.1.0",
            dependencies: new { minecraft = "=1.16.1", java = ">=17", fabric = "*" });
        FabricJar(artifacts.FirstPartyJar(RequiredModArtifacts.Splitscreen, legacy), RequiredModArtifacts.Splitscreen, "1.0.0", SessionRules.ProtocolVersion,
            new { minecraft = "=1.16.1", java = ">=17", fabric = "*" });
        string legacyApi = Path.Combine(bundle, "1.16.1", "fabric", "fabric.jar");
        WriteArchive(legacyApi, ("fabric.mod.json", """{"id":"fabric","version":"0.18.0+build.387-1.16.1","depends":{"minecraft":"=1.16.1"}}"""),
            ("META-INF/jars/fabric-rendering-v1-test.jar", "test module"),
            ("META-INF/jars/fabric-lifecycle-events-v1-test.jar", "test module"));
        FabricJar(Path.Combine(legacyGame, "mods", "fabric.jar"), "fabric", "0.18.0+build.387-1.16.1",
            dependencies: new { minecraft = "=1.16.1" });
        await prepare.Prepare(legacyGame, legacy, default);
        check(Directory.GetFiles(Path.Combine(legacyGame, "mods"), "*.jar").Length == 3 &&
            File.ReadAllBytes(Path.Combine(legacyGame, "mods", "fabric.jar")).SequenceEqual(File.ReadAllBytes(legacyApi)),
            "Legacy preflight stages its own two mods and repairs an incomplete Fabric API");
        await prepare.Prepare(legacyGame, legacy, default);
        check(Directory.GetFiles(Path.Combine(legacyGame, "splitscreen-mod-backups"), "*.jar", SearchOption.AllDirectories).Length == 1,
            "Legacy preflight retains the complete Fabric API on later launches");
    }

    private static async Task Modrinth(string root, Action<bool, string> check)
    {
        string archive = Path.Combine(root, "fabric.mrpack");
        var files = new[] {
            IndexFile("mods/client.jar", "optional"), IndexFile("mods/server.jar", "unsupported"),
            IndexFile("configs/download.txt", "required")
        };
        WriteArchive(archive, ("modrinth.index.json", ModrinthIndex("1.21.1", "0.16.4", files)),
            ("overrides/configs/download.txt", "common"), ("client-overrides/configs/download.txt", "client"),
            ("server-overrides/configs/only-server.txt", "server"));
        string runtime = Path.Combine(root, "mr-runtime");
        string storePath = Path.Combine(root, "mr-instances.json");
        File.WriteAllText(storePath, """
            {"Version":1,"Configurations":[{"Id":"00000000-0000-0000-0000-000000000001","Name":"Default Minecraft","MaximumRamMb":2048}]}
            """);
        var store = new ConfigurationStore(storePath);
        check(store.Configurations.Single().Target == MinecraftTarget.Default, "Legacy instances receive the existing Fabric defaults");
        using var client = new HttpClient(new TestHandler(request => request.RequestUri!.AbsolutePath == "/bad"
            ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[ExactDownload.Length]) }
            : Binary(ExactDownload)));
        var importer = new ModpackImporter(store, runtime, new PackHttp(client), null);
        var preview = ModpackManifest.Inspect(archive);
        check(preview.Target.NeedsFabricUpdate && preview.Target.LoaderVersion == "0.16.4", "Preview retains the pack's declared Fabric pin");
        await Expect<InvalidDataException>(() => importer.Import(preview, "Pack", 4096, false, Progress, NoManual, default));
        check(!Directory.Exists(runtime), "No files are installed before an older Fabric pin is confirmed");
        var saved = await importer.Import(preview, "Pack", 4096, true, Progress, NoManual, default);
        string game = saved.GameDirectory(runtime);
        check(saved.Pack?.Source == PackSource.Modrinth && saved.Target == MinecraftTarget.Default && saved.MaximumRamMb == 4096,
            "Confirmed loader, release metadata and memory persist");
        check(File.ReadAllBytes(Path.Combine(game, "mods/client.jar")).SequenceEqual(ExactDownload) && !File.Exists(Path.Combine(game, "mods/server.jar")),
            "Client optional files are included, server-only files are skipped, and a bad mirror can be retried");
        check(File.ReadAllText(Path.Combine(game, "configs/download.txt")) == "client" && !File.Exists(Path.Combine(game, "configs/only-server.txt")),
            "Overrides layer over exact downloads and only client overrides are applied");
        var reloaded = new ConfigurationStore(storePath);
        check(reloaded.Configurations.Contains(saved), "Saved pack metadata round-trips through version 2");
        check(reloaded.Save(saved.Id, "Renamed", 4608).Pack == saved.Pack, "Editing preserves imported metadata");

        string invalid = Path.Combine(root, "invalid.mrpack");
        WriteArchive(invalid, ("modrinth.index.json", ModrinthIndex("1.21.4", "0.19.5", [])));
        await Expect<InvalidDataException>(() => Task.FromResult(ModpackManifest.Inspect(invalid)), "1.21.4");
        WriteArchive(invalid, ("modrinth.index.json", ModrinthIndex("1.21.1", "0.19.5", [])), ("overrides/../outside.txt", "bad"));
        await Expect<InvalidDataException>(() => Task.FromResult(ModpackManifest.Inspect(invalid)), "path");
        WriteArchive(invalid, ("modrinth.index.json", ModrinthIndex("1.21.1", "0.19.5", [])),
            ("overrides/mods/One.jar", "one"), ("overrides/mods/one.jar", "two"));
        await Expect<InvalidDataException>(() => Task.FromResult(ModpackManifest.Inspect(invalid)), "Conflicting");

        WriteArchive(invalid, ("modrinth.index.json", ModrinthIndex("1.21.1", "0.19.5", [IndexFile("mods/a.jar", "required", mirrors: false)])));
        await Expect<IOException>(() => importer.Import(ModpackManifest.Inspect(invalid), "Broken", 2048, false, Progress, NoManual, default), "verify");
        check(store.Configurations.Count == 2 && !Directory.EnumerateDirectories(Path.Combine(runtime, "instances"), ".import-*").Any(),
            "Download failures leave the library and staging clean");

        string blockedStore = Path.Combine(root, "blocked-instances.json");
        var unpublished = new ConfigurationStore(blockedStore);
        Directory.CreateDirectory(blockedStore);
        string blockedRuntime = Path.Combine(root, "blocked-runtime");
        var unpublishedImporter = new ModpackImporter(unpublished, blockedRuntime, new PackHttp(client), null);
        await Expect<UnauthorizedAccessException>(() => unpublishedImporter.Import(preview, "Blocked import", 2048, true, Progress, NoManual, default));
        check(unpublished.Configurations.Count == 1 && !Directory.EnumerateDirectories(Path.Combine(blockedRuntime, "instances")).Any(),
            "A failed metadata write rolls back the published directory");
    }

    private static async Task CurseForge(string root, Action<bool, string> check)
    {
        var downloads = Path.Combine(root, "downloads");
        var installed = Path.Combine(root, "installed-curseforge");
        Directory.CreateDirectory(downloads);
        Directory.CreateDirectory(Path.Combine(installed, "mods"));
        File.WriteAllBytes(Path.Combine(downloads, "manual.jar"), new byte[ExactDownload.Length]);
        File.WriteAllBytes(Path.Combine(installed, "mods", "manual (1).jar"), ExactDownload);
        string archive = Path.Combine(root, "neo.zip");
        string world = Path.Combine(root, "world.zip");
        WriteArchive(world, ("Example World/level.dat", "world marker"), ("Example World/region/r.0.0.mca", "region"));
        byte[] worldBytes = File.ReadAllBytes(world);
        WriteArchive(archive, ("manifest.json", """
            {"manifestVersion":1,"manifestType":"minecraftModpack","name":"Neo sample","version":"2",
             "minecraft":{"version":"1.21.1","modLoaders":[{"id":"neoforge-21.1.248","primary":true}]},"overrides":"overrides",
             "files":[{"projectID":123,"fileID":1,"required":true},{"projectID":123,"fileID":2,"required":true},
                      {"projectID":456,"fileID":3,"required":true}]}
            """), ("overrides/options.txt", "fullscreen:true"));
        string runtime = Path.Combine(root, "cf-runtime");
        var store = new ConfigurationStore(Path.Combine(root, "cf-instances.json"));
        int requests = 0;
        using var client = new HttpClient(new TestHandler(request => {
            requests++;
            string path = request.RequestUri!.AbsolutePath;
            bool curseForge = request.RequestUri.Host == "api.curseforge.com";
            check(curseForge == request.Headers.Contains("x-api-key"), "The CurseForge key stays on official API requests");
            if (path == "/v1/mods") return Json(new { data = new[] {
                new { id = 123, classId = 6, links = new { websiteUrl = "https://www.curseforge.com/minecraft/mc-mods/test" } },
                new { id = 456, classId = 17, links = new { websiteUrl = "https://www.curseforge.com/minecraft/worlds/test" } }
            } });
            if (path == "/v1/mods/files") return Json(new { data = new[] {
                CurseFile(1, "match.jar", Sha1), CurseFile(2, "manual.jar", null),
                CurseFile(3, "world.zip", Convert.ToHexString(SHA1.HashData(worldBytes)), 456, worldBytes.Length, "https://edge.forgecdn.net/test/world")
            } });
            if (path.Contains("/version_file/")) return Json(new {
                files = new[] { new { filename = "elsewhere.jar", size = ExactDownload.Length,
                    hashes = new { sha1 = Sha1, sha512 = Sha512 }, url = "https://cdn.modrinth.com/test/exact" } }
            });
            if (path == "/test/world") return Binary(worldBytes);
            return Binary(ExactDownload);
        }));
        var http = new PackHttp(client);
        var preview = ModpackManifest.Inspect(archive);
        await Expect<IOException>(() => new ModpackImporter(store, runtime, http, null)
            .Import(preview, "Missing key", 2048, false, Progress, NoManual, default), "API_KEY");
        check(requests == 0, "Missing CurseForge credentials stop before the first request");
        int attempts = 0;
        var importer = new ModpackImporter(store, runtime, http, "fixture-key");
        var saved = await importer.Import(preview, "Neo sample", 2048, false, Progress, (manual, _) => {
            check(store.Configurations.Count == 1 && manual.Files.Count == 1 && manual.Files[0].Website.AbsolutePath.EndsWith("/files/2"),
                "Only unavailable files are requested manually and the installation has not yet been published");
            check(manual.PreviousFolderIncomplete == (attempts == 1), "Manual retry reports incorrect files");
            return Task.FromResult<string?>(attempts++ == 0 ? downloads : installed);
        }, default);
        string game = saved.GameDirectory(runtime);
        check(saved.Target == new MinecraftTarget("1.21.1", ModLoader.NeoForge, "21.1.248") &&
            File.ReadAllBytes(Path.Combine(game, "mods/match.jar")).SequenceEqual(ExactDownload) &&
            File.ReadAllBytes(Path.Combine(game, "mods/manual.jar")).SequenceEqual(ExactDownload) && File.Exists(Path.Combine(game, "options.txt")),
            "NeoForge keeps its declared version and both exact-hash fallback and verified local copies install");
        check(File.Exists(Path.Combine(game, "saves/Example World/level.dat")) && !File.Exists(Path.Combine(game, "saves/world.zip")),
            "A referenced CurseForge world is available as an extracted save");

        using var cancellation = new CancellationTokenSource();
        await Expect<OperationCanceledException>(() => importer.Import(preview, "Canceled", 2048, false, Progress, (_, _) => {
            cancellation.Cancel();
            return Task.FromResult<string?>(null);
        }, cancellation.Token));
        check(store.Configurations.Count == 2 && Directory.EnumerateDirectories(Path.Combine(runtime, "instances")).Count() == 1,
            "Canceling manual recovery rolls back all staged downloads");
    }

    private static async Task Preflight(string root, Action<bool, string> check)
    {
        string workspace = Path.Combine(root, "test-workspace");
        string game = Path.Combine(root, "preflight-fabric");
        string mods = Path.Combine(game, "mods");
        using var client = new HttpClient(new TestHandler(request => {
            if (request.RequestUri!.AbsolutePath.Contains("/version/Mys3P7lK")) {
                string temporary = Path.Combine(root, "pinned-fabric-api.jar");
                FabricJar(temporary, "fabric-api", "0.116.17+1.21.1", dependencies: new { minecraft = ">=1.21- <1.21.2-" });
                byte[] jar = File.ReadAllBytes(temporary);
                return Json(new { files = new[] { new { filename = "fabric-api.jar", primary = true, size = jar.Length,
                    hashes = new { sha512 = Convert.ToHexString(SHA512.HashData(jar)) }, url = "https://cdn.modrinth.com/test/fabric-api" } } });
            }
            if (request.RequestUri.AbsolutePath == "/test/fabric-api") return Binary(File.ReadAllBytes(Path.Combine(root, "pinned-fabric-api.jar")));
            throw new InvalidOperationException($"Unexpected download: {request.RequestUri}");
        }));
        var artifacts = new RequiredModArtifacts(workspace, new PackHttp(client));
        var prepare = new RequiredMods(artifacts);
        FabricJar(artifacts.WorkspaceJar("splitscreen_ultimate", MinecraftTarget.Default), "splitscreen_ultimate", "1.0.0", SessionRules.ProtocolVersion,
            new { simple_controller_support = ">=1.1.0 <2.0.0", fabricloader = ">=0.19.5", architectury = ">=13.0.11", minecraft = "~1.21.1" });
        FabricJar(artifacts.WorkspaceJar("simple_controller_support", MinecraftTarget.Default), "simple_controller_support", "1.1.0");
        string architectury = Path.Combine(mods, "from-pack.jar");
        FabricJar(architectury, "architectury", "13.0.12", dependencies: new { minecraft = new[] { "~1.21.1", "1.20.x" } });
        byte[] original = File.ReadAllBytes(architectury);
        string multiline = Path.Combine(mods, "multiline-description.jar");
        WriteArchive(multiline, ("fabric.mod.json", """
            {
              "schemaVersion": 1,
              "id": "bwncr",
              "version": "3.20.4",
              "description": "The \"first\" line
            and the second line."
            }
            """));
        byte[] multilineOriginal = File.ReadAllBytes(multiline);
        await prepare.Prepare(game, MinecraftTarget.Default, default);
        check(Directory.EnumerateFiles(mods, "*.jar").Count() == 5 && File.ReadAllBytes(architectury).SequenceEqual(original),
            "Fabric preflight keeps compatible pack mods and installs only missing workspace and pinned JARs");
        check(File.ReadAllBytes(multiline).SequenceEqual(multilineOriginal),
            "A Fabric mod with literal line breaks in its description passes preflight without a JAR rewrite");
        await prepare.Prepare(game, MinecraftTarget.Default, default);
        string malformed = Path.Combine(mods, "malformed.jar");
        WriteArchive(malformed, ("fabric.mod.json", """{"id" "bwncr","version":"3.20.4"}"""));
        await Expect<InvalidDataException>(() => prepare.Prepare(game, MinecraftTarget.Default, default), "malformed.jar");
        File.Delete(malformed);
        File.Copy(architectury, Path.Combine(mods, "duplicate.jar"));
        await Expect<InvalidDataException>(() => prepare.Prepare(game, MinecraftTarget.Default, default), "duplicate.jar");
        File.Delete(Path.Combine(mods, "duplicate.jar"));
        FabricJar(architectury, "architectury", "13.0.10");
        await Expect<InvalidDataException>(() => prepare.Prepare(game, MinecraftTarget.Default, default), "13.0.10");
        FabricJar(Path.Combine(mods, "splitscreen_ultimate.jar"), "splitscreen_ultimate", "1.0.0");
        await Expect<InvalidDataException>(() => prepare.Prepare(game, MinecraftTarget.Default, default), $"IPC version {SessionRules.ProtocolVersion}");

        string neo = Path.Combine(root, "preflight-neo");
        string neoMods = Path.Combine(neo, "mods");
        var neoTarget = new MinecraftTarget("1.21.1", ModLoader.NeoForge, "21.1.248");
        NeoJar(Path.Combine(neoMods, "architectury.jar"), "architectury", "13.0.11");
        NeoJar(Path.Combine(neoMods, "controller.jar"), "simple_controller_support", "1.1.0");
        NeoJar(artifacts.WorkspaceJar("splitscreen_ultimate", neoTarget), "splitscreen_ultimate", "1.0.0", SessionRules.ProtocolVersion);
        await prepare.Prepare(neo, neoTarget, default);
        check(Directory.EnumerateFiles(neoMods, "*.jar").Count() == 3, "NeoForge preflight accepts TOML dependencies and does not require Fabric API");
        FabricJar(Path.Combine(neoMods, "architectury.jar"), "architectury", "13.0.11");
        await Expect<InvalidDataException>(() => prepare.Prepare(neo, neoTarget, default), "NeoForge definition");
    }

    private static string ModrinthIndex(string game, string loader, object[] files) => JsonSerializer.Serialize(new {
        formatVersion = 1, game = "minecraft", name = "Fabric example", versionId = "1.0",
        dependencies = new Dictionary<string, string> { ["minecraft"] = game, ["fabric-loader"] = loader }, files
    });
    private static object IndexFile(string path, string environment, bool mirrors = true) => new {
        path, env = new { client = environment }, fileSize = ExactDownload.Length, hashes = new { sha1 = Sha1, sha512 = Sha512 },
        downloads = mirrors ? new[] { "https://cdn.modrinth.com/bad", "https://cdn.modrinth.com/exact" } : ["https://cdn.modrinth.com/bad"]
    };
    private static object CurseFile(int id, string name, string? sha1, int modId = 123, int? length = null, string? downloadUrl = null) => new {
        id, modId, fileName = name, fileLength = length ?? ExactDownload.Length, downloadUrl,
        hashes = new[] { new { algo = sha1 == null ? 2 : 1, value = sha1 ?? Convert.ToHexString(MD5.HashData(ExactDownload)) } }
    };
    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value)) };
    private static HttpResponseMessage Binary(byte[] value) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(value) };
    private static Task<string?> NoManual(ManualPackFiles _, CancellationToken __) => throw new InvalidOperationException("Unexpected manual fallback.");

    private static void FabricJar(string path, string id, string version, int? protocol = null, object? dependencies = null)
    {
        var json = JsonSerializer.Serialize(new {
            id, version, custom = protocol == null ? new Dictionary<string, int>() : new() { ["splitscreen:ipc_protocol"] = protocol.Value },
            depends = dependencies ?? new { }
        });
        WriteArchive(path, ("fabric.mod.json", json));
    }

    private static void NeoJar(string path, string id, string version, int? protocol = null) => WriteArchive(path,
        ("META-INF/neoforge.mods.toml", $$"""
            modLoader = "javafml"
            [[mods]]
            modId = "{{id}}"
            version = "{{version}}"
            {{(protocol is int number ? $"[modproperties.{id}]\nipc_protocol = {number}" : "")}}
            [[dependencies.{{id}}]]
            modId = "minecraft"
            type = "required"
            versionRange = "[1.21.1,1.21.2)"
            [[dependencies.{{id}}]]
            modId = "neoforge"
            type = "required"
            versionRange = "[21.1,)"
            """));

    private static void WriteArchive(string path, params (string Name, string Text)[] files)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var output = File.Create(path);
        using var archive = new ZipArchive(output, ZipArchiveMode.Create);
        foreach (var file in files) {
            using var writer = new StreamWriter(archive.CreateEntry(file.Name).Open());
            writer.Write(file.Text);
        }
    }

    private static async Task Expect<T>(Func<Task> action, string? message = null) where T : Exception
    {
        try { await action(); }
        catch (T e) when (message == null || e.Message.Contains(message, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception($"Expected {typeof(T).Name} containing {message}.");
    }

    private sealed class TestHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request));
        }
    }
}
