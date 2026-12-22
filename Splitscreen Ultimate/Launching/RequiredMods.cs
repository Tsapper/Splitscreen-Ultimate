using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Splitscreen_Ultimate.Configurations;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.Launching;

internal sealed class RequiredMods(RequiredModArtifacts artifacts, bool replaceFirstParty = false)
{
    public async Task Prepare(string game, MinecraftTarget target, CancellationToken cancellation)
    {
        string mods = Path.Combine(game, "mods");
        Directory.CreateDirectory(mods);
        var required = new HashSet<string>(StringComparer.Ordinal) {
            RequiredModArtifacts.Splitscreen, RequiredModArtifacts.Controller
        };
        if (target.Profile.ArchitecturyApi != null) required.Add(RequiredModArtifacts.Architectury);
        if (target.Loader == ModLoader.Fabric) required.Add(target.Profile.FabricApiId);
        var installed = Directory.EnumerateFiles(mods, "*.jar")
            .SelectMany(file => RequiredModMetadata.Read(file, required)).ToLookup(mod => mod.Id);
        var picked = new Dictionary<string, RequiredModMetadata>();
        foreach (string id in required) {
            var definitions = installed[id].ToArray();
            if (definitions.Length == 0) continue;
            var providers = definitions.GroupBy(mod => mod.File).ToArray();
            if (providers.Length != 1)
                throw new InvalidDataException($"Duplicate {id} mods: {string.Join(", ", providers.Select(group => Path.GetFileName(group.Key)))}.");
            var matching = providers[0].Where(mod => mod.Loader == target.Loader).ToArray();
            if (matching.Length != 1)
                throw new InvalidDataException($"{Path.GetFileName(providers[0].Key)} must contain one {target.Loader} definition for {id}.");
            picked.Add(id, matching[0]);
        }
        var replaced = new List<string>();
        // A legacy Fabric API Maven aggregate has metadata but no nested
        // modules. Replace incomplete copies while retaining complete APIs
        // from imported packs (including separately installed modules).
        if (target.Profile.FabricApiDistribution != null &&
            picked.TryGetValue(target.Profile.FabricApiId, out var legacyApi) &&
            !HasLegacyFabricModules(legacyApi.File, mods)) {
            if (RequiredModMetadata.Read(legacyApi.File, null).Any(mod => mod.Id != legacyApi.Id))
                throw new InvalidDataException($"{Path.GetFileName(legacyApi.File)} includes other mods. Separate Fabric API before replacing it.");
            picked.Remove(legacyApi.Id);
            replaced.Add(legacyApi.File);
        }
        if (artifacts.IsBundled || replaceFirstParty) {
            foreach (string id in required.Where(RequiredModArtifacts.IsFirstParty)) {
                string bundled = artifacts.FirstPartyJar(id, target);
                if (!File.Exists(bundled)) throw new FileNotFoundException($"The installed release is missing {id} for {target.Loader}.");
                if (!picked.TryGetValue(id, out var current) || SameContents(current.File, bundled)) continue;
                // Never remove an archive that also provides another mod.
                if (RequiredModMetadata.Read(current.File, null).Any(mod => mod.Id != id))
                    throw new InvalidDataException($"{Path.GetFileName(current.File)} includes other mods. Separate {id} before updating it.");
                picked.Remove(id);
                replaced.Add(current.File);
            }
        }
        CheckCompatibility(picked, target);
        string[] missing = required.Where(id => !picked.ContainsKey(id)).ToArray();
        if (missing.Length == 0) return;

        string staging = Path.Combine(game, ".splitscreen-mods-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        var staged = new List<(string Source, string Destination)>();
        var copied = new List<string>();
        var archived = new List<(string Original, string Backup)>();
        try {
            foreach (string id in missing) {
                string file = await artifacts.Stage(id, target, staging, cancellation);
                var actual = RequiredModMetadata.Read(file, required).Where(mod => mod.Loader == target.Loader).ToArray();
                if (actual.Length != 1 || actual[0].Id != id)
                    throw new InvalidDataException($"{Path.GetFileName(file)} does not provide {id} for {target.Loader}.");
                picked.Add(id, actual[0]);
                staged.Add((file, Path.Combine(mods, Path.GetFileName(file))));
            }
            CheckCompatibility(picked, target);
            foreach (var (_, destination) in staged)
                if (File.Exists(destination) && !replaced.Contains(destination, StringComparer.OrdinalIgnoreCase))
                    throw new IOException($"The existing file {Path.GetFileName(destination)} conflicts with a required mod.");
            if (replaced.Count > 0) {
                // Keep old pack-supplied and managed JARs out of the active mods directory.
                string backups = Path.Combine(game, "splitscreen-mod-backups", Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(backups);
                foreach (string original in replaced) {
                    cancellation.ThrowIfCancellationRequested();
                    string backup = Path.Combine(backups, Path.GetFileName(original));
                    File.Move(original, backup);
                    archived.Add((original, backup));
                }
            }
            foreach (var (source, destination) in staged) {
                cancellation.ThrowIfCancellationRequested();
                File.Move(source, destination);
                copied.Add(destination);
            }
        } catch {
            foreach (string path in copied) File.Delete(path);
            foreach (var (original, backup) in archived) File.Move(backup, original);
            throw;
        } finally {
            Directory.Delete(staging, recursive: true);
        }
    }

    private static bool SameContents(string left, string right)
    {
        using var first = File.OpenRead(left);
        using var second = File.OpenRead(right);
        return first.Length == second.Length && SHA256.HashData(first).SequenceEqual(SHA256.HashData(second));
    }

    private static bool HasLegacyFabricModules(string api, string mods)
    {
        var missing = new HashSet<string>(StringComparer.Ordinal) { "fabric-rendering-v1", "fabric-lifecycle-events-v1" };
        using (var zip = ZipFile.OpenRead(api)) {
            missing.RemoveWhere(id => zip.Entries.Any(entry =>
                entry.FullName.StartsWith($"META-INF/jars/{id}-", StringComparison.Ordinal) &&
                entry.FullName.EndsWith(".jar", StringComparison.Ordinal)));
        }
        if (missing.Count == 0) return true;
        foreach (string file in Directory.EnumerateFiles(mods, "*.jar")) {
            foreach (var module in RequiredModMetadata.Read(file, missing).Where(mod => mod.Loader == ModLoader.Fabric))
                missing.Remove(module.Id);
            if (missing.Count == 0) return true;
        }
        return false;
    }

    private static void CheckCompatibility(Dictionary<string, RequiredModMetadata> installed, MinecraftTarget target)
    {
        var versions = installed.ToDictionary(pair => pair.Key, pair => pair.Value.Version);
        versions["minecraft"] = target.GameVersion;
        versions["java"] = target.Profile.Java.ToString();
        versions[target.Loader == ModLoader.Fabric ? "fabricloader" : "neoforge"] = target.LoaderVersion;
        foreach (var mod in installed.Values) {
            string file = Path.GetFileName(mod.File);
            if (!mod.Client || string.IsNullOrWhiteSpace(mod.Version))
                throw new InvalidDataException($"{file} does not provide a versioned client mod for {mod.Id}.");
            if (mod.Id == RequiredModArtifacts.Splitscreen && mod.Protocol != SessionRules.ProtocolVersion)
                throw new InvalidDataException($"{file} does not declare splitscreen IPC version {SessionRules.ProtocolVersion}. Use the current {target.Loader} build of Splitscreen Ultimate.");
            foreach (var dependency in mod.Dependencies) {
                if (!versions.TryGetValue(dependency.Id, out var version) || mod.Matches(version, dependency) != dependency.Prohibited)
                    continue;
                string requirement = string.Join(" or ", dependency.Versions);
                string provider = installed.TryGetValue(dependency.Id, out var other) ? $" in {Path.GetFileName(other.File)}" : "";
                throw new InvalidDataException($"{file} {(dependency.Prohibited ? "conflicts with" : "requires")} {dependency.Id} {requirement}. Found {version}{provider}.");
            }
        }
    }
}
