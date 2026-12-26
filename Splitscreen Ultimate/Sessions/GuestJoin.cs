namespace Splitscreen_Ultimate.Sessions;

public enum GuestPhase { Waiting, Connecting, Loading, InWorld, Failed, Leaving }

public sealed class GuestJoin
{
    public bool ClientReady { get; set; }
    public long Attempt { get; private set; }
    public GuestPhase Phase { get; private set; }
    public bool WantsTile => Phase is GuestPhase.Loading or GuestPhase.InWorld;

    public bool Begin()
    {
        if (!ClientReady || Phase is not (GuestPhase.Waiting or GuestPhase.Failed)) return false;
        Attempt++;
        Phase = GuestPhase.Connecting;
        return true;
    }

    public void Reset() => Phase = GuestPhase.Waiting;

    public bool Report(long attempt, GuestPhase next)
    {
        if (attempt != Attempt) return false;
        bool valid = (Phase, next) switch {
            (GuestPhase.Connecting, GuestPhase.Loading or GuestPhase.Failed) => true,
            (GuestPhase.Loading, GuestPhase.InWorld or GuestPhase.Failed) => true,
            (GuestPhase.InWorld, GuestPhase.Leaving) => true,
            _ => false
        };
        if (valid) Phase = next;
        return valid;
    }
}
