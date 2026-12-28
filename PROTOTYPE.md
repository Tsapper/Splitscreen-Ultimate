# Four-player splitscreen prototype

This is a Windows launcher with one Minecraft process per local player. The build catalog includes
1.21.1 Fabric and NeoForge, and 1.16.1 Fabric.

## Build and run

Use a JDK 21 or newer supported by Gradle and the .NET 10 SDK. From the root, `./Build-Mods.ps1`
builds all targets. Use `-Minecraft 1.16.1` to select only the legacy target.
Run each command in its named component directory:

```powershell
# simple_controller_support/
.\gradlew.bat build publishToMavenLocal

# splitscreen_ultimate/
.\gradlew.bat build

# Splitscreen Ultimate/
dotnet build "Splitscreen Ultimate.csproj"
dotnet run --project "Splitscreen Ultimate.csproj"
```

The Gradle commands above default to Minecraft 1.21.1. To select 1.16.1, pass the quoted
`'-PtargetMinecraft=1.16.1'` argument to both commands. Its Fabric-only build targets Java 17.
Local Maven coordinates include the Minecraft version, e.g.
`tsapper.simple_controller_support:simple_controller_support-fabric-1.16.1:1.2.0` and
`tsapper.simple_controller_support:simple_controller_support-common-1.21.1:1.2.0`.
Republish before rebuilding the consumer after controller API changes.

The development launcher runs from this workspace or its build output. Plain instances stage both built
Fabric mods, Architectury 13.0.11, and Fabric API 0.116.17+1.21.1 from the Gradle cache. Imported
packs use the corresponding Fabric or NeoForge output JARs when either first-party mod is missing.
Rebuild Splitscreen Ultimate to include the IPC protocol marker for imported packs. Initial
installation downloads Minecraft, its loader, and any missing imported-pack dependencies.
The Windows installer and update process are documented in [README.md](README.md). Installed builds
bundle both first-party mods for all targets and the 1.16.1 Fabric API, download other missing third-party dependencies and keep all
runtime data under `%LOCALAPPDATA%\SplitscreenUltimateData`. Updates are offered at startup and the
matching first-party JARs are staged before the selected configuration launches.
The legacy Fabric API is the complete official distribution (CurseForge file
3049057 resolved through Curse Maven). Its ordinary Fabric Maven aggregate
contains metadata but omits runtime modules; the launcher repairs incomplete
copies during preflight.

Every player in a session uses the selected configuration's game directory. In the workspace the default preserves
`Splitscreen Ultimate/minecraft/game`; added configurations use
`Splitscreen Ultimate/minecraft/instances/<configuration-id>/game`. Shared downloads live under
`Splitscreen Ultimate/minecraft`. Installed builds use the same relative paths within their data directory.
Saved configurations live in launcher `instances.json` with stable
IDs, names and per-player memory limits (1024–16384 MB, in 512 MB steps). Creating/editing metadata
does not launch Java or download Minecraft. Version 1 configurations retain the Minecraft
1.21.1/Fabric 0.19.5 default when read. Version 2 also saves the selected loader and pack information.
In **Add instance**, choose a Minecraft version and loader, then use **Fabric Loader** to cycle through
versions starting at 0.19.5. Click the button or press A to advance. Left and Right step through versions
while the button has focus. The launcher checks Fabric Meta for newer releases and offers the catalog
versions offline. **Save** records the exact selection for launch.
All guests inherit the prepared loader and game directory. Profiles are saved atomically in launcher `profiles.json` with
stable IDs and names. Profile IDs select the settings directory and the name supplies the offline username.
Names use 3–16 ASCII letters, digits, or underscores and must be unique regardless of capitalization.
Unreadable profile data is reported without overwriting it. Profiles in starting/running/closing
instances remain reserved; controller disconnection retains the profile. Rename/delete are deferred.
The old launcher-level `player1`–`player4` directories were deleted once at the user's request.
Minecraft log writes remain concurrent. The launcher stages managed dependencies before main startup.
Each client loads its own options with `tutorialStep:none` to disable Minecraft's keyboard and
mouse beginner tutorial. Launcher console logs are separate under
`launcher-logs/<session>/player<slot>-<instance>.log`.

