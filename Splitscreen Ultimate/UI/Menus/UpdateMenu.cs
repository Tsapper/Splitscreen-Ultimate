using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using NetSparkleUpdater;
using NetSparkleUpdater.Enums;
using Splitscreen_Ultimate.Launching;

namespace Splitscreen_Ultimate.UI.Menus;

internal sealed class UpdateMenu : MenuView
{
    private readonly SparkleUpdater manager;
    private readonly CancellationToken cancellation;
    private readonly TaskCompletionSource finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextBlock heading = new() { FontSize = 28, FontWeight = FontWeight.Bold };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button install;
    private readonly Button later;
    private readonly ProgressBar progress = new() { Minimum = 0, Maximum = 100, IsVisible = false };
    private AppCastItem? update;
    private bool downloading;

    public UpdateMenu(SparkleUpdater manager, CancellationToken cancellation)
    {
        this.manager = manager;
        this.cancellation = cancellation;
        install = Button("Update and restart", () => _ = Install());
        install.IsVisible = false;
        later = Button("Continue", Back);
        heading.Text = "Checking for updates";
        status.Text = $"Splitscreen Ultimate {LauncherUpdates.Version}";
        SetPanel(new StackPanel { Spacing = 14, Children = { heading, status, progress, install, later } });
    }

    public async Task Run()
    {
        _ = Check();
        await finished.Task.WaitAsync(cancellation);
    }

    private async Task Check()
    {
        try {
            var info = await manager.CheckForUpdatesQuietly().WaitAsync(TimeSpan.FromSeconds(10), cancellation);
            if (finished.Task.IsCompleted || cancellation.IsCancellationRequested) return;
            if (info.Status == UpdateStatus.CouldNotDetermine) throw new InvalidOperationException("Could not check for updates.");
            update = info.Updates?.FirstOrDefault();
            if (info.Status != UpdateStatus.UpdateAvailable || update == null) { Back(); return; }
            heading.Text = $"Update available · {update.Version}";
            status.Text = $"Installed version {LauncherUpdates.Version}. Update the launcher and both Minecraft mods.";
            install.IsVisible = true;
            later.Content = "Later";
            FocusLater(install);
        } catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception) {
            if (finished.Task.IsCompleted || cancellation.IsCancellationRequested) return;
            heading.Text = "Could not check for updates";
            status.Text = "You can continue playing. The launcher will check again next time you open it.";
        }
    }

    private async Task Install()
    {
        if (update == null || downloading || finished.Task.IsCompleted || cancellation.IsCancellationRequested) return;
        downloading = true;
        install.IsEnabled = later.IsEnabled = false;
        progress.IsVisible = true;
        status.Text = "Downloading update…";
        var download = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var installFailure = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        DownloadEvent downloaded = (_, path) => download.TrySetResult(path);
        DownloadErrorEvent error = (_, _, exception) => download.TrySetException(exception);
        DownloadEvent canceled = (_, _) => download.TrySetCanceled();
        ItemDownloadProgressEvent madeProgress = (_, _, args) => Dispatcher.UIThread.Post(() => progress.Value = args.ProgressPercentage);
        InstallUpdateFailure failed = (reason, _) => installFailure.TrySetResult(reason.ToString());
        manager.DownloadFinished += downloaded;
        manager.DownloadHadError += error;
        manager.DownloadCanceled += canceled;
        manager.DownloadMadeProgress += madeProgress;
        manager.InstallUpdateFailed += failed;
        try {
            await manager.InitAndBeginDownload(update);
            string path = await download.Task.WaitAsync(cancellation);
            cancellation.ThrowIfCancellationRequested();
            progress.Value = 100;
            status.Text = "Installing update…";
            await manager.InstallUpdate(update, path);
            if (installFailure.Task.IsCompletedSuccessfully) throw new InvalidOperationException(await installFailure.Task);
        } catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        catch (Exception) {
            if (cancellation.IsCancellationRequested) return;
            heading.Text = "Update failed";
            status.Text = "Try again or continue with the installed version.";
            install.IsEnabled = later.IsEnabled = true;
            progress.IsVisible = false;
            downloading = false;
            FocusLater(install);
        } finally {
            manager.DownloadFinished -= downloaded;
            manager.DownloadHadError -= error;
            manager.DownloadCanceled -= canceled;
            manager.DownloadMadeProgress -= madeProgress;
            manager.InstallUpdateFailed -= failed;
        }
    }

    public override void Back()
    {
        if (!downloading) finished.TrySetResult();
    }
}
