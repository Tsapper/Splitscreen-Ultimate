using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System;
using System.Linq;

namespace Splitscreen_Ultimate.UI.Menus;

/// <summary>A menu can be presented as a launcher page or above a running game.</summary>
internal abstract class MenuView : UserControl
{
    protected MenuView()
    {
        Background = new SolidColorBrush(Color.Parse("#151922"));
        XYFocus.SetNavigationModes(this, XYFocusNavigationModes.Enabled);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        AddHandler(KeyDownEvent, (_, e) => {
            if (e.Key == Key.Escape) { Back(); e.Handled = true; }
            else {
                var direction = e.Key switch {
                    Key.Left => NavigationDirection.Left, Key.Right => NavigationDirection.Right,
                    Key.Up => NavigationDirection.Up, Key.Down => NavigationDirection.Down,
                    _ => (NavigationDirection?)null
                };
                if (direction != null && TryNavigate(direction.Value)) e.Handled = true;
            }
        }, RoutingStrategies.Tunnel);
        AddHandler(GotFocusEvent, (_, e) => { if (e.Source is Control control) control.BringIntoView(); });
    }

    public abstract void Back();

    internal virtual bool TryNavigate(NavigationDirection direction) => false;

    public virtual void FocusInitial()
    {
        var first = this.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsEffectivelyEnabled && b.IsEffectivelyVisible);
        if (first != null) FocusLater(first);
    }

    protected void SetPanel(Control panel) => Content = new Border {
        MaxWidth = 880, Margin = new Thickness(24), Padding = new Thickness(24), CornerRadius = new CornerRadius(12),
        Background = new SolidColorBrush(Color.Parse("#252B37")), VerticalAlignment = VerticalAlignment.Center,
        Child = new ScrollViewer { Content = panel }
    };

    protected static Button Button(string label, Action action)
    {
        var button = new Button { Content = label, MinHeight = 40, Padding = new Thickness(14, 8), HorizontalAlignment = HorizontalAlignment.Stretch };
        button.ContentTemplate = new FuncDataTemplate<string>((value, _) => new TextBlock { Text = value });
        button.Click += (_, _) => action();
        button.GotFocus += (_, _) => { button.BorderBrush = Brushes.DeepSkyBlue; button.BorderThickness = new Thickness(3); };
        button.LostFocus += (_, _) => button.BorderThickness = new Thickness(1);
        return button;
    }

    protected static Button CardButton(string label, string title, string detail, bool selected, Action action)
    {
        var button = Button(label, action);
        button.Background = new SolidColorBrush(Color.Parse(selected ? "#354E63" : "#303847"));
        button.Foreground = Brushes.White;
        button.BorderBrush = selected ? Brushes.DeepSkyBlue : new SolidColorBrush(Color.Parse("#4B5565"));
        button.BorderThickness = new Thickness(1);
        button.CornerRadius = new CornerRadius(8);
        button.VerticalAlignment = VerticalAlignment.Stretch;
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.VerticalContentAlignment = VerticalAlignment.Center;
        button.ContentTemplate = new FuncDataTemplate<string>((_, _) => new StackPanel {
            Spacing = 8,
            Children = {
                new TextBlock { Text = title, FontSize = 19, FontWeight = FontWeight.SemiBold,
                    TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = detail, FontSize = 13, Foreground = new SolidColorBrush(Color.Parse("#C4CFDD")),
                    TextWrapping = TextWrapping.Wrap, MaxLines = 3, TextTrimming = TextTrimming.CharacterEllipsis }
            }
        });
        button.LostFocus += (_, _) => button.BorderBrush = selected ? Brushes.DeepSkyBlue : new SolidColorBrush(Color.Parse("#4B5565"));
        return button;
    }

    protected static void FocusLater(Control control) => Dispatcher.UIThread.Post(() => {
        if (control.IsEffectivelyVisible && control.IsEffectivelyEnabled) control.Focus(NavigationMethod.Directional);
    }, DispatcherPriority.Loaded);
}
