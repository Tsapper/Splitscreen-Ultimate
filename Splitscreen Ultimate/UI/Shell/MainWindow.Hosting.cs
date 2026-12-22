using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Splitscreen_Ultimate.Native;
using Splitscreen_Ultimate.Sessions;

namespace Splitscreen_Ultimate.UI.Shell;

public partial class MainWindow
{
    private void Hide(PlayerInstance instance)
    {
        SetInputActive(instance, false);
        if (WindowEmbedder.BelongsToProcess(instance.Hwnd, instance.Process?.Id)) WindowEmbedder.Hide(instance.Hwnd);
    }
    private void SetInputActive(PlayerInstance instance, bool active)
    {
        active = active && !inputSuspended && instance.GateAcknowledged == inputEpoch;
        if (instance.Slot == 1 || instance.InputActive == active) return;
        instance.InputActive = active;
        var message = AttemptMessage("activate", instance); message["enabled"] = active; instance.Peer?.Send(message);
    }

    private void DetachWindow(int slot, IntPtr parent)
    {
        if (stopping || !instances.TryGetValue(slot, out var instance) ||
            !WindowEmbedder.BelongsToProcess(instance.Hwnd, instance.Process?.Id)) return;
        SetInputActive(instance, false);
        try { WindowEmbedder.Detach(instance.Hwnd, parent); }
        catch (System.ComponentModel.Win32Exception e) {
            Record($"Player {slot} window detachment error: {e.Message}");
        }
    }
    private void LayoutWindows()
    {
        if (stopping || Surface.Bounds.Width <= 0 || Surface.Bounds.Height <= 0) return;
        var visible = instances.Values.Where(WantsTile).ToArray();
        if (visible.Length == 0) return;
        var tiles = SessionRules.Layout(visible.Length);
        double scale = RenderScaling;
        int surfaceWidth = (int)Math.Round(Surface.Bounds.Width * scale);
        int surfaceHeight = (int)Math.Round(Surface.Bounds.Height * scale);
        Point origin = Surface.TranslatePoint(default, this) ?? default;
        // Avalonia's Win32 native host truncates both the scaled position and size. Snap the
        // absolute origin and add a fraction of a pixel so floating-point noise can't lose one.
        const double pixelBias = 0.001;
        double offsetX = (Math.Round(origin.X * scale) + pixelBias) / scale - origin.X;
        double offsetY = (Math.Round(origin.Y * scale) + pixelBias) / scale - origin.Y;
        for (int slot = 1; slot <= 4; slot++) {
            var host = Hosts[slot - 1];
            int index = Array.FindIndex(visible, i => i.Slot == slot);
            if (index < 0) { Canvas.SetLeft(host, -10000); continue; }
            PixelTile tile = tiles[index].InPixels(surfaceWidth, surfaceHeight);
            double width = (tile.Width + pixelBias) / scale;
            double height = (tile.Height + pixelBias) / scale;
            if (host.Width != width) host.Width = width;
            if (host.Height != height) host.Height = height;
            Canvas.SetLeft(host, offsetX + tile.Left / scale);
            Canvas.SetTop(host, offsetY + tile.Top / scale);
        }
        QueueNativeLayout();
    }

    private bool WantsTile(PlayerInstance instance) => instance.Slot == 1 || worldPort > 0 && instance.Join.WantsTile;

    private void QueueNativeLayout()
    {
        if (stopping || nativeLayoutQueued) return;
        nativeLayoutQueued = true;
        Dispatcher.UIThread.Post(() => {
            nativeLayoutQueued = false;
            if (!stopping) ApplyNativeLayout();
        }, DispatcherPriority.Loaded);
    }

    private void ApplyNativeLayout()
    {
        bool statusChanged = false;
        foreach (var instance in instances.Values) {
            var host = Hosts[instance.Slot - 1];
            if (!WindowEmbedder.BelongsToProcess(instance.Hwnd, instance.Process?.Id)) continue;
            if (host.ContainerHwnd == IntPtr.Zero) { Hide(instance); continue; }
            bool show = WantsTile(instance);
            try {
                WindowEmbedder.Apply(instance.Hwnd, host.ContainerHwnd, show,
                    instance.Slot == 1 && show && !inputSuspended && instance.GateAcknowledged == inputEpoch);
                SetInputActive(instance, show && instance.WorldReady);
                if (instance.WindowError != null) {
                    instance.WindowError = null;
                    statusChanged = true;
                }
            } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) {
                Hide(instance);
                if (instance.WindowError != e.Message) {
                    instance.WindowError = e.Message;
                    Record($"Player {instance.Slot} window error: {e.Message}");
                    statusChanged = true;
                }
            }
        }
        FocusMainGame();
        if (statusChanged) BroadcastStatus();
    }
}
