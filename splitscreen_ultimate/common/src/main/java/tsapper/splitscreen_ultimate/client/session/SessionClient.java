package tsapper.splitscreen_ultimate.client.session;

import com.google.gson.*;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.*;
import net.minecraft.client.server.IntegratedServer;
import org.lwjgl.glfw.GLFWNativeWin32;
import tsapper.simple_controller_support.api.*;
import tsapper.simple_controller_support.client.controller.ControllerAxis;
import tsapper.simple_controller_support.client.controller.ControllerButton;
import tsapper.splitscreen_ultimate.SplitscreenUltimateMod;
import tsapper.splitscreen_ultimate.mixin.ConnectScreenAccessor;
import tsapper.splitscreen_ultimate.mixin.DisconnectedScreenAccessor;
import java.util.*;

public final class SessionClient {
    public static SessionClient INSTANCE;
    private final Minecraft mc = Minecraft.getInstance();
    private final LaunchConfig config;
    private final Players players = new Players();
    private IpcClient ipc;
    private ExternalController external;
    private IntegratedServer world;
    private long generation, attempt, sequence, lastSequence = -1, connectingSince;
    private final Map<String, String> pendingOptions = new LinkedHashMap<>();
    private boolean registered, clientReady, joined, active, shutdown;
    private boolean guestLeaving, smokeTimeout;
    private ConnectScreen connector;
    private GuestReturnScreen joinParent;
    private boolean leavingWorld, retryHosting;
    private volatile Set<String> guestNames = Set.of();
    private final InputGate inputGate = new InputGate();
    private final Map<Integer, ControllerSnapshot> sent = new HashMap<>();
    private final Map<Integer, Long> sentAt = new HashMap<>();
    private final Map<Integer, Boolean> connectedControllers = new HashMap<>();
    private String error = "";
    private List<String> statusLines = List.of();
    private final PrototypeSmoke smoke;
    private final PlayTrace trace;
    private final Set<Integer> observedInput = new HashSet<>();
    private long observedAttempt;
    private static final class GuestReturnScreen extends TitleScreen {}

    public SessionClient(LaunchConfig config) {
        this.config = config;
        GlfwActiveWindowGuard.install(GLFWNativeWin32.glfwGetWin32Window(mc.getWindow().getWindow()));
        smoke = config.main() && Boolean.getBoolean("splitscreen.smoke") ? new PrototypeSmoke() : null;
        trace = Boolean.getBoolean("splitscreen.smoke.play") ? new PlayTrace(config.slot()) : null;
        INSTANCE = this;
        ControllerSupport.disable();
        ControllerSupport.setPhysicalInputEnabled(false);
        if (!config.main()) {
            ControllerSupport.setPhysicalInputEnabled(false);
            external = ControllerSupport.registerExternalController("Assigned local player " + config.slot());
        }
        ControllerSupport.onFrame(this::input);
        SessionGame.register(this, this::tick);
    }

    private void tick() {
        if (shutdown) return;
        if (ipc == null) {
            long hwnd = GLFWNativeWin32.glfwGetWin32Window(mc.getWindow().getWindow());
            ipc = new IpcClient(config, hwnd,
                    message -> {
                        if (trace != null && message.has("playTime")) message.addProperty("arrived", System.currentTimeMillis());
                        mc.execute(() -> receive(message));
                    },
                    problem -> mc.execute(() -> {
                        SplitscreenUltimateMod.LOGGER.error("Launcher connection failed: {}", problem);
                        error = "Launcher: " + problem; registered = false;
                        ControllerSupport.disable();
                        if (external != null) external.clear();
                        // A lost coordinator must never leave a hidden orphan running.
                        if (!config.main()) mc.stop();
                    }));
        }
        if (!registered) return;
        if (smoke != null) smoke.tick(this, (int)players.all().stream().filter(p -> p.ready).count(),
                (int)players.all().stream().filter(p -> p.world).count(), observedInput.size());
        if (config.main()) {
            if (leavingWorld) {
                if (mc.level != null || mc.getSingleplayerServer() != null) return;
                leavingWorld = false;
            }
            IntegratedServer current = mc.level != null && mc.player != null ? mc.getSingleplayerServer() : null;
            if (current != world || retryHosting) {
                retryHosting = false;
                generation++;
                observedInput.clear();
                LocalWorld.clear();
                world = current;
                JsonObject event = IpcClient.message("world");
                event.addProperty("generation", generation);
                event.addProperty("active", false);
                if (world != null) try {
                    int port = LocalWorld.open(world);
                    event.addProperty("active", true); event.addProperty("port", port); error = "";
                } catch (Exception exception) {
                    error = "Local hosting: " + exception.getMessage();
                    event.addProperty("error", error);
                }
                ipc.send(event);
            }
        } else {
            tickGuest();
        }
    }

