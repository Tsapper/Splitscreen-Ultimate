using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Splitscreen_Ultimate.Configurations;

namespace Splitscreen_Ultimate.UI.Menus;

internal sealed class ModpackImportView : MenuView
{
    private readonly ModpackImporter importer;
    private readonly ConfigurationStore store;
    private readonly TopLevel owner;
    private readonly CancellationToken lifetime;
    private readonly StackPanel panel = new() { Spacing = 12 };
    private readonly TextBlock error = Label("");
    private readonly TextBlock status = Label("");
    private CancellationTokenSource? operationCancellation;
    private TaskCompletionSource<string?>? folderChoice;
    private bool pickerOpen;

    public event Action<MinecraftConfiguration?>? Finished;
    public Task? ActiveImport { get; private set; }

    public ModpackImportView(ModpackImporter importer, ConfigurationStore store, TopLevel owner, CancellationToken lifetime)
    {
        this.importer = importer;
        this.store = store;
        this.owner = owner;
        this.lifetime = lifetime;
        error.Foreground = Brushes.OrangeRed;
        SetPanel(panel);
    }

    public async Task PickArchive()
    {
        if (pickerOpen || lifetime.IsCancellationRequested) return;
        pickerOpen = true;
        ShowPicker();
        try {
            var storage = owner.StorageProvider;
            var files = await storage.OpenFilePickerAsync(new FilePickerOpenOptions {
                Title = "Choose a modpack archive", AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("Minecraft modpacks") { Patterns = ["*.zip", "*.mrpack"] }]
            });
            if (lifetime.IsCancellationRequested) return;
            if (files.Count == 0) {
                Finished?.Invoke(null);
                return;
            }
            string path = files[0].TryGetLocalPath() ?? throw new IOException("Choose an archive on this computer.");
            await ReviewArchive(path);
        } catch (Exception e) when (IsImportError(e)) {
            if (!lifetime.IsCancellationRequested) ShowPicker(e.Message);
        } finally {
            pickerOpen = false;
        }
    }

    internal async Task ReviewArchive(string path)
    {
        var preview = await Task.Run(() => ModpackManifest.Inspect(path), lifetime);
        lifetime.ThrowIfCancellationRequested();
        ShowReview(preview, SuggestedName(preview.Origin.Name), 2048);
    }

    private string SuggestedName(string packName)
    {
        string name = packName.Length > 64 ? packName[..64].TrimEnd() : packName;
        string proposed = name;
        int number = 2;
        while (store.Configurations.Any(item => item.Name.Equals(proposed, StringComparison.OrdinalIgnoreCase))) {
            string suffix = $" ({number++})";
            proposed = name[..Math.Min(name.Length, 64 - suffix.Length)].TrimEnd() + suffix;
        }
        return proposed;
    }

    private void ShowPicker(string? issue = null)
    {
        bool busy = pickerOpen && issue == null;
        Render("Import modpack");
        panel.Children.Add(Label("Choose a CurseForge .zip or Modrinth .mrpack file."));
        error.Text = issue;
        panel.Children.Add(error);
        var choose = Button("Choose archive", () => _ = PickArchive());
        choose.IsEnabled = !busy;
        panel.Children.Add(choose);
        var back = Button("Back", Back);
        back.IsEnabled = !busy;
        panel.Children.Add(back);
        FocusLater(choose);
    }

    private void ShowReview(PackPreview preview, string name, int memory, string? issue = null)
    {
        Render("Review modpack");
        panel.Children.Add(Label($"{preview.Origin.Source} · {preview.Origin.Name} {preview.Origin.Release}".TrimEnd()));
        panel.Children.Add(Label(preview.Target.Display));
        var nameField = new TextBox { Text = name, MaxLength = 64 };
        panel.Children.Add(Label("Instance name"));
        panel.Children.Add(nameField);
        var memoryLabel = Label("");
        void ShowMemory() => memoryLabel.Text = $"Maximum memory per player: {memory} MB";
        ShowMemory();
        panel.Children.Add(memoryLabel);
        panel.Children.Add(Button("Less memory", () => { memory = Math.Max(1024, memory - 512); ShowMemory(); }));
        panel.Children.Add(Button("More memory", () => { memory = Math.Min(16384, memory + 512); ShowMemory(); }));
        bool update = preview.Target.NeedsFabricUpdate;
        if (update) panel.Children.Add(Label($"This pack uses Fabric Loader {preview.Target.LoaderVersion}. Importing will use {MinecraftConfiguration.FabricLoaderVersion} for splitscreen."));
        error.Text = issue;
        panel.Children.Add(error);
        var confirm = Button(update ? "Update Fabric Loader and import" : "Import", () =>
            ActiveImport = Install(preview, nameField.Text ?? "", memory, update));
        panel.Children.Add(confirm);
        panel.Children.Add(Button("Cancel", Back));
        FocusLater(confirm);
    }

    private async Task Install(PackPreview preview, string name, int memory, bool update)
    {
        if (operationCancellation != null) return;
        using var source = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        operationCancellation = source;
        ShowProgress();
        var progress = new Progress<string>(message => {
            if (operationCancellation == source) status.Text = message;
        });
        try {
            var configuration = await importer.Import(preview, name, memory, update, progress, ChooseManualFolder, source.Token);
            if (!lifetime.IsCancellationRequested) Finished?.Invoke(configuration);
        } catch (OperationCanceledException) when (source.IsCancellationRequested) {
            if (!lifetime.IsCancellationRequested) Finished?.Invoke(null);
        } catch (Exception e) when (IsImportError(e)) {
            if (!lifetime.IsCancellationRequested)
                ShowReview(preview, name, memory, e is OperationCanceledException
                    ? "The import timed out while waiting for a download. Try again." : e.Message);
        } finally {
            operationCancellation = null;
        }
    }

    private void ShowProgress()
    {
        Render("Installing modpack");
        status.Text = "Preparing import…";
        panel.Children.Add(status);
        var cancel = Button("Cancel import", Back);
        panel.Children.Add(cancel);
        FocusLater(cancel);
    }

    private async Task<string?> ChooseManualFolder(ManualPackFiles manual, CancellationToken cancellation)
    {
        Render("CurseForge files needed");
        panel.Children.Add(Label(manual.PreviousFolderIncomplete
            ? "Some files did not match. Download the exact files below and choose their folder again."
            : "Open the official file pages, then choose Downloads or the installed CurseForge profile folder."));
        error.Text = "";
        panel.Children.Add(error);
        foreach (var file in manual.Files) {
            string name = Path.GetFileName(file.Download.Path);
            panel.Children.Add(Button($"Open {name}" + (file.Required ? "" : " (optional)"), () => _ = OpenFilePage(file.Website)));
        }
        var choice = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        folderChoice = choice;
        var choose = Button("Choose files folder", () => _ = PickFolder(choice, cancellation));
        panel.Children.Add(choose);
        if (manual.Files.All(file => !file.Required))
            panel.Children.Add(Button("Continue without optional files", () => choice.TrySetResult(null)));
        panel.Children.Add(Button("Cancel import", Back));
        FocusLater(choose);
        try {
            var folder = await choice.Task.WaitAsync(cancellation);
            ShowProgress();
            return folder;
        } finally {
            folderChoice = null;
        }
    }

    private async Task OpenFilePage(Uri uri)
    {
        try {
            if (!await owner.Launcher.LaunchUriAsync(uri))
                error.Text = "Could not open the browser. " + uri;
        } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) {
            error.Text = "Could not open the browser. " + uri;
        }
    }

    private async Task PickFolder(TaskCompletionSource<string?> choice, CancellationToken cancellation)
    {
        if (pickerOpen) return;
        pickerOpen = true;
        try {
            var storage = owner.StorageProvider;
            var folders = await storage.OpenFolderPickerAsync(new FolderPickerOpenOptions {
                Title = "Choose Downloads or the installed CurseForge profile folder",
                SuggestedStartLocation = await storage.TryGetWellKnownFolderAsync(WellKnownFolder.Downloads),
                AllowMultiple = false
            });
            if (cancellation.IsCancellationRequested || folders.Count == 0 || folderChoice != choice) return;
            if (folders[0].TryGetLocalPath() is { } path) choice.TrySetResult(path);
            else error.Text = "Choose a folder on this computer.";
        } catch (Exception e) when (IsImportError(e)) {
            if (!cancellation.IsCancellationRequested) error.Text = e.Message;
        } finally {
            pickerOpen = false;
        }
    }

    public override void Back()
    {
        if (pickerOpen) return;
        if (operationCancellation != null) operationCancellation.Cancel();
        else Finished?.Invoke(null);
    }

    private void Render(string title)
    {
        panel.Children.Clear();
        panel.Children.Add(new TextBlock { Text = title, FontSize = 28 });
    }

    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private static bool IsImportError(Exception e) => e is IOException or InvalidDataException or UnauthorizedAccessException or HttpRequestException or
        ArgumentException or OperationCanceledException or JsonException or InvalidOperationException or System.Collections.Generic.KeyNotFoundException;
}
