using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Splitscreen_Ultimate.UI.Overlays;

// Interactive content used only by the generic native-overlay regression fixture.
internal sealed partial class OverlayTestContent : UserControl
{
    public TextBlock Status => this.FindControl<TextBlock>("StatusText")!;
    public Button Retry => this.FindControl<Button>("RetryButton")!;
    public Button Fullscreen => this.FindControl<Button>("FullscreenButton")!;
    public OverlayTestContent() => Avalonia.Markup.Xaml.AvaloniaXamlLoader.Load(this);
}