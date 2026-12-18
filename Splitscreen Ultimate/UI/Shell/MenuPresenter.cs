using Avalonia;
using Avalonia.Controls;
using Splitscreen_Ultimate.UI.Menus;
using Splitscreen_Ultimate.UI.Overlays;
using System;
using System.Threading.Tasks;

namespace Splitscreen_Ultimate.UI.Shell;

/// <summary>Owns one active menu, its presentation, and the lifetime of modal input suspension.</summary>
internal sealed class MenuPresenter : IDisposable
{
    private readonly ContentControl pages;
    private readonly LauncherOverlayHost overlays;
    private readonly Action<bool> setInputGate;
    private readonly Func<Task> waitForInputGate;
    private readonly Action restoreGameFocus;
    private LauncherOverlayHost.Overlay? modal;
    private long revision;
    public MenuView? Current { get; private set; }
    public bool HasPage => pages.IsVisible;
    public event Action? Changed;

    public MenuPresenter(ContentControl pages, LauncherOverlayHost overlays, Action<bool> setInputGate,
        Func<Task> waitForInputGate, Action restoreGameFocus)
    {
        this.pages = pages; this.overlays = overlays; this.setInputGate = setInputGate;
        this.waitForInputGate = waitForInputGate; this.restoreGameFocus = restoreGameFocus;
    }

    public void ShowPage(MenuView menu)
    {
        Clear();
        Current = menu; menu.IsEnabled = true;
        pages.Content = menu; pages.IsVisible = true;
        Changed?.Invoke(); menu.FocusInitial();
    }

    public async Task ShowModal(string title, MenuView menu)
    {
        Clear(resumeInput: false);
        long showingRevision = revision;
        setInputGate(true);
        Current = menu; menu.IsEnabled = false;
        modal = overlays.Create(title, menu, size => new Rect(size), modal: true);
        Changed?.Invoke();
        try {
            await waitForInputGate();
            if (revision != showingRevision) return;
            menu.IsEnabled = true; menu.FocusInitial();
        } catch {
            // The caller releases pending player/profile reservations before resuming claims.
            if (revision == showingRevision) Clear(resumeInput: false);
            throw;
        }
    }

    public void Clear(bool resumeInput = true)
    {
        revision++;
        Current = null;
        modal?.Dispose(); modal = null;
        pages.Content = null; pages.IsVisible = false;
        Changed?.Invoke();
        if (resumeInput) ResumeInput();
    }

    public void ResumeInput() { setInputGate(false); restoreGameFocus(); }
    public void Dispose() => Clear(resumeInput: false);
}
