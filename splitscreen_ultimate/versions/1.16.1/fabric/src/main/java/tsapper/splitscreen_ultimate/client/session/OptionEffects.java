package tsapper.splitscreen_ultimate.client.session;

import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.chat.NarratorChatListener;
import net.minecraft.sounds.SoundSource;
import java.util.Set;

/** 1.16.1 loads directly into fields, so run the side effects normally handled by its widgets. */
public final class OptionEffects {
    private OptionEffects() {}

    public static void apply(Minecraft mc, Set<String> changed) {
        var options = mc.options;
        if (changed.contains("enableVsync")) mc.getWindow().updateVsync(options.enableVsync);
        if (changed.contains("maxFps")) mc.getWindow().setFramerateLimit(options.framerateLimit);
        if (changed.contains("guiScale") || changed.contains("forceUnicodeFont")) mc.resizeDisplay();
        if (changed.contains("renderDistance")) mc.levelRenderer.needsUpdate();
        if (changed.contains("graphicsMode") || changed.contains("ao") || changed.contains("biomeBlendRadius"))
            mc.levelRenderer.allChanged();
        if (changed.contains("narrator")) NarratorChatListener.INSTANCE.updateNarratorStatus(options.narratorStatus);
        if (changed.stream().anyMatch(key -> key.startsWith("chat"))) mc.gui.getChat().rescaleChat();
        for (var sound : SoundSource.values()) {
            if (changed.contains("soundCategory_" + sound.getName()))
                mc.getSoundManager().updateSourceVolume(sound, options.getSoundSourceVolume(sound));
        }
        if (changed.contains("mipmapLevels")) {
            mc.updateMaxMipLevel(options.mipmapLevels);
            mc.delayTextureReload();
        }
        if (changed.contains("lang")) {
            var language = mc.getLanguageManager().getLanguage(options.languageCode);
            if (language != null) mc.getLanguageManager().setSelected(language);
        }
        if (changed.contains("resourcePacks") || changed.contains("incompatibleResourcePacks"))
            options.loadSelectedResourcePacks(mc.getResourcePackRepository());
        if (changed.contains("lang") || changed.contains("resourcePacks") || changed.contains("incompatibleResourcePacks")
                || changed.contains("forceUnicodeFont")) mc.reloadResourcePacks();
        options.broadcastOptions();
    }
}
