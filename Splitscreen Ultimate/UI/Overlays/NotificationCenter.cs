using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using System;
using System.Collections.Generic;

namespace Splitscreen_Ultimate.UI.Overlays;

/// <summary>Bounded, transient messages that never take game focus.</summary>
internal sealed class NotificationCenter : IDisposable
{
    private readonly Queue<(string Text, Action? Action)> pending = new();
    private readonly Button retry = new() { Content = "Retry guests", Focusable = false, Margin = new Thickness(16, 0, 16, 12), IsVisible = false };
    private Action? currentAction;
    private readonly TextBlock text = new() { Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) };
    private readonly LauncherOverlayHost host;
    private readonly LauncherOverlayHost.Overlay overlay;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(4) };
    private bool suppressed, showing;

    public NotificationCenter(LauncherOverlayHost host)
    {
        this.host = host;
        var panel = new StackPanel(); panel.Children.Add(text); panel.Children.Add(retry);
        retry.Click += (_, _) => currentAction?.Invoke();
        var content = new Border { Background = new SolidColorBrush(Color.Parse("#252B37")), Child = panel };
        overlay = host.Create("Notifications", content, size => {
            double width = Math.Min(360, Math.Max(0, size.Width - 32));
            content.Measure(new Size(width, double.PositiveInfinity));
            double height = Math.Min(size.Height, content.DesiredSize.Height);
            return new Rect(Math.Max(0, size.Width - width - 16), Math.Max(0, size.Height - height - 16), width, height);
        });
        overlay.Hide();
        timer.Tick += (_, _) => { timer.Stop(); showing = false; overlay.Hide(); DisplayNext(); };
    }
    public void SetSuppressed(bool value)
    {
        suppressed = value;
        if (value) { timer.Stop(); overlay.Hide(); }
        else if (showing) { overlay.Show(); timer.Start(); }
        else DisplayNext();
    }
    public void Show(string message, Action? retryAction = null)
    {
        if (pending.Count >= 8) pending.Dequeue();
        pending.Enqueue((message, retryAction)); DisplayNext();
    }
    private void DisplayNext()
    {
        if (suppressed || showing || !pending.TryDequeue(out var message)) return;
        text.Text = message.Text; currentAction = message.Action; retry.IsVisible = currentAction != null;
        showing = true; overlay.Show(); host.Refresh(); timer.Start();
    }
    public void Dispose() { timer.Stop(); pending.Clear(); overlay.Dispose(); }
}
