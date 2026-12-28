using System;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json.Nodes;
using Splitscreen_Ultimate.Ipc;
using Splitscreen_Ultimate.Native;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.UI.Shell;

public partial class MainWindow
{
    private readonly JsonObject sessionOptions = new();

    private void Receive(IpcPeer peer, JsonObject message)
    {
        if (stopping) { peer.Dispose(); return; }
        try {
            if (peer.Player == null) {
                int slot = message["slot"]!.GetValue<int>();
                if (!instances.TryGetValue(slot, out var instance) || instance.ClosingSince != null ||
                    instance.Peer != null || !SessionRules.Authenticates(message, session, instance)) {
                    peer.Dispose(); return;
                }
                if (!ulong.TryParse(message["hwnd"]!.GetValue<string>(), out ulong raw) || raw == 0) { peer.Dispose(); return; }
                var hwnd = new IntPtr(unchecked((long)raw));
                if (!WindowEmbedder.BelongsToProcess(hwnd, instance.Process?.Id)) { peer.Dispose(); return; }
                instance.Peer = peer; peer.Player = instance; instance.Hwnd = hwnd;
                if (instance.Slot == 1) { sessionOptions.Clear(); launchFlow.GameReady(); menus.Clear(); }
                Record($"Player {slot} registered");
                instance.Status = slot == 1 ? "Ready — waiting for world" : "Starting Minecraft";
                WindowEmbedder.Hide(hwnd);
                LayoutWindows();
                var registration = SessionRules.Message("registered");
                if (slot > 1) registration["options"] = sessionOptions.DeepClone();
                peer.Send(registration);
                SendInputGate(instance);
                BroadcastStatus(); return;
            }
            var sender = peer.Player;
            if (!instances.TryGetValue(sender.Slot, out var live) || live != sender ||
                live.Peer != peer || sender.ClosingSince != null) return;
            string type = message["type"]!.GetValue<string>();
            switch (type) {
                case "optionsChanged" when sender.Slot == 1:
                    var update = SessionRules.Message("optionsChanged");
                    var changes = message["options"]!.AsObject();
                    foreach (var (key, value) in changes)
                        sessionOptions[key] = value!.GetValue<string>();
                    update["options"] = changes.DeepClone();
                    foreach (var guestPlayer in instances.Values.Where(i => i.Slot > 1 && i.ClosingSince == null))
                        guestPlayer.Peer?.Send(update);
                    break;
                case "inputGateApplied":
                    if (inputGate.Acknowledge(sender, message["epoch"]!.GetValue<long>(), message["blocked"]!.GetValue<bool>())) {
                        Record($"Player {sender.Slot} acknowledged input gate {inputEpoch}");
                        LayoutWindows();
                        if (!inputSuspended) RestoreMainFocus();
                    }
                    break;
                case "profileAccepted" when sender.Slot == 1:
                    if (instances.TryGetValue(message["slot"]!.GetValue<int>(), out var selectedGuest) &&
                        SessionRules.MatchesProfileAcknowledgment(selectedGuest, message))
                        selectedGuest.ProfileAccepted?.TrySetResult(true);
                    break;
                case "launch" when sender.Slot == 1:
                    int slot = message["slot"]!.GetValue<int>();
                    string request = message["request"]!.GetValue<string>();
                    if (slot < 2 || slot > 4 || instances.Count >= 4 || instances.ContainsKey(slot)) break;
                    var guest = new PlayerInstance { Slot = slot, Request = request, Route = message["route"]!.GetValue<string>() };
                    instances.Add(slot, guest); BroadcastStatus(); QueueProfile(guest); break;
                case "world" when sender.Slot == 1:
                    long next = message["generation"]!.GetValue<long>(); if (next <= generation) break;
                    bool endingWorld = worldPort > 0;
                    generation = next; worldPort = message["active"]!.GetValue<bool>() ? message["port"]!.GetValue<int>() : 0;
                    hostingError = message["error"]?.GetValue<string>();
                    Record($"World generation {generation}, private port {worldPort}");
                    if (Smoke && worldPort > 0) {
                        var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(p => p.Port == worldPort).ToArray();
                        if (listeners.Length == 0 || listeners.Any(p => !p.Address.Equals(IPAddress.Loopback)))
                            throw new InvalidOperationException("Smoke test: private world must listen only on IPv4 loopback");
                        Record("Verified private listener is IPv4 loopback-only");
                    }
                    sender.HostWorldReady = worldPort > 0;
                    sender.Status = hostingError ?? (sender.WorldReady ? "In world" : "Ready — waiting for world");
                    foreach (var other in instances.Values.Where(i => i.Slot > 1).ToArray()) {
                        if (endingWorld) LeaveWorld(other);
                        Connect(other);
                    }
                    LayoutWindows(); BroadcastStatus(); break;
                case "clientReady" when sender.Slot > 1:
                    if (sender.Join.ClientReady) break;
                    sender.Join.ClientReady = true;
                    sender.Status = "Ready — waiting for world";
                    Record($"Player {sender.Slot} finished Minecraft startup");
                    Connect(sender);
                    BroadcastStatus(); break;
                case "worldLoading" when sender.Slot > 1:
                    if (!ReportJoin(sender, message, GuestPhase.Loading)) break;
                    sender.Status = "Loading world…";
                    Record($"Player {sender.Slot} loading generation {generation}, attempt {sender.Join.Attempt}");
                    LayoutWindows(); BroadcastStatus(); break;
                case "worldReady" when sender.Slot > 1:
                    if (!ReportJoin(sender, message, GuestPhase.InWorld)) break;
                    sender.Status = "In world";
                    Record($"Player {sender.Slot} joined generation {generation}, attempt {sender.Join.Attempt}");
                    LayoutWindows(); BroadcastStatus(); break;
                case "joinFailed" when sender.Slot > 1:
                    if (!ReportJoin(sender, message, GuestPhase.Failed)) break;
                    sender.Status = message["error"]?.GetValue<string>() ?? "Could not join host world";
                    Record($"Player {sender.Slot} join failed in generation {generation}, attempt {sender.Join.Attempt}: {sender.Status}");
                    Hide(sender); LayoutWindows(); BroadcastStatus(); break;
                case "guestLeft" when sender.Slot > 1:
                    if (!ReportJoin(sender, message, GuestPhase.Leaving)) break;
                    // The server can disconnect guests before the host's world event reaches us.
                    Hide(sender);
                    message["slot"] = sender.Slot;
                    instances[1].Peer?.Send(message);
                    LayoutWindows(); BroadcastStatus();
                    break;
                case "guestLeft" when sender.Slot == 1:
                    if (!CurrentWorld(message) || !instances.TryGetValue(message["slot"]!.GetValue<int>(), out var departed) ||
                        departed.Join.Phase != GuestPhase.Leaving || message["attempt"]!.GetValue<long>() != departed.Join.Attempt) break;
                    Record($"Player {departed.Slot} left generation {generation}: {message["error"]?.GetValue<string>()}");
                    CloseGuest(departed);
                    LayoutWindows(); BroadcastStatus(); break;
                case "controllerStatus" when sender.Slot == 1:
                    if (instances.TryGetValue(message["slot"]!.GetValue<int>(), out var owner)) {
                        bool connected = message["connected"]!.GetValue<bool>();
                        bool disconnected = owner.ControllerConnected && !connected;
                        owner.ControllerConnected = connected;
                        if (owner.Slot == 1 && disconnected) {
                            RestoreMainFocus();
                            notifications.Show("Player 1 controller disconnected. Keyboard and mouse are available.");
                        }
                        owner.Peer?.Send(message); BroadcastStatus();
                    }
                    break;
                case "retry" when sender.Slot == 1:
                    Retry(); break;
                case "toggleFullscreen":
                    ToggleFullscreen(); break;
                case "smokeDisconnect" when Smoke && sender.Slot == 1:
                    if (instances.TryGetValue(message["slot"]!.GetValue<int>(), out var leaving) &&
                        leaving.Slot > 1 && leaving.WorldReady) leaving.Peer?.Send(SessionRules.Message("smokeDisconnect"));
                    break;
                case "inputObserved" when Smoke && sender.Slot > 1:
                    if (CurrentWorld(message) && inputGate.IsGuestActive(sender) &&
                        message["attempt"]!.GetValue<long>() == sender.Join.Attempt && instances.TryGetValue(1, out var observer)) {
                        message["slot"] = sender.Slot; observer.Peer?.Send(message);
                        Record($"Player {sender.Slot} applied controller input in generation {generation}");
                    }
                    break;
                case "lanPublished" when Smoke && sender.Slot == 1:
                    int lanPort = message["port"]!.GetValue<int>();
                    bool wildcard = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
                        .Any(p => p.Port == lanPort && (p.Address.Equals(IPAddress.Any) || p.Address.Equals(IPAddress.IPv6Any)));
                    if (!wildcard) throw new InvalidOperationException("Smoke test: LAN listener is not network-facing");
                    Record($"Verified optional LAN listener on port {lanPort}");
                    break;
            }
        } catch (Exception e) {
            notifications.Show("Session protocol error: " + e.Message); peer.Dispose();
            Record("Protocol error: " + e.Message);
        }
    }

