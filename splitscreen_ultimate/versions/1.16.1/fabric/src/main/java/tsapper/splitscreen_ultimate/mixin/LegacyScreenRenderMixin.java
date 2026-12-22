package tsapper.splitscreen_ultimate.mixin;

import com.mojang.blaze3d.vertex.PoseStack;
import net.minecraft.client.gui.screens.Screen;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import tsapper.splitscreen_ultimate.client.session.SessionClient;
import tsapper.splitscreen_ultimate.client.session.SessionGame;

@Mixin(Screen.class)
public abstract class LegacyScreenRenderMixin {
    @Inject(method = "render", at = @At("TAIL"))
    private void su$renderError(PoseStack pose, int x, int y, float delta, CallbackInfo ci) {
        SessionGame.drawError(SessionClient.INSTANCE, pose);
    }
}
