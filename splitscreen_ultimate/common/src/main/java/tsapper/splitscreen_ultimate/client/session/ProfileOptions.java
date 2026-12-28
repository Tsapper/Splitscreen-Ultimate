package tsapper.splitscreen_ultimate.client.session;

import com.google.gson.Gson;
import com.google.gson.JsonObject;
import java.io.BufferedReader;
import java.io.IOException;
import java.io.StringReader;
import java.nio.file.Files;
import java.nio.file.Path;
import java.util.LinkedHashMap;
import java.util.Map;
import java.util.Set;
import java.util.StringJoiner;
import java.util.function.Consumer;

import static java.nio.file.StandardCopyOption.ATOMIC_MOVE;
import static java.nio.file.StandardCopyOption.REPLACE_EXISTING;

/** Retain Minecraft's own option encodings, including loader-specific key bindings. */
public final class ProfileOptions {
    private static final Set<String> SYNCED = Set.of("biomeBlendRadius", "graphicsMode", "renderDistance",
            "simulationDistance", "maxFps", "enableVsync", "mipmapLevels");

    private final Path installation;
    private final Path profile;
    private final boolean guest;
    private final Map<String, String> saved = new LinkedHashMap<>();
    private Map<String, String> incoming;
    private boolean writable = true;

    public ProfileOptions(Path installation, Path directory, boolean guest) {
        this.installation = installation;
        this.profile = directory.resolve("options.txt");
        this.guest = guest;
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
        if (incoming != null) return new BufferedReader(new StringReader(encode(incoming)));
        try {
            var values = Files.notExists(profile) ? initialValues() : read(profile);
            saved.clear();
            saved.putAll(values);
            // The launcher owns the window and disables vanilla onboarding prompts.
            values.put("fullscreen", "false");
            values.put("tutorialStep", "none");
            values.put("onboardAccessibility", "false");
            return new BufferedReader(new StringReader(encode(values)));
        } catch (IOException | RuntimeException e) {
            writable = false;
            throw new IOException("Cannot read profile settings " + profile, e);
        }
    }

    private Map<String, String> initialValues() throws IOException {
        var values = Files.notExists(installation) ? new LinkedHashMap<String, String>() : read(installation);
        Path controls = profile.resolveSibling("controls.json");
        if (Files.exists(controls)) {
            try (var reader = Files.newBufferedReader(controls)) {
                var json = new Gson().fromJson(reader, JsonObject.class);
                for (var entry : json.entrySet()) {
                    String key = entry.getKey();
                    String value = entry.getValue().getAsString();
                    if (key.contains(":") || key.contains("\n") || key.contains("\r")
                            || value.contains("\n") || value.contains("\r")) throw new IOException("Invalid control entry");
                    values.put(key, value);
                }
            }
        }
        if (Boolean.getBoolean("splitscreen.smoke")) {
            values.put("renderDistance", "4");
            values.put("simulationDistance", "5");
            values.put("maxFps", "30");
        }
        return values;
    }

    /** Compare against the main player's own previous save, even if a guest has overridden a value. */
    public Map<String, String> commit(Path serialized) throws IOException {
        var values = read(serialized);
        if (!values.containsKey("version") || !values.containsKey("autoJump") || !values.containsKey("renderDistance"))
            throw new IOException("Incomplete Minecraft options");
        var changed = new LinkedHashMap<String, String>();
        if (!guest) {
            for (String key : SYNCED) {
                String value = values.get(key);
                if (value != null && saved.containsKey(key) && !value.equals(saved.get(key))) changed.put(key, value);
            }
        }
        // Keep bindings for mods absent from this installation.
        saved.forEach((key, value) -> {
            if (key.startsWith("key_")) values.putIfAbsent(key, value);
        });
        if (writable && (!values.equals(saved) || Files.notExists(profile))) {
            replace(profile, encode(values) + "\n");
            saved.clear();
            saved.putAll(values);
        }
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

    /** Feed just the changed fields to Minecraft's decoder without reloading other settings. */
    public void refresh(Map<String, String> changes, Runnable load, Consumer<Set<String>> effects) {
        if (!guest) return;
        var fields = new LinkedHashMap<>(changes);
        fields.keySet().retainAll(SYNCED);
        if (fields.isEmpty()) return;
        incoming = new LinkedHashMap<>(fields);
        if (saved.containsKey("version")) incoming.put("version", saved.get("version"));
        try {
            load.run();
        } finally {
            incoming = null;
        }
        effects.accept(fields.keySet());
    }
}
