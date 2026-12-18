using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Splitscreen_Ultimate.Configurations;
using Splitscreen_Ultimate.Profiles;
using Splitscreen_Ultimate.Sessions;
using Splitscreen_Ultimate.UI.Menus;

namespace Splitscreen_Ultimate.UI.Shell;

public partial class MainWindow
{
    private void QueueProfile(PlayerInstance instance)
    {
        instance.Status = "Choosing profile";
        BroadcastStatus();
        profileQueue.Enqueue(instance);
        ShowNextProfile();
    }
    private async void ShowNextProfile()
    {
        if (stopping || choosingProfile != null) return;
        while (profileQueue.TryDequeue(out var next)) {
            if (!instances.TryGetValue(next.Slot, out var live) || live != next || next.ClosingSince != null) continue;
            choosingProfile = next; selectionBusy = false;
            try {
                profilePicker!.Begin(next.Slot, continueToLibrary: next.Slot == 1);
                if (next.Slot > 1) await menus.ShowModal("Choose profile", profilePicker);
                else if (!Smoke) menus.ShowPage(profilePicker);
                if (stopping || choosingProfile != next) return;
                profilePicker.IsEnabled = true;
                profilePicker.FocusInitial();
                if (Smoke) {
                    string name = "SmokePlayer" + next.Slot;
                    var profile = profiles!.Profiles.FirstOrDefault(p => p.Name == name) ?? profiles.Create(name);
                    await SelectProfile(profile);
                }
            } catch (Exception e) when (e is TimeoutException or OperationCanceledException or IOException or InvalidDataException or
                System.Net.Http.HttpRequestException or ArgumentException) {
                if (stopping || choosingProfile != next) return;
                launchError = e.Message;
                if (next.Slot == 1) { notifications.Show(e.Message); if (Smoke) { Record(e.Message); _ = CloseSession(); } }
                else CancelProfile();
            }
            return;
        }
        menus.ResumeInput();
    }
    private async Task SelectProfile(PlayerProfile profile)
    {
        var instance = choosingProfile;
        if (stopping || instance == null || selectionBusy || !profilesInUse.Reserve(profile, instance.Id)) return;
        selectionBusy = true; profilePicker!.IsEnabled = false; instance.Profile = profile;
        Record($"Player {instance.Slot} selected profile {profile.Name}");
        if (instance.Slot == 1) {
            launchFlow.SelectProfile(profile);
            instance.Status = "Choosing Minecraft instance";
            if (Smoke) {
                var configuration = MinecraftConfiguration.Default;
                if (Launching.Launcher.SmokeArchive is { } path) {
                    var preview = await Task.Run(() => ModpackManifest.Inspect(Path.GetFullPath(path)), lifetime.Token);
                    configuration = await importer!.Import(preview, $"Smoke {preview.Target.Loader} {Guid.NewGuid():N}", 2048, true,
                        new Progress<string>(), (_, _) => Task.FromResult<string?>(null), lifetime.Token);
                    Record($"Imported smoke instance {configuration.Id:N} with {configuration.Target.Display}");
                }
                LaunchSelectedConfiguration(configuration);
            }
            else { instanceLibrary!.Begin(profile.Name); menus.ShowPage(instanceLibrary); }
            return;
        }
        try {
            if (instance.Slot > 1) {
                instance.ProfileAccepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
                var message = SessionRules.Message("profileSelected");
                message["slot"] = instance.Slot; message["request"] = instance.Request;
                message["profileId"] = profile.Id.ToString(); message["name"] = profile.Name;
                if (!instances.TryGetValue(1, out var main) || main.Peer?.Send(message) != true)
                    throw new InvalidOperationException("The main Minecraft instance is unavailable.");
                await instance.ProfileAccepted.Task.WaitAsync(TimeSpan.FromSeconds(10), lifetime.Token);
            }
            if (stopping || !instances.TryGetValue(instance.Slot, out var live) || live != instance) return;
            if (choosingProfile == instance) FinishProfile();
            _ = Start(instance);
        } catch (Exception e) when (e is TimeoutException or OperationCanceledException or InvalidOperationException) {
            if (stopping || !instances.TryGetValue(instance.Slot, out var live) || live != instance) return;
            launchError = "Could not prepare profile: " + e.Message;
            Exited(instance);
            BroadcastStatus();
        } finally { instance.ProfileAccepted = null; }
    }
    private void CancelProfile()
    {
        if (selectionBusy || choosingProfile == null) return;
        if (choosingProfile.Slot == 1) { Close(); return; }
        Exited(choosingProfile);
        BroadcastStatus();
    }
    private void FinishProfile()
    {
        menus.Clear(resumeInput: false);
        choosingProfile = null; selectionBusy = false;
        ShowNextProfile();
    }
    private void BackToProfiles()
    {
        if (stopping || choosingProfile is not { Slot: 1 } main) return;
        profilesInUse.Release(main.Id); main.Profile = null;
        launchFlow.BackToProfiles(); selectionBusy = false;
        profilePicker!.Begin(1, continueToLibrary: true); menus.ShowPage(profilePicker);
    }
    private void LaunchSelectedConfiguration(MinecraftConfiguration configuration)
    {
        if (stopping || choosingProfile is not { Slot: 1 } main) return;
        launchFlow.Launch(configuration);
        FinishProfile();
        if (!Smoke) menus.ShowPage(new LoadingMenu(configuration.Name, Close));
        _ = Start(main);
    }
}
