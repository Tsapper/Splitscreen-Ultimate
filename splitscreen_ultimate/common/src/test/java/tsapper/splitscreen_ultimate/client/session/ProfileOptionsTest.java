package tsapper.splitscreen_ultimate.client.session;

import org.junit.jupiter.api.Test;
import org.junit.jupiter.api.io.TempDir;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.Map;
import java.util.Set;
import static org.junit.jupiter.api.Assertions.*;

class ProfileOptionsTest {
    @TempDir Path root;
    private static final String DEFAULTS = """
            version:3955
            autoJump:false
            renderDistance:8
            simulationDistance:6
            graphicsMode:1
            biomeBlendRadius:2
            enableVsync:true
            maxFps:60
            mipmapLevels:4
            fov:0.0
            modelPart_cape:true
            key_key.jump:key.keyboard.space
            """;

    private Set<String> lines(ProfileOptions profile) {
        try (var reader = profile.reader()) {
            return Set.copyOf(reader.lines().toList());
        } catch (IOException e) {
            throw new AssertionError(e);
        }
    }

    @Test void profilesMigrateControlsAndRetainAllSettingsAcrossRoles() throws IOException {
        Path installation = root.resolve("options.txt");
        Path saved = root.resolve("saved.txt");
        Path alice = Files.createDirectory(root.resolve("alice"));
        Path bob = Files.createDirectory(root.resolve("bob"));
        Files.writeString(installation, DEFAULTS);
        Files.writeString(bob.resolve("controls.json"), """
                {"autoJump":"true","key_key.jump":"key.keyboard.b","key_mod.action":"key.keyboard.c"}
                """);
        var host = new ProfileOptions(installation, alice, false);
        var guest = new ProfileOptions(installation, bob, true);
        host.reader().close();
        assertTrue(lines(guest).containsAll(Set.of("autoJump:true", "key_key.jump:key.keyboard.b", "fov:0.0")));
        Files.writeString(saved, DEFAULTS.replace("space", "a").replace("cape:true", "cape:false"));
        assertTrue(host.commit(saved).isEmpty());
        Files.writeString(saved, DEFAULTS.replace("space", "b").replace("autoJump:false", "autoJump:true")
                .replace("fov:0.0", "fov:0.5") + "resourcePacks:[\"file/a:b\"]\n");
        assertTrue(guest.commit(saved).isEmpty());
        assertEquals(DEFAULTS, Files.readString(installation));

        var nextHost = lines(new ProfileOptions(installation, bob, false));
        assertTrue(nextHost.containsAll(Set.of("key_key.jump:key.keyboard.b", "key_mod.action:key.keyboard.c",
                "autoJump:true", "fov:0.5", "modelPart_cape:true", "resourcePacks:[\"file/a:b\"]")));
        var nextGuest = lines(new ProfileOptions(installation, alice, true));
        assertTrue(nextGuest.containsAll(Set.of("key_key.jump:key.keyboard.a", "autoJump:false", "fov:0.0", "modelPart_cape:false")));
    }

    @Test void onlySevenVideoChangesPropagateAndGuestOverridesSurviveOtherSaves() throws IOException {
        Path installation = root.resolve("options.txt");
        Path saved = root.resolve("saved.txt");
        Files.writeString(installation, DEFAULTS);
        var host = new ProfileOptions(installation, Files.createDirectory(root.resolve("alice")), false);
        var guest = new ProfileOptions(installation, Files.createDirectory(root.resolve("bob")), true);
        host.reader().close();
        guest.reader().close();
        String changed = DEFAULTS.replace("Distance:8", "Distance:12").replace("Distance:6", "Distance:10")
                .replace("graphicsMode:1", "graphicsMode:0").replace("biomeBlendRadius:2", "biomeBlendRadius:1")
                .replace("enableVsync:true", "enableVsync:false").replace("maxFps:60", "maxFps:90")
                .replace("mipmapLevels:4", "mipmapLevels:2").replace("fov:0.0", "fov:0.5")
                .replace("cape:true", "cape:false") + "soundCategory_master:0.2\n";
        Files.writeString(saved, changed);
        var updates = host.commit(saved);
        assertEquals(Map.of("graphicsMode", "0", "biomeBlendRadius", "1", "renderDistance", "12",
                "simulationDistance", "10", "maxFps", "90", "enableVsync", "false", "mipmapLevels", "2"), updates);
        guest.refresh(updates, () -> {
            var fields = lines(guest);
            assertEquals(8, fields.size());
            assertTrue(fields.contains("version:3955"));
            updates.forEach((key, value) -> assertTrue(fields.contains(key + ":" + value)));
        }, keys -> assertEquals(updates.keySet(), keys));

        String guestValues = changed.replace("maxFps:90", "maxFps:120").replace("fov:0.5", "fov:0.0")
                .replace("cape:false", "cape:true");
        Files.writeString(saved, guestValues);
        assertTrue(guest.commit(saved).isEmpty());
        Files.writeString(saved, changed.replace("fov:0.5", "fov:0.25"));
        assertTrue(host.commit(saved).isEmpty());
        Files.writeString(saved, changed.replace("renderDistance:12", "renderDistance:14"));
        assertEquals(Map.of("renderDistance", "14"), host.commit(saved));
        assertTrue(lines(guest).containsAll(Set.of("maxFps:120", "modelPart_cape:true", "fov:0.0")));
        Files.writeString(saved, changed.replace("maxFps:90", "maxFps:60").replace("renderDistance:12", "renderDistance:14"));
        var reset = host.commit(saved);
        assertEquals(Map.of("maxFps", "60"), reset);
        guest.refresh(reset, () -> assertEquals(Set.of("version:3955", "maxFps:60"), lines(guest)),
                keys -> assertEquals(Set.of("maxFps"), keys));
        guest.refresh(Map.of("fov", "0.0"), () -> fail("Unexpected reload"), keys -> fail("Unexpected effects"));
    }

    @Test void incompleteSavesAndDamagedProfilesPreserveExistingFiles() throws IOException {
        Path directory = Files.createDirectory(root.resolve("profile"));
        Path controls = directory.resolve("controls.json");
        Path saved = root.resolve("saved.txt");
        Files.writeString(controls, "{broken");
        var host = new ProfileOptions(root.resolve("options.txt"), directory, false);
        assertThrows(IOException.class, host::reader);
        Files.writeString(saved, "version:3955");
        assertThrows(IOException.class, () -> host.commit(saved));
        Files.writeString(saved, DEFAULTS);
        host.commit(saved);
        assertFalse(Files.exists(directory.resolve("options.txt")));
        assertEquals("{broken", Files.readString(controls));
    }
}
