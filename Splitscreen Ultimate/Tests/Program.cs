using Splitscreen_Ultimate.Sessions;
using Splitscreen_Ultimate.Ipc;
using Splitscreen_Ultimate.Profiles;
using Splitscreen_Ultimate.UI.Input;
using Splitscreen_Ultimate.Configurations;
using Splitscreen_Ultimate.Launching;
using System;
using System.Linq;
using System.Net.Sockets;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Splitscreen_Ultimate;

static void Check(bool value, string description) { if (!value) throw new Exception(description); }
for (int count = 1; count <= 4; count++) {
    var tiles = SessionRules.Layout(count);
    Check(tiles.Length == count, "Tile count");
    Check(tiles.Sum(t => t.Rows * t.Columns) == 4, "Full coverage");
    for (int row = 0; row < 2; row++) for (int col = 0; col < 2; col++)
        Check(tiles.Count(t => row >= t.Row && row < t.Row + t.Rows && col >= t.Column && col < t.Column + t.Columns) == 1, "No gaps or overlap");
}
Check(SessionRules.Layout(3)[0] == new Tile(0, 0, 1, 2), "Three-player host top half");
foreach (int count in new[] { 1, 2, 3, 4 }) {
    var pixels = SessionRules.Layout(count).Select(tile => tile.InPixels(1599, 847)).ToArray();
    Check(pixels.Sum(tile => tile.Width * tile.Height) == 1599 * 847, "Odd pixel dimensions cover the surface");
    for (int i = 0; i < pixels.Length; i++) for (int j = i + 1; j < pixels.Length; j++) {
        var a = pixels[i]; var b = pixels[j];
        Check(a.Left + a.Width <= b.Left || b.Left + b.Width <= a.Left ||
              a.Top + a.Height <= b.Top || b.Top + b.Height <= a.Top, "Odd pixel dimensions don't overlap");
    }
}
var instance = new PlayerInstance { Slot = 2 };
var hello = new JsonObject { ["type"] = "hello", ["version"] = SessionRules.ProtocolVersion, ["session"] = "session", ["instance"] = instance.Id, ["slot"] = 2, ["token"] = instance.Token };
Check(SessionRules.Authenticates(hello, "session", instance), "Valid registration");
hello["token"] = "wrong"; Check(!SessionRules.Authenticates(hello, "session", instance), "Reject wrong token");
hello["token"] = instance.Token; hello["slot"] = 3;
Check(!SessionRules.Authenticates(hello, "session", instance), "Reject wrong instance slot");
hello["slot"] = 2; hello["version"] = 1;
Check(!SessionRules.Authenticates(hello, "session", instance), "Reject unsupported protocol");
hello["version"] = 2;
Check(!SessionRules.Authenticates(hello, "session", instance), "Reject clients missing modal/profile protocol");
hello["version"] = 3;
Check(!SessionRules.Authenticates(hello, "session", instance), "Reject clients missing world reuse protocol");
hello["version"] = 4;
Check(!SessionRules.Authenticates(hello, "session", instance), "Reject clients without profile settings synchronization");
hello["version"] = 5;
Check(!SessionRules.Authenticates(hello, "session", instance), "Reject clients using shared options files");
Check(!SessionRules.IsCurrentWorld(1, 2, true), "Reject old-world readiness");
Check(!SessionRules.IsCurrentWorld(2, 2, false), "Reject readiness after world closes");
Check(SessionRules.IsCurrentWorld(2, 2, true), "Accept current readiness");

