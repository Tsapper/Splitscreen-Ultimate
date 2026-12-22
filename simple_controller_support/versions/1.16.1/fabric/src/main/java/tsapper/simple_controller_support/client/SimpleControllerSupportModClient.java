package tsapper.simple_controller_support.client;

import net.fabricmc.fabric.api.client.rendering.v1.HudRenderCallback;
import net.minecraft.client.Minecraft;
import tsapper.simple_controller_support.SimpleControllerSupportMod;
import tsapper.simple_controller_support.client.binding.BuiltinActions;
import tsapper.simple_controller_support.client.config.ControllerConfig;
import tsapper.simple_controller_support.client.compat.GuiDraw;
import tsapper.simple_controller_support.client.input.ControllerInputHandler;

public final class SimpleControllerSupportModClient {
    public void init() {
        ControllerConfig.load();
        BuiltinActions.register();
        HudRenderCallback.EVENT.register((pose, delta) -> {
            Minecraft minecraft = Minecraft.getInstance();
            if (ControllerInputHandler.isControllerActive() && minecraft.screen == null && !minecraft.options.hideGui) {
                ControllerInputHandler.primary().combos().render(new GuiDraw(pose));
            }
        });
        SimpleControllerSupportMod.LOGGER.info("Controller support initialised");
    }

    public static void renderScreen(GuiDraw graphics) {
        if (!ControllerInputHandler.isControllerActive()) return;
        var context = ControllerInputHandler.primary();
        if (context.keyboard().isOpen()) context.keyboard().render(graphics);
        else context.cursor().render(graphics);
    }
}
