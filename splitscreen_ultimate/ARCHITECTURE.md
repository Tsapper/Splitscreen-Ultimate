# Splitscreen Ultimate mod architecture

See [../ARCHITECTURE.md](../ARCHITECTURE.md) for the cross-component architecture and [AGENTS.md](AGENTS.md) for component instructions. Run commands from this directory.

## Project

Client-side Minecraft **1.21.1** mod built with Architectury, Fabric and NeoForge (Java 21), with a Fabric-only **1.16.1** build (Java 17). Minecraft target definitions and mappings match `../simple_controller_support/`.

Session state, IPC, reservations and controller routing are shared. `SessionGame` centralizes Minecraft-dependent lifecycle, rendering, joining and world APIs. The legacy source replacements use Fabric lifecycle/render events and 1.16.1 mixin signatures. Its private login bypass remains limited to an expected name on the private loopback listener.

## Current implementation

This is a four-local-player prototype. In launcher sessions the main instance owns controller reservations, launches/reclaims players on A, forwards guest input through launcher IPC, opens host worlds on loopback, and automatically coordinates guest joins. Guests remain hidden/disabled outside a host world. The main menu shows launch/readiness/world counts and player status. Failed guest joins can be retried in the launcher while the world is open. Without session launch properties the mod remains passive. Read `../PROTOTYPE.md` for setup/contracts and testing limitations.

## Component boundaries

- This mod coordinates sessions and controller-to-instance assignments and communicates bidirectionally with the desktop app.
- `../simple_controller_support/` owns gamepad polling, input, bindings, virtual cursor, menus, and on-screen keyboard. Keep it usable standalone.
- `../Splitscreen Ultimate/` is the separate .NET launcher/window host. It owns process launching, window embedding, layout, and resizing.
- Splitscreen uses one Minecraft process per local player. Keep player, instance, and controller identities distinct; keep client-specific state within its owning context.
- This mod depends on Simple Controller Support 1.2.0 through group-filtered `mavenLocal()`. Publish the common/Fabric/NeoForge artifacts from that component before building this one. Common integration uses its common artifact; platform builds use matching runtime artifacts and required loader metadata. Do not shade controller-mod classes.
- The main instance owns reservations and controller routing; the launcher owns process/window operations and IPC routing. Local physical connection UUIDs never leave the main instance. Session routing IDs identify guest input streams, which feed generic external controllers through the controller API.
- Assignments never fall back. Player one can use keyboard/mouse in menus and gameplay whenever session input is ungated, even with an assigned controller. Controller disconnection releases input and retains the player slot/process. An unassigned controller pressing A reclaims the lowest slot without a controller. An independent guest departure shuts down that process and frees its reservation when the launcher confirms exit. Host world changes retain reservations. A first controller A claims player one's controller. Four includes the main player and pending launches.

## Startup and session contracts

- On both Minecraft targets, `OptionsMixin` returns zero from `Options.getSoundSourceVolume` for `SoundSource.MUSIC` when `LaunchConfig.guest()` is true. This applies from startup through shared settings reloads. The saved music volume still controls playback for player one.
- Keep the Fabric `splitscreen:ipc_protocol` custom field and NeoForge `modproperties.splitscreen_ultimate.ipc_protocol` value aligned with the implemented IPC version. The launcher reads these fields before launching imported packs, including when older JARs share the current mod version.
- Use IPv4 loopback for the launcher IPC connection, automatic private-world bind, and guest joins. NeoForge can prefer IPv6 for the JVM's default loopback address. The optional public LAN listener uses its own binding.