var join = instance.Join;
Check(!join.Begin(), "Registration alone doesn't start a join");
join.ClientReady = true;
Check(join.Begin() && !join.WantsTile, "Wait for guest to open its loading screen");
long firstAttempt = join.Attempt;
Check(!join.Report(firstAttempt, GuestPhase.InWorld), "Reject readiness before the guest starts loading");
Check(join.Report(firstAttempt, GuestPhase.Loading) && join.WantsTile, "Show a tile during loading");
Check(!join.Begin(), "Ignore retry while already loading");
Check(join.Report(firstAttempt, GuestPhase.Failed) && !join.WantsTile, "Hide tile on failure");
Check(join.Begin(), "Retry in the same world");
Check(!join.Report(firstAttempt, GuestPhase.Failed), "Ignore failure from a superseded attempt");
Check(join.Report(join.Attempt, GuestPhase.Loading), "Show tile again on retry");
Check(join.Report(join.Attempt, GuestPhase.InWorld) && join.WantsTile, "Keep tile when gameplay starts");
Check(!join.Report(join.Attempt, GuestPhase.Failed), "A playing guest cannot return to join retry");
long previousWorld = join.Attempt;
Check(join.Report(previousWorld, GuestPhase.Leaving) && !join.WantsTile && !join.Begin(), "Hide a departing guest while the host confirms the departure");
join.Reset();
Check(!join.WantsTile && !join.Report(join.Attempt, GuestPhase.Loading), "World exit hides tile and cancels the attempt");
Check(join.ClientReady && join.Begin() && join.Attempt > previousWorld, "Reuse the ready guest with a new attempt");
Check(!join.Report(previousWorld, GuestPhase.Leaving) && !join.Report(previousWorld, GuestPhase.Loading), "Reject late reports from the old world");
Check(join.Report(join.Attempt, GuestPhase.Loading) && join.Report(join.Attempt, GuestPhase.InWorld), "Show the reused guest in the next world");

var received = new TaskCompletionSource<(string Type, bool DedicatedReader)>(TaskCreationOptions.RunContinuationsAsynchronously);
var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
using (var server = new IpcServer(new SessionInputGate(), (peer, message) => {
    received.TrySetResult((message["type"]!.GetValue<string>(), !System.Threading.Thread.CurrentThread.IsThreadPoolThread));
    peer.Send(new JsonObject { ["type"] = "reply" });
    return Task.CompletedTask;
}, _ => disconnected.TrySetResult())) {
    using (var client = new TcpClient()) {
        await client.ConnectAsync("127.0.0.1", server.Port);
        using var writer = new StreamWriter(client.GetStream(), leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client.GetStream(), leaveOpen: true);
        // Split a message across socket writes and put the next frame in the same buffer.
        await writer.WriteAsync("{\"type\":\"pro");
        await writer.WriteAsync("be\"}\r\n{\"type\":\"next\"}\n");
        var first = await received.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Check(first.Type == "probe", "IPC receives JSON");
        Check(first.DedicatedReader, "IPC reads must run independently of the shared worker pool");
        Check(JsonNode.Parse((await reader.ReadLineAsync())!)!["type"]!.GetValue<string>() == "reply", "IPC replies");
        Check(JsonNode.Parse((await reader.ReadLineAsync())!)!["type"]!.GetValue<string>() == "reply", "IPC receives consecutive frames");
    }
    await disconnected.Task.WaitAsync(TimeSpan.FromSeconds(5));
}
Console.WriteLine("Passed: four layouts, authentication, guest join transitions, world generations, IPC framing/replies/disconnect cleanup.");

await TestGuestRouting();

