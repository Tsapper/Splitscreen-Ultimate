package tsapper.splitscreen_ultimate.mixin;

import net.minecraft.client.Option;
import net.minecraft.client.Options;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.OptionsList;
import net.minecraft.client.gui.screens.OptionsSubScreen;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.VideoSettingsScreen;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.TranslatableComponent;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.*;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import tsapper.splitscreen_ultimate.client.session.LaunchConfig;
import tsapper.splitscreen_ultimate.client.session.SessionClient;
import java.util.Arrays;

@Mixin(VideoSettingsScreen.class)
public abstract class VideoSettingsScreenMixin extends OptionsSubScreen {
    protected VideoSettingsScreenMixin(Screen parent, Options options, Component title) {
        super(parent, options, title);
    }

    @Redirect(method = "init", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/client/gui/components/OptionsList;addBig(Lnet/minecraft/client/Option;)I", ordinal = 0))
    private int su$hideGameResolution(OptionsList list, Option resolution) {
        return LaunchConfig.enabled() ? -1 : list.addBig(resolution);
    }

    @ModifyArg(method = "init", at = @At(value = "INVOKE",
            target = "Lnet/minecraft/client/gui/components/OptionsList;addSmall([Lnet/minecraft/client/Option;)V"), index = 0)
    private Option[] su$hideGameFullscreen(Option[] options) {
        if (!LaunchConfig.enabled()) return options;
        return Arrays.stream(options).filter(option -> option != Option.USE_FULLSCREEN).toArray(Option[]::new);
    }

    @Inject(method = "init", at = @At("TAIL"))
    private void su$addLauncherFullscreen(CallbackInfo ci) {
        if (LaunchConfig.enabled()) addButton(new Button(width / 2 - 76, 5, 152, 20,
                new TranslatableComponent("splitscreen_ultimate.fullscreen"),
                button -> { if (SessionClient.INSTANCE != null) SessionClient.INSTANCE.toggleFullscreen(); }));
    }
}
