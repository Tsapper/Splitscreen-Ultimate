package tsapper.splitscreen_ultimate.client.session;

import net.minecraft.client.Minecraft;
import java.util.Set;

/** 1.16.1 loads directly into fields, so run the side effects normally handled by its widgets. */
public final class OptionEffects {
    private OptionEffects() {}

    public static void apply(Minecraft mc, Set<String> changed) {
        var options = mc.options;
        if (changed.contains("enableVsync")) mc.getWindow().updateVsync(options.enableVsync);
        if (changed.contains("maxFps")) mc.getWindow().setFramerateLimit(options.framerateLimit);
        if (changed.contains("renderDistance")) mc.levelRenderer.needsUpdate();
        if (changed.contains("graphicsMode") || changed.contains("biomeBlendRadius"))
            mc.levelRenderer.allChanged();
        if (changed.contains("mipmapLevels")) {
            mc.updateMaxMipLevel(options.mipmapLevels);
            mc.delayTextureReload();
        }
    }
}