    private void tickGuest() {
        if (SessionGame.ready(mc)) {
            if (!clientReady && Boolean.getBoolean("splitscreen.smoke") && !Boolean.getBoolean("splitscreen.smoke.pack"))
                PrototypeSmoke.checkGuestMenu(mc);
            if (!pendingOptions.isEmpty()) {
                ((ProfileOptionsAccess) mc.options).su$refreshOptions(pendingOptions);
                pendingOptions.clear();
            }
            if (!clientReady) {
                clientReady = true;
                ipc.send(IpcClient.message("clientReady"));
            }
        }
        if (connector == null || guestLeaving) return;
        var connection = ((ConnectScreenAccessor) connector).su$connection();
        // Exercise cancellation and retry on a real connection, without waiting 45 seconds in the fixture.
        if (mc.screen instanceof DisconnectedScreen disconnected) {
            String reason = disconnectReason(disconnected);
            if (joined) guestLeft(reason); else guestFailed(reason);
        } else if (joined) {
            if (connection == null || !connection.isConnected() || mc.getConnection() == null) guestLeft(null);
        } else if (!smokeTimeout && connection != null && connection.isConnected() && mc.getConnection() != null
                && mc.getConnection().getConnection() == connection && mc.level != null
                && mc.getOverlay() == null && mc.screen == null) {
            joined = true;
            ipc.send(attemptMessage("worldReady"));
        } else if (System.nanoTime() - connectingSince > (smokeTimeout ? 2_000_000_000L : 45_000_000_000L)) {
            guestFailed(SessionGame.text("splitscreen_ultimate.join_timeout").getString());
        }
    }

    private void input(ControllerFrame frame) {
        if (!registered) return;
        if (trace != null && (smoke == null || smoke.playing())) trace.frame(mc, frame);
        if (!config.main()) {
            if (Boolean.getBoolean("splitscreen.smoke") && active && frame.controllerInputActive() && observedAttempt != attempt
                    && frame.controllers().stream().anyMatch(c -> c.info().connectionId().equals(external.connectionId())
                    && c.down().contains(ControllerButton.A))) {
                if (!Boolean.getBoolean("splitscreen.smoke.pack") && !SessionGame.smokeSettingsApplied(mc)) return;
                observedAttempt = attempt;
                var observed = attemptMessage("inputObserved");
                ipc.send(observed);
            }
            return;
        }
        Set<UUID> ids = new HashSet<>();
        for (var device : frame.controllers()) ids.add(device.info().connectionId());
        players.disconnected(ids);
        for (var device : frame.controllers()) if (!inputGate.blocked() && device.pressed().contains(ControllerButton.A)) {
            Players.Player player = players.claim(device.info().connectionId());
            if (player == null) continue;
            player.status = "Controller connected";
            if (player.slot == 1) ControllerSupport.assign(player.physical);
            else if (!player.launched && !player.request.isEmpty()) {
                JsonObject request = IpcClient.message("launch");
                request.addProperty("slot", player.slot); request.addProperty("route", player.route);
                request.addProperty("request", player.request); ipc.send(request);
                inputGate.blockLocally(); applyInputPolicy();
            }
        }
        for (Players.Player player : players.all()) {
            boolean connected = player.physical != null;
            if (!Objects.equals(connectedControllers.put(player.slot, connected), connected)) {
                JsonObject event = IpcClient.message("controllerStatus");
                event.addProperty("slot", player.slot); event.addProperty("connected", connected); ipc.send(event);
            }
            // Waiting/initializing guests cannot consume input. Avoid building a stale input backlog
            // while native embedding or resource loading temporarily occupies the launcher's UI thread.
            if (inputGate.blocked() || player.slot == 1 || player.physical == null || !player.world) continue;
            var device = frame.controllers().stream().filter(c -> c.info().connectionId().equals(player.physical)).findFirst().orElse(null);
            if (device == null) continue;
            long now = System.nanoTime();
            var previous = sent.get(player.slot);
            if (previous == null || !previous.down().equals(device.down()) || now - sentAt.getOrDefault(player.slot, 0L) >= 16_000_000L) {
                JsonObject message = IpcClient.message("input");
                message.addProperty("slot", player.slot); message.addProperty("route", player.route);
                message.addProperty("sequence", ++sequence);
                message.addProperty("generation", generation);
                message.addProperty("epoch", inputGate.epoch());
                message.add("sample", IpcClient.GSON.toJsonTree(new ControllerSample(device.axes(), device.down())));
                if (trace != null && smoke.playing()) {
                    long nowMs = System.currentTimeMillis();
                    trace.sample(player.slot, nowMs);
                    message.addProperty("playTime", nowMs);
                }
                ipc.send(message); sent.put(player.slot, device); sentAt.put(player.slot, now);
                if (Boolean.getBoolean("splitscreen.smoke") && device.pressed().contains(ControllerButton.A))
                    SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE forwarding A to player {}", player.slot);
            }
        }
        refreshGuestNames();
    }

