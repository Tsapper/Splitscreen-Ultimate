using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Splitscreen_Ultimate.Configurations;

internal sealed record ManualPackFiles(IReadOnlyList<CursePackFile> Files, bool PreviousFolderIncomplete);

internal sealed class ModpackImporter(ConfigurationStore store, string minecraftDirectory, PackHttp http, string? curseForgeKey)
{
    public const string CurseForgeKeyVariable = "SPLITSCREEN_CURSEFORGE_API_KEY";

    public async Task<MinecraftConfiguration> Import(
        PackPreview preview, string name, int memory, bool acceptFabricUpdate,
        IProgress<string> progress, Func<ManualPackFiles, CancellationToken, Task<string?>> chooseFolder,
        CancellationToken cancellation)
    {
        name = name.Trim();
        if (ConfigurationStore.Validate(name, memory) is { } error) throw new ArgumentException(error);
        if (store.LoadError != null) throw new IOException(store.LoadError);
        if (store.Configurations.Any(saved => saved.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That instance name already exists.");

        cancellation.ThrowIfCancellationRequested();
        using var archive = ZipFile.OpenRead(preview.ArchivePath);
        var manifest = await Task.Run(() => ModpackManifest.Read(preview.ArchivePath, archive), cancellation);
        if (manifest.Preview != preview)
            throw new IOException("The archive changed after preview. Open it again to review the new pack.");
        var target = preview.Target;
        if (target.NeedsFabricUpdate && acceptFabricUpdate)
            target = target with { LoaderVersion = MinecraftConfiguration.FabricLoaderVersion };
        target.Validate();
        if (manifest.References.Length != 0 && string.IsNullOrWhiteSpace(curseForgeKey))
            throw new IOException($"This ZIP references CurseForge files. Configure an approved {CurseForgeKeyVariable} and restart the launcher.");

        var configuration = new MinecraftConfiguration(Guid.NewGuid(), name, memory) { Pack = preview.Origin, Target = target };
        string finalDirectory = Path.GetDirectoryName(configuration.GameDirectory(minecraftDirectory))!;
        string staging = Path.Combine(Path.GetDirectoryName(finalDirectory)!, ".import-" + configuration.Id.ToString("N"));
        string game = Path.Combine(staging, "game");
        Directory.CreateDirectory(game);
        bool moved = false;
        try {
            var materializedPaths = new List<string>();
            if (manifest.References.Length != 0)
                materializedPaths.AddRange(await InstallCurseFiles(manifest.References, game, progress, chooseFolder, cancellation));
            materializedPaths.AddRange(manifest.Files.Select(file => file.Path));
            CheckLayers(materializedPaths, manifest.Layers);
            for (int index = 0; index < manifest.Files.Length; index++) {
                var file = manifest.Files[index];
                progress.Report($"Downloading file {index + 1} of {manifest.Files.Length} · {file.Path}");
                if (!await http.Download(file, PackPaths.Under(game, file.Path), cancellation))
                    throw new IOException($"Could not download and verify {file.Path}.");
            }
            progress.Report("Applying pack overrides…");
            foreach (var layer in manifest.Layers)
                await ExtractLayer(game, layer, FileMode.Create, cancellation);
            cancellation.ThrowIfCancellationRequested();
            Directory.Move(staging, finalDirectory);
            moved = true;
            var saved = store.AddImported(configuration);
            moved = false;
            return saved;
        } finally {
            if (moved) Directory.Delete(finalDirectory, recursive: true);
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static void CheckLayers(List<string> downloadedPaths, PackOverride[][] layers)
    {
        var allPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in downloadedPaths.Concat(layers.SelectMany(layer => layer.Select(item => item.Path)))) {
            if (allPaths.TryGetValue(path, out var previous) && previous != path)
                throw new InvalidDataException($"Conflicting modpack paths: {previous} and {path}");
            allPaths[path] = path;
        }
        PackPaths.CheckCollisions(allPaths.Keys);
    }

    private async Task<IEnumerable<string>> InstallCurseFiles(
        CurseReference[] references, string game, IProgress<string> progress,
        Func<ManualPackFiles, CancellationToken, Task<string?>> chooseFolder, CancellationToken cancellation)
    {
        var resolver = new CurseForgeFiles(http, curseForgeKey!);
        progress.Report($"Resolving {references.Length} CurseForge files…");
        var files = await resolver.Resolve(references, cancellation);
        PackPaths.CheckCollisions(files.Select(file => file.Download.Path));
        var missing = new List<CursePackFile>();
        var installed = new List<string>();
        for (int index = 0; index < files.Count; index++) {
            var file = files[index];
            progress.Report($"Downloading file {index + 1} of {files.Count} · {file.Download.Path}");
            string destination = PackPaths.Under(game, file.Download.Path);
            if (await http.Download(file.Download, destination, cancellation) ||
                await resolver.SameFileOnModrinth(file.Download, cancellation) is { } fallback &&
                await http.Download(fallback, destination, cancellation)) {
                installed.Add(file.Download.Path);
            } else {
                missing.Add(file);
            }
        }

        bool triedFolder = false;
        while (missing.Count > 0) {
            string? folder = await chooseFolder(new ManualPackFiles(missing.ToArray(), triedFolder), cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (folder == null) {
                if (missing.Any(file => file.Required)) throw new OperationCanceledException("The required CurseForge files are still missing.");
                break;
            }
            triedFolder = true;
            foreach (var file in missing.ToArray()) {
                string relative = file.Download.Path;
                string destination = PackPaths.Under(game, relative);
                foreach (string candidate in ManualCandidates(folder, relative)) {
                    cancellation.ThrowIfCancellationRequested();
                    if (!await PackHttp.CopyLocal(candidate, destination, file.Download, cancellation)) continue;
                    installed.Add(relative);
                    missing.Remove(file);
                    break;
                }
            }
        }
        var paths = new List<string>();
        foreach (string relative in installed) {
            if (relative.StartsWith("saves/", StringComparison.Ordinal) && relative.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                paths.AddRange(await InstallWorldArchive(game, relative, cancellation));
            else paths.Add(relative);
        }
        return paths;
    }

    private static IEnumerable<string> ManualCandidates(string folder, string relative)
    {
        string filename = Path.GetFileName(relative);
        string extension = Path.GetExtension(filename);
        string category = Path.GetDirectoryName(PackPaths.Under(folder, relative))!;
        foreach (string directory in new[] { folder, category }) {
            string exact = Path.Combine(directory, filename);
            yield return exact;
            if (!Directory.Exists(directory)) continue;
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly)) {
                if (!file.Equals(exact, StringComparison.OrdinalIgnoreCase) &&
                    Path.GetExtension(file).Equals(extension, StringComparison.OrdinalIgnoreCase))
                    yield return file;
            }
        }
    }

    private static async Task<string[]> InstallWorldArchive(string game, string relative, CancellationToken cancellation)
    {
        string path = PackPaths.Under(game, relative);
        string[] result;
        using (var archive = ZipFile.OpenRead(path)) {
            var files = ModpackManifest.ReadLayer(archive, "");
            var levels = files.Where(item => Path.GetFileName(item.Path).Equals("level.dat", StringComparison.OrdinalIgnoreCase)).ToArray();
            if (levels.Length != 1) throw new InvalidDataException($"Expected one Minecraft world in {Path.GetFileName(relative)}.");
            string level = levels[0].Path;
            int separator = level.LastIndexOf('/');
            string prefix = separator >= 0 ? level[..(separator + 1)] : "";
            string worldName = separator >= 0 ? Path.GetFileName(level[..separator]) : Path.GetFileNameWithoutExtension(relative);
            string destination = "saves/" + PackPaths.FileName(worldName) + "/";
            var world = files.Where(item => item.Path.StartsWith(prefix, StringComparison.Ordinal))
                .Select(item => item with { Path = destination + item.Path[prefix.Length..] }).ToArray();
            if (Directory.Exists(PackPaths.Under(game, destination.TrimEnd('/'))))
                throw new InvalidDataException($"A different save already uses the name {worldName}.");
            await ExtractLayer(game, world, FileMode.CreateNew, cancellation);
            result = world.Select(item => item.Path).ToArray();
        }
        File.Delete(path);
        return result;
    }

    private static async Task ExtractLayer(string game, IEnumerable<PackOverride> layer, FileMode mode, CancellationToken cancellation)
    {
        foreach (var item in layer) {
            cancellation.ThrowIfCancellationRequested();
            string destination = PackPaths.Under(game, item.Path);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var output = new FileStream(destination, mode, FileAccess.Write, FileShare.None);
            using var input = item.Entry.Open();
            if (await PackHttp.CopyBounded(input, output, item.Entry.Length, cancellation) != item.Entry.Length)
                throw new InvalidDataException($"The archive entry for {item.Path} is incomplete.");
        }
    }
}
