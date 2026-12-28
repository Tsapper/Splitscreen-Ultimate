package tsapper.splitscreen_ultimate.mixin;

import com.google.common.io.Files;
import net.minecraft.client.Minecraft;
import net.minecraft.client.Options;
import net.minecraft.sounds.SoundSource;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.Unique;
import org.spongepowered.asm.mixin.injection.At;
import org.spongepowered.asm.mixin.injection.Inject;
import org.spongepowered.asm.mixin.injection.Redirect;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfoReturnable;
import tsapper.splitscreen_ultimate.SplitscreenUltimateMod;
import tsapper.splitscreen_ultimate.client.session.LaunchConfig;
import tsapper.splitscreen_ultimate.client.session.OptionEffects;
import tsapper.splitscreen_ultimate.client.session.ProfileOptions;
import tsapper.splitscreen_ultimate.client.session.ProfileOptionsAccess;
import tsapper.splitscreen_ultimate.client.session.SessionClient;

import java.io.BufferedReader;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.Charset;
import java.nio.file.Path;
import java.util.Map;

@Mixin(Options.class)
public abstract class OptionsMixin implements ProfileOptionsAccess {
    @Unique private ProfileOptions su$profile;
    @Unique private Path su$pending;

    @Inject(method = "getSoundSourceVolume", at = @At("HEAD"), cancellable = true)
    private void su$muteGuestMusic(SoundSource source, CallbackInfoReturnable<Float> cir) {
        // 1.16.1 uses this getter when writing the player's actual volume to disk.
        if (source == SoundSource.MUSIC && su$pending == null && LaunchConfig.guest()) cir.setReturnValue(0.0F);
    }

    // NeoForge delegates load() to load(boolean), which owns the file read.
    @Redirect(method = "load*", at = @At(value = "INVOKE", target = "Ljava/io/File;exists()Z"))
    private boolean su$hasOptions(File file) {
        return LaunchConfig.enabled() || file.exists();
    }

    @Redirect(method = "load*", at = @At(value = "INVOKE",
            target = "Lcom/google/common/io/Files;newReader(Ljava/io/File;Ljava/nio/charset/Charset;)Ljava/io/BufferedReader;"))
    private BufferedReader su$readOptions(File file, Charset charset) throws IOException {
        if (!LaunchConfig.enabled()) return Files.newReader(file, charset);
        if (su$profile == null) su$profile = new ProfileOptions(file.toPath(), LaunchConfig.profileDirectory(), LaunchConfig.guest());
        return su$profile.reader();
    }

    @Redirect(method = "save", at = @At(value = "NEW", target = "(Ljava/io/File;)Ljava/io/FileOutputStream;"))
    private FileOutputStream su$writeOptions(File file) throws IOException {
        if (!LaunchConfig.enabled()) return new FileOutputStream(file);
        if (su$profile == null) su$profile = new ProfileOptions(file.toPath(), LaunchConfig.profileDirectory(), LaunchConfig.guest());
        su$pending = java.nio.file.Files.createTempFile(LaunchConfig.profileDirectory(), "minecraft-", ".tmp");
        return new FileOutputStream(su$pending.toFile());
    }

    @Inject(method = "save", at = @At("TAIL"))
    private void su$commitOptions(CallbackInfo ci) {
        if (su$pending == null) return;
        Path pending = su$pending;
        su$pending = null;
        try {
            var changed = su$profile.commit(pending);
            if (!changed.isEmpty() && SessionClient.INSTANCE != null) SessionClient.INSTANCE.optionsChanged(changed);
        } catch (IOException e) {
            SplitscreenUltimateMod.LOGGER.error("Failed to save player settings", e);
        } finally {
            try {
                java.nio.file.Files.deleteIfExists(pending);
            } catch (IOException e) {
                SplitscreenUltimateMod.LOGGER.warn("Failed to remove temporary options", e);
            }
        }
    }

    @Override public void su$refreshOptions(Map<String, String> changes) {
        Options options = (Options)(Object)this;
        su$profile.refresh(changes, options::load, changed -> {
            OptionEffects.apply(Minecraft.getInstance(), changed);
            options.save();
        });
    }
}
