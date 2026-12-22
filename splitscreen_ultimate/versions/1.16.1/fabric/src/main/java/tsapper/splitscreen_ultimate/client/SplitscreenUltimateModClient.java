package tsapper.splitscreen_ultimate.client;

import net.fabricmc.fabric.api.client.event.lifecycle.v1.ClientTickEvents;
import net.minecraft.client.gui.screens.*;
import tsapper.splitscreen_ultimate.SplitscreenUltimateMod;

public final class SplitscreenUltimateModClient {
    public void init() {
        SplitscreenUltimateMod.LOGGER.info("Splitscreen Ultimate client initialised");
        if (Boolean.getBoolean("splitscreen.loaderCheck")) {
            ClientTickEvents.END_CLIENT_TICK.register(client -> {
                if (client.getOverlay() == null && client.level == null && !(client.screen instanceof TitleScreen))
                    client.setScreen(new TitleScreen());
                if (client.screen instanceof TitleScreen && client.getOverlay() == null) {
                    Class<?>[] targets = { net.minecraft.client.server.IntegratedServer.class,
                            net.minecraft.server.network.ServerLoginPacketListenerImpl.class, PauseScreen.class,
                            ShareToLanScreen.class, ConnectScreen.class, DisconnectedScreen.class,
                            VideoSettingsScreen.class, net.minecraft.client.player.KeyboardInput.class };
                    for (Class<?> target : targets) target.getDeclaredMethods();
                    SplitscreenUltimateMod.LOGGER.info("SPLITSCREEN_LOADER_CHECK PASS: title screen and session mixin targets loaded");
                    client.stop();
                }
            });
        }
    }
}
