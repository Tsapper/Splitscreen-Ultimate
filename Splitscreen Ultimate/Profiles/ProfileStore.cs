using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Splitscreen_Ultimate.Profiles;

/// <summary>Launcher-owned identities. A failed read never becomes an empty writable store.</summary>
public sealed class ProfileStore
{
    private sealed record Document(int Version, PlayerProfile[] Profiles);
    private readonly string path;
    private readonly List<PlayerProfile> profiles = new();
    public IReadOnlyList<PlayerProfile> Profiles => profiles.AsReadOnly();
    public string? LoadError { get; private set; }
    public ProfileStore(string path)
    {
        this.path = path;
        try {
            if (!File.Exists(path)) return;
            var data = JsonSerializer.Deserialize<Document>(File.ReadAllText(path));
            if (data is not { Version: 1, Profiles: not null } || data.Profiles.Any(p => p == null || p.Id == Guid.Empty || ValidateName(p.Name) != null) ||
                data.Profiles.Select(p => p.Id).Distinct().Count() != data.Profiles.Length ||
                data.Profiles.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != data.Profiles.Length)
                throw new InvalidDataException("Invalid profile data or unsupported version.");
            profiles.AddRange(data.Profiles);
        } catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) {
            LoadError = "Could not load profiles: " + e.Message;
        }
    }
    public static string? ValidateName(string? name) => name != null && Regex.IsMatch(name, "\\A[A-Za-z0-9_]{3,16}\\z")
        ? null : "Use 3–16 letters, digits, or underscores.";

    public PlayerProfile Create(string name)
    {
        if (LoadError != null) throw new IOException(LoadError);
        name = name.Trim();
        if (ValidateName(name) is { } error) throw new ArgumentException(error);
        if (profiles.Any(p => string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("That profile name already exists");
        var profile = new PlayerProfile(Guid.NewGuid(), name);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None)) {
                JsonSerializer.Serialize(stream, new Document(1, profiles.Append(profile).ToArray()), new JsonSerializerOptions { WriteIndented = true });
                stream.Flush(true);
            }
            File.Move(temporary, path, true);
            profiles.Add(profile);
            return profile;
        } finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}

