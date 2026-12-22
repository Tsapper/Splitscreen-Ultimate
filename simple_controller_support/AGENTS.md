# Simple Controller Support

Read [../AGENTS.md](../AGENTS.md) for workspace rules, including when opened independently. Use [ARCHITECTURE.md](ARCHITECTURE.md) for the input flow and source map. See [API.md](API.md) for public controller integration contracts.

Client-side Minecraft 1.21.1 mod using Java 21, Architectury, Fabric and NeoForge, with a Java 17 Fabric-only 1.16.1 target. Keep shared logic in `common` and legacy game adapters in `versions/1.16.1/fabric`.

- Preserve standalone selection and input behavior. Explicit assignments never fall back. Keep per-player state in `ControllerContext` and release held input across assignment changes.
- Keep the API generic and client-thread-only. Session coordination, launcher IPC and cross-process routing belong in the splitscreen mod.
- Put mixins in the client section of `simple_controller_support.mixins.json` with the `scs$` prefix. Check exact vanilla signatures and validate changed mixins at runtime on both loaders. See architecture for the local vanilla source reference.
- User-facing strings belong in `assets/simple_controller_support/lang/en_us.json`.

## Commands

Run from this directory.

- Build both loaders: `./gradlew build`
- Publish for the splitscreen mod: `./gradlew build publishToMavenLocal`
- Tests: `./gradlew :common:test`
- Dev clients: `./gradlew :fabric:runClient` or `./gradlew :neoforge:runClient`

Use `.\gradlew.bat` on Windows with `'-PtargetMinecraft=1.16.1'` for the legacy target (use `:fabric:test` there). JARs are in `build/targets/<minecraft>/<loader>/libs`.
