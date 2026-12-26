package tsapper.splitscreen_ultimate.client.session;

import net.minecraft.client.Minecraft;
import java.util.Set;

/** OptionInstance handles live changes except for work normally done by the settings screens. */
public final class OptionEffects {
    private OptionEffects() {}

    public static void apply(Minecraft mc, Set<String> changed) {
        if (changed.contains("mipmapLevels")) {
            mc.updateMaxMipLevel(mc.options.mipmapLevels().get());
            mc.delayTextureReload();
        }
        if (changed.contains("lang")) mc.getLanguageManager().setSelected(mc.options.languageCode);
        if (changed.contains("resourcePacks") || changed.contains("incompatibleResourcePacks"))
            mc.options.loadSelectedResourcePacks(mc.getResourcePackRepository());
        if (changed.contains("lang") || changed.contains("resourcePacks") || changed.contains("incompatibleResourcePacks"))
            mc.reloadResourcePacks();
        mc.options.broadcastOptions();
    }
}
