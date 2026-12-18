using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Splitscreen_Ultimate.Profiles;

namespace Splitscreen_Ultimate.UI.Menus;

internal sealed class ProfilePicker : MenuView
{
    private readonly ProfileStore store;
    private readonly ProfileReservations reservations;
    private readonly StackPanel panel = new() { Spacing = 12 };
    private readonly TextBox name = new() { PlaceholderText = "Player name", FontSize = 22 };
    private readonly TextBlock error = new() { Foreground = Brushes.OrangeRed, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock heading = new() { FontSize = 28, FontWeight = FontWeight.Bold };
    private const double CardWidth = 208, CardHeight = 144, CardGap = 12;
    private Button[] profileCards = [];
    private Canvas? carousel;
    private Button? initialFocus;
    private int centeredIndex;
    private PlayerProfile? selected;
    private bool editing, shift;
    private int slot;
    private bool continueToLibrary;
    public event Action<PlayerProfile>? Confirmed;
    public event Action? Canceled;
    internal bool Editing => editing;
    internal TextBox NameInput => name;
    internal string? ErrorText => error.Text;
    internal void ShowError(string message) => error.Text = message;

    public ProfilePicker(ProfileStore store, ProfileReservations reservations)
    {
        this.store = store; this.reservations = reservations;
        SetPanel(panel);
    }

    internal void Begin(int playerSlot, bool continueToLibrary = false)
    {
        slot = playerSlot; this.continueToLibrary = continueToLibrary; selected = null; editing = false; name.Text = ""; error.Text = store.LoadError;
        ShowProfiles();
    }
    private void ShowProfiles()
    {
        editing = false;
        panel.Children.Clear(); heading.Text = $"Choose a profile · Player {slot}";
        panel.Children.Add(heading);
        panel.Children.Add(new TextBlock { Text = "← / →: browse   A: select   B: back", TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(CreateCarousel());
        panel.Children.Add(error);
        var actions = new UniformGrid { Rows = 1, Columns = 2, ColumnSpacing = 12 };
        var create = Button("Create profile", () => { editing = true; name.Text = ""; error.Text = ""; ShowKeyboard(); });
        create.IsEnabled = store.LoadError == null;
        var play = Button((continueToLibrary ? "Continue" : "Play") + (selected == null ? "" : " as " + selected.Name), () => { if (selected != null) Confirmed?.Invoke(selected); });
        play.IsEnabled = selected != null && !reservations.IsInUse(selected);
        var back = Button(slot == 1 ? "Exit" : "Cancel", () => Canceled?.Invoke());
        panel.Children.Add(play);
        actions.Children.Add(create); actions.Children.Add(back);
        panel.Children.Add(actions);
        initialFocus = play.IsEnabled ? play : profileCards.FirstOrDefault(b => b.IsEnabled) ?? (create.IsEnabled ? create : back);
        FocusInitial();
    }

    private Control CreateCarousel()
    {
        var strip = new Canvas { Height = CardHeight, ClipToBounds = true };
        profileCards = store.Profiles.Select((profile, index) => {
            bool used = reservations.IsInUse(profile);
            bool isSelected = selected == profile;
            var card = CardButton(profile.Name + (used ? "  ·  In use" : isSelected ? "  ✓" : ""),
                profile.Name, used ? "In use" : isSelected ? "Selected" : "", isSelected,
                () => { selected = profile; ShowProfiles(); });
            card.Width = CardWidth; card.Height = CardHeight; card.IsEnabled = !used;
            card.GotFocus += (_, e) => {
                // Keep a side card under the pointer until the click is completed.
                if (e.NavigationMethod == NavigationMethod.Pointer) return;
                centeredIndex = index; CenterCarousel();
            };
            strip.Children.Add(card);
            return card;
        }).ToArray();
        carousel = null;
        if (profileCards.Length == 0)
            return new TextBlock { Text = "Create a profile to get started.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 24) };

        centeredIndex = Math.Max(0, Array.FindIndex(profileCards, b => b.IsEnabled));
        if (selected != null) centeredIndex = Math.Max(0, store.Profiles.ToList().IndexOf(selected));
        carousel = strip;
        strip.SizeChanged += (_, _) => CenterCarousel();
        var previous = Button("‹", () => MoveCarousel(-1));
        var next = Button("›", () => MoveCarousel(1));
        foreach (var arrow in new[] { previous, next }) {
            arrow.Width = 40; arrow.FontSize = 25; arrow.Padding = new Thickness(0);
            arrow.VerticalAlignment = VerticalAlignment.Center; arrow.HorizontalContentAlignment = HorizontalAlignment.Center;
            arrow.Focusable = false; arrow.IsEnabled = profileCards.Count(b => b.IsEnabled) > 1;
        }
        var layout = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 8 };
        Grid.SetColumn(strip, 1); Grid.SetColumn(next, 2);
        layout.Children.Add(previous); layout.Children.Add(strip); layout.Children.Add(next);
        CenterCarousel();
        return layout;
    }

    private void CenterCarousel()
    {
        if (carousel == null || editing) return;
        double center = (carousel.Bounds.Width - CardWidth) / 2;
        for (int index = 0; index < profileCards.Length; index++) {
            int offset = (index - centeredIndex + profileCards.Length) % profileCards.Length;
            if (offset > profileCards.Length / 2) offset -= profileCards.Length;
            Canvas.SetLeft(profileCards[index], center + offset * (CardWidth + CardGap));
        }
    }

    private void MoveCarousel(int step)
    {
        for (int distance = 1; distance <= profileCards.Length; distance++) {
            int index = (centeredIndex + step * distance + profileCards.Length) % profileCards.Length;
            if (!profileCards[index].IsEnabled) continue;
            profileCards[index].Focus(NavigationMethod.Directional);
            centeredIndex = index;
            CenterCarousel();
            return;
        }
    }

    public override void FocusInitial()
    {
        if (initialFocus != null) FocusLater(initialFocus);
    }

    internal override bool TryNavigate(NavigationDirection direction)
    {
        if (editing || direction is not (NavigationDirection.Left or NavigationDirection.Right) ||
            TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not Button card || !profileCards.Contains(card)) return false;
        centeredIndex = Array.IndexOf(profileCards, card);
        MoveCarousel(direction == NavigationDirection.Left ? -1 : 1);
        return true;
    }
    private void ShowKeyboard()
    {
        panel.Children.Clear(); heading.Text = "Create a profile";
        panel.Children.Add(heading); panel.Children.Add(name); panel.Children.Add(error);
        panel.Children.Add(new TextBlock { Text = "3–16 letters, digits, or underscores. Names must be unique.", TextWrapping = TextWrapping.Wrap });
        Button? first = null;
        foreach (string letters in new[] { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm_" }) {
            var row = new UniformGrid { Rows = 1, Columns = letters.Length };
            foreach (char c in letters) {
                string text = shift ? c.ToString().ToUpperInvariant() : c.ToString();
                var key = Button(text, () => Insert(text)); key.Margin = new Thickness(2); key.Padding = new Thickness(4);
                key.HorizontalContentAlignment = HorizontalAlignment.Center;
                first ??= key; row.Children.Add(key);
            }
            panel.Children.Add(row);
        }
        var actions = new UniformGrid { Rows = 1, Columns = 5 };
        actions.Children.Add(Button(shift ? "Shift ✓" : "Shift", () => { shift = !shift; ShowKeyboard(); }));
        actions.Children.Add(Button("Backspace", Delete)); actions.Children.Add(Button("Clear", () => name.Text = ""));
        actions.Children.Add(Button("Done", Save)); actions.Children.Add(Button("Back", Back)); panel.Children.Add(actions);
        initialFocus = first; FocusInitial();
    }
    private void Insert(string text)
    {
        string current = name.Text ?? "";
        int start = Math.Min(name.SelectionStart, name.SelectionEnd), end = Math.Max(name.SelectionStart, name.SelectionEnd);
        name.Text = current[..start] + text + current[end..];
        name.CaretIndex = start + text.Length; name.SelectionStart = name.SelectionEnd = name.CaretIndex;
    }
    private void Delete()
    {
        if (name.SelectionStart != name.SelectionEnd) { Insert(""); return; }
        int caret = name.CaretIndex;
        if (caret > 0) { name.SelectionStart = caret - 1; name.SelectionEnd = caret; Insert(""); }
    }
    internal void Save()
    {
        try { selected = store.Create(name.Text ?? ""); error.Text = ""; ShowProfiles(); }
        catch (Exception e) when (e is ArgumentException or System.IO.IOException or UnauthorizedAccessException) { error.Text = e.Message; }
    }
    public override void Back() { if (editing) { error.Text = store.LoadError; ShowProfiles(); } else Canceled?.Invoke(); }
}
