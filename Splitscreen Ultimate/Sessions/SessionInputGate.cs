namespace Splitscreen_Ultimate.Sessions;

/// <summary>Modal policy is independent of world/tile state. New clients have no acknowledgment.</summary>
public sealed class SessionInputGate
{
    public long Epoch { get; private set; }
    public bool Blocked { get; private set; }
    public bool Set(bool blocked) {
        if (Blocked == blocked) return false;
        Blocked = blocked; Epoch++; return true;
    }
    public bool Acknowledge(PlayerInstance instance, long epoch, bool blocked) {
        if (epoch != Epoch || blocked != Blocked) return false;
        instance.GateAcknowledged = epoch; return true;
    }
    public bool Allows(PlayerInstance instance) => !Blocked && instance.GateAcknowledged == Epoch;
    public bool AllowsSample(PlayerInstance instance, long epoch) => Allows(instance) && epoch == Epoch;
}
