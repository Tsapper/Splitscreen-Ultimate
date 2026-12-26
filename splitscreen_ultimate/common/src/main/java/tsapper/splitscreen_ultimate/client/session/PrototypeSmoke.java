package tsapper.splitscreen_ultimate.client.session;

import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.TitleScreen;
import net.minecraft.client.gui.screens.options.OptionsScreen;
import tsapper.simple_controller_support.client.gui.ControllerControlsScreen;
import tsapper.simple_controller_support.api.*;
import tsapper.simple_controller_support.client.controller.ControllerButton;
import tsapper.simple_controller_support.client.controller.ControllerAxis;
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
    private long playStarted;

    boolean playing() { return playStarted != 0; }

    static void checkGuestMenu(Minecraft mc) {
        var parent = mc.screen;
        mc.setScreen(new OptionsScreen(parent, mc.options));
        if (!(mc.screen instanceof ControllerControlsScreen))
            throw new IllegalStateException("Guest Options did not open controller controls");
        SessionGame.setSmokeControls(mc, true);
        mc.screen.onClose();
        if (mc.screen != parent) throw new IllegalStateException("Guest Controls did not return to its parent");
    }

    void tick(SessionClient session, int ready, int inWorld, int observedInput) {
        var mc = Minecraft.getInstance();
        if (!playing() && System.nanoTime() - started > 600_000_000_000L) {
            SplitscreenUltimateMod.LOGGER.error("SPLITSCREEN_SMOKE FAIL: timeout, phase {} ready {} world {}", phase, ready, inWorld);
            mc.stop(); return;
        }
        if (pads.isEmpty()) {
            if (!(mc.screen instanceof TitleScreen)) return;
            if (players == 4) {
                SessionGame.setSmokeFov(mc, 70);
                mc.options.save();
            }
            for (int i = 0; i < players; i++) pads.add(ControllerSupport.registerExternalController("Smoke test pad " + (i + 1)));
        }
        tick++;
        if (phase == Phase.PLAY && inWorld == players) stable++;
        if (playing()) {
            play(mc, inWorld);
            return;
        }
        for (int i = 0; i < pads.size(); i++) {
            boolean claimMain = phase == Phase.CLAIM_MAIN && i == 0 && tick == 20;
            // Wait for the previous guest to join and retry if its profile gate was still closing.
            boolean lateJoin = worlds == 1 && phase == Phase.PLAY && i > 0 && i == inWorld &&
                    tick % 40 == 20 && !session.hasGuest(i + 1);
            boolean rejoin = phase == Phase.REJOIN_GUEST && i == 1 && tick % 40 == 10 && !session.hasGuest(2);
            boolean gameplay = phase == Phase.PLAY && stable > 0 && stable % 40 >= 30;
            pads.get(i).submit(new ControllerSample(Map.of(),
                    claimMain || lateJoin || rejoin || gameplay ? Set.of(ControllerButton.A) : Set.of()));
        }
        if (phase == Phase.CLAIM_MAIN && tick == 80) {
            phase = Phase.WAIT_FOR_WORLD;
            createWorld();
        } else if (phase == Phase.WAIT_FOR_WORLD && inWorld > 0) {
            phase = Phase.PLAY;
            tick = 0;
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE: host world {} active", worlds);
        } else if (phase == Phase.PLAY && players == 2 && inWorld == 2 && observedInput == 1) {
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_MODPACK_SMOKE PASS: guest joined the private world and received controller input");
            mc.stop(); phase = Phase.DONE;
        } else if (phase == Phase.PLAY && worlds == 1 && inWorld < players && tick % 40 == 0) {
            session.retry();
        } else if (phase == Phase.PLAY && inWorld == 4 && stable == 1) {
            SessionGame.setSmokeControls(mc, false);
            SessionGame.setSmokeFov(mc, 79);
            mc.options.save();
            SessionGame.toggleVideoFullscreen(mc);
        } else if (phase == Phase.PLAY && inWorld == 4 && stable == 40) {
            mc.getWindow().toggleFullScreen();
        } else if (phase == Phase.PLAY && inWorld == 4 && observedInput == 3 && stable > 90) {
            if (Boolean.getBoolean("splitscreen.smoke.play")) {
                playStarted = System.nanoTime();
                SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_PLAY start {}", System.currentTimeMillis());
                return;
            }
            if (!testedGuestExit) {
                phase = Phase.WAIT_FOR_GUEST_EXIT;
                session.smokeDisconnectGuest(2);
                return;
            }
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE: four players connected with shared FOV and separate controls in world {}", worlds);
            if (worlds == 1) session.smokePublishLan();
            // Force the pause/LAN screen classes to transform during runtime validation.
            mc.setScreen(new net.minecraft.client.gui.screens.PauseScreen(true));
            new net.minecraft.client.gui.screens.ShareToLanScreen(mc.screen);
            phase = Phase.WAIT_FOR_WORLD_EXIT; tick = stable = 0;
            mc.level.disconnect();
            SessionGame.disconnect(mc, new TitleScreen());
        } else if (phase == Phase.WAIT_FOR_GUEST_EXIT && !session.hasGuest(2) && inWorld == 3) {
            phase = Phase.REJOIN_GUEST;
            tick = 0;
        } else if (phase == Phase.REJOIN_GUEST && inWorld == 4) {
            testedGuestExit = true;
            phase = Phase.PLAY;
            tick = 100;
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE: guest quit and rejoined the same world by pressing A");
        } else if (phase == Phase.WAIT_FOR_WORLD_EXIT && inWorld == 0 && tick > 60
                && mc.level == null && mc.getSingleplayerServer() == null) {
            if (ready != players) {
                SplitscreenUltimateMod.LOGGER.error("SPLITSCREEN_SMOKE FAIL: expected {} ready clients after world exit, got {}", players, ready);
                mc.stop(); phase = Phase.DONE;
                return;
            }
            if (worlds == 1) { phase = Phase.WAIT_FOR_WORLD; createWorld(); }
            else {
                SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE PASS: independent guest replacement and automatic rejoin with the same guests across worlds");
                mc.stop(); phase = Phase.DONE;
            }
        }
        if (tick % 200 == 0) SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_SMOKE progress: phase {} ready {} world {} observed {} stable {}", phase, ready, inWorld, observedInput, stable);
    }

    private void play(Minecraft mc, int inWorld) {
        long elapsed = (System.nanoTime() - playStarted) / 1_000_000L;
        if (inWorld != 4 || mc.level == null || mc.screen != null) {
            SplitscreenUltimateMod.LOGGER.error("SPLITSCREEN_PLAY FAIL at {} ms: players {}, screen {}", elapsed, inWorld, mc.screen);
            mc.stop();
            return;
        }
        if (elapsed >= 300_000) {
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_PLAY complete {} ms at {}", elapsed, System.currentTimeMillis());
            mc.stop();
            return;
        }
        for (int i = 0; i < pads.size(); i++) {
            // Walk forward, sweeping the camera left and right. Stagger the neutral periods between players.
            long cycle = (elapsed + i * 500) % 4000;
            var axes = cycle < 100 ? Map.<ControllerAxis, Float>of() : Map.of(
                    ControllerAxis.LEFT_Y, -1f,
                    ControllerAxis.RIGHT_X, cycle < 2000 ? 0.35f : -0.35f);
            pads.get(i).submit(new ControllerSample(axes, cycle >= 100 && cycle % 1000 < 300
                    ? Set.of(ControllerButton.A) : Set.of()));
        }
    }

    private void createWorld() {
        worlds++;
        var mc = Minecraft.getInstance();
        String name = "splitscreen-smoke-" + UUID.randomUUID();
        SessionGame.createSmokeWorld(mc, name);
    }
}
