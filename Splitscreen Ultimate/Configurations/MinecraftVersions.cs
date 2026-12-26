using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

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
    private sealed record Catalog(string DefaultMinecraft, string[] FabricLoaderVersions, MinecraftVersionProfile[] Targets);
    private static readonly Catalog Data = Load();

    public static MinecraftVersionProfile Default => Get(Data.DefaultMinecraft);
    public static IReadOnlyList<MinecraftTarget> Supported { get; } =
        Data.Targets.SelectMany(target => target.Targets()).ToArray();

    internal static string[] FabricLoaders(MinecraftVersionProfile profile, IEnumerable<string>? releases = null) =>
        Data.FabricLoaderVersions.Append(profile.FabricLoader)
            .Concat(releases ?? [])
            .Where(version => Version.TryParse(version, out var parsed) && parsed.Build >= 0 && parsed.Revision < 0 &&
                ModVersion.Compare(version, profile.FabricLoader) >= 0)
            .Distinct()
            .OrderBy(Version.Parse)
            .ToArray();

    internal static async Task<string[]> FetchFabricLoaders(PackHttp http)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try {
            using var document = await http.GetJson("https://meta.fabricmc.net/v2/versions/loader", timeout.Token);
            return document!.RootElement.EnumerateArray()
                .Select(entry => entry.Text("version")).ToArray();
        } catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or
            JsonException or InvalidOperationException or KeyNotFoundException) {
            return [];
        }
    }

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