    private void receive(JsonObject message) {
        if (shutdown) return;
        try {
            String type = message.get("type").getAsString();
            switch (type) {
                case "inputGate" -> {
                    long epoch = message.get("epoch").getAsLong();
                    boolean blocked = message.get("blocked").getAsBoolean();
                    if (!inputGate.apply(epoch, blocked)) break;
                    sent.clear(); sentAt.clear();
                    if (external != null) external.clear();
                    applyInputPolicy();
                    if (blocked) mc.mouseHandler.releaseMouse();
                    var reply = IpcClient.message("inputGateApplied");
                    reply.addProperty("epoch", epoch); reply.addProperty("blocked", blocked); ipc.send(reply);
                }
                case "profileSelected" -> {
                    if (!config.main()) break;
                    int slot = message.get("slot").getAsInt();
                    String request = message.get("request").getAsString();
                    String id = message.get("profileId").getAsString();
                    String name = message.get("name").getAsString();
                    if (mc.getUser().getName().equalsIgnoreCase(name) || !players.selectProfile(slot, request, id, name)) break;
                    refreshGuestNames();
                    var reply = IpcClient.message("profileAccepted");
                    reply.addProperty("slot", slot); reply.addProperty("request", request); reply.addProperty("profileId", id); ipc.send(reply);
                }
                case "registered" -> {
                    // Establish the local baseline before publishing any changes.
                    mc.options.save();
                    registered = true;
                    if (!config.main()) queueOptions(message);
                }
                case "optionsChanged" -> {
                    if (!config.main()) queueOptions(message);
                }
                case "inputObserved" -> {
                    if (smoke != null && message.get("generation").getAsLong() == generation)
                        observedInput.add(message.get("slot").getAsInt());
                }
                case "shutdown" -> {
                    shutdown = true;
                    ControllerSupport.disable();
                    if (external != null) { cancelConnector(); external.close(); }
                    ipc.close();
                    mc.stop();
                }
                case "retryHosting" -> retryHosting = config.main() && world != null && LocalWorld.host == null;
                case "launchResult" -> {
                    if (config.main()) {
                        int slot = message.get("slot").getAsInt();
                        boolean ok = message.get("success").getAsBoolean();
                        if (players.launchResult(slot, message.get("request").getAsString(), ok) && !ok) {
                            error = message.get("error").getAsString();
                            connectedControllers.remove(slot);
                            refreshGuestNames();
                        }
                    }
                }
                case "guestExited" -> {
                    int slot = message.get("slot").getAsInt();
                    if (!players.remove(slot, message.get("request").getAsString())) break;
                    refreshGuestNames();
                    observedInput.remove(slot);
                    connectedControllers.remove(slot); sent.remove(slot); sentAt.remove(slot);
                }
                case "status" -> {
                    List<String> lines = new ArrayList<>(); int launched = 0, ready = 0, inWorld = 0;
                    for (var item : message.getAsJsonArray("players")) {
                        var p = item.getAsJsonObject(); int slot = p.get("slot").getAsInt();
                        if (p.get("launched").getAsBoolean()) launched++;
                        if (p.get("ready").getAsBoolean()) ready++;
                        if (p.get("world").getAsBoolean()) inWorld++;
                        String status = p.get("status").getAsString();
                        lines.add(SessionGame.text("splitscreen_ultimate.player_status", slot, status).getString());
                        var local = players.get(slot); if (local != null) {
                            local.launched = p.get("launched").getAsBoolean(); local.ready = p.get("ready").getAsBoolean(); local.world = p.get("world").getAsBoolean();
                        }
                    }
                    lines.add(0, SessionGame.text("splitscreen_ultimate.counts", launched, ready, inWorld).getString());
                    statusLines = List.copyOf(lines);
                }
                case "guestLeft" -> {
                    // Confirm an independent departure only while we still host this generation.
                    if (config.main() && world != null && message.get("generation").getAsLong() == generation)
                        ipc.send(message);
                }
                case "leaveWorld" -> {
                    if (config.main() || message.get("generation").getAsLong() <= generation
                            || message.get("attempt").getAsLong() != attempt) break;
                    generation = message.get("generation").getAsLong();
                    error = "";
                    if (connector != null || guestLeaving) leaveGuest();
                }
                case "connect" -> {
                    if (config.main() || !clientReady || guestLeaving) break;
                    long next = message.get("generation").getAsLong();
                    long nextAttempt = message.get("attempt").getAsLong();
                    if (next < generation || nextAttempt <= attempt) break;
                    generation = next;
                    attempt = nextAttempt;
                    smokeTimeout = Boolean.getBoolean("splitscreen.smoke") && message.has("smokeTimeout")
                            && message.get("smokeTimeout").getAsBoolean();
                    startGuestJoin(message.get("port").getAsInt());
                }
                case "smokeDisconnect" -> {
                    if (!config.main() && Boolean.getBoolean("splitscreen.smoke") && joined && mc.level != null) {
                        mc.level.disconnect();
                        SessionGame.disconnect(mc, new TitleScreen());
                    }
                }
                case "activate" -> {
                    if (!config.main() && currentAttempt(message)) {
                        active = message.get("enabled").getAsBoolean() && joined;
                        external.clear();
                        applyInputPolicy();
                    }
                }
                case "controllerStatus" -> {
                    if (!config.main() && !message.get("connected").getAsBoolean()) {
                        external.clear(); error = SessionGame.text("splitscreen_ultimate.controller_disconnected").getString();
                    } else error = "";
                }
                case "input" -> {
                    if (config.main() || !active || !inputGate.permits(message.get("epoch").getAsLong()) || !currentAttempt(message)
                            || !config.route().equals(message.get("route").getAsString())) break;
                    long seq = message.get("sequence").getAsLong(); if (seq <= lastSequence) break;
                    lastSequence = seq;
                    external.submit(readSample(message.getAsJsonObject("sample")));
                    if (trace != null && message.has("playTime")) trace.received(message);
                    else if (Boolean.getBoolean("splitscreen.smoke") && message.getAsJsonObject("sample").getAsJsonArray("down").toString().contains("\"A\""))
                        SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE guest received A (active {})", active);
                }
                default -> { }
            }
        } catch (Exception exception) {
            error = "Session message: " + exception.getMessage();
            SplitscreenUltimateMod.LOGGER.error("Session message failed", exception);
            if (!config.main()) { ControllerSupport.disable(); external.clear(); }
        }
    }
    private static ControllerSample readSample(JsonObject sample) {
        Map<ControllerAxis, Float> axes = new EnumMap<>(ControllerAxis.class);
        Set<ControllerButton> down = EnumSet.noneOf(ControllerButton.class);
        for (var entry : sample.getAsJsonObject("axes").entrySet()) {
            axes.put(ControllerAxis.valueOf(entry.getKey()), entry.getValue().getAsFloat());
        }
        for (var button : sample.getAsJsonArray("down")) down.add(ControllerButton.valueOf(button.getAsString()));
        return new ControllerSample(axes, down);
    }
    private void refreshGuestNames() {
        var names = new HashSet<String>();
        for (var player : players.all()) if (player.slot > 1 && !player.name.isEmpty()) names.add(player.name);
        guestNames = Set.copyOf(names);
    }
    private void applyInputPolicy() {
        ControllerSupport.setPhysicalInputEnabled(config.main() && !inputGate.blocked());
        if (inputGate.blocked()) { ControllerSupport.disable(); return; }
        if (config.main()) {
            var player = players.get(1);
            if (player.physical != null) ControllerSupport.assign(player.physical); else ControllerSupport.disable();
        } else if (active && joined) ControllerSupport.assign(external.connectionId());
        else ControllerSupport.disable();
    }
    private void startGuestJoin(int port) {
        if (connector != null || joined) leaveGuest();
        error = "";
        lastSequence = -1;
        joinParent = new GuestReturnScreen();
        try {
            connector = SessionGame.open(mc, joinParent, port);
            connectingSince = System.nanoTime();
            ipc.send(attemptMessage("worldLoading"));
        } catch (Exception exception) {
            SplitscreenUltimateMod.LOGGER.error("Could not start guest join", exception);
            guestFailed(exception.getMessage());
        }
    }

