# Splitscreen Minecraft architecture

## Goal and component boundaries

Bring local splitscreen multiplayer to Minecraft Java Edition by running separate Minecraft instances and embedding their windows in one desktop window. This is a multi-process design: each local player has their own Minecraft instance. Do not assume multiple local players will be rendered inside one Minecraft client.

The project has three components:

1. **Simple Controller Support** (`simple_controller_support/`): the basic client-side controller support mod. It handles gamepad discovery/polling, gameplay input, bindings, virtual cursor, menus, and on-screen keyboard. It works standalone and exposes `tsapper.simple_controller_support.api.ControllerSupport` for explicit per-instance controller selection and immutable input snapshots.
2. **Splitscreen Ultimate** (`Splitscreen Ultimate/`): the .NET desktop launcher and window host. It launches Minecraft processes and nests their windows inside one app window. It owns process launching, native window embedding, resizing, and layout. It must communicate bidirectionally with the splitscreen mod.
3. **Splitscreen Ultimate mod** (`splitscreen_ultimate/`): a Fabric/NeoForge client mod depending on Simple Controller Support through target-qualified local Maven artifacts. In launcher sessions the main instance coordinates up to four local players, reserves controllers, requests guest processes, forwards their input, hosts singleplayer worlds privately, and coordinates LAN joins and visibility with the app.

## Minecraft targets and builds

`minecraft-targets.json` is the shared catalog of Minecraft versions, Java runtimes, loaders and pinned third-party dependencies. The first targets are Minecraft 1.21.1 Fabric and NeoForge (Java 21) and Minecraft 1.16.1 Fabric (Java 17). 1.16.1 is the only planned pre-1.20 target. Modern Minecraft remains the baseline source and development target.

Both mods have shared `common` code and modern Architectury loader modules. The legacy Fabric build uses matching source replacements in `versions/1.16.1/fabric/src/main` and the shared code, with small compile-time import adaptations for legacy Minecraft types. The legacy runtime uses Fabric API and a few vanilla mixins for lifecycle/render hooks. Java 17 on that target lets it share records, switch expressions and other language features with current builds. Modern per-version source overrides can live in `versions/<minecraft>/<module>/src/main`. Keep version changes at game integration boundaries.

Gradle defaults to 1.21.1. `'-PtargetMinecraft=<version>'` selects one Minecraft version and its supported loaders. Maven artifact IDs include the Minecraft version, so builds cannot overwrite or consume a different game's controller artifacts. The consumer resolves the matching Maven coordinate and supplies the resulting JAR to Loom by file, allowing content changes to invalidate its remap cache. Each build stages its runtime JAR under `build/targets/<minecraft>/<loader>/runtime`. Run `./Build-Mods.ps1` from the root to build and publish all controller targets in dependency order and build the splitscreen mods.

## Required communication

The intended integration is:

```text
.NET launcher/window host <--> Splitscreen mod <--> Simple Controller Support
     separate process          inside Minecraft     inside Minecraft
```

- App <-> splitscreen mod: bidirectional inter-process communication for session coordination and instance lifecycle, including requests to launch a new instance when a player is added and the corresponding status/results.
- Splitscreen mod <-> controller mod: an in-process mod integration for controller assignment and the controller information/state needed to coordinate it.
- The splitscreen mod decides controller ownership; the controller mod applies the assignment to input for its instance; the app performs requested process/window operations.
- Keep these responsibilities separate. Preserve standalone controller behavior when the splitscreen mod is absent.
- In coordinated splitscreen, one physical controller should control only its assigned instance. Automatic fallback to another player's controller must not defeat an explicit assignment.
- Player one can use the physical keyboard and mouse in Minecraft menus and gameplay, including while a controller is assigned or disconnected. The launcher restores keyboard focus to the main game when no modal menu is open. Guests remain controller-only.
- Keep player, instance, and controller identities distinct. Account for startup, reassignment, disconnection, and release of held input when designing the integration.

## Prototype integration contract

