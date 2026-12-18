package tsapper.splitscreen_ultimate.mixin;

import net.minecraft.client.Minecraft;
import net.minecraft.client.renderer.GameRenderer;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Redirect;
import tsapper.splitscreen_ultimate.client.session.SessionClient;

/** An intentional launcher focus handoff must not open a clickable pause menu underneath it. */
@Mixin(GameRenderer.class)
public abstract class GameRendererSessionMixin {
    @Redirect(method = "render", at = @At(value = "INVOKE", target = "Lnet/minecraft/client/Minecraft;pauseGame(Z)V"))
    private void su$focusPause(Minecraft client, boolean pauseOnly) {
        if (SessionClient.INSTANCE == null || !SessionClient.INSTANCE.suppressFocusPause()) client.pauseGame(pauseOnly);
    }
}