static async Task TestGuestRouting()
{
    var gate = new SessionInputGate();
    var players = new PlayerInstance[4];
    var uiBusy = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var releaseUi = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var server = new IpcServer(gate, (peer, message) => {
        if (message["type"]?.GetValue<string>() == "probe") {
            uiBusy.TrySetResult();
            return releaseUi.Task;
        }
        int slot = message["slot"]!.GetValue<int>();
        var player = new PlayerInstance { Slot = slot, Route = $"route-{slot}", Peer = peer };
        players[slot - 1] = player;
        peer.Player = player;
        gate.Acknowledge(player, 0, false);
        if (slot > 1) {
            player.Join.ClientReady = true;
            player.Join.Begin();
            player.Join.Report(1, GuestPhase.Loading);
            player.Join.Report(1, GuestPhase.InWorld);
            gate.SetGuestActive(player, true, 7);
        } else {
            peer.Send(SessionRules.Message("registered"));
        }
        return Task.CompletedTask;
    }, _ => { });

    var clients = Enumerable.Range(0, 4).Select(_ => new TcpClient()).ToArray();
    var timeout = TimeSpan.FromSeconds(5);
    try {
        var streams = new StreamWriter[4];
        var readers = new StreamReader[4];
        async Task<JsonObject> Read(int index) =>
            JsonNode.Parse((await readers[index].ReadLineAsync().WaitAsync(timeout))!)!.AsObject();
        JsonObject Sample(int slot, long epoch = 0, long generation = 7, string? route = null) => new() {
            ["type"] = "input", ["slot"] = slot, ["route"] = route ?? $"route-{slot}",
            ["epoch"] = epoch, ["generation"] = generation, ["sequence"] = slot
        };

        for (int i = 0; i < clients.Length; i++) {
            await clients[i].ConnectAsync("127.0.0.1", server.Port);
            var stream = clients[i].GetStream();
            streams[i] = new StreamWriter(stream) { AutoFlush = true };
            readers[i] = new StreamReader(stream);
            await streams[i].WriteLineAsync(new JsonObject { ["slot"] = i + 1 }.ToJsonString());
            Check((await Read(i))["type"]!.GetValue<string>() == (i == 0 ? "registered" : "activate"),
                "Register main and activate each guest before routing");
        }

        // Hold the control callback open on another peer while the main sends all three samples.
        await streams[1].WriteLineAsync(Sample(3).ToJsonString());
        await streams[1].WriteLineAsync(SessionRules.Message("probe").ToJsonString());
        await uiBusy.Task.WaitAsync(timeout);
        foreach (var stale in new[] { Sample(2, epoch: 1), Sample(2, generation: 6), Sample(2, route: "route-3") })
            await streams[0].WriteLineAsync(stale.ToJsonString());
        for (int slot = 2; slot <= 4; slot++)
            await streams[0].WriteLineAsync(Sample(slot).ToJsonString());
        for (int slot = 2; slot <= 4; slot++) {
            var input = await Read(slot - 1);
            Check(input["slot"]!.GetValue<int>() == slot && input["attempt"]!.GetValue<long>() == 1 &&
                input["generation"]!.GetValue<long>() == 7 && input["epoch"]!.GetValue<long>() == 0 &&
                input["route"]!.GetValue<string>() == $"route-{slot}", "Only current main input reaches each guest during a UI stall");
        }
        releaseUi.TrySetResult();
        gate.Set(true);
        var suspended = Sample(2, epoch: 1);
        gate.Forward(players[0].Peer!, suspended);
        Check(!suspended.ContainsKey("attempt"), "Suspension immediately blocks routing");
        gate.SetGuestActive(players[1], false, 7);
        Check(!(await Read(1))["enabled"]!.GetValue<bool>(), "Deactivate the guest on suspension");
        gate.Set(false);
        gate.Acknowledge(players[0], 2, false);
        gate.SetGuestActive(players[1], true, 7);
        Check(!gate.IsGuestActive(players[1]), "Wait for guest resume acknowledgment");
        gate.Acknowledge(players[1], 2, false);
        gate.SetGuestActive(players[1], true, 7);
        Check((await Read(1))["enabled"]!.GetValue<bool>(), "Reactivate after both acknowledgments");
        gate.Forward(players[0].Peer!, Sample(2));
        gate.Forward(players[0].Peer!, Sample(2, epoch: 2));
        Check((await Read(1))["epoch"]!.GetValue<long>() == 2, "Reject old samples after resume");
    } finally {
        releaseUi.TrySetResult();
        foreach (var client in clients) client.Dispose();
    }
    Console.WriteLine("Passed: three guests receive controller input while the UI is busy.");
}