- Each profile saves its own sound settings. Guest clients mute Minecraft's Music category locally during play.
- The launcher starts exactly one main instance. JVM properties under `splitscreen.` identify session, instance, slot, main/guest role, IPC port/token, and initial controller routing ID. The main role is explicit, never inferred from launch order. See `PROTOTYPE.md` for exact properties and protocol.
- The main mod instance owns player/controller reservations. The first controller A claims player one; other A presses launch/reclaim guests, up to four. Guests receive controller samples through main -> launcher -> guest routing; session routing IDs are passed at launch, while hardware UUIDs/GLFW slots remain process-local.
- Simple Controller Support 1.2.0 supplies generic external gamepads and physical-input gating, with unchanged standalone defaults. It owns no session/IPC code. The splitscreen mod consumes its common/platform artifacts using group-filtered `mavenLocal()` and required loader metadata.
- Version 6 IPC is bounded UTF-8 newline-delimited JSON over authenticated IPv4 loopback TCP. The launcher validates per-instance tokens and reported HWND process ownership. Launch requests have correlation IDs. A world generation and guest join attempt identify join results, activation, and input routed to a guest. Session input epochs fence modal suspension/resumption and reject stale controller samples.
- The launcher UI publishes active guest routes after embedding and gate acknowledgment. Each IPC connection has a dedicated buffered reader and a dedicated writer with a bounded queue. The main client's reader forwards controller samples using the published routes while the UI checks windows or updates layout.
- The launcher owns persistent named profiles (`profiles.json`) and their active-instance reservations. Startup selects a profile, then a saved Minecraft configuration (`instances.json`), then explicitly launches the main client. Saved configurations are distinct from running `PlayerInstance` processes. All local players in a session use the same immutable configuration snapshot, prepared loader profile, and game directory. Each new guest selects only a profile before launch. `profileSelected`/`profileAccepted` install the chosen private-login name in the main mod before starting a guest. Reclaiming an existing player retains its profile. The default configuration preserves `Splitscreen Ultimate/minecraft/game`. Added and imported configurations use `minecraft/instances/<configuration-id>/game`. Each profile stores Minecraft and controller settings under `profiles/<profile-id>/`. The main client sends changes to seven video settings over IPC. Guests save those changes locally and can override them.
- The instance library creates and imports configurations for the cataloged Minecraft/loader combinations. Before starting an imported instance, the launcher checks required JARs using loader metadata, preserves compatible third-party pack versions, and stages missing dependencies. Each client disables vanilla beginner tutorials when loading its profile. The Splitscreen Ultimate JAR declares the expected IPC protocol in loader metadata. CurseForge references require an approved API key.
- Windows releases use an Inno Setup wizard with a user-selectable application directory and NetSparkle updates from signed GitHub Release appcasts. Silent upgrades reuse the existing per-user installation directory. The installer bundles both first-party mods under `bundled-mods/<minecraft>/<loader>`, including the old Fabric API for 1.16.1. Installed builds keep profiles, instances, Minecraft data and logs under `%LOCALAPPDATA%\SplitscreenUltimateData`, outside the application directory. Before starting any selected instance, an installed launcher stages its bundled first-party JARs and verifies compatibility; replaced JARs are archived outside the active mods directory. Compatible third-party pack dependencies are retained. Development builds continue using workspace data and artifacts. Update prompts occur before starting any game process.
- Launcher pages and modal menus share reusable Avalonia controls and SDL3 XYFocus navigation. Startup menus are ordinary launcher pages; in-game menus use focus-taking overlays. Modal input gates release held input in every client, disable physical input, and suppress claims/routing until dismissed. SDL device IDs stay local to launcher UI; main-mod controller ownership is unchanged. Transient player-status notifications preserve game focus; there is no persistent status bar.
- Guests start hidden and disabled. After Minecraft startup they can join the active private IPv4 loopback world. The launcher displays their loading screen as soon as they start connecting and activates controller input after successful entry. An independent guest departure closes that Minecraft process. When the host leaves a world, the launcher hides guests and the mod disconnects them. The same processes, profiles and controller assignments carry over automatically to the next world. Fully exiting the main Minecraft client or losing its IPC connection shuts down guests and closes the launcher. Once a guest process exits, A can launch a fresh guest while the main client is running. Only the launcher window goes fullscreen. Optional Open to LAN opens a separate listener.

These contracts are implemented as a prototype, not a persistent hardware-identity mapping. See `simple_controller_support/API.md` and `PROTOTYPE.md` for contracts, limitations, build order, and runtime testing. Never use GLFW slots or connection UUIDs as shared hardware identifiers.

## Current implementation and gaps

- Controller mod: Minecraft target-specific client integration with one primary `ControllerContext` per process. Standalone preference/fallback is the default; the public API also supports strict connection assignment and disabled controller input. Assignment changes release held input and require neutral input before handover. Missing assignments never fall back or automatically bind a replacement connection. Session-wide ownership is not enforced by this local API.
- Desktop app: Avalonia on .NET `10.0`, Win32 embedding, CmlLib/Fabric/NeoForge launching, authenticated session IPC, persistent profiles and Minecraft configurations, one initial player process, dynamic four-player layouts, and graceful shutdown. Startup navigation is separate from process launching. Launcher-owned overlays provide a non-activating player-status notification queue and focus-taking modal profile picker/on-screen keyboard. Plain instances use the default Fabric target. Imported packs retain their selected loader and permit name and per-player memory edits. Native runtime remains Windows-only.
- Splitscreen Ultimate mod: shared session logic with Minecraft-version-specific game integration. Implements main-instance coordination, join reservations, guest input, private-world TCP hosting, LAN extension, and a main-menu status panel. The launcher offers in-world retry. Without launcher session properties the mod performs no automation. Every target uses the same session protocol.

## Working in this workspace

- [AGENTS.md](AGENTS.md) contains workspace-wide instructions. Each component also has a short `AGENTS.md`.
- [Controller architecture](simple_controller_support/ARCHITECTURE.md) covers input flow, conventions, build commands, and runtime mixin validation. See [API.md](simple_controller_support/API.md) for the public controller integration contract.
- [Launcher architecture](<Splitscreen Ultimate/ARCHITECTURE.md>) covers the desktop source map, commands, and current limitations.
- [Splitscreen mod architecture](splitscreen_ultimate/ARCHITECTURE.md) covers session coordination, build commands, and integration boundaries. Build both loaders from that directory with `./gradlew build`.
- [PROTOTYPE.md](PROTOTYPE.md) covers build order, session protocol, runtime workflows and testing.
- Run build commands from their component directory. The workspace root is one Git repository containing three separate build projects; component directories must not contain nested Git repositories.
- Keep player-specific input state scoped to its player/client context. One context per Minecraft process is consistent with this design; multiple players do not require multiple contexts inside a single client.
- When implementing integration, update the relevant component architecture, this map and any affected protocol/API documentation with the agreed contracts.
- Clearly distinguish working behavior from plans.
