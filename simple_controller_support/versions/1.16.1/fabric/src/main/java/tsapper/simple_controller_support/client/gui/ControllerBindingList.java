package tsapper.simple_controller_support.client.gui;

import tsapper.simple_controller_support.client.compat.ClientCompatibility;

import com.google.common.collect.ImmutableList;
import net.minecraft.ChatFormatting;
import net.minecraft.client.Minecraft;
import com.mojang.blaze3d.vertex.PoseStack;
import net.minecraft.client.gui.GuiComponent;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.ContainerObjectSelectionList;
import net.minecraft.client.gui.components.events.GuiEventListener;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.MutableComponent;
import org.jetbrains.annotations.Nullable;
import tsapper.simple_controller_support.client.binding.ActionRegistry;
import tsapper.simple_controller_support.client.binding.Binding;
import tsapper.simple_controller_support.client.binding.BindingAction;
import tsapper.simple_controller_support.client.binding.BindingManager;
import tsapper.simple_controller_support.client.controller.ControllerButton;

import java.util.Collections;
import java.util.List;

/** Scrollable list of actions grouped by category, modelled on the vanilla key binds list. */
public class ControllerBindingList extends ContainerObjectSelectionList<ControllerBindingList.Entry> {
    private static final int ITEM_HEIGHT = 20;
    private static final int ROW_WIDTH = 360;
    private static final int GAP = 3;

    private final ControllerControlsScreen screen;

    public ControllerBindingList(ControllerControlsScreen screen, Minecraft minecraft) {
        super(minecraft, screen.width, screen.height, 44, screen.height - 56, ITEM_HEIGHT);
        this.screen = screen;

        // Sticks are fixed, but listing them makes the full layout visible in one place
        addEntry(new CategoryEntry(ClientCompatibility.translatable("simple_controller_support.category.sticks")));
        addEntry(new InfoEntry(ClientCompatibility.translatable("simple_controller_support.stick.move"),
                ClientCompatibility.translatable("simple_controller_support.button.left_stick_move")));
        addEntry(new InfoEntry(ClientCompatibility.translatable("simple_controller_support.stick.look"),
                ClientCompatibility.translatable("simple_controller_support.button.right_stick_move")));
        addEntry(new InfoEntry(ClientCompatibility.translatable("simple_controller_support.stick.cursor"),
                ClientCompatibility.translatable("simple_controller_support.button.left_stick_move")));
        addEntry(new InfoEntry(ClientCompatibility.translatable("simple_controller_support.stick.scroll"),
                ClientCompatibility.translatable("simple_controller_support.button.right_stick_move")));

        for (ActionRegistry.Category category : ActionRegistry.categories()) {
            addEntry(new CategoryEntry(ClientCompatibility.translatable(category.translationKey())));
            for (BindingAction action : category.actions()) {
                addEntry(new BindingEntry(action));
            }
        }
    }

    public void refreshEntries() {
        children().forEach(Entry::refresh);
    }

    @Override
    public int getRowWidth() {
        return ROW_WIDTH;
    }

    public abstract static class Entry extends ContainerObjectSelectionList.Entry<Entry> {
        abstract void refresh();
    }

    /** Centered category title. */
    public class CategoryEntry extends Entry {
        private final Component name;

        CategoryEntry(Component name) {
            this.name = name;
        }

        @Override
        public void render(PoseStack graphics, int index, int top, int left, int width, int height,
                           int mouseX, int mouseY, boolean hovering, float partialTick) {
            int textWidth = minecraft.font.width(name);
            minecraft.font.drawShadow(graphics, name, ControllerBindingList.this.width / 2 - textWidth / 2,
                    top + height - 9 - 1, 0xFFFFFF);
        }


        @Override
        public List<? extends GuiEventListener> children() {
            return Collections.emptyList();
        }


        @Override
        void refresh() {
        }
    }

    /** A read-only row, used for the fixed stick functions. */
    public class InfoEntry extends Entry {
        private final Component name;
        private final Component value;

        InfoEntry(Component name, Component value) {
            this.name = name;
            this.value = value.copy().withStyle(ChatFormatting.GRAY);
        }