### Profile settings and video synchronization

Everyone has the full **Options** menu, including Video Settings and Skin Customization.
**Controls** opens **Controller Controls** with access to keyboard and mouse bindings.
Guests play with their assigned controllers. Fullscreen controls the launcher window.

Each profile saves Minecraft settings in `profiles/<id without hyphens>/options.txt` and
controller settings in `controller.json` beside it. The smoke fixture uses `minecraft/smoke/profiles/`.
Settings follow the profile across slots and installations. On first use, the selected game's
`options.txt` and controller config supply defaults. Existing `controls.json` entries override
those defaults during migration. Third-party mod configuration files have their own persistence rules.

When player one changes **Biome Blend**, **Graphics**, **Render Distance**, **Simulation Distance**,
**Max Framerate**, **VSync** or **Mipmap Levels**, guests apply and save just the changed settings
after Minecraft saves them. A guest can override each value locally until player one changes that
setting again. Late joiners receive the latest changes from the current session. Other settings,
including FOV, skin customization, sound and controls, are independent. Minecraft 1.16.1 has
no separate Simulation Distance setting.

Only player one hears Minecraft's background music. Guests keep their own Music volume for
future use as player one. Sound effects and jukeboxes use each player's own volume settings.

## Importing a modpack

- After choosing your profile, select **Import modpack** and open a Modrinth `.mrpack` or a
  CurseForge `.zip`. Review the loader and memory per player, then confirm. Fabric packs with
  older loader pins ask to use the minimum Fabric Loader version from the target catalog.
- For a CurseForge manifest with file references, set an approved
  `SPLITSCREEN_CURSEFORGE_API_KEY` in the launcher environment. If an exact file is unavailable
  from CurseForge and Modrinth, the importer shows its official file page and accepts a
  hash-matching copy from your Downloads folder or installed CurseForge profile.
- Select **Launch** when ready. The launcher preserves compatible third-party pack JARs and fills in missing
  Splitscreen Ultimate, Simple Controller Support, Architectury API for modern targets, and the appropriate Fabric API on Fabric.
  Installed builds also replace outdated first-party JARs with their bundled copies. Resolve incompatible or duplicate copies identified by launch preflight, then retry.
- To run the automated two-player join and controller smoke check on a test pack, add
  `"--smoke-modpack=C:\path\to\test.mrpack"` after `--prototype-smoke-test`. Its imported
  configuration, game data and test worlds live under `minecraft/smoke`. Use an archive that can
  install without manual entries. The fixture also accepts a CurseForge ZIP.

## Playing

- Start the launcher: it opens fullscreen with a centered profile picker before any Minecraft process or download.
  Select a saved profile or create one, then choose **Continue** to open the instance library.
  Select the default or an added instance, optionally configure its name/memory, then choose
  **Launch** to start player one. **Back to profiles** releases the startup profile reservation.
  **Open Minecraft folder** opens the selected instance's game directory in File Explorer, creating it if needed.
  Startup and loading screens are ordinary launcher pages; native game hosts are hidden beneath them.
- Player one can use keyboard/mouse in the main menu and in gameplay at any time outside a launcher
  modal, including after the assigned controller disconnects. The first controller to press A claims
  player one's controller; release controls to neutral before using it or switching back from
  keyboard/mouse. Other unassigned controllers pressing A open profile
  selection for a new guest. Profiles already in use are unavailable. **Cancel** releases the pending
  guest reservation. Reclaiming an existing player's controller keeps its profile without a picker.
- Any SDL3 gamepad or mouse can use the launcher menu. D-pad/left stick navigate through Avalonia
  XYFocus; A confirms and B goes back/cancels. Profile creation includes an on-screen QWERTY keyboard,
  Shift, digits, underscore, Backspace, Clear, Done, and Back. Physical keyboard typing also works.
  Duplicate names show “That profile name already exists” and remain editable.
