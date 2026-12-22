package tsapper.simple_controller_support.client.compat;

import net.minecraft.client.gui.Font;
import net.minecraft.client.gui.GuiGraphics;
import net.minecraft.network.chat.Component;

/** Drawing operations used by the shared controller overlays. */
public final class GuiDraw {
    private final GuiGraphics graphics;
    public GuiDraw(GuiGraphics graphics) { this.graphics = graphics; }
    public void pushLayer(float z) {
        graphics.pose().pushPose();
        graphics.pose().translate(0, 0, z);
    }
    public void popLayer() { graphics.pose().popPose(); }
    public int guiHeight() { return graphics.guiHeight(); }
    public void fill(int x, int y, int right, int bottom, int color) { graphics.fill(x, y, right, bottom, color); }
    public void drawString(Font font, Component text, int x, int y, int color) { graphics.drawString(font, text, x, y, color); }
    public void drawString(Font font, Component text, int x, int y, int color, boolean shadow) {
        graphics.drawString(font, text, x, y, color, shadow);
    }
    public void drawCenteredString(Font font, Component text, int x, int y, int color) {
        graphics.drawCenteredString(font, text, x, y, color);
    }
}
