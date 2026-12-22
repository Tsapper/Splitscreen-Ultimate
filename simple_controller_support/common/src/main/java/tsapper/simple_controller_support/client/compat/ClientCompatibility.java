package tsapper.simple_controller_support.client.compat;

import dev.architectury.platform.Platform;
import java.nio.file.Path;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.player.LocalPlayer;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.MutableComponent;

public final class ClientCompatibility {
    private ClientCompatibility() {}

    public static Path configDirectory() { return Platform.getConfigFolder(); }
    public static MutableComponent literal(String text) { return Component.literal(text); }
    public static MutableComponent translatable(String key, Object... args) { return Component.translatable(key, args); }
    public static MutableComponent empty() { return Component.empty(); }
    public static void afterMouseMove(Screen screen) { screen.afterMouseMove(); }
    public static int widgetY(net.minecraft.client.gui.components.AbstractWidget widget) { return widget.getY(); }
    public static void scrollHotbar(LocalPlayer player, int direction) { player.getInventory().swapPaint(direction); }
    public static boolean isScoping(LocalPlayer player) {
        return Minecraft.getInstance().options.getCameraType().isFirstPerson() && player.isScoping();
    }
}
