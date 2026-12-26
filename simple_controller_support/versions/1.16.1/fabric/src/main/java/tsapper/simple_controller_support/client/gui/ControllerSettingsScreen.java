package tsapper.simple_controller_support.client.gui;

import com.mojang.blaze3d.vertex.PoseStack;
import net.minecraft.client.Minecraft;
import net.minecraft.client.gui.components.AbstractWidget;
import net.minecraft.client.gui.components.Button;
import net.minecraft.client.gui.screens.Screen;
import net.minecraft.client.gui.screens.OptionsSubScreen;
import net.minecraft.network.chat.Component;
import tsapper.simple_controller_support.client.compat.ClientCompatibility;
import tsapper.simple_controller_support.client.config.ControllerConfig;
import tsapper.simple_controller_support.client.controller.Controller;
import tsapper.simple_controller_support.client.input.ControllerInputHandler;

import java.util.ArrayList;
import java.util.List;

public class ControllerSettingsScreen extends OptionsSubScreen {
    private static final Component TITLE = text("title");

    public ControllerSettingsScreen(Screen parent) {
        super(parent, Minecraft.getInstance().options, TITLE);
    }

    @Override
    protected void init() {
        ControllerConfig c = ControllerConfig.get();
        List<AbstractWidget> widgets = new ArrayList<>();
        widgets.add(new SettingSlider(text("look_speed"), 60, 720, 10, () -> c.lookSpeed,
                v -> c.lookSpeed = (float)v, v -> text("degrees_per_second", (int)v)));
        widgets.add(new SettingSlider(text("look_curve"), 1, 3, 0.1, () -> c.lookCurve,
                v -> c.lookCurve = (float)v, v -> ClientCompatibility.literal(String.format("%.1f", v))));
        widgets.add(new Button(0, 0, 150, 20, toggleText("invert_look_y", c.invertLookY), b -> {
            c.invertLookY = !c.invertLookY;
            b.setMessage(toggleText("invert_look_y", c.invertLookY));
        }));
        widgets.add(new SettingSlider(text("cursor_speed"), 100, 1000, 25, () -> c.cursorSpeed,
                v -> c.cursorSpeed = (float)v, v -> ClientCompatibility.literal(String.valueOf((int)v))));
        widgets.add(new SettingSlider(text("stick_deadzone"), 0.05, 0.5, 0.01, () -> c.stickDeadzone,
                v -> c.stickDeadzone = (float)v, SettingSlider::percent));
        widgets.add(new SettingSlider(text("trigger_threshold"), 0.05, 0.95, 0.05, () -> c.triggerThreshold,
                v -> c.triggerThreshold = (float)v, SettingSlider::percent));
        widgets.add(new Button(0, 0, 150, 20, toggleText("keyboard_auto_open", c.keyboardAutoOpen), b -> {
            c.keyboardAutoOpen = !c.keyboardAutoOpen;
            b.setMessage(toggleText("keyboard_auto_open", c.keyboardAutoOpen));
        }));
        widgets.add(new SettingSlider(text("combo_timeout"), 0.5, 5, 0.25, () -> c.comboTimeout,
                v -> c.comboTimeout = (float)v, v -> text("seconds", String.format("%.2f", v))));
        if (ControllerConfig.customFile()) {
            var options = Minecraft.getInstance().options;
            widgets.add(net.minecraft.client.Option.AUTO_JUMP.createButton(options, 0, 0, 150));
            widgets.add(net.minecraft.client.Option.TOGGLE_CROUCH.createButton(options, 0, 0, 150));
            widgets.add(net.minecraft.client.Option.TOGGLE_SPRINT.createButton(options, 0, 0, 150));
        } else {
            widgets.add(new Button(0, 0, 150, 20, controllerName(c.preferredController), b -> {
                List<Integer> choices = new ArrayList<>();
                choices.add(-1);
                for (Controller controller : ControllerInputHandler.manager().controllers()) choices.add(controller.joystickId());
                c.preferredController = choices.get((choices.indexOf(c.preferredController) + 1) % choices.size());
                b.setMessage(controllerName(c.preferredController));
            }));
        }
        widgets.add(new Button(0, 0, 150, 20, text("reset"), b -> {
            c.resetSettings();
            minecraft.setScreen(new ControllerSettingsScreen(lastScreen));
        }));
        for (int i = 0; i < widgets.size(); ++i) {
            AbstractWidget widget = widgets.get(i);
            widget.x = width / 2 - 154 + (i % 2) * 158;
            widget.y = 32 + (i / 2) * 24;
            addButton(widget);
        }
        addButton(new Button(width / 2 - 100, height - 26, 200, 20,
                ClientCompatibility.translatable("gui.done"), b -> onClose()));
    }

    @Override
    public void render(PoseStack pose, int x, int y, float delta) {
        renderBackground(pose);
        drawCenteredString(pose, font, TITLE, width / 2, 12, 0xFFFFFF);
        super.render(pose, x, y, delta);
    }

    private static Component text(String key, Object... args) {
        return ClientCompatibility.translatable("simple_controller_support.settings." + key, args);
    }

    private static Component toggleText(String key, boolean enabled) {
        return ClientCompatibility.translatable("options.generic_value", text(key),
                ClientCompatibility.translatable(enabled ? "options.on" : "options.off"));
    }

    private static Component controllerName(int id) {
        if (id < 0) return text("controller.auto");
        for (Controller controller : ControllerInputHandler.manager().controllers()) {
            if (controller.joystickId() == id) return ClientCompatibility.literal(controller.name());
        }
        return text("controller.disconnected", id + 1);
    }

    @Override public void removed() {
        super.removed();
        ControllerConfig.save();
    }
}