    private void guestFailed(String reason) {
        var message = attemptMessage("joinFailed");
        error = reason == null || reason.isBlank()
                ? SessionGame.text("splitscreen_ultimate.join_failed").getString() : reason;
        message.addProperty("error", error);
        ipc.send(message);
        leaveGuest();
    }

    private void guestLeft(String reason) {
        guestLeaving = true;
        joined = active = false;
        ControllerSupport.disable();
        external.clear();
        var message = attemptMessage("guestLeft");
        message.addProperty("error", reason == null
                ? SessionGame.text("splitscreen_ultimate.guest_left").getString() : reason);
        ipc.send(message);
    }

    private static String disconnectReason(DisconnectedScreen screen) {
        return SessionGame.disconnectReason(screen);
    }

    private void leaveGuest() {
        joined = active = guestLeaving = false;
        joinParent = null;
        ControllerSupport.disable();
        external.clear();
        cancelConnector();
        if (mc.level != null) mc.level.disconnect();
        SessionGame.disconnect(mc, SessionGame.waitingScreen());
    }

    private void cancelConnector() {
        ConnectScreen screen = connector;
        connector = null;
        if (screen == null) return;
        SessionGame.cancel(screen);
    }

    public boolean isObsoleteJoinError(Screen screen) {
        return screen instanceof DisconnectedScreen
                && ((DisconnectedScreenAccessor) screen).su$parent() instanceof GuestReturnScreen parent
                && parent != joinParent;
    }

