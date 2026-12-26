using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using Splitscreen_Ultimate.Ipc;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.UI.Shell;

public partial class MainWindow
{
    private async Task Start(PlayerInstance instance)
    {
        launchError = null;

        using var startup = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        instance.Startup = startup;
        instance.Status = "Starting Minecraft"; BroadcastStatus();
        try {
            var configuration = launchFlow.Configuration ?? throw new InvalidOperationException("Choose a Minecraft instance first.");
            if (instance.Slot == 1)
                launchFlow.SetPrepared(await launcher!.Prepare(configuration, startup.Token));
            var prepared = launchFlow.Prepared ?? throw new InvalidOperationException("The main installation is not ready.");
            var process = await launcher!.Launch(instance, prepared, session, server!.Port, startup.Token);
            instance.Process = process;
            instance.StartedAt = Environment.TickCount64;
            Record($"Player {instance.Slot} process {process.Id} started");
            if (stopping || !instances.TryGetValue(instance.Slot, out var current) || current != instance) {
                if (!process.HasExited) process.Kill(true); return;
            }
            process.Exited += (_, _) => Dispatcher.UIThread.Post(() => Exited(instance));
            if (process.HasExited) Exited(instance);
            else if (instance.ClosingSince != null) Kill(instance);
            else { instance.Status = "Starting Minecraft"; SendLaunchResult(instance, true); BroadcastStatus(); }
        } catch (Exception e) {
            if (stopping) return;
            if (instance.ClosingSince != null) { Exited(instance); return; }
            launchError = $"P{instance.Slot} launch failed: {e.Message}";
            Record($"Player {instance.Slot} launch failed: {e.Message}");
            if (instance.Slot == 1 && instance.Process == null && !Smoke) {
                var selection = launchFlow.Configuration;
                launchFlow.LaunchFailed();
                choosingProfile = instance;
                selectionBusy = true;
                instance.Status = "Choosing Minecraft instance";
                instanceLibrary!.Begin(instance.Profile!.Name, selection, launchError);
                menus.ShowPage(instanceLibrary);
            } else {
                SendLaunchResult(instance, false, e.Message);
                instances.Remove(instance.Slot);
                profilesInUse.Release(instance.Id);
                if (Smoke) _ = CloseSession();
            }
            BroadcastStatus();
        } finally {
            instance.Startup = null;
        }
    }

    private void PeerClosed(IpcPeer peer)
    {
        var instance = peer.Player;
        if (stopping || instance == null || instance.Peer != peer ||
            !instances.TryGetValue(instance.Slot, out var live) || live != instance) return;
        Record($"Player {instance.Slot} IPC closed: {peer.CloseReason}");
        instance.Peer = null; Hide(instance);
        if (instance.Slot == 1) _ = CloseSession();
        else { CloseGuest(instance); LayoutWindows(); BroadcastStatus(); }
    }
    private void Exited(PlayerInstance instance)
    {
        if (stopping || instance.Process is { HasExited: false } ||
            !instances.TryGetValue(instance.Slot, out var live) || live != instance) return;
        if (instance.Peer is { } peer) {
            inputGate.RemoveMain(peer);
            peer.Dispose();
        }
        Hide(instance); instances.Remove(instance.Slot);
        profilesInUse.Release(instance.Id);
        instance.ProfileAccepted?.TrySetCanceled();
        if (instance.Slot > 1 && instance.Process != null) notifications.Show($"Player {instance.Slot} left the session.");
        Record($"Player {instance.Slot} {(instance.Process == null ? "launch canceled" : "exited")}");
        if (instance.Slot == 1) _ = CloseSession();
        else {
            var exited = SessionRules.Message("guestExited"); exited["slot"] = instance.Slot; exited["request"] = instance.Request;
            if (instances.TryGetValue(1, out var main)) main.Peer?.Send(exited);
            // Release the main mod's old reservation before resuming controller claims.
            if (choosingProfile == instance) FinishProfile();
            LayoutWindows(); BroadcastStatus();
        }
    }
    private void CheckInstances()
    {
        foreach (var instance in instances.Values.ToArray()) {
            if (instance.Process?.HasExited == true) Exited(instance);
            else if (instance.ClosingSince is long closingSince) {
                if (Environment.TickCount64 - closingSince >= 8000) Kill(instance);
            }
            else if (instance.Process != null && (instance.Peer == null || instance.Slot > 1 && !instance.Join.ClientReady)
                && Environment.TickCount64 - instance.StartedAt > 180000) {
                var error = instance.Peer == null ? "did not register" : "did not finish Minecraft startup";
                launchError = $"Player {instance.Slot} {error}";
                Record(launchError);
                if (instance.Slot == 1) Kill(instance);
                else { CloseGuest(instance); BroadcastStatus(); }
            }
        }
        LayoutWindows();
    }
    private static void Kill(PlayerInstance instance) { try { if (instance.Process is { HasExited: false } process) process.Kill(true); } catch (InvalidOperationException) { } }
    private Task Stop() => stopTask ??= StopCore();
    private async Task CloseSession()
    {
        await Stop();
        if (closed) return;
        closed = true;
        Close();
    }
    private async Task StopCore()
    {
        if (stopping) return;
        stopping = true; watchdog.Stop(); lifetime.Cancel();
        inputGate.Set(true);
        menus.Dispose(); menuInput?.Dispose(); menuInput = null;
        if (modpackImport?.ActiveImport is { } import) await import;
        var owned = instances.Values.ToArray();
        foreach (var instance in owned) { Hide(instance); instance.Peer?.Send(SessionRules.Message("shutdown")); }
        await Task.WhenAll(owned.Select(async instance => {
            if (instance.Process is not { } process) return;
            try { using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8)); await process.WaitForExitAsync(timeout.Token); }
            catch (OperationCanceledException) { Kill(instance); }
            catch (InvalidOperationException) { }
        }));
        foreach (var instance in owned) instance.Peer?.Dispose(); server?.Dispose();
    }
}
