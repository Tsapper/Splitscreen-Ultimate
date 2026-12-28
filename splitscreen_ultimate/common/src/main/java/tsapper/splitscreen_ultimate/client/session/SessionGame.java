package tsapper.splitscreen_ultimate.client.session;

import dev.architectury.event.events.client.ClientGuiEvent;
import dev.architectury.event.events.client.ClientTickEvent;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.client.gui.screens.*;
import net.minecraft.client.multiplayer.ServerData;
import net.minecraft.client.multiplayer.resolver.ServerAddress;
import net.minecraft.client.server.IntegratedServer;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.level.GameType;
import net.minecraft.network.chat.Component;
import tsapper.splitscreen_ultimate.mixin.ConnectScreenAccessor;
import tsapper.splitscreen_ultimate.mixin.DisconnectedScreenAccessor;

final class SessionGame {
    private SessionGame() {}

    static void register(SessionClient session, Runnable tick) {
        ClientTickEvent.CLIENT_POST.register(client -> tick.run());
        ClientGuiEvent.RENDER_HUD.register((graphics, delta) -> drawError(session, graphics));
        ClientGuiEvent.RENDER_POST.register((screen, graphics, x, y, delta) -> drawError(session, graphics));
    }
    static boolean ready(Minecraft mc) { return mc.isGameLoadFinished() && mc.getOverlay() == null; }
    static Component text(String key, Object... args) { return Component.translatable(key, args); }
    static void disconnect(Minecraft mc, Screen next) { mc.disconnect(next); }
    static Screen waitingScreen() { return new GenericMessageScreen(text("splitscreen_ultimate.waiting_for_host")); }
    static void createSmokeWorld(Minecraft mc, String name) {
        boolean normal = Boolean.getBoolean("splitscreen.smoke.play");
        var rules = new net.minecraft.world.level.GameRules();
        // Keep a fall on the test route from leaving a guest on the death screen.
        if (normal) rules.getRule(net.minecraft.world.level.GameRules.RULE_FALL_DAMAGE).set(false, null);
        mc.createWorldOpenFlows().createFreshLevel(name,
                new net.minecraft.world.level.LevelSettings(name, normal ? GameType.SURVIVAL : GameType.CREATIVE, false, net.minecraft.world.Difficulty.PEACEFUL,
                        true, rules, net.minecraft.world.level.WorldDataConfiguration.DEFAULT),
                new net.minecraft.world.level.levelgen.WorldOptions(12345L, normal, false), registries -> registries
                        .registryOrThrow(net.minecraft.core.registries.Registries.WORLD_PRESET)
                        .getHolderOrThrow(normal ? net.minecraft.world.level.levelgen.presets.WorldPresets.NORMAL
                                : net.minecraft.world.level.levelgen.presets.WorldPresets.FLAT).value().createWorldDimensions(), new TitleScreen());
    }
    static float playerYaw(Minecraft mc) { return mc.player.getYRot(); }
    static void setSmokeSettings(Minecraft mc, boolean guest, int fov, int fps) {
        mc.options.autoJump().set(guest);
        mc.options.fov().set(fov);
        mc.options.framerateLimit().set(fps);
        mc.options.toggleModelPart(net.minecraft.world.entity.player.PlayerModelPart.CAPE, !guest);
    }
    static boolean smokeSettingsApplied(Minecraft mc) {
        return mc.options.framerateLimit().get() == 40 && mc.options.fov().get() == 82 && mc.options.autoJump().get()
                && !mc.options.isModelPartEnabled(net.minecraft.world.entity.player.PlayerModelPart.CAPE);
    }
    static void toggleVideoFullscreen(Minecraft mc) {
        var video = new net.minecraft.client.gui.screens.options.VideoSettingsScreen(null, mc, mc.options);
        mc.setScreen(video);
        var label = text("splitscreen_ultimate.fullscreen");
        var list = video.children().stream().filter(net.minecraft.client.gui.components.OptionsList.class::isInstance)
                .map(net.minecraft.client.gui.components.events.ContainerEventHandler.class::cast).findFirst().orElseThrow();
        var button = list.children().stream().map(net.minecraft.client.gui.components.events.ContainerEventHandler.class::cast)
                .flatMap(row -> row.children().stream()).filter(widget -> widget instanceof net.minecraft.client.gui.components.Button b && label.equals(b.getMessage()))
                .map(net.minecraft.client.gui.components.Button.class::cast).findFirst().orElseThrow();
        button.onPress();
        mc.setScreen(null);
    }
    static void configureLan(IntegratedServer server, GameType mode, boolean commands) {
        server.getPlayerList().setAllowCommandsForAllPlayers(commands);
        ((tsapper.splitscreen_ultimate.mixin.IntegratedServerAccessor) server).su$gameType(mode);
        if (mode != null) for (ServerPlayer player : server.getPlayerList().getPlayers()) player.setGameMode(mode);
        for (ServerPlayer player : server.getPlayerList().getPlayers()) server.getCommands().sendCommands(player);
    }

    static ConnectScreen open(Minecraft mc, Screen parent, int port) {
        String address = LaunchConfig.LOOPBACK + ":" + port;
        ConnectScreen.startConnecting(parent, mc, ServerAddress.parseString(address),
                new ServerData("Local splitscreen", address, ServerData.Type.LAN), false, null);
        if (!(mc.screen instanceof ConnectScreen screen)) throw new IllegalStateException("Connection screen did not open");
        return screen;
    }

    static void cancel(ConnectScreen screen) {
        synchronized (screen) {
            var access = (ConnectScreenAccessor) screen;
            access.su$setAborted(true);
            var future = access.su$channelFuture();
            if (future != null) {
                future.cancel(false);
                future.channel().close();
            }
            var connection = access.su$connection();
            if (connection != null) connection.disconnect(ConnectScreen.ABORT_CONNECTION);
        }
    }

    static String disconnectReason(DisconnectedScreen screen) {
        return ((DisconnectedScreenAccessor) screen).su$details().reason().getString();
    }

    private static void drawError(SessionClient session, GuiGraphics graphics) {
        Minecraft mc = Minecraft.getInstance();
        if (session.main() || mc.font == null) return;
        int width = mc.getWindow().getGuiScaledWidth();
        if (session.loading() && mc.screen instanceof ConnectScreen)
            graphics.drawCenteredString(mc.font, text("splitscreen_ultimate.loading_world"), width / 2, 12, 0xFFFFFF);
        String error = session.error();
        if (error.isEmpty()) return;
        int height = mc.getWindow().getGuiScaledHeight();
        var lines = mc.font.split(Component.literal(error), Math.max(40, width - 32));
        int top = height / 2 - lines.size() * 5;
        graphics.fill(8, top - 8, width - 8, top + lines.size() * 10 + 6, 0xCC000000);
        for (var line : lines) {
            graphics.drawString(mc.font, line, (width - mc.font.width(line)) / 2, top, 0xFFFFFF);
            top += 10;
        }
    }
}