- Profile menus block all Minecraft controller, keyboard, and mouse input and release held actions.
  Gameplay resumes after selection/cancellation while a selected guest starts in the background;
  controllers must return to neutral. Menus ignore controller input when another app is foreground.
- Guest Minecraft startup happens in the background. When a guest starts joining the host world,
  its tile opens and shows “Loading world…” and Minecraft's connection/terrain progress.
  That guest's controller starts working once it enters the world.
- A transient notification such as “Starting player 2…” appears above the game without taking
  focus. Notifications are queued and temporarily hidden while launcher menus are open.
- Two players use top/bottom halves. With three, player one takes the top half and guests take
  the bottom quarters. Four use a 2×2 grid.
- When player one leaves a world, guest windows hide and the main window fills the launcher.
  Guests keep their profiles and controller assignments and automatically join the next world
  in the same Minecraft processes. A guest who disconnects independently closes their instance.
  Press A on their controller to start a fresh instance. A failed join hides the tile and shows the reason in the
  launcher. Use **Retry guests** on the failure notification while the host world stays open.
- Use F11 in the launcher, **Toggle launcher fullscreen** in Minecraft's video
  settings, or Minecraft's fullscreen shortcut. Each game stays fitted to its own tile.
- A disconnected controller leaves its player in place with released input. An unassigned
  controller pressing A reclaims the lowest disconnected player slot before launching another.
- The pause menu's **Open to LAN** opens a second, network-facing listener and advertises that
  chosen port. The private local listener and its existing connections stay intact. Before this
  action the automatic listener is bound only to IPv4 loopback. Standard LAN behavior applies to
  other devices; the four-player cap applies to local windows.
- Closing the launcher shuts down its clients, allowing eight seconds for graceful exit before
  terminating remaining owned processes. Quitting Minecraft from player one's main menu or losing
  the main client's IPC connection also shuts down guests and closes the launcher.

Transient notifications report player startup, readiness, world loading, joins, controller disconnection,
closure and errors. Failed-join notifications offer **Retry guests**. There is no persistent top bar;
game tiles fill the entire launcher client area. Notifications preserve game focus and follow the
launcher window; fullscreen remains available through F11 and Minecraft's launcher-fullscreen action.
Guests do not accept physical keyboard/mouse events, even when visible. Simple Controller Support
alone retains normal standalone selection; Splitscreen Ultimate without session properties does
not automate anything.

Profile selection uses an owned focus-taking modal window covering the game surface with a centered
panel and click-blocking backdrop. It is never globally topmost. Player-status notifications remain
non-activating. Intentional modal/controller focus handoffs do not trigger vanilla's automatic
focus-loss pause menu; manual pause remains available.

## Integration contract

The launcher supplies JVM properties `splitscreen.session`, `instance`, `slot` (1–4), `role`
(`main` or `guest`), `port`, `token`, `profileDirectory`, and `controller`. Session/instance IDs and tokens are
per launch. `controller` is a session routing ID, not a physical-device or GLFW identifier.

The launcher binds IPv4 loopback on an ephemeral port. Protocol version 6 uses UTF-8 JSON
objects separated by newlines, with a 64 KiB line limit. Each client first sends `hello` with
version/session/instance/slot/token and its Win32 `hwnd` as an unsigned decimal string. The
launcher validates credentials and window ownership before `registered` and embedding.

`splitscreen.profileDirectory` is the absolute directory for the selected profile.
The launcher also passes `simple_controller_support.configFile` for the profile's `controller.json`.
Only the main client sends `optionsChanged`, with an `options` object containing changed Minecraft
keys and their serialized string values. The launcher forwards each update to guests and accumulates
the latest value per changed key for guest `registered` messages. The main registration starts a new
set of changes. Guests merge pending values by key, apply them on the client thread after resource
loading and save their own profile before initial readiness or on the next available tick.

