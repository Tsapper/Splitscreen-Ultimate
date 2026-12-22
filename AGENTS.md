# Splitscreen Minecraft

Minecraft Java local splitscreen uses one Minecraft process per player, up to four. The target catalog is `minecraft-targets.json`: 1.21.1 Fabric/NeoForge (Java 21) and the sole legacy target, 1.16.1 Fabric (Java 17).

## Components

- `simple_controller_support/`: standalone controller input, bindings, cursor and keyboard. Exposes the generic ControllerSupport API.
- `Splitscreen Ultimate/` (.NET 10, Avalonia, Windows): launcher, process lifecycle, IPC routing, window embedding and layout.
- `splitscreen_ultimate/`: main-client session coordination, controller reservations, guest input routing and world joins.

The splitscreen mod owns controller assignment, the controller mod applies it, and the launcher executes process/window requests. Preserve standalone controller support. Explicit assignments must never fall back. Keep player, process and controller identities distinct. Connection UUIDs and GLFW slots are process-local. Player one retains physical keyboard/mouse when input is ungated; guests are controller-only.

## Context and documentation

- Read the relevant component's `AGENTS.md`. Consult its `ARCHITECTURE.md` before exploring unfamiliar code.
- Read [ARCHITECTURE.md](ARCHITECTURE.md) for cross-component design and lifecycle. Consult [PROTOTYPE.md](PROTOTYPE.md) for protocol, launch, installation and integration testing. Use `simple_controller_support/API.md` for the controller API.
- Load only sections relevant to the task. Use targeted source searches. Avoid unrelated components, generated builds, Gradle caches, downloaded Minecraft files, player data and logs unless needed for the issue.
- Update the relevant architecture and contract documents when behavior changes. Keep instruction files short and distinguish implemented behavior from plans.

Run commands from their component directories. The workspace is one Git repository with three separate build projects. Select a target with `'-PtargetMinecraft=1.16.1'`; the default is 1.21.1. Publish the controller artifacts for the matching target before building the dependent splitscreen mod. From the root, `./Build-Mods.ps1` builds the full catalog.
