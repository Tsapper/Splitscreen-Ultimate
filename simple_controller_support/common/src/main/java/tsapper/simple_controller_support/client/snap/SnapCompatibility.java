package tsapper.simple_controller_support.client.snap;

import net.minecraft.client.gui.components.AbstractSelectionList;
import net.minecraft.client.gui.components.AbstractWidget;
import net.minecraft.client.gui.navigation.ScreenRectangle;
import net.minecraft.client.gui.screens.inventory.CreativeModeInventoryScreen;
import net.minecraft.world.item.CreativeModeTab;
import net.minecraft.world.item.CreativeModeTabs;
import tsapper.simple_controller_support.mixin.AbstractContainerScreenAccessor;
import tsapper.simple_controller_support.mixin.CreativeModeInventoryScreenAccessor;

import java.util.function.Consumer;

final class SnapCompatibility {
    private SnapCompatibility() {}

    static ScreenRectangle widgetRect(AbstractWidget widget) { return widget.getRectangle(); }
    static ScreenRectangle listRect(AbstractSelectionList<?> list) { return list.getRectangle(); }
    static boolean visible(AbstractSelectionList<?> list) { return list.visible; }
    static int rowLeft(AbstractSelectionList<?> list) { return list.getRowLeft(); }
    static int rowRight(AbstractSelectionList<?> list) { return list.getRowRight(); }

    static void collectCreativeTabs(CreativeModeInventoryScreen screen, AbstractContainerScreenAccessor container,
                                    int left, int top, Consumer<SnapTarget> out) {
        var accessor = (CreativeModeInventoryScreenAccessor) screen;
        for (CreativeModeTab tab : CreativeModeTabs.tabs()) {
            int tabX = accessor.scs$getTabX(tab);
            // NeoForge omits tabs on other pages.
            if (tab.shouldDisplay() && tabX >= 0)
                out.accept(new SnapTarget(left + tabX + 3, top + accessor.scs$getTabY(tab) + 3, 21, 27));
        }
    }
}
