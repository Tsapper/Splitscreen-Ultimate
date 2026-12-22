package tsapper.simple_controller_support.client.snap;

import net.minecraft.client.gui.components.AbstractSelectionList;
import net.minecraft.client.gui.components.AbstractWidget;
import net.minecraft.client.gui.screens.inventory.CreativeModeInventoryScreen;
import net.minecraft.world.item.CreativeModeTab;
import tsapper.simple_controller_support.client.compat.navigation.ScreenRectangle;
import tsapper.simple_controller_support.mixin.AbstractContainerScreenAccessor;
import tsapper.simple_controller_support.mixin.AbstractSelectionListAccessor;

import java.util.function.Consumer;

final class SnapCompatibility {
    private SnapCompatibility() {}

    static ScreenRectangle widgetRect(AbstractWidget widget) {
        return new ScreenRectangle(widget.x, widget.y, widget.getWidth(), widget.getHeight());
    }
    static ScreenRectangle listRect(AbstractSelectionList<?> list) {
        var accessor = (AbstractSelectionListAccessor) list;
        return new ScreenRectangle(rowLeft(list) - 2, accessor.scs$getTop(), list.getRowWidth() + 2,
                accessor.scs$getBottom() - accessor.scs$getTop());
    }
    static boolean visible(AbstractSelectionList<?> list) { return true; }
    static int rowLeft(AbstractSelectionList<?> list) { return ((AbstractSelectionListAccessor) list).scs$getRowLeft(); }
    static int rowRight(AbstractSelectionList<?> list) { return rowLeft(list) + list.getRowWidth(); }

    static void collectCreativeTabs(CreativeModeInventoryScreen screen, AbstractContainerScreenAccessor container,
                                    int left, int top, Consumer<SnapTarget> out) {
        for (CreativeModeTab tab : CreativeModeTab.TABS) {
            if (tab == null) continue;
            int column = tab.getColumn();
            int x = tab.isAlignedRight() ? container.scs$getImageWidth() - 28 * (6 - column) + 2 : 29 * column;
            int y = tab.isTopRow() ? -32 : container.scs$getImageHeight();
            out.accept(new SnapTarget(left + x + 3, top + y + 3, 23, 27));
        }
    }
}