var gate = new SessionInputGate();
var mainGateClient = new PlayerInstance { Slot = 1 };
Check(!gate.Allows(mainGateClient), "New registrations wait for current gate");
Check(gate.Acknowledge(mainGateClient, 0, false) && gate.Allows(mainGateClient), "Initial acknowledgment permits main input");
gate.Set(true);
Check(!gate.Allows(mainGateClient), "Opening a menu immediately blocks input without waiting for acknowledgment");
Check(!gate.Acknowledge(mainGateClient, 0, false), "Reject delayed resume acknowledgment");
Check(gate.Acknowledge(mainGateClient, 1, true) && !gate.Allows(mainGateClient), "Suspension acknowledgment cannot enable input");
var registeringGuest = new PlayerInstance { Slot = 2 };
Check(!gate.Allows(registeringGuest), "Registration during suspension stays blocked");
gate.Acknowledge(registeringGuest, 1, true);
gate.Set(false);
Check(!gate.Allows(mainGateClient) && !gate.Allows(registeringGuest), "World readiness/layout cannot bypass unacknowledged resume");
gate.Acknowledge(mainGateClient, 2, false); gate.Acknowledge(registeringGuest, 2, false);
var pendingProfile = new PlayerInstance { Slot = 2, Request = "new-request", Profile = new PlayerProfile(Guid.NewGuid(), "GuestOne"), ProfileAccepted = new() };
var acknowledgment = new JsonObject { ["slot"] = 2, ["request"] = "new-request", ["profileId"] = pendingProfile.Profile.Id.ToString() };
Check(SessionRules.MatchesProfileAcknowledgment(pendingProfile, acknowledgment), "Accept selected profile acknowledgment");
acknowledgment["request"] = "old-request";
Check(!SessionRules.MatchesProfileAcknowledgment(pendingProfile, acknowledgment), "Reject stale selection from previous launch");
acknowledgment["request"] = "new-request"; pendingProfile.ClosingSince = 1;
Check(!SessionRules.MatchesProfileAcknowledgment(pendingProfile, acknowledgment), "World closure cancels pending selection acknowledgment");
pendingProfile.ClosingSince = null; pendingProfile.ProfileAccepted = null;
Check(!SessionRules.MatchesProfileAcknowledgment(pendingProfile, acknowledgment), "Canceled selection cannot launch on a late acknowledgment");
pendingProfile.ProfileAccepted = new(); pendingProfile.ProfileAccepted.SetCanceled();
Check(!SessionRules.MatchesProfileAcknowledgment(pendingProfile, acknowledgment), "Canceled acknowledgment task cannot be reused");
Console.WriteLine("Passed: gate acknowledgment ordering, registration during suspension, stale samples, correlated/canceled profile acknowledgments.");

