package tsapper.simple_controller_support.mixin;

import net.minecraft.client.gui.screens.inventory.AbstractContainerScreen;
import org.spongepowered.asm.mixin.Mixin;
import org.spongepowered.asm.mixin.gen.Accessor;

@Mixin(AbstractContainerScreen.class)
public interface AbstractContainerScreenAccessor {
    @Accessor("leftPos") int scs$getLeftPos();
    @Accessor("topPos") int scs$getTopPos();
    @Accessor("imageWidth") int scs$getImageWidth();
    @Accessor("imageHeight") int scs$getImageHeight();
}
