package tsapper.splitscreen_ultimate.mixin;

import net.minecraft.client.OptionInstance;
import net.minecraft.client.Options;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.OptionsList;
import net.minecraft.client.gui.screens.options.VideoSettingsScreen;
import net.minecraft.network.chat.Component;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.Redirect;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;
import tsapper.splitscreen_ultimate.client.session.LaunchConfig;
import tsapper.splitscreen_ultimate.client.session.SessionClient;

import java.util.Arrays;

@Mixin(VideoSettingsScreen.class)
public abstract class VideoSettingsScreenMixin {
    @Inject(method = "options", at = @At("RETURN"), cancellable = true)
    private static void su$hideGameFullscreen(Options options, CallbackInfoReturnable<OptionInstance<?>[]> cir) {
        if (LaunchConfig.enabled()) cir.setReturnValue(Arrays.stream(cir.getReturnValue())
                .filter(option -> option != options.fullscreen()).toArray(OptionInstance<?>[]::new));
    }

    @Redirect(method = "addOptions", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/client/gui/components/OptionsList;addBig(Lnet/minecraft/client/OptionInstance;)V", ordinal = 0))
    private void su$addLauncherFullscreen(OptionsList list, OptionInstance<?> resolution) {
        if (!LaunchConfig.enabled()) {
            list.addBig(resolution);
            return;
        }
        list.addSmall(Button.builder(Component.translatable("splitscreen_ultimate.fullscreen"), button -> {
            if (SessionClient.INSTANCE != null) SessionClient.INSTANCE.toggleFullscreen();
        }).width(150).build(), null);
    }
}
