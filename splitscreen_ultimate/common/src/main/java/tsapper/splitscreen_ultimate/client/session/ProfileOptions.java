package tsapper.splitscreen_ultimate.client.session;

import com.google.gson.Gson;
import com.google.gson.GsonBuilder;
import com.google.gson.JsonObject;
import tsapper.splitscreen_ultimate.SplitscreenUltimateMod;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.StringReader;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.Set;
import java.util.StringJoiner;

import static java.nio.file.StandardCopyOption.ATOMIC_MOVE;
import static java.nio.file.StandardCopyOption.REPLACE_EXISTING;

/** Retain Minecraft's own option encodings, including loader-specific key bindings. */
public final class ProfileOptions {
    private static final Gson GSON = new GsonBuilder().setPrettyPrinting().create();
    private static final Set<String> CONTROLS = Set.of("autoJump", "toggleCrouch", "toggleSprint", "operatorItemsTab",
            "mouseSensitivity", "invertYMouse", "mouseWheelSensitivity", "discrete_mouse_scroll", "rawMouseInput", "touchscreen");
    private static final Set<String> LOCAL = Set.of("fullscreen", "fullscreenResolution", "overrideWidth", "overrideHeight",
            "lastServer", "tutorialStep", "onboardAccessibility", "joinedFirstServer", "hideBundleTutorial");

    private final Path shared;
    private final Path controls;
    private final boolean guest;
    private final Map<String, String> defaults = new LinkedHashMap<>();
    private final Map<String, String> personal = new LinkedHashMap<>();
    private Map<String, String> previous = Map.of();
    private Map<String, String> changes;
    private boolean writable = true;

    public ProfileOptions(Path shared, Path directory, boolean guest) {
        this.shared = shared;
        this.controls = directory.resolve("controls.json");
        this.guest = guest;
    }

    private static boolean personal(String key) {
        return key.startsWith("key_") || CONTROLS.contains(key);
    }

    private static Map<String, String> read(Path file) throws IOException {
        var values = new LinkedHashMap<String, String>();
        for (String line : Files.readAllLines(file)) {
            int colon = line.indexOf(':');
            if (colon > 0) values.put(line.substring(0, colon), line.substring(colon + 1));
        }
        return values;
    }

    private static String encode(Map<String, String> values) {
        var lines = new StringJoiner("\n");
        values.forEach((key, value) -> lines.add(key + ":" + value));
        return lines.toString();
    }

    public BufferedReader reader() throws IOException {
        if (changes != null) return new BufferedReader(new StringReader(encode(changes)));
        var values = read(shared);
        // Keep the installation's original bindings as defaults for new profiles.
        values.forEach((key, value) -> {
            if (personal(key)) defaults.putIfAbsent(key, value);
        });
        if (Files.exists(controls)) {
            try (var reader = Files.newBufferedReader(controls)) {
                var json = GSON.fromJson(reader, JsonObject.class);
                var loaded = new LinkedHashMap<String, String>();
                for (var entry : json.entrySet()) {
                    String key = entry.getKey();
                    String value = entry.getValue().getAsString();
                    if (!personal(key) || key.contains(":") || key.contains("\n") || key.contains("\r")
                            || value.contains("\n") || value.contains("\r")) throw new IOException("Invalid control entry");
                    loaded.put(key, value);
                }
                personal.clear();
                personal.putAll(loaded);
            } catch (IOException | RuntimeException e) {
                writable = false;
                SplitscreenUltimateMod.LOGGER.error("Cannot read {}", controls, e);
            }
        }
        values.putAll(personal);
        previous = synchronizedValues(values);
        return new BufferedReader(new StringReader(encode(values)));
    }

    private static Map<String, String> synchronizedValues(Map<String, String> values) {
        var result = new LinkedHashMap<>(values);
        result.keySet().removeIf(key -> personal(key) || LOCAL.contains(key));
        return result;
    }

    /** Vanilla writes to a private file. Only a complete serialization can replace either destination. */
    public boolean commit(Path serialized) throws IOException {
        var values = read(serialized);
        if (!values.containsKey("version") || !values.containsKey("autoJump") || !values.containsKey("renderDistance"))
            throw new IOException("Incomplete Minecraft options");
        var next = new LinkedHashMap<>(personal);
        values.forEach((key, value) -> {
            if (personal(key)) next.put(key, value);
        });
        if (writable && (!next.equals(personal) || Files.notExists(controls))) {
            replace(controls, GSON.toJson(next));
            personal.putAll(next);
        }
        if (guest) return false;
        values.keySet().removeIf(ProfileOptions::personal);
        values.putAll(defaults);
        replace(shared, encode(values) + "\n");
        var current = synchronizedValues(values);
        boolean changed = !current.equals(previous);
        previous = current;
        return changed;
    }

    private static void replace(Path file, String data) throws IOException {
        Path temp = Files.createTempFile(file.getParent(), "options-", ".tmp");
        try {
            Files.writeString(temp, data);
            Files.move(temp, file, ATOMIC_MOVE, REPLACE_EXISTING);
        } finally {
            Files.deleteIfExists(temp);
        }
    }

    /** Feed only changed shared fields to vanilla's decoder, retaining its version and callbacks. */
    public void refresh(Runnable load, java.util.function.Consumer<Set<String>> effects) throws IOException {
        var current = synchronizedValues(read(shared));
        changes = new LinkedHashMap<>(current);
        changes.entrySet().removeIf(entry -> entry.getValue().equals(previous.get(entry.getKey())));
        try {
            if (!changes.isEmpty()) {
                if (current.containsKey("version")) changes.put("version", current.get("version"));
                load.run();
                effects.accept(changes.keySet());
            }
            previous = current;
        } finally {
            changes = null;
        }
    }
}
