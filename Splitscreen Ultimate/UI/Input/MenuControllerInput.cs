using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using SDL3;
using Splitscreen_Ultimate.UI.Menus;

namespace Splitscreen_Ultimate.UI.Input;

internal sealed class MenuControllerInput : IDisposable
{
    private readonly Window owner;
    private readonly Func<MenuView?> current;
    private readonly Dictionary<uint, (IntPtr Handle, MenuPadState State)> pads = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    public MenuControllerInput(Window owner, Func<MenuView?> current)
    {
        this.owner = owner; this.current = current;
        SDL.SetHint("SDL_JOYSTICK_ALLOW_BACKGROUND_EVENTS", "1");
        if (!SDL.InitSubSystem(SDL.InitFlags.Gamepad)) throw new InvalidOperationException("Gamepad input: " + SDL.GetError());
        timer.Tick += (_, _) => Poll(); timer.Start();
    }
    public void Reset()
    {
        foreach (var id in pads.Keys.ToArray()) pads[id] = (pads[id].Handle, new MenuPadState());
    }
    private void Poll()
    {
        SDL.PumpEvents();
        while (SDL.PollEvent(out _)) { }
        var ids = SDL.GetGamepads(out _) ?? Array.Empty<uint>();
        foreach (uint id in pads.Keys.Except(ids).ToArray()) { SDL.CloseGamepad(pads[id].Handle); pads.Remove(id); }
        foreach (uint id in ids) if (!pads.ContainsKey(id)) {
            IntPtr handle = SDL.OpenGamepad(id);
            if (handle != IntPtr.Zero) pads.Add(id, (handle, new MenuPadState()));
        }
        var picker = current();
        if (picker == null || !picker.IsEnabled || !IsForeground(owner)) { Reset(); return; }
        MenuAction action = MenuAction.None;
        foreach (var pad in pads.Values) {
            bool Button(SDL.GamepadButton button) => SDL.GetGamepadButton(pad.Handle, button);
            float x = SDL.GetGamepadAxis(pad.Handle, SDL.GamepadAxis.LeftX) / 32768f;
            float y = SDL.GetGamepadAxis(pad.Handle, SDL.GamepadAxis.LeftY) / 32768f;
            if (Button(SDL.GamepadButton.DPadLeft)) x = -1; else if (Button(SDL.GamepadButton.DPadRight)) x = 1;
            if (Button(SDL.GamepadButton.DPadUp)) y = -1; else if (Button(SDL.GamepadButton.DPadDown)) y = 1;
            var next = pad.State.Update(x, y, Button(SDL.GamepadButton.South), Button(SDL.GamepadButton.East), Environment.TickCount64);
            if (action == MenuAction.None) action = next;
        }
        Dispatch(picker, action);
    }
    internal static void Dispatch(MenuView picker, MenuAction action)
    {
        if (!picker.IsEnabled) return;
        var focus = TopLevel.GetTopLevel(picker)?.FocusManager;
        if (action == MenuAction.Back) { picker.Back(); return; }
        if (action == MenuAction.Confirm) {
            if (focus?.GetFocusedElement() is Button button && button.IsEffectivelyEnabled && button.GetVisualAncestors().Contains(picker))
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return;
        }
        var direction = action switch {
            MenuAction.Up => NavigationDirection.Up, MenuAction.Down => NavigationDirection.Down,
            MenuAction.Left => NavigationDirection.Left, MenuAction.Right => NavigationDirection.Right,
            _ => (NavigationDirection?)null
        };
        if (direction != null && !picker.TryNavigate(direction.Value))
            focus?.TryMoveFocus(direction.Value, new FindNextElementOptions { SearchRoot = picker });
    }
    internal static bool IsForeground(Window owner)
    {
        IntPtr root = owner.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        IntPtr foreground = GetForegroundWindow();
        return root != IntPtr.Zero && (foreground == root || GetWindow(foreground, 4) == root);
    }
    public void Dispose()
    {
        timer.Stop(); foreach (var pad in pads.Values) SDL.CloseGamepad(pad.Handle); pads.Clear();
        SDL.QuitSubSystem(SDL.InitFlags.Gamepad);
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
}
