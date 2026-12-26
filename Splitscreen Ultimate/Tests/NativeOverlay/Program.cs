using Splitscreen_Ultimate.Sessions;
using Splitscreen_Ultimate.Profiles;
using Splitscreen_Ultimate.Native;
using Splitscreen_Ultimate.UI.Shell;
using Splitscreen_Ultimate.UI.Menus;
using Splitscreen_Ultimate.UI.Input;
using Splitscreen_Ultimate.UI.Overlays;
using Splitscreen_Ultimate.Configurations;
using Splitscreen_Ultimate.Ipc;
using Splitscreen_Ultimate.Launching;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Input;
using Avalonia.VisualTree;
using Avalonia.Media.Imaging;
using System.IO;
using System.IO.Compression;
using System.Diagnostics;
using System.Collections.Generic;
using System.Reflection;
using Splitscreen_Ultimate;
using System;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        if (!OperatingSystem.IsWindows()) { Console.Error.WriteLine("Native overlays require Windows."); return 1; }
        return AppBuilder.Configure<OverlayTestApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}

public sealed class OverlayTestApp : Application
{
    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        var desktop = (IClassicDesktopStyleApplicationLifetime)ApplicationLifetime!;
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var surface = new Canvas();
        var native = new MinecraftHost();
        surface.Children.Add(native);
        surface.SizeChanged += (_, _) => { native.Width = surface.Bounds.Width; native.Height = surface.Bounds.Height; };
        var owner = new Window { Title = "Native overlay regression", Width = 800, Height = 600, Content = surface };
        desktop.MainWindow = owner;
        bool started = false;
        owner.Opened += async (_, _) => {
            if (started) return;
            started = true;
            try {
                await Run(owner, surface, native);
                var args = Environment.GetCommandLineArgs();
                Console.WriteLine(args.Contains("--notifications-only")
                    ? "PASS: notification focus and launcher startup without a persistent status bar."
                    : args.Contains("--menus-only") ? "PASS: profile carousel and instance grid regression."
                    : "PASS: native overlay ownership, z-order, hit testing, buttons, focus, wrapping, movement, resize, fullscreen, minimize/restore, show/hide/reuse and cleanup.");
                desktop.Shutdown(0);
            } catch (Exception e) {
                Console.Error.WriteLine(e);
                desktop.Shutdown(1);
            }
        };
        base.OnFrameworkInitializationCompleted();
    }

    private static async Task Run(Window owner, Canvas surface, MinecraftHost native)
    {
        using var host = new LauncherOverlayHost(owner, surface);
        var args = Environment.GetCommandLineArgs();
        if (args.Contains("--menus-only")) {
            await Settle(); owner.Close();
            await TestProfileCarouselPage(); await TestInstanceLibrary(); return;
        }
        if (args.Contains("--notifications-only")) {
            await Settle();
            GetClientRect(native.ContainerHwnd, out var bounds);
            var gameWindow = CreateWindowEx(0, "BUTTON", "Notification regression", 0x50000000,
                0, 0, bounds.Width, bounds.Height, native.ContainerHwnd, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Check(gameWindow != IntPtr.Zero, "Synthetic game created");
            await TestNotifications(owner, host, gameWindow);
            owner.Close(); await Settle(); await TestStartup(); return;
        }
        var status = new OverlayTestContent();
        using var bar = host.Create("Session status test", status, size => {
            status.Measure(new Size(size.Width, double.PositiveInfinity));
            return new Rect(0, 0, size.Width, Math.Min(size.Height, status.DesiredSize.Height));
        });
        await Settle();
        var overlay = (WindowBase)TopLevel.GetTopLevel(status)!;
        IntPtr root = owner.TryGetPlatformHandle()!.Handle;
        IntPtr hwnd = overlay.TryGetPlatformHandle()!.Handle;
        Check(GetWindow(hwnd, 4) == root, "Native owner is the launcher");
        int styles = GetWindowLong(hwnd, -20);
        Check((styles & 0x08040088) == 0x08000080, "Non-activating tool window without app-window/topmost flags");
        Check(SendMessage(hwnd, 0x21, IntPtr.Zero, IntPtr.Zero) == new IntPtr(3), "Mouse activation returns MA_NOACTIVATE");
        AssertPlacement(owner, overlay);
        bool above = false;
        for (IntPtr previous = GetWindow(root, 3); previous != IntPtr.Zero; previous = GetWindow(previous, 3))
            if (previous == hwnd) { above = true; break; }
        Check(above, "Overlay is above its owner in native z-order");

        SetForegroundWindow(root);
        // WindowFromPoint deliberately skips STATIC controls. Add an enabled native child
        // to stand in for Minecraft's GLFW window within the real embedding container.
        GetClientRect(native.ContainerHwnd, out var gameBounds);
        IntPtr game = CreateWindowEx(0, "BUTTON", "Synthetic Minecraft", 0x50000000,
            0, 0, gameBounds.Width, gameBounds.Height, native.ContainerHwnd, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        Check(game != IntPtr.Zero, "Synthetic native game window created");
        SetFocus(game);
        IntPtr focus = GetFocus();
        Check(focus == game, "Native game surface received focus");
        SetFocus(root);
        Check(GetFocus() == root, "Launcher received keyboard focus");
        WindowEmbedder.RestoreKeyboardFocus(game, root);
        Check(GetFocus() == game, "Main game recovered keyboard focus from launcher");
        status.Status.Text = string.Join(" · ", Enumerable.Repeat("Player status and controller disconnected — press A to reconnect", 8));
        host.Refresh();
        await Settle();
        Check(GetFocus() == focus, "Status updates preserve native game focus");
        var tall = Bounds(hwnd);
        Check(tall.Height > 60 * overlay.RenderScaling, "Long status text wraps and grows the overlay");

        // Use the native window's message path to exercise Avalonia buttons without
        // an automation tool activating the overlay before clicking it.
        int retry = 0, fullscreen = 0;
        status.Retry.IsEnabled = true;
        status.Retry.Click += (_, _) => retry++;
        status.Fullscreen.Click += (_, _) => {
            fullscreen++;
            host.PreserveGameFocus(() => owner.WindowState = owner.WindowState == WindowState.FullScreen ? WindowState.Normal : WindowState.FullScreen);
        };
        Click(hwnd, status.Retry);
        Click(hwnd, status.Fullscreen);
        await Settle();
        Check(owner.WindowState == WindowState.FullScreen && GetFocus() == focus, $"Fullscreen button preserves native game focus (state={owner.WindowState}, clicks={fullscreen}, focus={GetFocus()}, expected={focus})");
        Click(hwnd, status.Fullscreen);
        await Settle();
        Check(owner.WindowState == WindowState.Normal, "Fullscreen button restores the launcher");
        Check(retry == 1 && fullscreen == 2, $"Both buttons receive native pointer messages (retry={retry}, fullscreen={fullscreen})");
        Check(GetFocus() == focus, "Button clicks preserve native game focus");

        tall = Bounds(hwnd);
        Check(WindowFromPoint(new Point(tall.Left + 2, tall.Top + 2)) == hwnd, "Overlay receives pointer input inside its rectangle");
        var below = surface.PointToScreen(new Avalonia.Point(20, surface.Bounds.Height - 20));
        Check(WindowFromPoint(new Point(below.X, below.Y)) == game, "Native game receives pointer input outside overlay");

        owner.Position = new PixelPoint(owner.Position.X + 31, owner.Position.Y + 23);
        await Settle();
        AssertPlacement(owner, overlay);
        owner.Width = 639;
        owner.Height = 481;
        await Settle();
        AssertPlacement(owner, overlay);
        SetFocus(game);
        bar.Hide();
        await Settle();
        Check(!IsWindowVisible(hwnd), "Explicit overlay hide");
        bar.Show();
        await Settle();
        Check(IsWindowVisible(hwnd) && TopLevel.GetTopLevel(status)!.TryGetPlatformHandle()!.Handle == hwnd, "Show reuses native overlay window");
        Check(GetFocus() == game, "Showing an existing overlay preserves native game focus");

        var extraContent = new Border { Background = Brushes.Blue };
        var extra = host.Create("Other content", extraContent, _ => new Rect(120, 200, 90, 40));
        await Settle();
        IntPtr extraHwnd = TopLevel.GetTopLevel(extraContent)!.TryGetPlatformHandle()!.Handle;
        Check(extraHwnd != hwnd && GetWindow(extraHwnd, 4) == root, "Reusable host supports another overlay");
        Check(GetFocus() == game, "Creating another overlay during play preserves native game focus");
        extra.SetPlacement(_ => new Rect(-10, 200, 90, 40));
        await Settle();
        var clipped = Bounds(extraHwnd);
        Check(clipped.Left == Bounds(hwnd).Left && Math.Abs(clipped.Width - 80 * owner.RenderScaling) <= 1, "Overlay bounds clip to the game surface");
        extra.Dispose();
        await Settle();
        Check(!IsWindow(extraHwnd) && IsWindow(hwnd), "Individual overlay disposal");

        owner.WindowState = WindowState.Minimized;
        await Settle();
        Check(!IsWindowVisible(hwnd), "Overlay hides when launcher is minimized");
        owner.WindowState = WindowState.Normal;
        await Settle();
        Check(IsWindowVisible(hwnd), "Overlay restores with launcher");
        AssertPlacement(owner, overlay);
        owner.WindowState = WindowState.Maximized;
        await Settle();
        AssertPlacement(owner, overlay);
        owner.WindowState = WindowState.FullScreen;
        await Settle();
        AssertPlacement(owner, overlay);
        owner.WindowState = WindowState.Normal;
        status.Status.Text = "P1 In world";
        host.Refresh();
        await Settle();
        AssertPlacement(owner, overlay);
        Check(Bounds(hwnd).Height < tall.Height, "Short status text shrinks the overlay");
        owner.Hide();
        await Settle();
        Check(!IsWindowVisible(hwnd), "Overlay hides with launcher visibility");
        owner.Show();
        await Settle();
        Check(IsWindowVisible(hwnd), "Overlay restores with launcher visibility");
        await TestProfiles(owner, surface, host, root, game);
        await TestMenuPresenter(owner, surface, host, game);
        await TestInstanceLibrary();
        await TestNotifications(owner, host, game);
        Console.WriteLine($"Validated at {owner.RenderScaling * 100:0}% scaling.");
        owner.Close();
        await Settle();
        Check(!IsWindow(hwnd), "Launcher close destroys owned overlay HWNDs");
        await TestStartup();
    }

    private static async Task TestStartup()
    {
        int JavaCount() { var processes = Process.GetProcessesByName("java"); try { return processes.Length; } finally { foreach (var p in processes) p.Dispose(); } }
        int before = JavaCount();
        var main = new MainWindow();
        try {
            main.Show(); await Task.Delay(500);
            var desktop = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
            var picker = main.GetVisualDescendants().OfType<ProfilePicker>().Single();
            Check(TopLevel.GetTopLevel(picker) == main, "Startup profile selection is a normal launcher page");
            Check(JavaCount() == before, "Startup picker does not start a JVM");
            Check(!desktop.Windows.Any(w => w.Title == "Splitscreen overlay: Choose profile"), "Startup does not create a modal overlay window");
            // Exercise the actual pending-launch lifecycle without starting a game or modifying user profiles.
            T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(main)!;
            void Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(main, args);
            var instances = Field<SortedDictionary<int, PlayerInstance>>("instances");
            var reservations = Field<ProfileReservations>("profilesInUse");
            var startupProfile = new PlayerProfile(Guid.NewGuid(), "StartupTest");
            Call("SelectProfile", startupProfile); await Settle();
            Check(Field<MenuPresenter>("menus").Current is InstanceLibrary && Field<LaunchFlow>("launchFlow").Stage == LaunchStage.InstanceSelection,
                "Selecting a profile navigates to the instance library");
            Check(reservations.IsInUse(startupProfile) && JavaCount() == before, "Library retains the profile reservation without starting Java");
            Call("BackToProfiles"); await Settle();
            Check(Field<MenuPresenter>("menus").Current is ProfilePicker && !reservations.IsInUse(startupProfile), "Back restores profile selection and releases its reservation");
            Check(!Field<SessionInputGate>("inputGate").Blocked, "Startup pages do not suspend a game session");
            Call("FinishProfile");
            var guest = new PlayerInstance { Slot = 2, Request = "canceled-request", Profile = new PlayerProfile(Guid.NewGuid(), "CanceledGuest"), ProfileAccepted = new() };
            var third = new PlayerInstance { Slot = 3, Request = "queued-request" };
            var fourth = new PlayerInstance { Slot = 4, Request = "world-closing-request" };
            instances.Add(2, guest); instances.Add(3, third); instances.Add(4, fourth);
            reservations.Reserve(guest.Profile, guest.Id);
            Call("QueueProfile", guest); Call("QueueProfile", third); Call("QueueProfile", fourth);
            await Settle();
            Check(Field<PlayerInstance>("choosingProfile") == guest, "Simultaneous join requests serialize one picker");
            Call("CancelProfile"); await Settle();
            Check(!instances.ContainsKey(2) && !reservations.IsInUse(guest.Profile) && guest.ProfileAccepted.Task.IsCanceled,
                "Cancel releases pending instance/profile and cancels its acknowledgment");
            Check(Field<PlayerInstance>("choosingProfile") == third, "Cancel advances to next queued picker");
            foreach (var pending in new[] { third, fourth }) Call("CloseGuest", pending);
            await Settle();
            Check(!instances.ContainsKey(3) && !instances.ContainsKey(4) && !Field<SessionInputGate>("inputGate").Blocked,
                "Host-world closure cancels active and queued selections and restores input policy");
            Check(typeof(MainWindow).GetField("statusOverlay", BindingFlags.Instance | BindingFlags.NonPublic) == null, "Launcher has no persistent status overlay");
            Check(JavaCount() == before, "Canceled/queued selections never launch a JVM");
            Console.WriteLine("PASS: real launcher startup, profile/library/back navigation and reservation cleanup without launching Minecraft.");
            Console.WriteLine("PASS: serialized pending guests, cancellation/profile release, acknowledgment cancellation, and host-world closure.");
        } finally { main.Close(); await Settle(); }
        await TestMainExit(ipcFirst: false);
        await TestMainExit(ipcFirst: true);
    }

    private static async Task TestMainExit(bool ipcFirst)
    {
        var main = new MainWindow();
        var closed = new TaskCompletionSource();
        main.Closed += (_, _) => closed.TrySetResult();
        try {
            main.Show(); await Settle();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var instances = (SortedDictionary<int, PlayerInstance>)typeof(MainWindow).GetField("instances", flags)!.GetValue(main)!;
            var player = instances[1];
            using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/d /c exit 0") {
                UseShellExecute = false, CreateNoWindow = true
            })!;
            if (ipcFirst) {
                using var peer = new IpcPeer(new TcpClient()) { Player = player };
                player.Process = process;
                player.Peer = peer;
                typeof(MainWindow).GetMethod("PeerClosed", flags)!.Invoke(main, new object[] { peer });
            } else {
                await process.WaitForExitAsync();
                player.Process = process;
                typeof(MainWindow).GetMethod("Exited", flags)!.Invoke(main, new object[] { player });
            }
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Check(process.HasExited && !main.IsVisible, "Main Minecraft exit closes the launcher");
            Console.WriteLine($"PASS: launcher closes after {(ipcFirst ? "main IPC disconnect" : "main process exit")}.");
        } finally { if (main.IsVisible) { main.Close(); await Settle(); } }
    }

    private static async Task TestProfiles(Window owner, Canvas surface, LauncherOverlayHost host, IntPtr root, IntPtr game)
    {
        string directory = Path.Combine(Path.GetTempPath(), "splitscreen-modal-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        try {
            var profiles = new ProfileStore(Path.Combine(directory, "profiles.json"));
            var alice = profiles.Create("Alice"); profiles.Create("Bobby");
            profiles.Create("Drew"); profiles.Create("Ellie");
            var reservations = new ProfileReservations(); reservations.Reserve(alice, "main");
            var picker = new ProfilePicker(profiles, reservations);
            using var modal = host.Create("Profile regression", picker, size => new Rect(size), modal: true);
            picker.Begin(2);
            await Settle();
            var window = (Window)TopLevel.GetTopLevel(picker)!;
            IntPtr modalHwnd = window.TryGetPlatformHandle()!.Handle;
            Check(GetWindow(modalHwnd, 4) == root, "Profile modal is owned by launcher");
            Check(MenuControllerInput.IsForeground(owner), "Owned profile modal accepts launcher gamepad navigation");
            Check((GetWindowLong(modalHwnd, -20) & 8) == 0, "Modal is never globally topmost");
            var bounds = Bounds(modalHwnd); var origin = surface.PointToScreen(default);
            Check(bounds.Left == origin.X && bounds.Top == origin.Y && Math.Abs(bounds.Width - surface.Bounds.Width * owner.RenderScaling) <= 1 &&
                Math.Abs(bounds.Height - surface.Bounds.Height * owner.RenderScaling) <= 1, "Modal covers launcher surface");
            Check(WindowFromPoint(new Point(origin.X + 3, origin.Y + 3)) == modalHwnd, "Backdrop intercepts outside clicks");
            Button Find(string label) => picker.GetVisualDescendants().OfType<Button>().First(b => b.Content?.ToString() == label);
            await CheckCarousel(picker, window, "Play");
            Find("Bobby").Focus(); MenuControllerInput.Dispatch(picker, MenuAction.Confirm);
            await Settle();
            Check(window.FocusManager!.GetFocusedElement() == Find("Play as Bobby"), "Controller selection focuses Play");
            PlayerProfile? selected = null; picker.Confirmed += profile => selected = profile;
            MenuControllerInput.Dispatch(picker, MenuAction.Confirm);
            Check(selected?.Name == "Bobby", "Controller confirms selected profile");
            Click(modalHwnd, Find("Create profile")); await Settle();
            Check(picker.Editing, "Mouse opens on-screen keyboard");
            Find("1").Focus(); MenuControllerInput.Dispatch(picker, MenuAction.Right);
            Check(window.FocusManager.GetFocusedElement() == Find("2"), "Avalonia XYFocus moves across keys");
            MenuControllerInput.Dispatch(picker, MenuAction.Confirm);
            Check(picker.NameInput.Text == "2", "Controller types on keyboard");
            Click(modalHwnd, Find("_"));
            Check(picker.NameInput.Text == "2_", "Underscore key inserts a literal underscore");
            picker.NameInput.Text = "aLICE"; picker.Save();
            Check(picker.Editing && picker.ErrorText == "That profile name already exists", "Duplicate error keeps name editor open");
            picker.NameInput.Text = "Carla_3"; picker.Save(); await Settle();
            Check(!picker.Editing && profiles.Profiles.Any(p => p.Name == "Carla_3"), "Create saves and returns to selection");
            Click(modalHwnd, Find("Create profile")); await Settle();
            picker.NameInput.Focus(); SendMessage(modalHwnd, 0x102, new IntPtr('X'), IntPtr.Zero);
            Check(picker.NameInput.Text == "X", "Physical keyboard text reaches modal");
            MenuControllerInput.Dispatch(picker, MenuAction.Back); await Settle();
            Check(!picker.Editing, "B returns to profile selection");
            bool canceled = false; picker.Canceled += () => canceled = true;
            MenuControllerInput.Dispatch(picker, MenuAction.Back); Check(canceled, "B cancels guest selection");
            var unrelated = new Window { Title = "Foreground input regression", Width = 200, Height = 150, ShowInTaskbar = false };
            unrelated.Show(); await Settle();
            Check(!MenuControllerInput.IsForeground(owner), "Unrelated foreground window rejects launcher gamepad navigation");
            unrelated.Close(); window.Activate(); await Settle();
            owner.Width = 1100; owner.Height = 820; await Settle();
            bounds = Bounds(modalHwnd); origin = surface.PointToScreen(default);
            Check(bounds.Left == origin.X && bounds.Top == origin.Y && Math.Abs(bounds.Width - surface.Bounds.Width * owner.RenderScaling) <= 1, "Modal follows resizing");
            string screenshots = Path.Combine(AppContext.BaseDirectory, "profile-previews"); Directory.CreateDirectory(screenshots);
            void Capture(string file) {
                using var bitmap = new RenderTargetBitmap(new PixelSize((int)picker.Bounds.Width, (int)picker.Bounds.Height));
                bitmap.Render(picker); bitmap.Save(Path.Combine(screenshots, file), PngBitmapEncoderOptions.Default);
            }
            Capture("picker.png");
            Click(modalHwnd, Find("Create profile")); await Settle(); Capture("keyboard.png");
            modal.Dispose(); await Settle();
            Check(!IsWindow(modalHwnd) && IsWindow(game), "Modal disposal retains embedded game");
            Console.WriteLine("PASS: modal ownership/backdrop/resize, profile reservation/selection/creation/errors, XYFocus, on-screen and physical keyboard, cancel and cleanup.");
            Console.WriteLine("Profile previews: " + screenshots);
        } finally { Directory.Delete(directory, true); }
    }

    private static async Task CheckCarousel(ProfilePicker picker, Window window, string action)
    {
        Button Find(string label) => picker.GetVisualDescendants().OfType<Button>().First(b => b.Content?.ToString() == label);
        Check(!Find("Alice  ·  In use").IsEnabled, "Active profile is unavailable");
        Find("Bobby").Focus(); await Settle();
        MenuControllerInput.Dispatch(picker, MenuAction.Left); await Settle();
        Check(window.FocusManager!.GetFocusedElement() == Find("Ellie"), "Carousel wraps and skips unavailable profiles");
        Check(Find("Bobby").Bounds.Size == Find("Ellie").Bounds.Size, "Carousel cards retain equal size during navigation");
        MenuControllerInput.Dispatch(picker, MenuAction.Right); await Settle();
        Check(window.FocusManager.GetFocusedElement() == Find("Bobby"), "Carousel wraps forward to the first available profile");
        Click(window.TryGetPlatformHandle()!.Handle, Find("Drew")); await Settle();
        Check(window.FocusManager.GetFocusedElement() == Find(action + " as Drew"), "Clicking a neighboring carousel card selects it");
    }

    private static async Task TestProfileCarouselPage()
    {
        string directory = Path.Combine(Path.GetTempPath(), "splitscreen-carousel-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var window = new Window { Title = "Profile carousel regression", Width = 1000, Height = 700 };
        try {
            var profiles = new ProfileStore(Path.Combine(directory, "profiles.json"));
            var alice = profiles.Create("Alice"); profiles.Create("Bobby");
            profiles.Create("Drew"); profiles.Create("Ellie");
            var reservations = new ProfileReservations(); reservations.Reserve(alice, "main");
            var picker = new ProfilePicker(profiles, reservations);
            picker.Begin(1, continueToLibrary: true);
            window.Content = picker; window.Show(); await Settle();
            await CheckCarousel(picker, window, "Continue");
            Console.WriteLine("PASS: startup profile carousel keyboard/controller focus, fixed-size cards and mouse selection.");
        } finally { window.Close(); await Settle(); Directory.Delete(directory, true); }
    }

    private static async Task TestMenuPresenter(Window owner, Canvas surface, LauncherOverlayHost host, IntPtr game)
    {
        var pages = new ContentControl();
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        bool blocked = false;
        int resumes = 0;
        using var presenter = new MenuPresenter(pages, host, value => { blocked = value; EnableWindow(game, !value); },
            () => released.Task, () => { resumes++; SetFocus(game); });
        var menu = new LoadingMenu("Modal regression", () => presenter.Clear());
        var showing = presenter.ShowModal("Menu lifecycle regression", menu);
        await Settle();
        Check(blocked && !menu.IsEnabled && !showing.IsCompleted, "Reusable modal waits for input-release acknowledgment");
        var modalHwnd = TopLevel.GetTopLevel(menu)!.TryGetPlatformHandle()!.Handle;
        released.SetResult(); await showing; await Settle();
        Check(menu.IsEnabled && presenter.Current == menu, "Acknowledgment enables the active menu");
        MenuControllerInput.Dispatch(menu, MenuAction.Back); await Settle();
        Check(!blocked && presenter.Current == null && !IsWindow(modalHwnd) && GetFocus() == game && resumes > 0,
            "Generic B closes modal, resumes input and restores native game focus");

        var delayed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var canceled = new MenuPresenter(pages, host, value => blocked = value, () => delayed.Task, () => { });
        var oldMenu = new LoadingMenu("Canceled", () => { });
        var oldShow = canceled.ShowModal("Canceled modal regression", oldMenu);
        await Settle(); canceled.Clear(); delayed.SetResult(); await oldShow; await Settle();
        Check(canceled.Current == null && !oldMenu.IsEnabled && !blocked, "Late modal acknowledgment cannot revive a canceled menu");
        var firstGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int waits = 0;
        using var reused = new MenuPresenter(pages, host, value => blocked = value,
            () => ++waits == 1 ? firstGate.Task : secondGate.Task, () => { });
        var sharedMenu = new LoadingMenu("Reused content", () => { });
        var firstShow = reused.ShowModal("First request", sharedMenu); await Settle();
        reused.Clear(resumeInput: false);
        var secondShow = reused.ShowModal("Second request", sharedMenu); await Settle();
        firstGate.SetResult(); await firstShow; await Settle();
        Check(!sharedMenu.IsEnabled && !secondShow.IsCompleted, "Old acknowledgment cannot enable reused menu content for a different request");
        secondGate.SetResult(); await secondShow;
        Check(sharedMenu.IsEnabled, "Reused content waits for its own modal acknowledgment");
        reused.Clear();
        Console.WriteLine("PASS: generic modal input acknowledgment, B cancellation, focus restoration, and stale acknowledgment handling.");
    }

    private static async Task TestInstanceLibrary()
    {
        string directory = Path.Combine(Path.GetTempPath(), "splitscreen-library-" + Guid.NewGuid());
        Directory.CreateDirectory(directory);
        var window = new Window { Title = "Instance library regression", Width = 1000, Height = 850 };
        try {
            var store = new ConfigurationStore(Path.Combine(directory, "instances.json"));
            var library = new InstanceLibrary(store, directory); library.Begin("Tester");
            window.Content = library; window.Show(); await Settle();
            Button Find(string label) => library.GetVisualDescendants().OfType<Button>().First(b => b.Content?.ToString() == label);
            void Confirm(string label) { Find(label).Focus(); MenuControllerInput.Dispatch(library, MenuAction.Confirm); }
            Confirm("Add instance"); await Settle();
            Confirm("Minecraft 1.21.1 · Fabric"); await Settle();
            Check(!library.GetVisualDescendants().OfType<Button>().Any(b => b.IsVisible && b.Content?.ToString()?.StartsWith("Fabric Loader ") == true),
                "NeoForge hides the Fabric Loader picker");
            Confirm("Minecraft 1.21.1 · NeoForge 21.1.248"); await Settle();
            Confirm("Minecraft 1.16.1 · Fabric"); await Settle();
            Confirm("Fabric Loader 0.19.5"); await Settle();
            Check(Find("Fabric Loader 0.20.0").Focus(), "The next Fabric release is selectable");
            MenuControllerInput.Dispatch(library, MenuAction.Right); await Settle();
            Check(Find("Fabric Loader 0.20.1").IsFocused, "Controller steps forward through loader versions");
            MenuControllerInput.Dispatch(library, MenuAction.Left); await Settle();
            library.GetVisualDescendants().OfType<TextBox>().Single().Text = "Adventure";
            Confirm("More memory"); Confirm("Save"); await Settle();
            var added = store.Configurations.Single(c => c.Name == "Adventure");
            Check(added.MaximumRamMb == 2560, "Library adds a named instance with configurable memory");
            Check(added.Target == (MinecraftTarget.Default with { LoaderVersion = "0.20.0" }) &&
                new ConfigurationStore(Path.Combine(directory, "instances.json")).Configurations.Single(c => c.Id == added.Id).Target == added.Target,
                "The selected Fabric Loader version survives saving and reopening the library");
            Confirm("Configure instance"); await Settle();
            library.GetVisualDescendants().OfType<TextBox>().Single().Text = "Adventure renamed";
            Confirm("More memory"); Confirm("Save"); await Settle();
            var edited = store.Configurations.Single(c => c.Id == added.Id);
            Check(edited.Name == "Adventure renamed" && edited.MaximumRamMb == 3072, "Library editing retains instance identity");
            MinecraftConfiguration? launched = null; library.LaunchRequested += configuration => launched = configuration;
            Confirm("Launch Adventure renamed");
            Check(launched == edited, "Launch emits the selected saved configuration");
            bool back = false; library.BackRequested += () => back = true;
            Confirm("Configure instance"); await Settle(); MenuControllerInput.Dispatch(library, MenuAction.Back); await Settle();
            Check(!back, "B in the editor returns to the library");
            MenuControllerInput.Dispatch(library, MenuAction.Back); Check(back, "B in the library requests profile navigation");

            string archive = Path.Combine(directory, "fixture.mrpack");
            using (var zip = ZipFile.Open(archive, ZipArchiveMode.Create)) {
                using var manifest = new StreamWriter(zip.CreateEntry("modrinth.index.json").Open());
                manifest.Write("""
                    {"formatVersion":1,"game":"minecraft","name":"Imported Pack","versionId":"1",
                    "dependencies":{"minecraft":"1.21.1","fabric-loader":"0.16.4"},"files":[]}
                    """);
            }
            var import = new ModpackImportView(new ModpackImporter(store, directory, PackHttp.Shared, null), store, window, default);
            Task? review = null;
            library.ImportRequested += () => { window.Content = import; review = import.ReviewArchive(archive); };
            import.Finished += result => { library.Begin("Tester", result); window.Content = library; };
            library.Begin("Tester");
            launched = null;
            await Settle();
            Confirm("Import modpack");
            await (review ?? throw new InvalidOperationException("Controller import did not open the review screen."));
            await Settle();
            Check(store.Configurations.All(c => c.Pack == null), "Review does not install the pack before confirmation");
            var confirm = import.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == "Update Fabric Loader and import");
            confirm.Focus();
            MenuControllerInput.Dispatch(import, MenuAction.Confirm);
            await (import.ActiveImport ?? throw new InvalidOperationException("Controller did not confirm import."));
            await Settle();
            Check(Find("Launch Imported Pack").IsEnabled && launched == null, "Import selects the saved pack and leaves launch separate");
            Check(store.Configurations.Single(c => c.Pack != null).Target == MinecraftTarget.Default, "Confirmed loader upgrade reaches the saved instance");

            var fourth = store.Save(null, "Fourth instance", 2048);
            library.Begin("Tester", fourth); await Settle();
            var defaultCard = Find("Default Minecraft");
            var secondCard = Find("Adventure renamed");
            var fourthCard = Find("Fourth instance  ✓");
            Check(defaultCard.TranslatePoint(default, library)!.Value.Y == secondCard.TranslatePoint(default, library)!.Value.Y &&
                defaultCard.TranslatePoint(default, library)!.Value.X < secondCard.TranslatePoint(default, library)!.Value.X &&
                fourthCard.TranslatePoint(default, library)!.Value.Y > defaultCard.TranslatePoint(default, library)!.Value.Y,
                "Instance cards occupy a wrapping grid with multiple columns and rows");
            defaultCard.Focus(); MenuControllerInput.Dispatch(library, MenuAction.Right);
            Check(window.FocusManager!.GetFocusedElement() == secondCard, "Controller navigates horizontally in instance grid");
            defaultCard.Focus(); MenuControllerInput.Dispatch(library, MenuAction.Down);
            Check(window.FocusManager.GetFocusedElement() == fourthCard, "Controller navigates vertically in instance grid");

            string screenshots = Path.Combine(AppContext.BaseDirectory, "profile-previews"); Directory.CreateDirectory(screenshots);
            using var bitmap = new RenderTargetBitmap(new PixelSize((int)library.Bounds.Width, (int)library.Bounds.Height));
            bitmap.Render(library); bitmap.Save(Path.Combine(screenshots, "instance-library.png"), PngBitmapEncoderOptions.Default);
            Console.WriteLine("PASS: controller-driven instance creation/configuration/selection, modpack review and import, launch request, and back navigation.");
        } finally { window.Close(); await Settle(); Directory.Delete(directory, true); }
    }

    private static async Task TestNotifications(Window owner, LauncherOverlayHost host, IntPtr game)
    {
        SetForegroundWindow(owner.TryGetPlatformHandle()!.Handle); SetFocus(game);
        using var notifications = new NotificationCenter(host);
        notifications.Show("Starting player 2…"); await Settle();
        Check(GetFocus() == game, "Notifications preserve native game focus");
        notifications.SetSuppressed(true); await Settle();
        notifications.Show("Starting player 3…");
        notifications.SetSuppressed(false); await Settle();
        Check(GetFocus() == game, "Suppressing and resuming notifications preserves native focus");
        await Task.Delay(4200);
        Check(GetFocus() == game, "Advancing the notification queue preserves native focus");
        Console.WriteLine("PASS: transient notifications, modal suppression and queue advance preserve game focus.");
    }

    private static void Click(IntPtr hwnd, Button button)
    {
        var window = TopLevel.GetTopLevel(button)!;
        var point = button.TranslatePoint(new Avalonia.Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
        var coordinates = new IntPtr(((int)(point.Y * window.RenderScaling) << 16) | ((int)(point.X * window.RenderScaling) & 0xffff));
        SendMessage(hwnd, 0x200, IntPtr.Zero, coordinates);
        SendMessage(hwnd, 0x201, new IntPtr(1), coordinates);
        SendMessage(hwnd, 0x202, IntPtr.Zero, coordinates);
    }

    private static void AssertPlacement(Window owner, WindowBase overlay)
    {
        var rect = Bounds(overlay.TryGetPlatformHandle()!.Handle);
        var origin = owner.PointToScreen(default);
        Check(rect.Left == origin.X && rect.Top == origin.Y, "Overlay tracks launcher client origin");
        GetClientRect(owner.TryGetPlatformHandle()!.Handle, out var client);
        Check(rect.Width == client.Width && rect.Height > 0 && rect.Height <= client.Height, "Overlay width matches full client area");
    }

    private static NativeRect Bounds(IntPtr hwnd) { Check(GetWindowRect(hwnd, out var rect), "Native window bounds"); return rect; }
    private static Task Settle() => Task.Delay(180);
    private static void Check(bool success, string message) { if (!success) throw new Exception(message); }
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; public readonly int Width => Right - Left; public readonly int Height => Bottom - Top; }
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; public Point(int x, int y) { X = x; Y = y; } }
    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr hwnd, bool enabled);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point point);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateWindowEx(int exStyle, string className, string title, int style, int x, int y, int width, int height,
        IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
}
