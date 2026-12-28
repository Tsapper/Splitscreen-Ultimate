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
    }
}
