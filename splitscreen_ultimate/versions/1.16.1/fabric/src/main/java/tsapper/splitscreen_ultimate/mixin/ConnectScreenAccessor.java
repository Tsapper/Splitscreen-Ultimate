package tsapper.splitscreen_ultimate.mixin;

import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.network.Connection;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.gen.Accessor;

@Mixin(ConnectScreen.class)
public interface ConnectScreenAccessor {
    @Accessor("connection") Connection su$connection();
    @Accessor("aborted") void su$setAborted(boolean aborted);
    @Accessor("aborted") boolean su$isAborted();
}
