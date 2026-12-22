using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Splitscreen_Ultimate.Configurations;
using System;
using System.IO;
using System.Linq;

namespace Splitscreen_Ultimate.UI.Menus;

internal sealed class InstanceLibrary : MenuView
{
    private readonly ConfigurationStore store;
    private readonly StackPanel panel = new() { Spacing = 12 };
    private readonly TextBlock error = new() { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
    private MinecraftConfiguration? selected;
    private Button? initialFocus;
    private WrapPanel? instanceCards;
    private bool editing;
    public event Action<MinecraftConfiguration>? LaunchRequested;
    public event Action? ImportRequested;
    public event Action? BackRequested;

    public InstanceLibrary(ConfigurationStore store) { this.store = store; SetPanel(panel); }

    public void Begin(string profileName, MinecraftConfiguration? selection = null, string? issue = null)
    {
        ProfileName = profileName;
        selected = selection ?? selected ?? store.Configurations.FirstOrDefault();
        ShowLibrary(issue, focusSelection: true);
    }
    private string ProfileName { get; set; } = "";

    private void ShowLibrary(string? issue = null, bool focusSelection = false)
    {
        editing = false; panel.Children.Clear(); error.Text = issue ?? store.LoadError;
        panel.Children.Add(new TextBlock { Text = "Choose a Minecraft instance", FontSize = 28 });
        panel.Children.Add(new TextBlock { Text = $"Playing as {ProfileName} · A: select   B: back", TextWrapping = TextWrapping.Wrap });
        const double minimumCardWidth = 244, gap = 12;
        var cards = new WrapPanel { ItemWidth = minimumCardWidth, ItemHeight = 128, ItemSpacing = gap, LineSpacing = gap };
        instanceCards = cards;
        Button? selectedCard = null;
        foreach (var configuration in store.Configurations) {
            bool isSelected = selected?.Id == configuration.Id;
            string detail = $"{configuration.Target.GameVersion} · {configuration.Target.Loader}\n{configuration.MaximumRamMb} MB per player";
            if (configuration.Pack is { } origin) detail += $" · {origin.Source}";
            var card = CardButton(configuration.Name + (isSelected ? "  ✓" : ""), configuration.Name,
                detail, isSelected, () => {
                selected = configuration; ShowLibrary();
            });
            ToolTip.SetTip(card, configuration.Name);
            cards.Children.Add(card);
            if (isSelected) selectedCard = card;
        }
        var grid = new ScrollViewer {
            Content = cards, MaxHeight = 292, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false
        };
        grid.ScrollChanged += (_, e) => {
            if (e.ViewportDelta.X == 0 || grid.Viewport.Width <= 0) return;
            int columns = Math.Max(1, (int)((grid.Viewport.Width + gap) / (minimumCardWidth + gap)));
            cards.ItemWidth = Math.Max(1, Math.Floor((grid.Viewport.Width - (columns - 1) * gap) / columns));
        };
        panel.Children.Add(grid);
        panel.Children.Add(new TextBlock {
            Text = selected == null ? "" : $"{selected.Target.Display} · {selected.MaximumRamMb} MB per player",
            TextWrapping = TextWrapping.Wrap
        });
        if (selected?.Pack is { } pack)
            panel.Children.Add(new TextBlock { Text = $"{pack.Source} · {pack.Name} {pack.Release}".TrimEnd(), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(error);
        var launch = Button("Launch" + (selected == null ? "" : " " + selected.Name), () => { if (selected != null) LaunchRequested?.Invoke(selected); });
        launch.IsEnabled = selected != null && store.LoadError == null; panel.Children.Add(launch);
        var actions = new UniformGrid { Columns = 2, RowSpacing = 8, ColumnSpacing = 12 };
        var add = Button("Add instance", () => ShowEditor(null)); add.IsEnabled = store.LoadError == null; actions.Children.Add(add);
        var import = Button("Import modpack", () => ImportRequested?.Invoke());
        import.IsEnabled = ImportRequested != null && store.LoadError == null;
        actions.Children.Add(import);
        var configure = Button("Configure instance", () => ShowEditor(selected)); configure.IsEnabled = selected != null && store.LoadError == null; actions.Children.Add(configure);
        var back = Button("Back to profiles", Back); actions.Children.Add(back);
        panel.Children.Add(actions);
        initialFocus = focusSelection && selectedCard != null ? selectedCard : launch.IsEnabled ? launch : add.IsEnabled ? add : back;
        FocusInitial();
        if (selectedCard != null && !focusSelection)
            Dispatcher.UIThread.Post(() => selectedCard.BringIntoView(), DispatcherPriority.Loaded);
    }

    public override void FocusInitial()
    {
        if (initialFocus != null) FocusLater(initialFocus);
    }

    internal override bool TryNavigate(NavigationDirection direction)
    {
        if (editing || instanceCards == null || TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Button card ||
            !instanceCards.Children.Contains(card)) return false;
        var bounds = card.Bounds;
        var buttons = instanceCards.Children.OfType<Button>();
        Button? next = direction switch {
            NavigationDirection.Left => buttons.Where(b => b.Bounds.Y == bounds.Y && b.Bounds.X < bounds.X)
                .OrderByDescending(b => b.Bounds.X).FirstOrDefault(),
            NavigationDirection.Right => buttons.Where(b => b.Bounds.Y == bounds.Y && b.Bounds.X > bounds.X)
                .OrderBy(b => b.Bounds.X).FirstOrDefault(),
            NavigationDirection.Up => buttons.Where(b => b.Bounds.Y < bounds.Y)
                .OrderByDescending(b => b.Bounds.Y).ThenBy(b => Math.Abs(b.Bounds.X - bounds.X)).FirstOrDefault(),
            NavigationDirection.Down => buttons.Where(b => b.Bounds.Y > bounds.Y)
                .OrderBy(b => b.Bounds.Y).ThenBy(b => Math.Abs(b.Bounds.X - bounds.X)).FirstOrDefault(),
            _ => null
        };
        return next?.Focus(NavigationMethod.Directional) ?? false;
    }

    private void ShowEditor(MinecraftConfiguration? configuration)
    {
        editing = true; panel.Children.Clear(); error.Text = "";
        string proposed = "Minecraft instance"; int suffix = 2;
        while (store.Configurations.Any(c => string.Equals(c.Name, proposed, StringComparison.OrdinalIgnoreCase))) proposed = "Minecraft instance " + suffix++;
        var name = new TextBox { Text = configuration?.Name ?? proposed, MaxLength = 64 };
        int memory = configuration?.MaximumRamMb ?? 2048;
        var memoryLabel = new TextBlock();
        void MemoryText() => memoryLabel.Text = $"Maximum memory per player: {memory} MB";
        MemoryText();
        panel.Children.Add(new TextBlock { Text = configuration == null ? "Add Minecraft instance" : "Configure Minecraft instance", FontSize = 28 });
        panel.Children.Add(new TextBlock { Text = "Name" }); panel.Children.Add(name);
        var target = configuration?.Target ?? MinecraftTarget.Default;
        if (configuration == null) {
            var choices = MinecraftVersions.Supported.ToArray();
            Button? targetButton = null;
            targetButton = Button(target.Display, () => {
                target = choices[(Array.IndexOf(choices, target) + 1) % choices.Length];
                targetButton!.Content = target.Display;
            });
            panel.Children.Add(targetButton);
        } else panel.Children.Add(new TextBlock { Text = target.Display, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(memoryLabel);
        panel.Children.Add(Button("Less memory", () => { memory = Math.Max(1024, memory - 512); MemoryText(); }));
        panel.Children.Add(Button("More memory", () => { memory = Math.Min(16384, memory + 512); MemoryText(); }));
        panel.Children.Add(new TextBlock { Text = "Each instance has its own saves, mods, and settings. Local players share the selected instance.", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(error);
        var save = Button("Save", () => {
            try { selected = store.Save(configuration?.Id, name.Text ?? "", memory, target); ShowLibrary(); }
            catch (Exception e) when (e is ArgumentException or IOException or UnauthorizedAccessException) { error.Text = e.Message; }
        });
        panel.Children.Add(save); panel.Children.Add(Button("Cancel", () => ShowLibrary()));
        initialFocus = save; FocusInitial();
    }
    public override void Back() { if (editing) ShowLibrary(); else BackRequested?.Invoke(); }
}
