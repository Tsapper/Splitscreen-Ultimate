# Prototype validation — November 19, 2026

## Multi-version target validation

- The full `Build-Mods.ps1` command passed for all cataloged targets. All six
  runtime JARs were checked for matching Minecraft/loader metadata and Java
  bytecode levels; the 1.16.1 JARs use Java 17 and the 1.21.1 JARs use Java 21.
- The auto-closing 1.21.1 Fabric and NeoForge development client checks both
  reached the title screen and reported the session mixin validation pass.
- Minecraft 1.16.1 Fabric builds and shared JUnit tests passed for both mods. The
  auto-closing client check reached the title screen and loaded the session mixin
  targets. The launcher then launched both clients with Java 17 and a complete
  Fabric API 0.18.0 distribution.
- The actual two-player launcher smoke test passed for 1.16.1. The host bound a
  private IPv4 loopback-only server, the guest acknowledged input gates, timed out
  as deliberately requested by the fixture, retried successfully, and applied
  routed controller input. The fixture created isolated test data in `minecraft/smoke`.
- The launcher build and regression suite passed with cataloged target selection,
  version-qualified JAR resolution, Java compatibility checks, and repair of an
  incomplete legacy Fabric API aggregate.
- The native Windows suite passed its instance creation, selection and import
  section on the first run. The complete suite remains unverified because of
  intermittent main-window focus and profile-modal controller-navigation assertions
  on reruns. Real gamepad hardware, all legacy
  screen paths, optional LAN and the legacy four-player fixture remain to be
  manually exercised.

## Modpack imports — November 21, 2026

- Launcher regression fixtures passed Modrinth client filtering, override precedence, exact
  download verification, CurseForge hash fallback and manual recovery, transactional rollback,
  older Fabric loader confirmation, and required-mod repair without replacing compatible JARs.
  The tests used simulated CurseForge API responses.
- The native Windows regression passed controller-menu navigation through modpack review and
  confirmation. The imported pack was selected in the library before any Minecraft launch.
- Real two-player sessions passed for a Modrinth Fabric 0.19.5 archive and a CurseForge
  NeoForge 21.1.248 archive. Both used Minecraft 1.21.1, installed missing required JARs, waited
  for the guest to join the private IPv4 world after a forced retry, and verified that the
  guest received routed controller input.
- The default Fabric instance passed the four-player fixture across two worlds, including
  guest controller input, same-world guest relaunch, optional LAN, and closing guest processes
  after each host world ended.

## Shared directory and launcher profiles — November 21, 2026

- Launcher profile/protocol/layout regression passed persistence and stable IDs, trimmed/valid names,
  case-insensitive duplicates, active reservations/reuse, corrupt-file protection, atomic-save failure,
  menu neutral arming/repeat, gate acknowledgment ordering, new registration during suspension,
  stale sample rejection, and stale/canceled profile acknowledgments.
- Native overlay/profile regression passed at 125% scaling: modal ownership/full-surface backdrop,
  active-profile exclusion, selection/creation/error handling, Avalonia XYFocus, literal underscore
  keys, physical keyboard text, Back/Cancel, foreground input gating, resize, disposal, and the
  existing non-activating status overlay checks. Real launcher startup initialized SDL and showed
  profile selection without starting a JVM. The real launcher lifecycle also passed serialized
  pending guest selection, Cancel advancing the queue, reservation/acknowledgment release, and
  host-world closure canceling active/queued selections without starting any JVM. Preview PNGs
  are in the native test's output directory.
- Both mod loader builds passed, with seven common JUnit tests. NeoForge's auto-closing Java 21
  startup check passed after adding the GameRenderer focus-pause redirect. Manual pause and
  passive/standalone behavior remain unchanged.
- Fabric's four-client fixture passed using deterministic SmokePlayer profiles, one shared
  `minecraft/smoke/game` directory, and isolated profile data. It covered forced timeout/retry,
  controller input in every guest, guest exit/profile reuse/fresh launch in the same world,
  closing every guest on host-world exit, fresh launches in a second world, private/public
  listener scope, fullscreen, and graceful shutdown. All connected clients acknowledged modal
  suspend/resume epochs when selecting a replacement while other guests were playing.
- Independent Win32 inspection passed loading visibility, disabled guest HWNDs, owned status
  overlay styles/z-order, fullscreen, gap-free odd-width layout, and main-only world-exit layout.
  An initial inspector attempt started after the earlier fixture ended and observed no game
  states; the concurrent rerun passed.
- The old launcher-level player1–player4 directories were deleted once after checking no Java
  or launcher clients were running. Normal profiles use `minecraft/game`; no recurring cleanup
  or migration was added. Shared Minecraft options/log writes remain intentionally deferred.
- Real gamepad input/hotplug, held gameplay actions with physical hardware, cross-monitor DPI,
  and another LAN device still require manual acceptance. SDL initialization and UI navigation
  were exercised; controller navigation actions in the native test were injected programmatically.

The sections below record earlier prototype behavior and tests before shared profiles.

- Simple Controller Support: Fabric/NeoForge builds and local Maven publication passed. All 14
  JUnit tests passed (standalone/strict/disabled selection, external-source exclusion from fallback,
  stale handles, immutable snapshots, input transitions/coalescing/timeouts, and sample validation).