- `LaunchConfig` reads `splitscreen.session`, `instance`, `slot`, `role`, `port`, `token`, `profileDirectory`, and `controller` JVM properties. Role is explicit; controller is a routing ID, not a GLFW slot/hardware UUID. See `../PROTOTYPE.md` for version 5 JSON protocol.
- The launcher persists/reserves profiles and sends `profileSelected` with slot/request/profileId/name before guest launch. The main mod validates the pending reservation, installs the private-login name, then returns `profileAccepted`. Never reconstruct guest names from slots. `guestExited` includes the launch request so stale exits cannot remove a replacement. Controller reclaim keeps the current profile.
- `InputGate` separates session modal suspension from guest world readiness. Every client begins gated; launcher `inputGate`/`inputGateApplied` exchange monotonic epochs. Suspension releases controller/physical input and mouse capture, clears external samples, and prevents new claims/routing while discovery/disconnection tracking continues. The main blocks locally as soon as it requests a guest. Restore only its explicit assignment or an active joined guest, with neutral handover; input messages must carry the current epoch.
- `GameRendererSessionMixin` suppresses only vanilla's automatic focus-loss pause while a launcher modal, guest, or controller-assigned main is active. This prevents hidden pause menus during intentional focus handoffs. Manual pause and passive/standalone behavior are unchanged. Keep the redirect target checked on both loaders.
- Fabric client entrypoints run before Minecraft finishes initializing its thread/window. `MinecraftSessionMixin` bootstraps session state at the first `runTick` HEAD with priority 1100, before Simple Controller Support's first input poll. Do not move controller API calls back into client entrypoints.
- `MinecraftSessionMixin` redirects guest Options to controller controls with the original parent. `OptionsMixin` intercepts Minecraft's file reader and writer before session bootstrap. `ProfileOptions` overlays personal controls at load, separates the vanilla save into profile and shared fields, and commits shared settings only on the main client. Existing installation controls seed new profiles. Guests apply changed shared fields through vanilla loading after IPC notifications. `OptionEffects` handles screen-specific refreshes and legacy rendering and sound updates.
- IPC uses bounded background socket IO over authenticated IPv4 loopback; messages marshal onto the client thread. World generations and per-guest attempts reject stale join results and activation/input. Request IDs correlate launches. Guest input streams expire after 500 ms and require neutral input on recovery.
- The private host uses `publishServer` with a loopback-only bind and suppressed advertisement. The pause menu still offers Open to LAN, adding a separate network-facing listener and advertisement. Expected offline guest names bypass authentication only on the private listener's port; do not globally disable authentication.
- Guest native windows start hidden before `glfwCreateWindow`; registration reports the Win32 HWND. After initial resource loading, the guest signals readiness to connect. The launcher displays the tile when the guest starts connecting and enables routed controller input after successful world entry. Join failures and timeouts cancel the connection and leave the process available for retry in that world. On `leaveWorld`, guests clear input, cancel the old connection and return to a waiting screen. The same clients automatically join the next world. The main client confirms a guestLeft report only for the world it still hosts, so a host shutdown can supersede guest disconnections. Guests keep keyboard/mouse input gated. Fullscreen requests go to the launcher in coordinated sessions.
- NeoForge replaces the vanilla window-creation call with its early-window provider. The pre-create visibility hook is therefore optional (`require=0`); a required constructor TAIL hook hides reused guest windows. The current launcher installs Fabric, so NeoForge's earlier bootstrap splash is not part of launcher guest startup.
- Common compilation pins Mixin annotations to `0.15.2+mixin.0.8.7` on its compile classpath. New Fabric Mixin serializes `Redirect.at` as an array; NeoForge 1.21.1's bundled MixinExtras 0.5.3 requires the older single-annotation form. Do not remove this compatibility pin without rerunning both loaders.
- `GlfwActiveWindowGuard` guards only the current GLFW DLL's GetActiveWindow import. When the active top-level window contains the focused game child, report this process's game HWND; otherwise reject foreign HWNDs. Win32 parenting joins input queues; without this guard GLFW can dereference another JVM's window property and crash. It is installed only in launcher sessions, not in passive/standalone use.

## Commands

- Build both modern loaders: `./gradlew build` (Windows: `.\gradlew.bat build`). Build legacy Fabric with `'-PtargetMinecraft=1.16.1'`. Output JARs: `build/targets/<minecraft>/<loader>/libs` and staged JARs under `runtime`.
- Run Fabric: `./gradlew :fabric:runClient`.
- Run NeoForge: `./gradlew :neoforge:runClient`.
- Run directories: `fabric/run` and `neoforge/run`.
- Tests: `./gradlew :common:test` (included in build) covers main reservation/capacity/reconnect/launch-correlation logic. A build alone does not prove runtime mixin compatibility. Launcher smoke fixture and manual hardware checks are described in `../PROTOTYPE.md`.
- The opt-in `splitscreen.smoke.play` fixture drives four simulated pads through the regular controller API for five minutes. `PlayTrace` correlates host sample timestamps, launcher receipt, guest socket receipt, game-thread application and camera movement in each process. See `../PROTOTYPE.md` for the launcher command.

## Architecture and conventions

- Shared logic belongs in `common/src/main/java/tsapper/splitscreen_ultimate`.
- `SplitscreenUltimateMod` holds `MOD_ID`, `LOGGER`, and loader-neutral setup.
- Loader setup belongs in `client/SplitscreenUltimateModClient`; runtime sessions belong in `client/session`. NeoForge uses `enqueueWork`, but actual session/API initialization is consistently deferred to the first frame on both loaders.
- Platform modules contain thin entrypoints only. Keep client classes out of loader-neutral initialisation.
- Future mixins belong in the `client` section of `splitscreen_ultimate.mixins.json`; use the `su$` handler/accessor prefix. Check exact Minecraft signatures before adding mixins and launch both loaders after changing them (`defaultRequire` is 1).
- Future user-facing strings belong in `assets/splitscreen_ultimate/lang/en_us.json`.
- Update this file, the workspace architecture and relevant protocol/API documentation when integration contracts or implemented behavior change.
