package tsapper.simple_controller_support.mixin;

import net.minecraft.client.player.Input;
import net.minecraft.client.player.KeyboardInput;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import tsapper.simple_controller_support.client.input.ControllerInputHandler;

@Mixin(KeyboardInput.class)
public abstract class KeyboardInputMixin extends Input {
    @Inject(method = "tick", at = @At("TAIL"))
    private void scs$controllerMovement(boolean sneaking, CallbackInfo ci) {
        if (ControllerInputHandler.isControllerActive()) {
            ControllerInputHandler.primary().gameplayInput().applyMovement(this, sneaking, 0.3f);
        }
    }
}
