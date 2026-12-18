using System;
using System.IO;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Splitscreen_Ultimate.Configurations;

[JsonConverter(typeof(JsonStringEnumConverter<ModLoader>))]
public enum ModLoader { Fabric, NeoForge }

[JsonConverter(typeof(JsonStringEnumConverter<PackSource>))]
public enum PackSource { Modrinth, CurseForge }

public sealed record PackOrigin(PackSource Source, string Name, string Release);

public sealed record MinecraftTarget(string GameVersion, ModLoader Loader, string LoaderVersion)
{
    public static MinecraftTarget Default => new(MinecraftConfiguration.MinecraftVersion, ModLoader.Fabric, MinecraftConfiguration.FabricLoaderVersion);
    [JsonIgnore] public string Display => $"Minecraft {GameVersion} · {Loader} {LoaderVersion}";
    [JsonIgnore] public bool NeedsFabricUpdate => Loader == ModLoader.Fabric &&
        ModVersion.Compare(LoaderVersion, MinecraftConfiguration.FabricLoaderVersion) < 0;

    public void Validate(bool allowOlderFabric = false)
    {
        if (GameVersion != MinecraftConfiguration.MinecraftVersion)
            throw new InvalidDataException($"Minecraft {GameVersion} is unsupported. Choose a Minecraft {MinecraftConfiguration.MinecraftVersion} pack.");
        if (!Enum.IsDefined(Loader))
            throw new InvalidDataException("Only Fabric and NeoForge packs are supported.");
        if (LoaderVersion == null || !Regex.IsMatch(LoaderVersion, @"\A[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}(?:-[0-9A-Za-z][0-9A-Za-z.-]{0,31})?\z"))
            throw new InvalidDataException($"Invalid {Loader} version: {LoaderVersion}");
        if (Loader == ModLoader.NeoForge && !LoaderVersion.StartsWith("21.1.", StringComparison.Ordinal))
            throw new InvalidDataException($"NeoForge {LoaderVersion} does not target Minecraft {GameVersion}. Use NeoForge 21.1.");
        if (!allowOlderFabric && NeedsFabricUpdate)
            throw new InvalidDataException($"Splitscreen requires Fabric Loader {MinecraftConfiguration.FabricLoaderVersion} or newer.");
    }
}
