package tsapper.simple_controller_support.mixin;

import com.mojang.blaze3d.vertex.PoseStack;
import net.minecraft.Util;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.renderer.GameRenderer;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Shadow;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.Redirect;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import tsapper.simple_controller_support.client.SimpleControllerSupportModClient;
import tsapper.simple_controller_support.client.compat.GuiDraw;
import tsapper.simple_controller_support.client.input.ControllerInputHandler;

@Mixin(GameRenderer.class)
public abstract class GameRendererMixin {
    @Shadow private long lastActiveTime;

    @Inject(method = "render", at = @At("HEAD"))
    private void scs$keepActiveForController(float delta, long time, boolean renderLevel, CallbackInfo ci) {
        if (ControllerInputHandler.isControllerActive()) lastActiveTime = Util.getMillis();
    }

    @Redirect(method = "render", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/client/gui/screens/Screen;render(Lcom/mojang/blaze3d/vertex/PoseStack;IIF)V"))
    private void scs$renderOverlay(Screen screen, PoseStack pose, int x, int y, float delta) {
        screen.render(pose, x, y, delta);
        SimpleControllerSupportModClient.renderScreen(new GuiDraw(pose));
    }
}
