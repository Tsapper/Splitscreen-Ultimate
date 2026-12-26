using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Splitscreen_Ultimate.Configurations;
using Splitscreen_Ultimate.Ipc;
using Splitscreen_Ultimate.Launching;
using Splitscreen_Ultimate.Native;
using Splitscreen_Ultimate.Profiles;
using Splitscreen_Ultimate.Sessions;
using Splitscreen_Ultimate.UI.Input;
using Splitscreen_Ultimate.UI.Menus;
using Splitscreen_Ultimate.UI.Overlays;

namespace Splitscreen_Ultimate.UI.Shell;

public partial class MainWindow : Window
{
    private readonly SortedDictionary<int, PlayerInstance> instances = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly string session = Guid.NewGuid().ToString();
    private Launcher? launcher;
    private IpcServer? server;
    private readonly DispatcherTimer watchdog = new() { Interval = TimeSpan.FromSeconds(1) };
    private bool stopping, closed;
    private bool nativeLayoutQueued;
    private bool smokeTimeoutPending = true;
    private Task? stopTask;
    private long generation;
    private int worldPort;
    private string? hostingError;
    private string? launchError;
    private WindowState stateBeforeFullscreen = WindowState.Normal;
    private readonly Dictionary<string, string> playerNotifications = new();
    private string? notifiedLaunchError;
    private readonly LauncherOverlayHost overlays;
    private readonly ProfileReservations profilesInUse = new();
    private ProfileStore? profiles;
    private ProfilePicker? profilePicker;
    private readonly MenuPresenter menus;
    private readonly NotificationCenter notifications;
    private readonly LaunchFlow launchFlow = new();
    private InstanceLibrary? instanceLibrary;
    private ModpackImportView? modpackImport;
    private ModpackImporter? importer;
    private MenuControllerInput? menuInput;
    private readonly Queue<PlayerInstance> profileQueue = new();
    private PlayerInstance? choosingProfile;
    private bool selectionBusy;
    private readonly SessionInputGate inputGate = new();
    private long inputEpoch => inputGate.Epoch;
    private bool inputSuspended => inputGate.Blocked;
    private static bool Smoke => Splitscreen_Ultimate.Launching.Launcher.Smoke;
    private void Record(string text) {
        if (launcher != null) File.AppendAllText(Path.Combine(launcher.DataDirectory, "prototype-session.log"), DateTimeOffset.Now + " " + text + Environment.NewLine);
    }
    private MinecraftHost[] Hosts => new[] { Host1, Host2, Host3, Host4 };

    public MainWindow()
    {
        InitializeComponent();
        overlays = new LauncherOverlayHost(this, Surface);
        menus = new MenuPresenter(MenuPage, overlays, SetInputGate, WaitForInputGate, RestoreMainFocus);
        notifications = new NotificationCenter(overlays);
        menus.Changed += () => {
            Surface.IsVisible = !menus.HasPage;
            menuInput?.Reset();
            notifications.SetSuppressed(menus.Current != null);
            overlays.Refresh();
        };
        KeyDown += (_, e) => {
            if (e.Key == Key.F11 && e.KeyModifiers == KeyModifiers.None) {
                ToggleFullscreen();
                e.Handled = true;
            }
        };
        Surface.SizeChanged += (_, _) => LayoutWindows();
        ScalingChanged += (_, _) => LayoutWindows();
        Activated += (_, _) => RestoreMainFocus();
        for (int i = 0; i < Hosts.Length; i++) {
            var host = Hosts[i];
            int slot = i + 1;
            host.UseLayoutRounding = false;
            host.SizeChanged += (_, _) => QueueNativeLayout();
            host.HandleChanged += (_, _) => QueueNativeLayout();
            host.HandleDestroying += parent => DetachWindow(slot, parent);
        }
        Loaded += async (_, _) => {
            try {
                launcher = new Launcher();
                Directory.CreateDirectory(launcher.DataDirectory);
                Record("Session started");
                try { menuInput = new MenuControllerInput(this, () => menus.Current); }
                catch (Exception e) { launchError = e.Message; Record("Menu controller initialization failed: " + e.Message); }
                if (!Smoke && LauncherUpdates.IsInstalled()) {
                    using var updateManager = LauncherUpdates.Create(() => Dispatcher.UIThread.Post(Close));
                    var updateMenu = new UpdateMenu(updateManager, lifetime.Token);
                    menus.ShowPage(updateMenu);
                    await updateMenu.Run();
                }
                if (stopping) return;
                server = new IpcServer(inputGate, (peer, message) => Dispatcher.UIThread.InvokeAsync(() => Receive(peer, message)).GetTask(),
                    peer => Dispatcher.UIThread.Post(() => PeerClosed(peer)));
                watchdog.Tick += (_, _) => CheckInstances(); watchdog.Start();
                profiles = new ProfileStore(Path.Combine(launcher.DataDirectory, Smoke ? "minecraft/smoke/profiles.json" : "profiles.json"));
                profilePicker = new ProfilePicker(profiles, profilesInUse);
                profilePicker.Confirmed += profile => _ = SelectProfile(profile);
                profilePicker.Canceled += CancelProfile;
                var configurations = new ConfigurationStore(Path.Combine(launcher.DataDirectory, Smoke ? "minecraft/smoke/instances.json" : "instances.json"));
                instanceLibrary = new InstanceLibrary(configurations, launcher.InstanceDirectory);
                instanceLibrary.LaunchRequested += LaunchSelectedConfiguration;
                importer = new ModpackImporter(configurations, launcher.InstanceDirectory, PackHttp.Shared,
                    Environment.GetEnvironmentVariable(ModpackImporter.CurseForgeKeyVariable));
                modpackImport = new ModpackImportView(importer, configurations, this, lifetime.Token);
                instanceLibrary.ImportRequested += () => {
                    menus.ShowPage(modpackImport);
                    _ = modpackImport.PickArchive();
                };
                modpackImport.Finished += selection => {
                    instanceLibrary.Begin(launchFlow.Profile!.Name, selection);
                    menus.ShowPage(instanceLibrary);
                };
                instanceLibrary.BackRequested += BackToProfiles;
                var main = new PlayerInstance { Slot = 1 }; instances.Add(1, main);
                QueueProfile(main);
            } catch (OperationCanceledException) when (stopping) { }
            catch (Exception e) { notifications.Show(e.Message); Record("Startup failed: " + e.Message); }
        };
        Closed += (_, _) => notifications.Dispose();
        Closing += async (_, e) => {
            if (closed) return;
            e.Cancel = true;
            await CloseSession();
        };
    }

    private void ToggleFullscreen() => overlays.PreserveGameFocus(ToggleFullscreenCore);

    private void ToggleFullscreenCore()
    {
        if (WindowState == WindowState.FullScreen) {
            WindowState = stateBeforeFullscreen;
            if (Smoke && WindowState == WindowState.Normal) {
                Width = 1279;
                Height = 719;
            }
        } else {
            stateBeforeFullscreen = WindowState;
            WindowState = WindowState.FullScreen;
        }
        if (Smoke) Record($"Launcher window state: {WindowState}");
        QueueNativeLayout();
    }

}
