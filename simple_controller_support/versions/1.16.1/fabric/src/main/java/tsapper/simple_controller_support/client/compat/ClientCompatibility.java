package tsapper.simple_controller_support.client.compat;

import java.nio.file.Path;
import net.fabricmc.loader.api.FabricLoader;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.player.LocalPlayer;
import net.minecraft.network.chat.MutableComponent;
import net.minecraft.network.chat.TextComponent;
import net.minecraft.network.chat.TranslatableComponent;

public final class ClientCompatibility {
    private ClientCompatibility() {}

    public static Path configDirectory() { return FabricLoader.getInstance().getConfigDir(); }
    public static MutableComponent literal(String text) { return new TextComponent(text); }
    public static MutableComponent translatable(String key, Object... args) { return new TranslatableComponent(key, args); }
    public static MutableComponent empty() { return new TextComponent(""); }
    public static void afterMouseMove(Screen screen) {}
    public static int widgetY(net.minecraft.client.gui.components.AbstractWidget widget) { return widget.y; }
    public static void scrollHotbar(LocalPlayer player, int direction) { player.inventory.swapPaint(direction); }
    public static boolean isScoping(LocalPlayer player) { return false; }
}
