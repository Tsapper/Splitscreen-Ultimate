using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace Splitscreen_Ultimate.Configurations;

public sealed record MinecraftVersionProfile(string Minecraft, int Java, string JavaComponent,
    string FabricLoader, string FabricApi, string FabricApiId, string? FabricApiRelease, string? FabricApiDistribution,
    string? ArchitecturyApi, string? ArchitecturyFabricRelease, string? ArchitecturyNeoForgeRelease,
    string? Neoforge, string? NeoforgePrefix)
{
    public IEnumerable<MinecraftTarget> Targets()
    {
        yield return new MinecraftTarget(Minecraft, ModLoader.Fabric, FabricLoader);
        if (Neoforge != null) yield return new MinecraftTarget(Minecraft, ModLoader.NeoForge, Neoforge);
    }
}

public static class MinecraftVersions
{
    private sealed record Catalog(string DefaultMinecraft, MinecraftVersionProfile[] Targets);
    private static readonly Catalog Data = Load();

    public static MinecraftVersionProfile Default => Get(Data.DefaultMinecraft);
    public static IReadOnlyList<MinecraftTarget> Supported { get; } =
        Data.Targets.SelectMany(target => target.Targets()).ToArray();

    public static MinecraftVersionProfile Get(string version) =>
        Data.Targets.SingleOrDefault(target => target.Minecraft == version) ??
        throw new InvalidDataException($"Minecraft {version} is unsupported. Choose {string.Join(", ", Data.Targets.Select(target => target.Minecraft))}.");

    private static Catalog Load()
    {
        using var stream = typeof(MinecraftVersions).Assembly.GetManifestResourceStream("SplitscreenUltimate.MinecraftTargets")
            ?? throw new InvalidDataException("The Minecraft target catalog is missing.");
        return JsonSerializer.Deserialize<Catalog>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("The Minecraft target catalog is invalid.");
    }
}
