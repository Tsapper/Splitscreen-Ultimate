package tsapper.simple_controller_support.client.gui;

import tsapper.simple_controller_support.client.compat.ClientCompatibility;

import net.minecraft.ChatFormatting;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.components.Button;
import com.mojang.blaze3d.vertex.PoseStack;

import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.OptionsSubScreen;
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

    private Button resetAllButton;

    public ControllerControlsScreen(Screen lastScreen) {
        super(lastScreen, Minecraft.getInstance().options, TITLE);


    }

    @Override
    protected void init() {
        bindingList = addWidget(new ControllerBindingList(this, minecraft));
        int center = width / 2;
        addButton(new Button(ControllerConfig.controllerOnly() ? center - 75 : center - 154, height - 50, 150, 20,
                ClientCompatibility.translatable("simple_controller_support.controls.settings"),
                button -> minecraft.setScreen(new ControllerSettingsScreen(this))));
        if (!ControllerConfig.controllerOnly()) {
            addButton(new Button(center + 4, height - 50, 150, 20,
                    ClientCompatibility.translatable("simple_controller_support.controls.keyboard"),
                    button -> ControlsScreenRedirect.openVanilla(this)));
        }
        resetAllButton = addButton(new Button(center - 154, height - 26, 150, 20,
                ClientCompatibility.translatable("controls.resetAll"), button -> {
            BindingManager.resetAll();
            bindingList.refreshEntries();
        }));
        addButton(new Button(center + 4, height - 26, 150, 20,
                ClientCompatibility.translatable("gui.done"), button -> onClose()));
    }

    @Override
    public void render(PoseStack pose, int mouseX, int mouseY, float delta) {
        renderBackground(pose);
        bindingList.render(pose, mouseX, mouseY, delta);
        drawCenteredString(pose, font, TITLE, width / 2, 12, 0xFFFFFF);
        drawCenteredString(pose, font, statusText(), width / 2, 26, 0xFFFFFF);
        super.render(pose, mouseX, mouseY, delta);
    }
    @Override
    public void tick() {
        super.tick();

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
