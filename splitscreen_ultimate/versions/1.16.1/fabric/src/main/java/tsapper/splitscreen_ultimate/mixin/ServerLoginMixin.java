package tsapper.splitscreen_ultimate.mixin;

import com.mojang.authlib.GameProfile;
import net.minecraft.network.Connection;
import net.minecraft.server.MinecraftServer;
import net.minecraft.server.network.ServerLoginPacketListenerImpl;
import org.spongepowered.asm.mixin.*;
import org.spongepowered.asm.mixin.injection.*;
import tsapper.splitscreen_ultimate.client.session.LocalWorld;

@Mixin(ServerLoginPacketListenerImpl.class)
public abstract class ServerLoginMixin {
    @Shadow @Final public Connection connection;
    @Shadow private GameProfile gameProfile;

    /** Bypass online authentication only for the reserved loopback guest on the private listener. */
    @Redirect(method = "handleHello", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/server/MinecraftServer;usesAuthentication()Z"))
    private boolean su$localOfflineGuest(MinecraftServer server) {
        var channel = ((ConnectionAccessor) connection).su$channel();
        if (channel != null && gameProfile != null
                && LocalWorld.expectedGuest(gameProfile.getName(), connection.getRemoteAddress(), channel.localAddress())) return false;
        return server.usesAuthentication();
    }
}
