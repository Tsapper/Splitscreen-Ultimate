package tsapper.splitscreen_ultimate.mixin;

import io.netty.channel.ChannelFuture;
import net.minecraft.client.gui.screens.ConnectScreen;
import net.minecraft.network.Connection;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.gen.Accessor;

@Mixin(ConnectScreen.class)
public interface ConnectScreenAccessor {
    @Accessor("aborted") void su$setAborted(boolean aborted);
    @Accessor("channelFuture") ChannelFuture su$channelFuture();
    @Accessor("connection") Connection su$connection();
}
