package tsapper.splitscreen_ultimate.mixin;

import com.mojang.blaze3d.vertex.PoseStack;
import net.minecraft.network.chat.TranslatableComponent;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.TitleScreen;
import net.minecraft.network.chat.Component;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.injection.*;
import org.spongepowered.asm.mixin.injection.callback.CallbackInfo;
import tsapper.splitscreen_ultimate.client.session.SessionClient;

@Mixin(TitleScreen.class)
public abstract class TitleScreenMixin extends Screen {
    protected TitleScreenMixin(Component title) { super(title); }
    @Inject(method = "render", at = @At("TAIL"))
    private void su$status(PoseStack graphics, int mouseX, int mouseY, float delta, CallbackInfo ci) {
        var session = SessionClient.INSTANCE;
        if (session == null || !session.main()) return;
        int y = 8;
        boolean hasController = session.mainHasController();
        fill(graphics, 4, 4, 300, (hasController ? 53 : 40) + session.statusLines().size() * 11, 0xB0000000);
        font.drawShadow(graphics, new TranslatableComponent(hasController
                ? "splitscreen_ultimate.join" : "splitscreen_ultimate.claim_main"), 8, y, 0xFFFFFF);
        y += 13;
        if (hasController) {
            font.drawShadow(graphics, new TranslatableComponent("splitscreen_ultimate.physical_input"), 8, y, 0xDDDDDD);
            y += 13;
        }
        for (String line : session.statusLines()) { font.drawShadow(graphics, line, 8, y, 0xDDDDDD); y += 11; }
        if (!session.error().isEmpty()) font.drawShadow(graphics, font.plainSubstrByWidth(session.error(), 280), 8, y + 2, 0xFF7777);
    }
}
