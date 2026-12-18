using Splitscreen_Ultimate.Configurations;
using Splitscreen_Ultimate.Profiles;
using System;

namespace Splitscreen_Ultimate.Launching;

public enum LaunchStage { ProfileSelection, InstanceSelection, Launching, Playing }
public sealed record PreparedLaunch(MinecraftConfiguration Configuration, string GameDirectory, string VersionId);

/// <summary>Startup navigation is separate from player process lifecycle and guest profile requests.</summary>
public sealed class LaunchFlow
{
    public LaunchStage Stage { get; private set; }
    public PlayerProfile? Profile { get; private set; }
    public MinecraftConfiguration? Configuration { get; private set; }
    public PreparedLaunch? Prepared { get; private set; }

    public void SelectProfile(PlayerProfile profile)
    {
        if (Stage != LaunchStage.ProfileSelection) throw new InvalidOperationException("Profile selection is not active.");
        Profile = profile; Stage = LaunchStage.InstanceSelection;
    }
    public void BackToProfiles()
    {
        if (Stage != LaunchStage.InstanceSelection) throw new InvalidOperationException("Cannot change profile during a game session.");
        Reset();
    }
    public void Launch(MinecraftConfiguration configuration)
    {
        if (Stage != LaunchStage.InstanceSelection || Profile == null) throw new InvalidOperationException("Choose a profile first.");
        Configuration = configuration; Stage = LaunchStage.Launching;
    }
    public void GameReady()
    {
        if (Stage == LaunchStage.Launching) Stage = LaunchStage.Playing;
    }
    public void SetPrepared(PreparedLaunch prepared)
    {
        if (Stage != LaunchStage.Launching || Configuration != prepared.Configuration)
            throw new InvalidOperationException("The prepared installation does not match the selected instance.");
        Prepared = prepared;
    }
    public void LaunchFailed()
    {
        if (Stage != LaunchStage.Launching) throw new InvalidOperationException("Startup is not active.");
        Stage = LaunchStage.InstanceSelection; Configuration = null; Prepared = null;
    }
    public void Reset() { Stage = LaunchStage.ProfileSelection; Profile = null; Configuration = null; Prepared = null; }
}
