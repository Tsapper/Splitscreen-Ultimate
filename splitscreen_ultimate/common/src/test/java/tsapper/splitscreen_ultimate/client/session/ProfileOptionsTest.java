package tsapper.splitscreen_ultimate.client.session;

import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Set;
import static org.junit.jupiter.api.Assertions.*;

class ProfileOptionsTest {
    @TempDir Path root;

    @Test void sharedChangesAndPersonalControlsSurviveRoleChanges() throws IOException {
        Path shared = root.resolve("options.txt");
        Path saved = root.resolve("saved.txt");
        Path alice = Files.createDirectory(root.resolve("alice"));
        Path bob = Files.createDirectory(root.resolve("bob"));
        String defaults = "version:3955\nautoJump:false\nrenderDistance:8\nkey_key.jump:key.keyboard.space";
        Files.writeString(shared, defaults);
        var host = new ProfileOptions(shared, alice, false);
        var guest = new ProfileOptions(shared, bob, true);
        host.reader().close();
        guest.reader().close();

        Files.writeString(saved, defaults.replace("space", "a").replace("8", "12") + "\nresourcePacks:[\"file/a:b\"]");
        assertTrue(host.commit(saved));
        String snapshot = Files.readString(shared);
        assertTrue(snapshot.contains("renderDistance:12"));
        assertTrue(snapshot.contains("key_key.jump:key.keyboard.space"));

        Files.writeString(saved, defaults.replace("space", "b").replace("false", "true"));
        assertFalse(guest.commit(saved));
        assertEquals(snapshot, Files.readString(shared));
        guest.refresh(() -> {
            try (var reader = guest.reader()) {
                assertEquals(Set.of("version:3955", "renderDistance:12", "resourcePacks:[\"file/a:b\"]"),
                        Set.copyOf(reader.lines().toList()));
            } catch (IOException e) {
                throw new AssertionError(e);
            }
        }, keys -> assertEquals(Set.of("version", "renderDistance", "resourcePacks"), keys));
        guest.refresh(() -> fail("Repeated snapshot"), keys -> fail("Repeated side effects"));

        try (var reader = new ProfileOptions(shared, bob, false).reader()) {
            var lines = reader.lines().toList();
            assertTrue(lines.contains("key_key.jump:key.keyboard.b"));
            assertTrue(lines.contains("autoJump:true"));
            assertTrue(lines.contains("renderDistance:12"));
        }
        try (var reader = new ProfileOptions(shared, alice, true).reader()) {
            assertTrue(reader.lines().anyMatch(line -> line.equals("key_key.jump:key.keyboard.a")));
        }
    }

    @Test void incompleteSavesAndDamagedProfilesPreserveExistingFiles() throws IOException {
        Path shared = root.resolve("options.txt");
        Path controls = root.resolve("controls.json");
        Path saved = root.resolve("saved.txt");
        Files.writeString(shared, "renderDistance:8");
        Files.writeString(controls, "{broken");
        var host = new ProfileOptions(shared, root, false);
        host.reader().close();
        Files.writeString(saved, "version:3955");
        assertThrows(IOException.class, () -> host.commit(saved));
        assertEquals("renderDistance:8", Files.readString(shared));
        Files.writeString(saved, "version:3955\nrenderDistance:12\nautoJump:true");
        assertTrue(host.commit(saved));
        assertEquals("{broken", Files.readString(controls));
    }
}