string testDirectory = Path.Combine(Path.GetTempPath(), "splitscreen-profiles-" + Guid.NewGuid());
Directory.CreateDirectory(testDirectory);
try {
    string path = Path.Combine(testDirectory, "profiles.json");
    var store = new ProfileStore(path);
    var profile = store.Create("  Alice_12  ");
    Check(profile.Name == "Alice_12", "Trim names");
    var loaded = new ProfileStore(path);
    Check(loaded.Profiles.Single() == profile, "Persist stable profile identity and name");
    foreach (string invalid in new[] { "alICE_12", "ab", "a b", "a-b", "abcdefghijklmnopq", "Ａlice", "abc\n" }) {
        bool rejected = false;
        try { loaded.Create(invalid); } catch (ArgumentException) { rejected = true; }
        // Surrounding whitespace is intentionally trimmed.
        if (invalid == "abc\n") Check(loaded.Profiles.Last().Name == "abc", "Trim surrounding newline");
        else Check(rejected, "Reject invalid/duplicate profile " + invalid);
    }
    var reservations = new ProfileReservations();
    Check(reservations.Reserve(profile, "starting"), "Reserve before process launch");
    Check(!reservations.Reserve(profile, "other") && reservations.IsInUse(profile), "Reject duplicate active identity");
    reservations.Release("other"); Check(reservations.IsInUse(profile), "Only owner releases profile");
    reservations.Release("starting"); Check(reservations.Reserve(profile, "replacement"), "Exit/cancel/failure allows reuse");
    File.WriteAllText(path, "broken data");
    var broken = new ProfileStore(path);
    Check(broken.LoadError != null, "Report unreadable profile data");
    bool protectedData = false;
    try { broken.Create("Other"); } catch (IOException) { protectedData = true; }
    Check(protectedData && File.ReadAllText(path) == "broken data", "Never overwrite unreadable profile data");
    string directoryAsFile = Path.Combine(testDirectory, "blocked.json");
    var failing = new ProfileStore(directoryAsFile); Directory.CreateDirectory(directoryAsFile);
    bool saveFailed = false;
    try { failing.Create("Other"); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { saveFailed = true; }
    Check(saveFailed && failing.Profiles.Count == 0, "Failed save does not create an in-memory profile");
    var pad = new MenuPadState();
    Check(pad.Update(0, 0, true, false, 0) == MenuAction.None, "Opening A is not confirmation");
    pad.Update(0, 0, false, false, 10);
    Check(pad.Update(0, 0, true, false, 20) == MenuAction.Confirm, "Fresh A confirms");
    Check(pad.Update(0, 0, true, false, 30) == MenuAction.None, "Held A cannot confirm twice");
    Check(pad.Update(1, 0, false, false, 40) == MenuAction.Right, "Stick direction");
    Check(pad.Update(1, 0, false, false, 389) == MenuAction.None, "Initial repeat delay");
    Check(pad.Update(1, 0, false, false, 390) == MenuAction.Right, "Repeat after delay");
    Check(pad.Update(.2f, 0, false, false, 400) == MenuAction.None, "Stick deadzone");
    Console.WriteLine("Passed: profile persistence, validation, duplicates, reservations, corrupt data, failed saves, menu neutral latch and repeat.");
} finally { Directory.Delete(testDirectory, true); }

string configurationDirectory = Path.Combine(Path.GetTempPath(), "splitscreen-configurations-" + Guid.NewGuid());
Directory.CreateDirectory(configurationDirectory);
try {
    string path = Path.Combine(configurationDirectory, "instances.json");
    var store = new ConfigurationStore(path);
    Check(store.Configurations.Single() == MinecraftConfiguration.Default && !File.Exists(path), "First startup offers the legacy instance without writing runtime data");
    var created = store.Save(null, "  Adventure  ", 3072);
    Check(created.Name == "Adventure" && created.Id != MinecraftConfiguration.DefaultId, "Create a separate configuration identity");
    var updated = store.Save(created.Id, "Adventure Updated", 4096);
    Check(updated.Id == created.Id && updated.MaximumRamMb == 4096, "Editing preserves configuration identity");
    Check(new ConfigurationStore(path).Configurations.Contains(updated), "Configuration edits survive reload");
    Check(MinecraftConfiguration.Default.GameDirectory(configurationDirectory) == Path.Combine(configurationDirectory, "game"), "Default preserves existing game directory");
    Check(created.GameDirectory(configurationDirectory) == Path.Combine(configurationDirectory, "instances", created.Id.ToString("N"), "game"), "Additional instance paths depend on stable IDs, not names");
    foreach (var invalid in new[] { ("Adventure Updated", 2048), ("", 2048), ("Invalid\nName", 2048), ("New", 100), ("New", 2050) }) {
        bool rejected = false;
        try { store.Save(null, invalid.Item1, invalid.Item2); } catch (ArgumentException) { rejected = true; }
        Check(rejected, "Reject invalid/duplicate configurations");
    }
    var flow = new LaunchFlow();
    bool launchRejected = false;
    try { flow.Launch(updated); } catch (InvalidOperationException) { launchRejected = true; }
    Check(launchRejected, "Cannot launch before selecting a profile");
    var profile = new PlayerProfile(Guid.NewGuid(), "Navigator");
    flow.SelectProfile(profile);
    Check(flow.Stage == LaunchStage.InstanceSelection && flow.Configuration == null, "Selecting a profile navigates without choosing/launching a game");
    flow.BackToProfiles();
    Check(flow.Stage == LaunchStage.ProfileSelection && flow.Profile == null, "Back clears the startup selection");
    flow.SelectProfile(profile); flow.Launch(updated);
    store.Save(updated.Id, "Edited after launch", 6144);
    Check(flow.Configuration == updated && flow.Configuration.MaximumRamMb == 4096, "A session retains its immutable launch configuration for future guests");
    bool backRejected = false;
    try { flow.BackToProfiles(); } catch (InvalidOperationException) { backRejected = true; }
    Check(backRejected, "Cannot change profile/configuration underneath a launching session");
    flow.GameReady(); Check(flow.Stage == LaunchStage.Playing, "Main registration completes startup navigation");
    flow.Reset(); Check(flow.Configuration == null && flow.Profile == null, "Launch failure can reset the flow");
    File.WriteAllText(path, "broken data");
    var broken = new ConfigurationStore(path);
    bool protectedData = false;
    try { broken.Save(null, "Other", 2048); } catch (IOException) { protectedData = true; }
    Check(protectedData && broken.LoadError != null && File.ReadAllText(path) == "broken data", "Corrupt instance metadata cannot be overwritten");
    string blocked = Path.Combine(configurationDirectory, "blocked.json");
    var failing = new ConfigurationStore(blocked); Directory.CreateDirectory(blocked);
    bool failed = false;
    try { failing.Save(null, "Other", 2048); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { failed = true; }
    Check(failed && failing.Configurations.Count == 1, "Failed configuration saves leave memory unchanged");
    Console.WriteLine("Passed: configuration persistence/validation/identity/paths, protected data, startup navigation, back, and immutable session configuration.");
} finally { Directory.Delete(configurationDirectory, true); }

await ModpackTests.Run(Check);
