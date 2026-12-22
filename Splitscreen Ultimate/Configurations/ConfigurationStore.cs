using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Splitscreen_Ultimate.Configurations;

/// <summary>Versioned, atomic configuration metadata. Invalid existing data is never overwritten.</summary>
public sealed class ConfigurationStore
{
    private sealed record Document(int Version, MinecraftConfiguration[] Configurations);
    // Schema 1 predates explicit targets. Its instances were always 1.21.1
    // Fabric and must keep that version if the new-instance default changes.
    private static readonly MinecraftTarget Version1Target = new("1.21.1", ModLoader.Fabric, "0.19.5");
    private readonly string path;
    private readonly List<MinecraftConfiguration> configurations = new();
    public IReadOnlyList<MinecraftConfiguration> Configurations => configurations.AsReadOnly();
    public string? LoadError { get; }

    public ConfigurationStore(string path)
    {
        this.path = path;
        try {
            if (!File.Exists(path)) { configurations.Add(MinecraftConfiguration.Default); return; }
            var data = JsonSerializer.Deserialize<Document>(File.ReadAllText(path));
            if (data is not { Version: 1 or 2, Configurations.Length: > 0 } ||
                data.Configurations.Any(c => c == null || c.Id == Guid.Empty || Validate(c.Name, c.MaximumRamMb) != null) ||
                data.Configurations.Select(c => c.Id).Distinct().Count() != data.Configurations.Length ||
                data.Configurations.Select(c => c.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != data.Configurations.Length)
                throw new InvalidDataException("Invalid instance data or unsupported version.");
            foreach (var configuration in data.Configurations) {
                var current = data.Version == 1 ? configuration with { Target = Version1Target, Pack = null } : configuration;
                if (current.Target == null || current.Pack is { } pack &&
                    (current.Id == MinecraftConfiguration.DefaultId || !Enum.IsDefined(pack.Source) ||
                     string.IsNullOrWhiteSpace(pack.Name) || pack.Release == null))
                    throw new InvalidDataException("Invalid instance target or modpack data.");
                configurations.Add(current);
            }
        } catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException) {
            configurations.Clear();
            LoadError = "Could not load Minecraft instances: " + e.Message;
        }
    }

    public static string? Validate(string? name, int memory) => string.IsNullOrWhiteSpace(name) || name.Length > 64 || name.Any(char.IsControl)
        ? "Use an instance name of 1–64 characters."
        : memory < 1024 || memory > 16384 || memory % 512 != 0 ? "Memory must be 1024–16384 MB in steps of 512 MB." : null;

    public MinecraftConfiguration Save(Guid? id, string name, int memory, MinecraftTarget? target = null)
    {
        var existing = configurations.FirstOrDefault(c => c.Id == id);
        if (id != null && existing == null) throw new ArgumentException("That Minecraft instance no longer exists.");
        if (existing != null && target != null && target != existing.Target)
            throw new ArgumentException("Create a new instance to choose a different Minecraft target.");
        if (existing == null) target?.Validate();
        var configuration = existing == null ? new MinecraftConfiguration(Guid.NewGuid(), name.Trim(), memory) { Target = target ?? MinecraftTarget.Default }
            : existing with { Name = name.Trim(), MaximumRamMb = memory };
        return SaveConfiguration(configuration);
    }

    public MinecraftConfiguration AddImported(MinecraftConfiguration configuration)
    {
        if (configuration.Pack == null || configuration.Id == Guid.Empty || configuration.Id == MinecraftConfiguration.DefaultId ||
            configurations.Any(c => c.Id == configuration.Id))
            throw new ArgumentException("The import must create a new modpack instance.");
        configuration.Target.Validate();
        return SaveConfiguration(configuration);
    }

    private MinecraftConfiguration SaveConfiguration(MinecraftConfiguration configuration)
    {
        if (LoadError != null) throw new IOException(LoadError);
        if (Validate(configuration.Name, configuration.MaximumRamMb) is { } error) throw new ArgumentException(error);
        if (configurations.Any(c => c.Id != configuration.Id && string.Equals(c.Name, configuration.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That instance name already exists.");
        var updated = configurations.Where(c => c.Id != configuration.Id).Append(configuration).ToArray();
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                JsonSerializer.Serialize(stream, new Document(2, updated), new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
            configurations.Clear(); configurations.AddRange(updated);
            return configuration;
        } finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
