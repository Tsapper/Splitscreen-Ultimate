package tsapper.splitscreen_ultimate.mixin;

import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.network.Connection;
import net.minecraft.network.chat.TranslatableComponent;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;

@Mixin(ConnectScreen.class)
public abstract class ConnectScreenMixin {
    /** The old connection thread can finish connecting after the user cancelled. */
    @Inject(method = "method_2126", at = @At("RETURN"))
    private static void su$closeAbortedConnection(ConnectScreen screen, Connection connection,
                                                  CallbackInfoReturnable<Connection> cir) {
        synchronized (screen) {
            if (((ConnectScreenAccessor) screen).su$isAborted())
                connection.disconnect(new TranslatableComponent("connect.aborted"));
        }
    }
}