The splitscreen mod also guards GLFW's process-local `GetActiveWindow` import. Cross-process
window parenting shares input queues; bundled GLFW otherwise reads the active window's `GLFW`
property as though it were an address in its own JVM. The guard rejects foreign-process HWNDs
without changing other modules or standalone controller support. See the
[upstream GLFW event-polling implementation](https://github.com/glfw/glfw/blob/3.3.3/src/win32_window.c).

The main mod owns reservations/controller routing. `launch`/`launchResult` use request IDs;
`guestExited` frees a reservation after the guest process exits or its pending launch is canceled.
It includes slot/request; stale exits cannot release a replacement. Before guest launch, launcher
`profileSelected` supplies slot/request/profileId/name. The main validates the pending reservation,
installs that name in its private-login allowlist, and echoes slot/request/profileId in
`profileAccepted`. Only then does the launcher start the guest. Status entries include profileId/name.

Every client initially gates physical/controller input. Launcher `inputGate` carries a session-local
monotonically increasing `epoch` and `blocked`; `inputGateApplied` echoes both after release/policy
application on the Minecraft thread. New registrations receive the current gate. The launcher
waits for suspension acknowledgments before enabling menu interaction. The main also suspends
locally when requesting a guest. Discovery/disconnection tracking continues, but claims and routing
stop during menus. Guest activation remains a separate world-readiness condition. Input packets
also carry `epoch`; both launcher and guests reject earlier epochs. Layout updates cannot bypass
suspension or missing acknowledgments. On resume, main restores its explicit controller/physical
input policy; guests retain physical-input gating and require normal joined/activated state.

Guest `clientReady` means Minecraft's initial load has finished. The launcher sends `connect`
for the current `world` once a guest is ready. Each connect also has a per-guest
`attempt` ID. The guest echoes the generation and attempt in `worldLoading`, `worldReady`,
`joinFailed`, and `guestLeft`. The launcher shows the tile on `worldLoading` and enables
controller input via `activate` only after `worldReady` and verified embedding.
`joinFailed` permits an in-world retry. When the host ends a world, the launcher hides each
ready guest, resets its join state and sends `leaveWorld` with the new generation and previous
attempt. Guests release input, cancel any pending connection and disconnect to a waiting screen.
Startup continues for guests already launching. Unstarted profile selections are canceled.
The next active world triggers a new `connect` for each ready guest.
On `guestLeft`, the launcher hides the tile and forwards the report with the slot to the main
client. The main client confirms it only while still hosting that generation. The launcher
sends `shutdown` on confirmation for the current attempt. This handles guest disconnects
that arrive before the host's world exit event.
`input` from the main mod includes slot, route, sequence, generation, epoch, and a `sample` containing
enum-named axes and held buttons. The launcher forwards it on the IPC reader thread only to
the active guest and adds the current attempt. The main peer must have acknowledged the current
unblocked epoch. The slot, route and generation must match the guest activated by the launcher UI.
`toggleFullscreen` changes the launcher window state.

Input IO is bounded and off the game thread. Each launcher connection uses a dedicated reader
and writer, with a 512-message outgoing queue. External samples expire after 500 ms, releasing
held input. Neutral input is required on handover/recovery. Short button transitions are queued;
redundant analog updates coalesce. GLFW slots and observed-connection UUIDs remain local to
the main process; guests receive samples through generic virtual controllers.

Private offline guest login is permitted only for expected player names on the loopback-only
listener's port. It does not globally disable server authentication. Opening LAN uses a distinct
port and does not apply that private guest exemption to the network-facing listener.

## Checks and runtime fixture

```powershell
# Controller tests (also run during build)
.\gradlew.bat :common:test

# Launcher tests, in Splitscreen Ultimate/
dotnet run --project Tests/Prototype.Tests.csproj

# Opt-in end-to-end fixture; launches four real clients using simulated controller samples
dotnet run --project "Splitscreen Ultimate.csproj" -- --prototype-smoke-test

# Five minutes of four-player movement and camera input in a normal Overworld
dotnet run --project "Splitscreen Ultimate.csproj" -- --prototype-smoke-test --smoke-play
```

With `--smoke-play`, the fixture uses one new peaceful survival world with normal terrain,
structures and seed 12345. Fall damage is disabled in this test world to keep the cameras
active through drops. Once the three guests have applied input, all four simulated
controllers walk forward, jump and turn for 300 seconds. The run ends before guest replacement
and LAN publication. Each client logs `SPLITSCREEN_PLAY` timing in its smoke console log.
Compare the Unix millisecond timestamps across players. The host measures sample generation,
and guests measure sample application, frame intervals and camera turns. The `delay` entries
split late samples into time to launcher receipt, time to guest socket receipt and time to
application on the game thread. The scripted sticks return to neutral for 100 ms every four
seconds. `SPLITSCREEN_PLAY complete` indicates elapsed play time.
Add `--smoke-play-history` to retain up to 4096 messages in the host's output queue instead
of 512 for this diagnostic run. This lets the test measure recovery after a long interruption.
Use the default queue to reproduce overflow and disconnection.

The fixture creates two uniquely named `splitscreen-smoke-*` worlds under the separate
`Splitscreen Ultimate/minecraft/smoke/game` directory, shared by the test clients. It uses isolated
`minecraft/smoke/profiles.json` data and deterministic `SmokePlayer1`–`SmokePlayer4` profiles without
changing saved user profiles. It starts guests after the first
world is open, forces one guest timeout and retry, and toggles launcher fullscreen. It then
disconnects a guest and presses A to launch a replacement in the same world. After the host
closes the world, it checks that all four clients stay ready and opens the second world.
The same guests must join automatically. It verifies controller input in every guest, opens
guest Options and checks the return path, and verifies that the host's max framerate reaches
guests while FOV, cape visibility and auto-jump stay independent. It checks both private and
optional public listener bindings. The test saves are retained for inspection.
It never opens an existing world. Look for `SPLITSCREEN_SMOKE PASS` in
the main instance's console log under `minecraft/smoke/launcher-logs/<session>/player1-<instance>.log`.
Session lifecycle diagnostics are in `prototype-session.log`; each smoke process has its own console
log. Shared Minecraft `logs/latest.log` is not authoritative because concurrent clients write it.

Automated tests cover selection, immutable samples, input transitions/timeouts, reservations,
capacity, reconnect priority, launch correlation, layouts, authentication, world generations,
and IPC framing/disconnect. The launcher tests also verify that three guests receive controller
samples while a UI callback is blocked. Hardware validation must additionally exercise real gamepads,
held attack/menu-click release, DPI resizing, unplug/reclaim, and access from a second LAN
device. A successful build alone does not validate mixin targets or native embedding.
Recorded checks and remaining manual acceptance scenarios are in `validation/RESULTS.md`.

Run `dotnet run --project Tests/NativeOverlay/NativeOverlay.Tests.csproj` from the launcher
directory for a Windows-only overlay regression without Minecraft. It opens a synthetic native
surface and checks ownership, z-order, pointer routing, both status buttons, focus preservation,
wrapped sizing, movement, resize, fullscreen, minimize/restore, reuse, and cleanup.
It also verifies modal profile selection/creation/reservations/errors, literal underscore keys,
physical keyboard entry, XYFocus navigation, outside-click capture, foreground input gating,
and real launcher/SDL startup without starting Minecraft. UI previews are written beneath the
test output directory in `profile-previews`.

While the smoke fixture runs, `./validation/Inspect-PrototypeWindows.ps1 -Seconds 180` checks
native window styles, loading visibility, tile boundaries, fullscreen, and the layout after
world exit. Its test-only interactive overlay fixture verifies native ownership, non-activating tool-window
styles, stacking above the launcher, and alignment over game tiles covering the full client area.

For an auto-closing NeoForge mixin startup check after the launcher has installed its Java 21 runtime:

```powershell
# In splitscreen_ultimate/
.\gradlew.bat :neoforge:runClient --offline -I ../validation/neoforge-runtime.init.gradle
```

Look for `SPLITSCREEN_LOADER_CHECK PASS` in `neoforge/run/logs/latest.log`. This validates target
loading/title startup on NeoForge, not a four-player NeoForge session. Common Mixin annotations
are compiled against the older NeoForge-compatible annotation API; Fabric supports that form too.
