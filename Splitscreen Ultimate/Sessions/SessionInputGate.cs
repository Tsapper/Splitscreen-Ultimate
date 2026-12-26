using System.Collections.Generic;
using System.Text.Json.Nodes;
using Splitscreen_Ultimate.Ipc;

namespace Splitscreen_Ultimate.Sessions;

/// <summary>Modal policy is independent of world/tile state. New clients have no acknowledgment.</summary>
public sealed class SessionInputGate
{
    // Only the UI thread reads PlayerInstance state. IPC reads the published routes under
    // the same lock used to order activation and suspension against outgoing samples.
    private readonly object sync = new();
    private readonly Dictionary<int, GuestRoute> routes = new();
    private IpcPeer? main;
    private readonly record struct GuestRoute(IpcPeer Peer, string Route, long Generation, long Attempt);

    public long Epoch { get; private set; }
    public bool Blocked { get; private set; }
    public bool Set(bool blocked)
    {
        lock (sync) {
            if (Blocked == blocked) return false;
            Blocked = blocked;
            Epoch++;
            main = null;
            return true;
        }
    }

    public bool Acknowledge(PlayerInstance instance, long epoch, bool blocked)
    {
        lock (sync) {
            if (epoch != Epoch || blocked != Blocked) return false;
            instance.GateAcknowledged = epoch;
            if (instance.Slot == 1 && !blocked) main = instance.Peer;
            return true;
        }
    }

    public bool Allows(PlayerInstance instance) => !Blocked && instance.GateAcknowledged == Epoch;

    // Called on the UI thread, which owns all route changes.
    public bool IsGuestActive(PlayerInstance guest) => routes.ContainsKey(guest.Slot);

    public void SetGuestActive(PlayerInstance guest, bool active, long generation)
    {
        if (guest.Slot == 1) return;
        lock (sync) {
            active = active && Allows(guest) && guest.WorldReady && guest.Peer != null;
            if (IsGuestActive(guest) == active) return;
            var message = SessionRules.Message("activate");
            message["generation"] = generation;
            message["attempt"] = guest.Join.Attempt;
            message["enabled"] = active;
            if (active) {
                routes[guest.Slot] = new GuestRoute(guest.Peer!, guest.Route, generation, guest.Join.Attempt);
            } else {
                routes.Remove(guest.Slot);
            }
            guest.Peer?.Send(message);
        }
    }

    public void RemoveMain(IpcPeer peer)
    {
        lock (sync) {
            if (main == peer) main = null;
        }
    }

    public void Forward(IpcPeer sender, JsonObject message)
    {
        lock (sync) {
            if (sender != main || message["epoch"]!.GetValue<long>() != Epoch ||
                !routes.TryGetValue(message["slot"]!.GetValue<int>(), out var target) ||
                message["generation"]!.GetValue<long>() != target.Generation ||
                message["route"]!.GetValue<string>() != target.Route) return;
            message["attempt"] = target.Attempt;
            target.Peer.Send(message);
        }
    }
}
