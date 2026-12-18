using Avalonia.Controls;
using System;

namespace Splitscreen_Ultimate.UI.Menus;

internal sealed class LoadingMenu : MenuView
{
    private readonly Action cancel;
    public LoadingMenu(string name, Action cancel)
    {
        this.cancel = cancel;
        var panel = new StackPanel { Spacing = 16 };
        panel.Children.Add(new TextBlock { Text = "Starting " + name + "…", FontSize = 28 });
        panel.Children.Add(new TextBlock { Text = "Preparing Minecraft and waiting for its window.", TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        panel.Children.Add(Button("Exit launcher", cancel));
        SetPanel(panel);
    }
    public override void Back() => cancel();
}
