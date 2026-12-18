package tsapper.splitscreen_ultimate.client.session;

import org.junit.jupiter.api.Test;
import java.util.*;
import static org.junit.jupiter.api.Assertions.*;

class ModalProfilesTest {
    @Test void gateRejectsStaleInputAndResume() {
        var gate = new InputGate();
        assertTrue(gate.blocked()); assertFalse(gate.permits(0));
        assertTrue(gate.apply(2, false)); assertTrue(gate.permits(2));
        gate.blockLocally(); assertFalse(gate.permits(2));
        assertTrue(gate.apply(3, true)); assertFalse(gate.apply(2, false));
        assertFalse(gate.permits(2)); assertFalse(gate.permits(3));
        assertTrue(gate.apply(4, false)); assertFalse(gate.permits(3)); assertTrue(gate.permits(4));
        assertFalse(gate.apply(4, true)); assertTrue(gate.apply(4, false));
    }
    @Test void profilesAreCorrelatedUniqueAndSurviveControllerReclaim() {
        var players = new Players(); var main = UUID.randomUUID(); var pad = UUID.randomUUID();
        players.claim(main); var guest = players.claim(pad);
        String id = UUID.randomUUID().toString();
        assertFalse(players.selectProfile(2, "old", id, "Alice"));
        assertFalse(players.selectProfile(2, guest.request, id, "bad name"));
        assertTrue(players.selectProfile(2, guest.request, id, "Alice"));
        var other = players.claim(UUID.randomUUID());
        assertFalse(players.selectProfile(3, other.request, UUID.randomUUID().toString(), "aLICE"));
        assertFalse(players.selectProfile(3, other.request, id, "Bobby"));
        assertTrue(players.launchResult(2, guest.request, true));
        assertFalse(players.selectProfile(2, guest.request, id, "Changed"));
        players.disconnected(Set.of(main));
        assertSame(guest, players.claim(UUID.randomUUID()));
        assertEquals("Alice", guest.name); assertEquals(id, guest.profileId);
        assertFalse(players.remove(2, "stale")); assertTrue(players.remove(2, guest.request));
        assertNull(players.get(2));
    }
}
