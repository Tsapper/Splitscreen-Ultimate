package tsapper.simple_controller_support.client.compat;

import com.mojang.blaze3d.vertex.PoseStack;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.Font;
import net.minecraft.client.gui.GuiComponent;
import net.minecraft.network.chat.Component;

public final class GuiDraw extends GuiComponent {
    private final PoseStack pose;
    public GuiDraw(PoseStack pose) { this.pose = pose; }
    public PoseStack pose() { return pose; }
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