- Splitscreen Ultimate mod: both loader builds passed. All five reservation/capacity/reconnect/
  request-correlation tests passed. Neither platform jar contains shaded controller-mod classes.
- Launcher: .NET 10 build passed with zero warnings/errors. The console regression suite passed
  layout coverage/no-overlap, authentication rejection, stale-world guards, IPC framing/replies,
  and disconnect cleanup.
- Fabric end-to-end: four real Minecraft clients launched using simulated external gamepads,
  joined two uniquely named flat worlds, applied controller input in each guest, reused the same
  guest processes across worlds, and shut down. The launcher verified loopback-only private
  listeners and a distinct wildcard-bound optional LAN listener. The final fixture logs
  `SPLITSCREEN_SMOKE PASS` in `Splitscreen Ultimate/player1/logs/latest.log`.
- Independent Win32 inspection passed: four visible native game windows had equal 640×347 tiles,
  all guest windows were disabled for physical input, and world exit restored the main window
  to 1280×694 with every guest hidden. These are the tested desktop's dimensions, not fixed sizes.
- NeoForge 21.1.248: a Java 21 development client loaded the title screen and all session mixin
  target classes, then stopped automatically with `SPLITSCREEN_LOADER_CHECK PASS` in
  `splitscreen_ultimate/neoforge/run/logs/latest.log`. This is a startup/mixin check, not a
  four-player NeoForge session; the launcher currently installs Fabric.

Real gamepad unplug/reclaim, held attack/menu-click behavior with physical hardware, multi-monitor
DPI changes, and joining from another LAN device remain manual acceptance checks. Socket binding
checks establish listener scope on this PC; they do not prove a separate device's firewall path.
Test saves and runtime downloads are retained in the managed player/shared directories.

## Guest loading and fullscreen — November 20, 2026

- The launcher regression suite passed join readiness, loading visibility rules, stale attempts,
  same-world retry, and layout coverage at odd pixel sizes. Both mod loader builds passed.
- The Fabric fixture launched three guests into an already active world. It forced a timeout,
  retried in the same world, verified controller input in all guests, and reused the same guest
  processes in a second world. It entered fullscreen through Minecraft's Video Settings button
  and restored the launcher through Minecraft's fullscreen shortcut path.
- The NeoForge development client loaded the new session mixin targets and reached the title
  screen. This check does not run a NeoForge splitscreen session.
- Independent Win32 inspection at 125% scaling passed loading visibility, borderless fullscreen,
  and gap-free layout after restoring to an odd 1,599-pixel width. It also confirmed that guest
  windows stayed disabled for physical input and hid when the world closed.

Run `./validation/Inspect-PrototypeWindows.ps1 -Seconds 180` from a second PowerShell during
the fixture to inspect the current test-session JVMs. It checks that the loading tile is visible,
guest HWNDs stay disabled for physical input, and borderless tiles fit their hosts without gaps
in fullscreen and after restoring to an odd window width. It also checks main-only visibility
after world exit.

## Guest disconnection and rejoin — November 20, 2026

- The Windows Fabric fixture disconnected player two from an active world, confirmed that
  their JVM exited, then pressed A on the same simulated controller. A new JVM joined the
  same world while the other players stayed connected.
- Closing the host world shut down all three guests before the next world opened. Fresh A
  presses launched three new guest JVMs into the next world. Native window inspection also
  verified the main-only layout after the host world closed.

## Launcher status overlays — November 20, 2026

- The status strip is now an always-visible, opaque black native popup owned by the launcher.
  Minecraft tiles fill the full client area underneath it; no status row is reserved in the layout.
- Launcher build and protocol/layout regressions passed. The native overlay regression passed
  at 125% scaling with a real Avalonia native host and synthetic game child. It checked native
  ownership, tool-window/non-activation styles, z-order, pointer hit testing inside/outside the
  strip, both buttons, focus across button-driven fullscreen entry/exit, wrapped text sizing,
  movement, resize, maximize, fullscreen, minimize/restore, explicit show/hide, HWND reuse,
  multiple overlays, surface clipping, individual disposal, and cleanup on launcher close.
- Independent inspection of real Minecraft windows passed overlay ownership/styles/z-order,
  top-of-client alignment, full-area game tiles, loading visibility, disabled guests, fullscreen,
  odd-size restoration (1,599 × 899 pixels), and main-only visibility after world exit. Native
  validation now includes owner and overlay geometry in stability detection to avoid reading
  halfway through a fullscreen transition.
- The final unattended Fabric fixture passed both worlds, forced timeout/retry, guest exit and
  fresh launch in the same world, fresh guest launches in the next world, routed controller
  input, and graceful session shutdown (`SPLITSCREEN_SMOKE PASS`). An earlier attempt stopped
  on a transient shared `version_manifest_v2.json` file lock; the clean rerun passed.
- Cross-monitor DPI transitions still need manual verification. Tests used the available 125%
  desktop scale. The new test project's first restore could not retrieve NuGet vulnerability
  metadata in the restricted environment (NU1900); packages restored from the local cache.
