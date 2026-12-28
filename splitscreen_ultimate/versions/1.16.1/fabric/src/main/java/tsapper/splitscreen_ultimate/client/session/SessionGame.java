package tsapper.splitscreen_ultimate.client.session;

import com.mojang.blaze3d.vertex.PoseStack;
import net.fabricmc.fabric.api.client.event.lifecycle.v1.ClientTickEvents;
import net.fabricmc.fabric.api.client.rendering.v1.HudRenderCallback;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.GuiComponent;
import net.minecraft.client.gui.screens.*;
import net.minecraft.client.server.IntegratedServer;
import net.minecraft.server.level.ServerPlayer;
import net.minecraft.world.level.GameType;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.TextComponent;
import net.minecraft.network.chat.TranslatableComponent;
import tsapper.splitscreen_ultimate.mixin.ConnectScreenAccessor;
import tsapper.splitscreen_ultimate.mixin.DisconnectedScreenAccessor;

public final class SessionGame {
    private SessionGame() {}

    static void register(SessionClient session, Runnable tick) {
        ClientTickEvents.END_CLIENT_TICK.register(client -> tick.run());
        HudRenderCallback.EVENT.register((pose, delta) -> drawError(session, pose));
    }
    static boolean ready(Minecraft mc) { return mc.getOverlay() == null; }
    static Component text(String key, Object... args) { return new TranslatableComponent(key, args); }
    static void disconnect(Minecraft mc, Screen next) { mc.clearLevel(next); }
    static Screen waitingScreen() {
        ProgressScreen screen = new ProgressScreen();
        screen.progressStartNoAbort(text("splitscreen_ultimate.waiting_for_host"));
        return screen;
    }
    static void createSmokeWorld(Minecraft mc, String name) {
        var dimensions = net.minecraft.world.level.levelgen.WorldGenSettings.withOverworld(
                net.minecraft.world.level.levelgen.WorldGenSettings.makeDefault().dimensions(),
                new net.minecraft.world.level.levelgen.FlatLevelSource(
                        net.minecraft.world.level.levelgen.flat.FlatLevelGeneratorSettings.getDefault()));
        mc.createLevel(name, new net.minecraft.world.level.LevelSettings(name, GameType.CREATIVE, false,
                net.minecraft.world.Difficulty.PEACEFUL, true, new net.minecraft.world.level.GameRules(),
                net.minecraft.world.level.DataPackConfig.DEFAULT),
                net.minecraft.core.RegistryAccess.builtin(),
                new net.minecraft.world.level.levelgen.WorldGenSettings(12345L, false, false, dimensions));
    }
    static float playerYaw(Minecraft mc) { return mc.player.yRot; }
    static void setSmokeSettings(Minecraft mc, boolean guest, int fov, int fps) {
        mc.options.autoJump = guest;
        mc.options.fov = fov;
        mc.options.framerateLimit = fps;
        mc.options.setModelPart(net.minecraft.world.entity.player.PlayerModelPart.CAPE, !guest);
    }
    static boolean smokeSettingsApplied(Minecraft mc) {
        return mc.options.framerateLimit == 40 && mc.options.fov == 82 && mc.options.autoJump
                && !mc.options.getModelParts().contains(net.minecraft.world.entity.player.PlayerModelPart.CAPE);
    }
    static void toggleVideoFullscreen(Minecraft mc) {
        var video = new VideoSettingsScreen(null, mc.options);
        mc.setScreen(video);
        var label = text("splitscreen_ultimate.fullscreen");
        var button = video.children().stream()
                .filter(widget -> widget instanceof net.minecraft.client.gui.components.Button b && label.equals(b.getMessage()))
                .map(net.minecraft.client.gui.components.Button.class::cast).findFirst().orElseThrow();
        button.onPress();
        mc.setScreen(null);
    }
    static void configureLan(IntegratedServer server, GameType mode, boolean commands) {
        server.getPlayerList().setAllowCheatsForAllPlayers(commands);
        server.getPlayerList().setOverrideGameMode(mode);
        if (mode != null) for (ServerPlayer player : server.getPlayerList().getPlayers()) player.setGameMode(mode);
        for (ServerPlayer player : server.getPlayerList().getPlayers()) server.getCommands().sendCommands(player);
    }

    static ConnectScreen open(Minecraft mc, Screen parent, int port) {
        ConnectScreen screen = new ConnectScreen(parent, mc, LaunchConfig.LOOPBACK, port);
        mc.setScreen(screen);
        return screen;
    }

    static void cancel(ConnectScreen screen) {
        synchronized (screen) {
            var access = (ConnectScreenAccessor) screen;
            access.su$setAborted(true);
            var connection = access.su$connection();
            if (connection != null) connection.disconnect(new TranslatableComponent("connect.aborted"));
        }
    }

    static String disconnectReason(DisconnectedScreen screen) {
        return ((DisconnectedScreenAccessor) screen).su$reason().getString();
    }

    public static void drawError(SessionClient session, PoseStack pose) {
        Minecraft mc = Minecraft.getInstance();
        if (session == null || session.main() || mc.font == null) return;
        int width = mc.getWindow().getGuiScaledWidth();
        if (session.loading() && mc.screen instanceof ConnectScreen) {
            var message = text("splitscreen_ultimate.loading_world");
            mc.font.drawShadow(pose, message, (width - mc.font.width(message)) / 2f, 12, 0xFFFFFF);
        }
        String error = session.error();
        if (error.isEmpty()) return;
        int height = mc.getWindow().getGuiScaledHeight();
        var lines = mc.font.split(new TextComponent(error), Math.max(40, width - 32));
        int top = height / 2 - lines.size() * 5;
        GuiComponent.fill(pose, 8, top - 8, width - 8, top + lines.size() * 10 + 6, 0xCC000000);
        for (var line : lines) {
            mc.font.drawShadow(pose, line, (width - mc.font.width(line)) / 2f, top, 0xFFFFFF);
            top += 10;
        }
    }
}
