using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Splitscreen_Ultimate.UI.Overlays;

/// <summary>
/// Hosts launcher UI above native game HWNDs. Bounds/placement use the surface's DIPs;
/// default overlays preserve game focus; modal overlays intentionally take keyboard focus.
/// The caller gates session input before showing modal content over the full surface.
/// Call Refresh after changing content that affects a placement's measured size.
/// All operations run on the Avalonia UI thread.
/// </summary>
internal sealed class LauncherOverlayHost : IDisposable
{
    private readonly Window owner;
    private readonly Control surface;
    private readonly List<Overlay> overlays = new();
    private bool queued, disposed;
    private (PixelPoint Origin, Size Size, double Scale)? lastGeometry;

    public LauncherOverlayHost(Window owner, Control surface)
    {
        this.owner = owner;
        this.surface = surface;
        owner.Opened += OwnerChanged;
        owner.PositionChanged += OwnerPositionChanged;
        owner.ScalingChanged += OwnerChanged;
        owner.PropertyChanged += OwnerPropertyChanged;
        owner.Closed += OwnerClosed;
        surface.LayoutUpdated += SurfaceLayoutUpdated;
    }

    public Overlay Create(string name, Control content, Func<Size, Rect> placement, bool modal = false)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        var overlay = new Overlay(this, name, content, placement, modal);
        overlays.Add(overlay);
        Refresh();
        return overlay;
    }

    public void Refresh()
    {
        if (disposed || queued) return;
        queued = true;
        Dispatcher.UIThread.Post(() => {
            queued = false;
            if (disposed) return;
            bool visible = owner.IsVisible && owner.WindowState != WindowState.Minimized &&
                surface.IsEffectivelyVisible && surface.Bounds.Width > 0 && surface.Bounds.Height > 0;
            foreach (var overlay in overlays) overlay.Update(visible);
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Keep the currently focused embedded game focused across launcher window-state actions.</summary>
    public void PreserveGameFocus(Action action)
    {
        IntPtr root = owner.TryGetPlatformHandle()!.Handle;
        IntPtr focus = GetFocus();
        bool restore = focus != IntPtr.Zero && focus != root && GetAncestor(focus, 2) == root && GetForegroundWindow() == root;
        try { action(); }
        finally {
            if (restore && GetForegroundWindow() == root && GetAncestor(focus, 2) == root &&
                IsWindowVisible(focus) && IsWindowEnabled(focus) && GetFocus() != focus) SetFocus(focus);
        }
    }

    private void OwnerChanged(object? sender, EventArgs e) => Refresh();
    private void OwnerPositionChanged(object? sender, PixelPointEventArgs e) => Refresh();
    private void OwnerPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.WindowStateProperty || e.Property == Visual.IsVisibleProperty) Refresh();
    }

    private void SurfaceLayoutUpdated(object? sender, EventArgs e)
    {
        if (!owner.IsVisible) return;
        var geometry = (surface.PointToScreen(default), surface.Bounds.Size, owner.RenderScaling);
        if (lastGeometry == geometry) return;
        lastGeometry = geometry;
        Refresh();
    }

    private void OwnerClosed(object? sender, EventArgs e) => Dispose();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        owner.Opened -= OwnerChanged;
        owner.PositionChanged -= OwnerPositionChanged;
        owner.ScalingChanged -= OwnerChanged;
        owner.PropertyChanged -= OwnerPropertyChanged;
        owner.Closed -= OwnerClosed;
        surface.LayoutUpdated -= SurfaceLayoutUpdated;
        foreach (var overlay in overlays.ToArray()) overlay.Dispose();
    }

    internal sealed class Overlay : IDisposable
    {
        private readonly LauncherOverlayHost host;
        private readonly Popup popup;
        private readonly Control content;
        private readonly string title;
        private WindowBase? window;
        private readonly bool modal;
        private Func<Size, Rect> placement;
        private bool visible = true, disposed;

        internal Overlay(LauncherOverlayHost host, string name, Control content, Func<Size, Rect> placement, bool modal)
        {
            this.host = host;
            this.placement = placement;
            this.content = content;
            this.modal = modal;
            title = "Splitscreen overlay: " + name;
            // Avalonia's regular Window implementation calls SetFocus on mouse-down,
            // even with WS_EX_NOACTIVATE. Its native popup backend explicitly avoids it.
            popup = new Popup {
                Child = content, PlacementTarget = host.surface,
                Placement = PlacementMode.AnchorAndGravity,
                PlacementAnchor = PopupAnchor.TopLeft,
                PlacementGravity = PopupGravity.BottomRight,
                PlacementConstraintAdjustment = PopupPositionerConstraintAdjustment.None,
                ShouldUseOverlayLayer = false, TakesFocusFromNativeControl = false,
                IsLightDismissEnabled = false, Topmost = false, WindowManagerAddShadowHint = false
            };
            // Inherit the launcher's styles/resources without taking any layout space.
            ((ISetLogicalParent)popup).SetParent(host.surface);
        }

        public void Show() { visible = true; host.Refresh(); }
        public void Hide() { visible = false; if (!disposed) window?.Hide(); }
        public void SetPlacement(Func<Size, Rect> value) { placement = value; host.Refresh(); }

        internal void Update(bool ownerVisible)
        {
            if (disposed) return;
            if (!visible || !ownerVisible) { window?.Hide(); return; }
            if (window == null) {
                if (modal) {
                    popup.Child = null;
                    var dialog = new Window {
                        Title = title, Content = content, WindowDecorations = WindowDecorations.None,
                        CanResize = false, ShowInTaskbar = false, Topmost = false, Background = Brushes.Black,
                        Width = host.surface.Bounds.Width, Height = host.surface.Bounds.Height,
                        Position = host.surface.PointToScreen(default)
                    };
                    // Owned regular windows intentionally take keyboard focus for modal UI.
                    // They are confined to the launcher; never globally topmost.
                    dialog.Closing += (_, e) => { if (!disposed) e.Cancel = true; };
                    dialog.Show(host.owner);
                    window = dialog;
                } else {
                    // Attach content before measuring templates and finish placement before rendering.
                    popup.Width = host.surface.Bounds.Width;
                    popup.Height = 1;
                    popup.Open();
                    window = TopLevel.GetTopLevel(content) as PopupRoot ??
                        throw new NotSupportedException("Launcher overlays require native popup windows.");
                    window.Background = Brushes.Black;
                    window.Focusable = false;
                    ConfigureWindow(window.TryGetPlatformHandle()!.Handle, title);
                }
                window.ScalingChanged += ScalingChanged;
            }
            // Constrain owned top-level windows to the game surface: they aren't child-clipped.
            Rect rect = placement(host.surface.Bounds.Size).Intersect(new Rect(host.surface.Bounds.Size));
            if (rect.Width <= 0 || rect.Height <= 0) { window?.Hide(); return; }
            var topLeft = host.surface.PointToScreen(rect.TopLeft);
            var bottomRight = host.surface.PointToScreen(rect.BottomRight);
            int width = bottomRight.X - topLeft.X, height = bottomRight.Y - topLeft.Y;
            if (width <= 0 || height <= 0) { window?.Hide(); return; }
            popup.PlacementRect = new Rect(rect.Position, default(Size));
            popup.Width = width / window.RenderScaling;
            popup.Height = height / window.RenderScaling;
            if (modal) { window.Width = popup.Width; window.Height = popup.Height; }
            // Apply physical bounds before showing to avoid an initial flash at default bounds.
            Place(window.TryGetPlatformHandle()!.Handle, topLeft, width, height);
            if (!window.IsVisible) window.Show();
        }

        private void ScalingChanged(object? sender, EventArgs e) => host.Refresh();

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (window != null) window.ScalingChanged -= ScalingChanged;
            if (window is Window dialog) { dialog.Close(); dialog.Content = null; }
            popup.Close();
            popup.Child = null;
            ((ISetLogicalParent)popup).SetParent(null);
            host.overlays.Remove(this);
        }
    }

    private static void ConfigureWindow(IntPtr hwnd, string title)
    {
        int exStyle = GetWindowLong(hwnd, -20);
        // NOACTIVATE and TOOLWINDOW, without APPWINDOW. PopupImpl already supplies
        // native ownership, MA_NOACTIVATE, borderless styles and non-activating Show.
        Marshal.SetLastPInvokeError(0);
        if (SetWindowLong(hwnd, -20, (exStyle | 0x08000080) & ~0x00040000) == 0 && Marshal.GetLastPInvokeError() != 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Overlay styles failed");
        if (!SetWindowText(hwnd, title)) throw new Win32Exception(Marshal.GetLastPInvokeError(), "Overlay title failed");
    }

    private static void Place(IntPtr hwnd, PixelPoint origin, int width, int height)
    {
        if (!SetWindowPos(hwnd, IntPtr.Zero, origin.X, origin.Y, width, height, 0x0014)) // NOACTIVATE | NOZORDER
            throw new Win32Exception(Marshal.GetLastPInvokeError(), "Overlay positioning failed");
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetWindowText(IntPtr hwnd, string title);
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
}
