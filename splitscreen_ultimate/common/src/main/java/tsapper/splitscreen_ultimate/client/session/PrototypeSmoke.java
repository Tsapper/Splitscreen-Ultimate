package tsapper.splitscreen_ultimate.client.session;

import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.OptionsList;
import net.minecraft.client.gui.components.events.ContainerEventHandler;
import net.minecraft.client.gui.screens.TitleScreen;
import net.minecraft.client.gui.screens.options.VideoSettingsScreen;
import net.minecraft.network.chat.Component;
import net.minecraft.world.Difficulty;
import net.minecraft.world.level.*;
import net.minecraft.world.level.levelgen.WorldOptions;
import net.minecraft.world.level.levelgen.presets.WorldPresets;
import tsapper.simple_controller_support.api.*;
import tsapper.simple_controller_support.client.controller.ControllerButton;
import tsapper.splitscreen_ultimate.SplitscreenUltimateMod;
import java.util.*;

/** Opt-in end-to-end fixture. Never runs in normal sessions; creates only uniquely named test worlds. */
final class PrototypeSmoke {
    private enum Phase { CLAIM_MAIN, WAIT_FOR_WORLD, PLAY, WAIT_FOR_GUEST_EXIT, REJOIN_GUEST, WAIT_FOR_WORLD_EXIT, DONE }

    private final List<ExternalController> pads = new ArrayList<>();
    private final int players = Boolean.getBoolean("splitscreen.smoke.pack") ? 2 : 4;
    private Phase phase = Phase.CLAIM_MAIN;
    private int tick, worlds, stable;
    private boolean testedGuestExit;
    private final long started = System.nanoTime();
    void tick(SessionClient session, int ready, int inWorld, int observedInput) {
        var mc = Minecraft.getInstance();
        if (System.nanoTime() - started > 600_000_000_000L) {
            SplitscreenUltimateMod.LOGGER.error("SPLITSCREEN_SMOKE FAIL: timeout, phase {} ready {} world {}", phase, ready, inWorld);
            mc.stop(); return;
        }
        if (pads.isEmpty()) {
            if (!(mc.screen instanceof TitleScreen)) return;
            for (int i = 0; i < players; i++) pads.add(ControllerSupport.registerExternalController("Smoke test pad " + (i + 1)));
        }
        tick++;
        if (phase == Phase.PLAY && inWorld == players) stable++;
        for (int i = 0; i < pads.size(); i++) {
            boolean claimMain = phase == Phase.CLAIM_MAIN && i == 0 && tick == 20;
            // Wait for the previous guest to join and retry if its profile gate was still closing.
            boolean lateJoin = phase == Phase.PLAY && i > 0 && i == inWorld &&
                    tick % 40 == 20 && !session.hasGuest(i + 1);
            boolean rejoin = phase == Phase.REJOIN_GUEST && i == 1 && tick % 40 == 10 && !session.hasGuest(2);
            boolean gameplay = phase == Phase.PLAY && stable > 0 && stable % 40 >= 30;
            pads.get(i).submit(new ControllerSample(Map.of(),
                    claimMain || lateJoin || rejoin || gameplay ? Set.of(ControllerButton.A) : Set.of()));
        }
        if (phase == Phase.CLAIM_MAIN && tick == 80) {
            phase = Phase.WAIT_FOR_WORLD;
            createWorld();
        } else if (phase == Phase.WAIT_FOR_WORLD && inWorld == 1) {
            phase = Phase.PLAY;
            tick = 0;
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE: host world active, now launching guests");
        } else if (phase == Phase.PLAY && players == 2 && inWorld == 2 && observedInput == 1) {
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_MODPACK_SMOKE PASS: guest joined the private world and received controller input");
            mc.stop(); phase = Phase.DONE;
        } else if (phase == Phase.PLAY && worlds == 1 && inWorld < players && tick % 40 == 0) {
            session.retry();
        } else if (phase == Phase.PLAY && inWorld == 4 && stable == 1) {
            toggleVideoFullscreen(mc);
        } else if (phase == Phase.PLAY && inWorld == 4 && stable == 40) {
            mc.getWindow().toggleFullScreen();
        } else if (phase == Phase.PLAY && inWorld == 4 && observedInput == 3 && stable > 90) {
            if (!testedGuestExit) {
                phase = Phase.WAIT_FOR_GUEST_EXIT;
                session.smokeDisconnectGuest(2);
                return;
            }
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE: four players connected in world {}", worlds);
            if (worlds == 1) session.smokePublishLan();
            // Force the pause/LAN screen classes to transform during runtime validation.
            mc.setScreen(new net.minecraft.client.gui.screens.PauseScreen(true));
            new net.minecraft.client.gui.screens.ShareToLanScreen(mc.screen);
            phase = Phase.WAIT_FOR_WORLD_EXIT; tick = stable = 0;
            mc.level.disconnect();
            mc.disconnect(new TitleScreen());
        } else if (phase == Phase.WAIT_FOR_GUEST_EXIT && !session.hasGuest(2) && inWorld == 3) {
            phase = Phase.REJOIN_GUEST;
            tick = 0;
        } else if (phase == Phase.REJOIN_GUEST && inWorld == 4) {
            testedGuestExit = true;
            phase = Phase.PLAY;
            tick = 100;
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE: guest quit and rejoined the same world by pressing A");
        } else if (phase == Phase.WAIT_FOR_WORLD_EXIT && !session.hasGuests() && inWorld == 0 && tick > 60
                && mc.level == null && mc.getSingleplayerServer() == null) {
            if (worlds == 1) { phase = Phase.WAIT_FOR_WORLD; createWorld(); }
            else {
                SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE PASS: guest shutdown and fresh launches by pressing A in the same and next worlds");
                mc.stop(); phase = Phase.DONE;
            }
        }
        if (tick % 200 == 0) SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE progress: phase {} ready {} world {} observed {} stable {}", phase, ready, inWorld, observedInput, stable);
    }

    private void toggleVideoFullscreen(Minecraft mc) {
        var video = new VideoSettingsScreen(null, mc, mc.options);
        mc.setScreen(video);
        var label = Component.translatable("splitscreen_ultimate.fullscreen");
        ContainerEventHandler list = video.children().stream().filter(OptionsList.class::isInstance)
                .map(ContainerEventHandler.class::cast).findFirst().orElseThrow();
        var button = list.children().stream().map(ContainerEventHandler.class::cast).flatMap(row -> row.children().stream())
                .filter(widget -> widget instanceof Button b && label.equals(b.getMessage()))
                .map(Button.class::cast).findFirst().orElseThrow();
        button.onPress();
        mc.setScreen(null);
    }
    private void createWorld() {
        worlds++;
        var mc = Minecraft.getInstance();
        String name = "splitscreen-smoke-" + UUID.randomUUID();
        mc.createWorldOpenFlows().createFreshLevel(name,
                new LevelSettings(name, GameType.CREATIVE, false, Difficulty.PEACEFUL, true, new GameRules(), WorldDataConfiguration.DEFAULT),
                new WorldOptions(12345L, false, false), registries -> registries
                        .registryOrThrow(net.minecraft.core.registries.Registries.WORLD_PRESET)
                        .getHolderOrThrow(WorldPresets.FLAT).value().createWorldDimensions(), new TitleScreen());
    }
}