    private bool CurrentWorld(JsonObject message) => SessionRules.IsCurrentWorld(message["generation"]!.GetValue<long>(), generation, worldPort > 0);
    private bool ReportJoin(PlayerInstance guest, JsonObject message, GuestPhase phase) =>
        CurrentWorld(message) && guest.Join.Report(message["attempt"]!.GetValue<long>(), phase);
    private JsonObject GenerationMessage(string type) { var m = SessionRules.Message(type); m["generation"] = generation; return m; }
    private JsonObject AttemptMessage(string type, PlayerInstance guest) {
        var message = GenerationMessage(type);
        message["attempt"] = guest.Join.Attempt;
        return message;
    }
    private void Retry()
    {
        if (hostingError != null && instances.TryGetValue(1, out var main)) {
            main.Peer?.Send(SessionRules.Message("retryHosting"));
        } else {
            foreach (var guest in instances.Values.Where(i => i.Slot > 1)) Connect(guest);
        }
        BroadcastStatus();
    }
    private void Connect(PlayerInstance guest)
    {
        if (worldPort <= 0 || guest.ClosingSince != null || guest.Peer == null || !guest.Join.Begin()) return;
        guest.Status = "Connecting to host world";
        var connect = AttemptMessage("connect", guest);
        connect["port"] = worldPort;
        if (Smoke && guest.Slot == 2 && smokeTimeoutPending) {
            connect["smokeTimeout"] = true;
            smokeTimeoutPending = false;
        }
        guest.Peer.Send(connect);
        Record($"Player {guest.Slot} connecting to generation {generation}, attempt {guest.Join.Attempt}");
    }
    private void LeaveWorld(PlayerInstance guest)
    {
        if (guest.ClosingSince != null) return;
        if (guest.Process == null && guest.Startup == null) {
            CloseGuest(guest);
            return;
        }
        if (!guest.Join.ClientReady) return;
        guest.Join.Reset();
        guest.Status = "Ready — waiting for world";
        guest.WindowError = null;
        Hide(guest);
        guest.Peer?.Send(AttemptMessage("leaveWorld", guest));
    }
    private void CloseGuest(PlayerInstance guest)
    {
        if (guest.ClosingSince != null) return;
        if (guest.Process == null && guest.Startup == null) {
            guest.ProfileAccepted?.TrySetCanceled();
            Exited(guest);
            return;
        }
        guest.ClosingSince = Environment.TickCount64;
        guest.Join.Reset();
        guest.Status = "Closing Minecraft";
        guest.WindowError = null;
        Hide(guest);
        guest.Startup?.Cancel();
        if (guest.Peer is { } peer) peer.Send(SessionRules.Message("shutdown"));
        else Kill(guest);
    }
    private void BroadcastStatus()
    {
        var status = SessionRules.Message("status"); var players = new JsonArray();
        foreach (var instance in instances.Values) players.Add(new JsonObject {
            ["slot"] = instance.Slot, ["launched"] = instance.Process is { HasExited: false },
            ["ready"] = instance.Slot == 1 ? instance.Peer != null : instance.Join.ClientReady && instance.ClosingSince == null,
            ["world"] = instance.WorldReady, ["status"] = PlayerStatus(instance),
            ["profileId"] = instance.Profile?.Id.ToString(), ["name"] = instance.Profile?.Name });
        status["players"] = players;
        foreach (var instance in instances.Values) instance.Peer?.Send(status);
        NotifyPlayerChanges();
    }
    private static string PlayerStatus(PlayerInstance instance) =>
        instance.WindowError ?? (instance.WorldReady && !instance.ControllerConnected && instance.Slot > 1
            ? "Controller disconnected — press A to reconnect" : instance.Status);
    private void SendLaunchResult(PlayerInstance instance, bool success, string error = "")
    {
        if (instance.Slot == 1) return;
        var result = SessionRules.Message("launchResult"); result["slot"] = instance.Slot; result["request"] = instance.Request;
        result["success"] = success; result["error"] = error;
        if (instances.TryGetValue(1, out var main)) main.Peer?.Send(result);
    }
}
