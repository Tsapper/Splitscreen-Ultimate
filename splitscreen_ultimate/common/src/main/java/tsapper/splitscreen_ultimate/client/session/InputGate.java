package tsapper.splitscreen_ultimate.client.session;

/** Session-local modal policy, independent of guest world readiness. */
public final class InputGate {
    private long epoch = -1;
    private boolean blocked = true;
    public long epoch() { return epoch; }
    public boolean blocked() { return blocked; }
    public void blockLocally() { blocked = true; }
    public boolean apply(long next, boolean block) {
        if (next < 0 || next < epoch) return false;
        if (next == epoch && block != blocked) return false;
        epoch = next; blocked = block; return true;
    }
    public boolean permits(long sampleEpoch) { return !blocked && sampleEpoch == epoch; }
}
