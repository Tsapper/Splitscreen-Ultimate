using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace Splitscreen_Ultimate.Configurations;

internal static class PackPaths
{
    private static readonly HashSet<string> WindowsDevices = new(StringComparer.OrdinalIgnoreCase) {
        "CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9", "COM¹", "COM²", "COM³",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9", "LPT¹", "LPT²", "LPT³"
    };

    public static string RelativeFile(string path)
    {
        string[] parts = path.Replace('\\', '/').Split('/');
        if (parts.Any(part => part.Length is 0 or > 255 || part.EndsWith('.') || part.EndsWith(' ') ||
            part.Any(c => c < ' ' || "<>:\"|?*".Contains(c)) || WindowsDevices.Contains(part.Split('.', 2)[0].TrimEnd())))
            throw new InvalidDataException($"Invalid modpack path: {path}");
        return string.Join('/', parts);
    }

    public static string FileName(string name)
    {
        string path = RelativeFile(name);
        return path.Contains('/') ? throw new InvalidDataException($"Expected a filename: {name}") : path;
    }

    public static string Under(string root, string relativeFile) => Path.Combine(root, RelativeFile(relativeFile));

    public static bool IsLink(ZipArchiveEntry entry) =>
        (entry.ExternalAttributes & (int)FileAttributes.ReparsePoint) != 0 ||
        ((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000;

    public static void CheckCollisions(IEnumerable<string> files, IEnumerable<string>? declaredDirectories = null)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddParents(string file)
        {
            for (int end = file.LastIndexOf('/'); end >= 0; end = file.LastIndexOf('/', end - 1)) {
                string parent = file[..end];
                if (seen.Contains(parent)) throw new InvalidDataException($"Conflicting modpack path: {file}");
                if (!directories.Add(parent)) break;
            }
        }
        foreach (string directory in declaredDirectories ?? []) {
            directories.Add(directory);
            AddParents(directory);
        }
        foreach (string file in files) {
            if (!seen.Add(file) || directories.Contains(file))
                throw new InvalidDataException($"Conflicting modpack path: {file}");
            AddParents(file);
        }
    }
}
