package tsapper.splitscreen_ultimate.client.session;

import net.minecraft.client.Minecraft;
import com.google.gson.JsonObject;
import tsapper.simple_controller_support.api.ControllerFrame;
import tsapper.splitscreen_ultimate.SplitscreenUltimateMod;

/** Smoke-only timing. All clients run on one machine, so their wall clock timestamps can be aligned. */
final class PlayTrace {
    private final int slot;
    private final long[] lastSample = new long[5];
    private long lastFrame, lastTurn, lastReport, maxFrame, maxTurn, maxSample, maxAge;
    private float yaw;
    private int frames, samples, turns;

    PlayTrace(int slot) { this.slot = slot; }

    void received(JsonObject message) {
        long sent = message.get("playTime").getAsLong();
        long relayed = message.get("relayTime").getAsLong();
        long arrived = message.get("arrived").getAsLong();
        long now = System.currentTimeMillis();
        if (now - sent >= 250 && now - lastSample[slot] >= 100)
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_PLAY delay player={} sent={} toRelay={} toSocket={} toGame={}",
                    slot, sent, relayed - sent, arrived - relayed, now - arrived);
        sample(slot, sent);
    }

    void sample(int player, long sent) {
        long now = System.currentTimeMillis();
        long previous = lastSample[player];
        lastSample[player] = now;
        samples++;
        long age = now - sent;
        maxAge = Math.max(maxAge, age);
        if (previous == 0) return;
        long gap = now - previous;
        maxSample = Math.max(maxSample, gap);
        if (gap >= 250 || age >= 250 && gap >= 100)
            SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_PLAY sample player={} at={} gap={} age={}", player, now, gap, age);
    }

    void frame(Minecraft mc, ControllerFrame frame) {
        if (mc.player == null || lastSample[slot == 1 ? 2 : slot] == 0) return;
        long now = System.currentTimeMillis();
        float currentYaw = SessionGame.playerYaw(mc);
        if (lastFrame == 0) {
            lastReport = lastTurn = now;
            yaw = currentYaw;
        } else {
            maxFrame = Math.max(maxFrame, now - lastFrame);
        }
        lastFrame = now;
        frames++;
        long gap = now - lastTurn;
        maxTurn = Math.max(maxTurn, gap);
        if (currentYaw != yaw) {
            if (gap >= 250)
                SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_PLAY turn player={} at={} gap={}", slot, now, gap);
            lastTurn = now;
            yaw = currentYaw;
            turns++;
        }
        if (now - lastReport >= 10_000) {
            SplitscreenUltimateMod.LOGGER.info(
                    "SPLITSCREEN_PLAY player={} at={} frames={} turns={} samples={} maxFrame={} maxTurn={} maxSample={} maxAge={} active={} pos={}",
                    slot, now, frames, turns, samples, maxFrame, maxTurn, maxSample, maxAge, frame.controllerInputActive(), mc.player.blockPosition());
            lastReport = now;
            frames = turns = samples = 0;
            maxFrame = maxTurn = maxSample = maxAge = 0;
        }
    }
}
