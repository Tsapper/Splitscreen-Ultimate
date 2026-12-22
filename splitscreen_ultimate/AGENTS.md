# Splitscreen Ultimate mod

Read [../AGENTS.md](../AGENTS.md) for workspace rules, including when opened independently. Use [ARCHITECTURE.md](ARCHITECTURE.md) for session lifecycle, source ownership, input gating and runtime compatibility. See [../PROTOTYPE.md](../PROTOTYPE.md) for IPC and integration testing.

Client-side Minecraft 1.21.1 mod using Java 21, Architectury, Fabric and NeoForge, with a Java 17 Fabric-only 1.16.1 target. Keep session coordination shared and version-specific game integration in `versions/1.16.1/fabric`.

- The main client owns reservations, controller assignments and world coordination. Keep launcher operations in the desktop app and input implementation in Simple Controller Support.
- Depend on Simple Controller Support via group-filtered local Maven and required loader metadata. Publish its common and both platform artifacts first. Never shade its classes.
- Keep both loaders' IPC protocol metadata aligned. Preserve explicit roles, IPv4 loopback, launch correlation, world/join generations and input epochs. The mod remains passive without session properties.
- Keep loader entrypoints thin and initialize sessions on the first client frame. Put client mixins in the client section with the `su$` prefix. Verify exact targets and run both loaders after mixin changes.
- User-facing strings belong in `assets/splitscreen_ultimate/lang/en_us.json`.

## Commands

Run from this directory.

- Build both loaders: `./gradlew build`
- Tests: `./gradlew :common:test`
- Dev clients: `./gradlew :fabric:runClient` or `./gradlew :neoforge:runClient`

Use `.\gradlew.bat` on Windows with `'-PtargetMinecraft=1.16.1'` for the legacy target (use `:fabric:test` there). Build the matching controller artifact first.
