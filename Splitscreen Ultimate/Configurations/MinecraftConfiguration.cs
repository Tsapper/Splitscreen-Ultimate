using System;
using System.IO;

namespace Splitscreen_Ultimate.Configurations;

/// <summary>A saved installation/configuration, shared by the player processes in one session.</summary>
public sealed record MinecraftConfiguration(Guid Id, string Name, int MaximumRamMb)
{
    public static string MinecraftVersion => MinecraftVersions.Default.Minecraft;
    public static string FabricLoaderVersion => MinecraftVersions.Default.FabricLoader;
    public static readonly Guid DefaultId = Guid.Parse("00000000-0000-0000-0000-000000000001");
    public static MinecraftConfiguration Default => new(DefaultId, "Default Minecraft", 2048);
    public MinecraftTarget Target { get; init; } = MinecraftTarget.Default;
    public PackOrigin? Pack { get; init; }

    // The existing installation keeps its saves/options/mods. New configurations use managed paths.
    public string GameDirectory(string minecraftDirectory) => Id == DefaultId
        ? Path.Combine(minecraftDirectory, "game")
        : Path.Combine(minecraftDirectory, "instances", Id.ToString("N"), "game");
}
