package tsapper.simple_controller_support.client.gui;

import tsapper.simple_controller_support.client.compat.ClientCompatibility;

import net.minecraft.ChatFormatting;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.components.StringWidget;
import net.minecraft.client.gui.layouts.LinearLayout;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.options.OptionsSubScreen;
import net.minecraft.network.chat.CommonComponents;
import net.minecraft.network.chat.Component;
import org.jetbrains.annotations.Nullable;
import org.lwjgl.glfw.GLFW;
import tsapper.simple_controller_support.client.binding.ActionRegistry;
import tsapper.simple_controller_support.client.binding.BindingAction;
import tsapper.simple_controller_support.client.binding.BindingManager;
import tsapper.simple_controller_support.client.config.ControllerConfig;
import tsapper.simple_controller_support.client.controller.Controller;
import tsapper.simple_controller_support.client.controller.ControllerButton;
import tsapper.simple_controller_support.client.input.ControllerInputHandler;

/** Opened by Options -> Controls. Lists every bindable action and lets the player assign controller buttons. */
public class ControllerControlsScreen extends OptionsSubScreen implements ControllerCaptureScreen {
    private static final Component TITLE = ClientCompatibility.translatable("simple_controller_support.controls.title");
    private static final int HEADER_HEIGHT = 48;
    private static final int FOOTER_HEIGHT = 56;

    private ControllerBindingList bindingList;
    private final BindingCapture capture = new BindingCapture(() -> bindingList.refreshEntries());
    private StringWidget statusWidget;
    private Button resetAllButton;

    public ControllerControlsScreen(Screen lastScreen) {
        super(lastScreen, Minecraft.getInstance().options, TITLE);
        layout.setHeaderHeight(HEADER_HEIGHT);
        layout.setFooterHeight(FOOTER_HEIGHT);
    }

    @Override
    protected void addTitle() {
        LinearLayout header = layout.addToHeader(LinearLayout.vertical().spacing(4));
        header.defaultCellSetting().alignHorizontallyCenter();
        header.addChild(new StringWidget(TITLE, font));
        statusWidget = header.addChild(new StringWidget(300, 9, statusText(), font));
    }

    @Override
    protected void addContents() {
        bindingList = layout.addToContents(new ControllerBindingList(this, minecraft));
    }

    @Override
    protected void addOptions() {
    }

    @Override
    protected void addFooter() {
        LinearLayout footer = layout.addToFooter(LinearLayout.vertical().spacing(4));
        LinearLayout topRow = footer.addChild(LinearLayout.horizontal().spacing(8));
        topRow.addChild(Button.builder(ClientCompatibility.translatable("simple_controller_support.controls.settings"),
                button -> minecraft.setScreen(new ControllerSettingsScreen(this))).build());
        if (!ControllerConfig.controllerOnly()) {
            topRow.addChild(Button.builder(ClientCompatibility.translatable("simple_controller_support.controls.keyboard"),
                    button -> ControlsScreenRedirect.openVanilla(this)).build());
        }

        LinearLayout bottomRow = footer.addChild(LinearLayout.horizontal().spacing(8));
        resetAllButton = bottomRow.addChild(Button.builder(ClientCompatibility.translatable("controls.resetAll"), button -> {
            BindingManager.resetAll();
            bindingList.refreshEntries();
        }).build());
        bottomRow.addChild(Button.builder(CommonComponents.GUI_DONE, button -> onClose()).build());
    }

    @Override
    protected void repositionElements() {
        layout.arrangeElements();
        bindingList.updateSize(width, layout);
    }

    @Override
    public void tick() {
        super.tick();
        statusWidget.setMessage(statusText());
        resetAllButton.active = ActionRegistry.all().stream().anyMatch(action -> !BindingManager.isDefault(action));
        capture.tick();
    }

    private static Component statusText() {
        Controller controller = ControllerInputHandler.primary().controller();
        return controller == null
                ? ClientCompatibility.translatable("simple_controller_support.controls.no_controller").withStyle(ChatFormatting.GRAY)
                : ClientCompatibility.translatable("simple_controller_support.controls.controller", controller.name()).withStyle(ChatFormatting.GREEN);
    }

    void select(BindingAction action) { capture.select(action); }
    @Nullable BindingAction selectedAction() { return capture.selectedAction(); }
    @Nullable ControllerButton pendingComboFirst() { return capture.pendingFirst(); }

    @Override public boolean isCapturingControllerInput() { return capture.isCapturingControllerInput(); }
    @Override public void onControllerButton(ControllerButton button) { capture.onControllerButton(button); }

    @Override
    public boolean keyPressed(int keyCode, int scanCode, int modifiers) {
        if (capture.isCapturingControllerInput()) {
            if (keyCode == GLFW.GLFW_KEY_ESCAPE) {
                capture.cancel();
            }
            return true;
        }
        return super.keyPressed(keyCode, scanCode, modifiers);
    }

    @Override
    public boolean mouseClicked(double mouseX, double mouseY, int button) {
        if (capture.isCapturingControllerInput()) {
            capture.cancel();
            return true;
        }
        return super.mouseClicked(mouseX, mouseY, button);
    }
}
