using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Splitscreen_Ultimate.Configurations;
using Tomlyn;
using Tomlyn.Model;

namespace Splitscreen_Ultimate.Launching;

internal sealed record ModRequirement(string Id, string[] Versions, bool Prohibited = false);
internal sealed record RequiredModMetadata(
    string File, string Id, ModLoader? Loader, string Version, int? Protocol, bool Client, ModRequirement[] Dependencies)
{
    public static IEnumerable<RequiredModMetadata> Read(string path, ISet<string>? required)
    {
        try {
            using var jar = ZipFile.OpenRead(path);
            var result = new List<RequiredModMetadata>();
            if (jar.GetEntry("fabric.mod.json") is { } fabric && ReadFabric(path, fabric, required) is { } item)
                result.Add(item);
            if (jar.GetEntry("META-INF/neoforge.mods.toml") is { } neoForge)
                result.AddRange(ReadToml(path, jar, neoForge, ModLoader.NeoForge, required));
            if (jar.GetEntry("META-INF/mods.toml") is { } forge)
                result.AddRange(ReadToml(path, jar, forge, null, required));
            return result;
        } catch (Exception e) when (e is InvalidDataException or IOException or JsonException or InvalidOperationException or
            ArgumentException or KeyNotFoundException or TomlException) {
            throw new InvalidDataException($"Could not read mod metadata in {Path.GetFileName(path)}: {e.Message}", e);
        }
    }

    private static RequiredModMetadata? ReadFabric(string path, ZipArchiveEntry entry, ISet<string>? required)
    {
        using var json = ParseFabricJson(ReadText(entry));
        var root = json.RootElement;
        string id = root.Text("id");
        if (required != null && !required.Contains(id)) return null;
        int? protocol = root.TryGetProperty("custom", out var custom) &&
            custom.TryGetProperty("splitscreen:ipc_protocol", out var value) && value.TryGetInt32(out int number) ? number : null;
        var dependencies = FabricDependencies(root, "depends", false).Concat(FabricDependencies(root, "breaks", true)).ToArray();
        return new RequiredModMetadata(path, id, ModLoader.Fabric, root.Text("version"), protocol,
            root.OptionalText("environment") != "server", dependencies);
    }

    private static JsonDocument ParseFabricJson(string metadata)
    {
        try {
            return JsonDocument.Parse(metadata);
        } catch (JsonException) {
            // Fabric's reader accepts literal line breaks in quoted metadata, including descriptions.
            var escapedMetadata = new StringBuilder(metadata.Length);
            bool quoted = false;
            bool escaped = false;
            foreach (char character in metadata) {
                if (quoted && !escaped && character is '\r' or '\n') {
                    escapedMetadata.Append(character == '\r' ? "\\r" : "\\n");
                    continue;
                }
                if (character == '"' && !escaped) quoted = !quoted;
                escaped = quoted && !escaped && character == '\\';
                escapedMetadata.Append(character);
            }
            if (escapedMetadata.Length == metadata.Length) throw;
            return JsonDocument.Parse(escapedMetadata.ToString());
        }
    }

    private static IEnumerable<ModRequirement> FabricDependencies(JsonElement root, string kind, bool prohibited)
    {
        if (!root.TryGetProperty(kind, out var dependencies)) yield break;
        foreach (var dependency in dependencies.EnumerateObject()) {
            var value = dependency.Value;
            yield return new ModRequirement(dependency.Name,
                value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().Select(item => item.GetString() ?? "").ToArray()
                : [value.GetString() ?? ""], prohibited);
        }
    }

    private static IEnumerable<RequiredModMetadata> ReadToml(
        string path, ZipArchive jar, ZipArchiveEntry entry, ModLoader? loader, ISet<string>? required)
    {
        var root = Toml.ToModel(ReadText(entry));
        foreach (var mod in Get<TomlTableArray>(root, "mods") ?? []) {
            string? id = Get<string>(mod, "modId");
            if (id == null || required != null && !required.Contains(id)) continue;
            string version = Get<string>(mod, "version") ?? "1";
            if (version == "${file.jarVersion}" && jar.GetEntry("META-INF/MANIFEST.MF") is { } manifest)
                version = Regex.Match(ReadText(manifest), @"(?m)^Implementation-Version: ([^\r\n]+)").Groups[1].Value.Trim();
            var properties = Get<TomlTable>(Get<TomlTable>(root, "modproperties"), id);
            int? protocol = properties?.TryGetValue("ipc_protocol", out var value) == true && value is long n && n <= int.MaxValue && n >= 0
                ? (int)n : null;
            var dependencies = new List<ModRequirement>();
            foreach (var dependency in Get<TomlTableArray>(Get<TomlTable>(root, "dependencies"), id) ?? []) {
                string? type = Get<string>(dependency, "type");
                string? dependencyId = Get<string>(dependency, "modId");
                if (dependencyId == null || Get<string>(dependency, "side") == "SERVER" ||
                    type is not ("required" or "incompatible") && !(dependency.TryGetValue("mandatory", out var mandatory) && mandatory is true))
                    continue;
                dependencies.Add(new ModRequirement(dependencyId, [Get<string>(dependency, "versionRange") ?? ""], type == "incompatible"));
            }
            yield return new RequiredModMetadata(path, id, loader, version, protocol, true, dependencies.ToArray());
        }
    }

    private static T? Get<T>(TomlTable? table, string key) where T : class =>
        table?.TryGetValue(key, out var value) == true ? value as T : null;

    private static string ReadText(ZipArchiveEntry entry)
    {
        if (entry.Length > 4 * 1024 * 1024) throw new InvalidDataException("The mod metadata is too large.");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }

    public bool Matches(string version, ModRequirement dependency) => dependency.Versions.Any(range =>
        Loader == ModLoader.Fabric ? MatchesFabric(version, range) : MatchesMaven(version, range));

    private static bool MatchesFabric(string version, string constraints)
    {
        foreach (string term in constraints.Split(' ', StringSplitOptions.RemoveEmptyEntries)) {
            if (term is "*" or "x" or "X") continue;
            string op = new(term.TakeWhile(c => c is '<' or '>' or '=' or '~' or '^').ToArray());
            string bound = term[op.Length..];
            if (bound.Length == 0) return false;
            var parts = bound.Split('.');
            if (parts.Any(part => part is "*" or "x" or "X")) {
                var prefix = parts.TakeWhile(part => part is not ("*" or "x" or "X"));
                if (!version.Split(['-', '+'], 2)[0].Split('.').Take(prefix.Count()).SequenceEqual(prefix)) return false;
                continue;
            }
            int order = ModVersion.Compare(version, bound);
            bool match = op switch {
                ">=" => order >= 0,
                ">" => order > 0,
                "<=" => order <= 0,
                "<" => order < 0,
                "~" => order >= 0 && SamePrefix(version, bound, 2),
                "^" => order >= 0 && SamePrefix(version, bound, 1),
                "" or "=" => order == 0,
                _ => false
            };
            if (!match) return false;
        }
        return true;
    }

    private static bool SamePrefix(string left, string right, int length)
    {
        var a = left.Split(['-', '+'], 2)[0].Split('.');
        var b = right.Split(['-', '+'], 2)[0].Split('.');
        return a.Take(Math.Min(length, b.Length)).SequenceEqual(b.Take(length));
    }

    private static bool MatchesMaven(string version, string range)
    {
        range = range.Trim();
        if (range.Length == 0) return true;
        if (range[0] is not ('[' or '(')) return true; // A Maven recommended version has no lower or upper bound.
        foreach (Match interval in Regex.Matches(range, @"([\[(])([^\])]*)([\])])")) {
            var bounds = interval.Groups[2].Value.Split(',', 2, StringSplitOptions.TrimEntries);
            if (bounds.Length == 1) {
                if (interval.Groups[1].Value == "[" && interval.Groups[3].Value == "]" && ModVersion.Compare(version, bounds[0]) == 0)
                    return true;
                continue;
            }
            int lower = bounds[0].Length == 0 ? 1 : ModVersion.Compare(version, bounds[0]);
            int upper = bounds[1].Length == 0 ? -1 : ModVersion.Compare(version, bounds[1]);
            if ((lower > 0 || lower == 0 && interval.Groups[1].Value == "[") &&
                (upper < 0 || upper == 0 && interval.Groups[3].Value == "]")) return true;
        }
        return false;
    }
}
