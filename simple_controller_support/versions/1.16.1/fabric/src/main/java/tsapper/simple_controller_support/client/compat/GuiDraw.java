package tsapper.simple_controller_support.client.compat;

import com.mojang.blaze3d.vertex.PoseStack;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.Font;
import net.minecraft.client.gui.GuiComponent;
import net.minecraft.network.chat.Component;

public final class GuiDraw extends GuiComponent {
    // The legacy GUI projection clips positive Z at 1000. Stay above tooltips and within that range.
    private static final float MAX_LAYER_Z = 900f;
    private final PoseStack pose;
    public GuiDraw(PoseStack pose) { this.pose = pose; }
    public void pushLayer(float z) {
        pose.pushPose();
        pose.translate(0, 0, Math.min(z, MAX_LAYER_Z));
    }
    public void popLayer() { pose.popPose(); }
    public int guiHeight() { return Minecraft.getInstance().getWindow().getGuiScaledHeight(); }
    public void fill(int x, int y, int right, int bottom, int color) { GuiComponent.fill(pose, x, y, right, bottom, color); }
    public void drawString(Font font, Component text, int x, int y, int color) { font.drawShadow(pose, text, x, y, color); }
    public void drawString(Font font, Component text, int x, int y, int color, boolean shadow) {
        if (shadow) font.drawShadow(pose, text, x, y, color);
        else font.draw(pose, text, x, y, color);
    }
    public void drawCenteredString(Font font, Component text, int x, int y, int color) {
        drawString(font, text, x - font.width(text) / 2, y, color);
    }
}