        @Override
        public void render(PoseStack graphics, int index, int top, int left, int width, int height,
                           int mouseX, int mouseY, boolean hovering, float partialTick) {
            int textY = top + height / 2 - 9 / 2;
            minecraft.font.drawShadow(graphics, name, left, textY, 0xFFFFFF);
            int right = getScrollbarPosition() - 10;
            minecraft.font.drawShadow(graphics, value, right - minecraft.font.width(value), textY, 0xFFFFFF);
        }

        @Override
        public List<? extends GuiEventListener> children() {
            return Collections.emptyList();
        }


        @Override
        void refresh() {
        }
    }

    /** [action name]  [button] [x] [Reset] */
    public class BindingEntry extends Entry {
        private final BindingAction action;
        private final Component name;
        private final Button bindButton;
        private final Button clearButton;
        private final Button resetButton;
        private boolean hasConflict;

        BindingEntry(BindingAction action) {
            this.action = action;
            this.name = action.displayName();
            this.bindButton = new Button(0, 0, 75, 20, name, button -> screen.select(action));
            this.clearButton = new Button(0, 0, 20, 20, ClientCompatibility.literal("✕"), button -> {
                BindingManager.set(action, null);
                refreshEntries();
            });
            this.resetButton = new Button(0, 0, 50, 20, ClientCompatibility.translatable("controls.reset"), button -> {
                BindingManager.reset(action);
                refreshEntries();
            });
            refresh();
        }

        @Override
        public void render(PoseStack graphics, int index, int top, int left, int width, int height,
                           int mouseX, int mouseY, boolean hovering, float partialTick) {
            int buttonY = top - 2;
            int resetX = getScrollbarPosition() - resetButton.getWidth() - 10;
            resetButton.x = resetX; resetButton.y = buttonY;
            int clearX = resetX - GAP - clearButton.getWidth();
            clearButton.x = clearX; clearButton.y = buttonY;
            int bindX = clearX - GAP - bindButton.getWidth();
            bindButton.x = bindX; bindButton.y = buttonY;

            resetButton.render(graphics, mouseX, mouseY, partialTick);
            clearButton.render(graphics, mouseX, mouseY, partialTick);
            bindButton.render(graphics, mouseX, mouseY, partialTick);

            int maxNameWidth = bindX - left - 8;
            Component shownName = name;
            if (minecraft.font.width(name) > maxNameWidth) {
                shownName = ClientCompatibility.literal(minecraft.font.plainSubstrByWidth(name.getString(), maxNameWidth - 6) + "...");
            }
            minecraft.font.drawShadow(graphics, shownName, left, top + height / 2 - 9 / 2, 0xFFFFFF);
            if (hasConflict) {
                int markerX = bindX - 6;
                GuiComponent.fill(graphics,markerX, top - 1, markerX + 3, top + height, 0xFFFF0000);
            }
        }

        @Override
        public List<? extends GuiEventListener> children() {
            return ImmutableList.of(bindButton, clearButton, resetButton);
        }


        @Override
        void refresh() {
            Binding bound = BindingManager.get(action);
            Component label = bound == null
                    ? ClientCompatibility.translatable("simple_controller_support.button.none")
                    : bound.displayName();

            List<BindingAction> conflicts = BindingManager.conflictsWith(action);
            hasConflict = !conflicts.isEmpty();
            if (hasConflict) {
                MutableComponent names = ClientCompatibility.empty();
                for (int i = 0; i < conflicts.size(); i++) {
                    if (i > 0) {
                        names.append(", ");
                    }
                    names.append(conflicts.get(i).displayName());
                }
                label = ClientCompatibility.literal("[ ").append(label.copy().withStyle(ChatFormatting.WHITE))
                        .append(" ]").withStyle(ChatFormatting.RED);
            } else {
            }

            if (screen.selectedAction() == action) {
                ControllerButton comboFirst = screen.pendingComboFirst();
                Component prompt = comboFirst == null
                        ? ClientCompatibility.translatable("simple_controller_support.controls.press_button")
                        : ClientCompatibility.translatable("simple_controller_support.controls.press_second", comboFirst.arrow());
                label = ClientCompatibility.literal("> ")
                        .append(prompt.copy().withStyle(ChatFormatting.WHITE, ChatFormatting.UNDERLINE))
                        .append(" <").withStyle(ChatFormatting.YELLOW);
            }
            bindButton.setMessage(label);
            clearButton.active = bound != null;
            resetButton.active = !BindingManager.isDefault(action);
        }
    }
}
