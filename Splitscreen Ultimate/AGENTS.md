# Splitscreen Ultimate launcher

Read [../AGENTS.md](../AGENTS.md) for workspace rules, including when opened independently. Use [ARCHITECTURE.md](ARCHITECTURE.md) for the source map, session lifecycle, UI, installation and runtime checks.

The launcher owns process lifecycle, native windows, IPC routing and layout. The main splitscreen mod owns controller reservations and world/player decisions.

- Keep types in their owning folder/namespace; only app bootstrap stays at the project root.
- Saved configurations, profiles and running instances have distinct identities. Guests share the selected immutable configuration and game directory.
- Honor input gates, epochs, guest readiness and HWND ownership. Keep physical keyboard focus on the main game when ungated; guests remain controller-only. Never log IPC tokens.
- Preserve player data. Avoid scanning `minecraft/`, `launcher-logs/`, `profiles.json`, `instances.json`, `bin/`, `obj/` and `.vs/` unless relevant.
- Keep signing keys outside source control.

## Commands

Run from this directory (Windows, .NET 10).

- Build: `dotnet build "Splitscreen Ultimate.csproj"`
- Run: `dotnet run --project "Splitscreen Ultimate.csproj"`
- Tests: `dotnet run --project Tests/Prototype.Tests.csproj`
- Native overlay tests: `dotnet run --project Tests/NativeOverlay/NativeOverlay.Tests.csproj`

See [../PROTOTYPE.md](../PROTOTYPE.md) for IPC and four-client runtime validation.
