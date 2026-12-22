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
    [JsonIgnore] public MinecraftVersionProfile Profile => MinecraftVersions.Get(GameVersion);
    [JsonIgnore] public string Display => $"Minecraft {GameVersion} · {Loader} {LoaderVersion}";
    [JsonIgnore] public bool NeedsFabricUpdate => Loader == ModLoader.Fabric &&
        ModVersion.Compare(LoaderVersion, Profile.FabricLoader) < 0;

    public void Validate(bool allowOlderFabric = false)
    {
        var profile = Profile;
        if (!Enum.IsDefined(Loader))
            throw new InvalidDataException("Only Fabric and NeoForge packs are supported.");
        if (LoaderVersion == null || !Regex.IsMatch(LoaderVersion, @"\A[0-9]{1,6}\.[0-9]{1,6}\.[0-9]{1,6}(?:-[0-9A-Za-z][0-9A-Za-z.-]{0,31})?\z"))
            throw new InvalidDataException($"Invalid {Loader} version: {LoaderVersion}");
        if (Loader == ModLoader.NeoForge && (profile.NeoforgePrefix == null ||
            !LoaderVersion.StartsWith(profile.NeoforgePrefix, StringComparison.Ordinal)))
            throw new InvalidDataException($"NeoForge {LoaderVersion} is unsupported for Minecraft {GameVersion}.");
        if (!allowOlderFabric && NeedsFabricUpdate)
            throw new InvalidDataException($"Splitscreen requires Fabric Loader {profile.FabricLoader} or newer.");
    }
}
