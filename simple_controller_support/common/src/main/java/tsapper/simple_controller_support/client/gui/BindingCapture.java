package tsapper.simple_controller_support.client.gui;

import net.minecraft.Util;
import org.jetbrains.annotations.Nullable;
import tsapper.simple_controller_support.client.binding.Binding;
import tsapper.simple_controller_support.client.binding.BindingAction;
import tsapper.simple_controller_support.client.binding.BindingManager;
import tsapper.simple_controller_support.client.config.ControllerConfig;
import tsapper.simple_controller_support.client.controller.ControllerButton;

/** Capture state shared by every version of the controls screen. */
final class BindingCapture implements ControllerCaptureScreen {
    private static final long CAPTURE_TIMEOUT_MS = 5000;
    private final Runnable changed;
    private BindingAction action;
    private ControllerButton pendingFirst;
    private long selectionTime;

    BindingCapture(Runnable changed) { this.changed = changed; }

    void select(BindingAction selected) {
        action = selected;
        selectionTime = Util.getMillis();
        pendingFirst = null;
        changed.run();
    }

    @Nullable BindingAction selectedAction() { return action; }
    @Nullable ControllerButton pendingFirst() { return pendingFirst; }

    void tick() {
        if (action == null) return;
        long elapsed = Util.getMillis() - selectionTime;
        if (pendingFirst != null && elapsed > ControllerConfig.get().comboTimeout * 1000)
            bind(Binding.of(pendingFirst));
        else if (elapsed > CAPTURE_TIMEOUT_MS) cancel();
    }

    void cancel() {
        action = null;
        pendingFirst = null;
        changed.run();
    }

    private void bind(Binding binding) {
        if (action != null) BindingManager.set(action, binding);
        cancel();
    }

    @Override public boolean isCapturingControllerInput() { return action != null; }

    @Override public void onControllerButton(ControllerButton button) {
        if (action == null) return;
        if (!button.isDpad()) bind(Binding.of(button));
        else if (pendingFirst != null) bind(new Binding.Combo(pendingFirst, button));
        else if (action.context() == BindingAction.ActionContext.GAMEPLAY) {
            pendingFirst = button;
            selectionTime = Util.getMillis();
            changed.run();
        } else bind(Binding.of(button));
    }
}