    private JsonObject attemptMessage(String type) {
        var message = IpcClient.message(type);
        message.addProperty("generation", generation);
        message.addProperty("attempt", attempt);
        return message;
    }
    private boolean currentAttempt(JsonObject message) {
        return message.get("generation").getAsLong() == generation && message.get("attempt").getAsLong() == attempt;
    }
    public boolean loading() { return !joined && connector != null; }
    public boolean expectedGuest(String name) { return guestNames.contains(name); }
    public void beforeDisconnect(Screen next) {
        if (!config.main()) {
            if (joined && !shutdown) guestLeft(next instanceof DisconnectedScreen screen ? disconnectReason(screen) : null);
            return;
        }
        if (world == null || ipc == null) return;
        generation++; world = null; leavingWorld = true; observedInput.clear(); LocalWorld.clear();
        retryHosting = false;
        var event = IpcClient.message("world"); event.addProperty("generation", generation);
        event.addProperty("active", false); ipc.send(event);
    }
    void smokePublishLan() {
        try (var probe = new java.net.ServerSocket(0)) {
            int port = probe.getLocalPort(); probe.close();
            if (!LocalWorld.publish(world, net.minecraft.world.level.GameType.CREATIVE, false, port))
                throw new IllegalStateException("Smoke test could not open optional LAN listener");
            var published = IpcClient.message("lanPublished"); published.addProperty("port", port); ipc.send(published);
        } catch (java.io.IOException e) { throw new IllegalStateException(e); }
    }
    boolean hasGuest(int slot) { return players.get(slot) != null; }
    void smokeDisconnectGuest(int slot) {
        var message = IpcClient.message("smokeDisconnect");
        message.addProperty("slot", slot);
        ipc.send(message);
    }
    public List<String> statusLines() { return statusLines; }
    public String error() { return error; }
    public boolean main() { return config.main(); }
    public boolean mainHasController() { return players.get(1).physical != null; }
    public boolean suppressFocusPause() { return inputGate.blocked() || !config.main() || mainHasController(); }
    void retry() {
        error = "";
        if (registered) ipc.send(IpcClient.message("retry"));
    }
    public void toggleFullscreen() { if (registered) ipc.send(IpcClient.message("toggleFullscreen")); }
    private void queueOptions(JsonObject message) {
        message.getAsJsonObject("options").entrySet().forEach(entry ->
                pendingOptions.put(entry.getKey(), entry.getValue().getAsString()));
    }
    public void optionsChanged(Map<String, String> changes) {
        if (!registered || !config.main()) return;
        var message = IpcClient.message("optionsChanged");
        message.add("options", IpcClient.GSON.toJsonTree(changes));
        ipc.send(message);
    }
}
