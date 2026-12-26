# Splitscreen Ultimate

Local splitscreen multiplayer for **Minecraft Java Edition**. Each local player runs a separate Minecraft instance, and a Windows desktop launcher embeds the game windows in one window with layouts for up to four players.

This repository contains three independently built components:

| Component | Source | Responsibility |
| --- | --- | --- |
| Simple Controller Support | [simple_controller_support](simple_controller_support/) | Standalone Fabric/NeoForge controller mod: gameplay input, bindings, virtual cursor, menus, and on-screen keyboard. |
| Splitscreen Ultimate launcher | [Splitscreen Ultimate](Splitscreen%20Ultimate/) | Windows desktop app: process launching, window embedding, resizing, and layouts. |
| Splitscreen Ultimate mod | [splitscreen_ultimate](splitscreen_ultimate/) | Fabric/NeoForge client mod: controller ownership, player sessions, guest input routing, and automatic local world joins. |

Simple Controller Support works independently of the launcher and splitscreen mod. Its source and [integration API documentation](simple_controller_support/API.md) live in its own folder.

## Status

The integrated project is a four-player prototype. Build targets are Minecraft 1.21.1 (Fabric and NeoForge) and 1.16.1 (Fabric). The launcher can create configurations and import CurseForge `.zip` or Modrinth `.mrpack` archives for these targets. See [validation results and remaining manual checks](validation/RESULTS.md).

## Install and update on Windows

Download `SplitscreenUltimate-<version>-Setup.exe` from [GitHub Releases](https://github.com/Tsapper/Splitscreen-Ultimate/releases) and run it. The Inno Setup wizard lets you choose the installation directory and whether to create a desktop shortcut. Its default is `%LOCALAPPDATA%\Programs\Splitscreen Ultimate`. This is a per-user installation, so the chosen directory must be writable by your Windows account. The installer includes .NET and both first-party mods for Fabric and NeoForge. Minecraft, Java and any missing third-party mod dependencies are downloaded when launching an instance.

The installed launcher checks for updates each time it starts using NetSparkle. Choose **Update and restart** to download the signed installer and upgrade the existing installation, or **Later** to continue playing. Updates reuse the directory selected at installation and restart the launcher when complete. Each update includes the matching controller and splitscreen mod builds. The next time an instance starts, its first-party mod files are brought into sync with the installed application, including imported modpacks.

Profiles, instance configurations, saves, mods and logs are stored under `%LOCALAPPDATA%\SplitscreenUltimateData`, separate from the application installation. This directory also survives uninstalling and reinstalling the application. Old first-party JARs replaced in an instance are retained in its `splitscreen-mod-backups` directory.

If you previously ran the launcher from a source checkout, close both launchers and copy `profiles.json`, `profiles/`, `instances.json`, `minecraft/` and `launcher-logs/` from the checkout's `Splitscreen Ultimate/` directory to `%LOCALAPPDATA%\SplitscreenUltimateData` before starting to use the installed launcher. Copy only files that exist, and use an empty destination to avoid overwriting existing installed data. The development launcher continues using its original checkout data.

If you installed the earlier experimental Velopack setup, close it and run the new Inno Setup installer once. Both use the same data directory, so the new launcher can open the previous profiles and instances. You can remove the older Velopack application through Windows Settings before installing the new one.

## Create an installer release

On Windows with PowerShell 7, the .NET 10 SDK, a compatible JDK and Inno Setup installed, run from the repository root:

```powershell
& 'Splitscreen Ultimate/Packaging/Build-Installer.ps1' -Version 1.0.0
```

This builds both mods, runs the launcher tests, publishes a self-contained Windows x64 build and creates the installer and signed NetSparkle appcast in `out/installer/inno-releases/<version>/`. Use `-CompilerPath` to specify an alternative `ISCC.exe` if needed.

For GitHub distribution, commit the release code and push a new `vMAJOR.MINOR.PATCH` tag. The [release workflow](.github/workflows/release.yml) builds and publishes a stable GitHub Release with the full installer, `appcast.xml`, and its signature. Each release must use a new, increasing version number. The GitHub public release assets provide the update feed, so users need no GitHub credentials.

If a tag push does not start a workflow run, open [Release Windows installer](https://github.com/Tsapper/Splitscreen-Ultimate/actions/workflows/release.yml), select **Run workflow** on `main`, and enter the existing tag. The workflow builds the tagged commit directly.

NetSparkle verifies the appcast and installer using the Ed25519 public key in `Packaging/UpdatePublicKey.txt`. The GitHub Actions secret `NETSPARKLE_PRIVATE_KEY` holds the matching private key. Local builds use `SPARKLE_PRIVATE_KEY` from the environment or the ignored `out/update-signing/NetSparkle_Ed25519.priv` file. Preserve a secure backup of this private key for future releases. Windows Authenticode signing is currently unconfigured.

## Build and run

Install the .NET 10 SDK and a JDK 21 or newer supported by the bundled Gradle wrappers. In PowerShell, run these commands from the repository root:

```powershell
.\Build-Mods.ps1

Push-Location 'Splitscreen Ultimate'
dotnet build 'Splitscreen Ultimate.csproj'
dotnet run --project 'Splitscreen Ultimate.csproj'
Pop-Location
```

The script builds all cataloged targets, publishing the controller artifacts before building the matching splitscreen mod. Use `.\Build-Mods.ps1 -Minecraft 1.16.1` to build one Minecraft version. The development launcher uses the corresponding staged workspace JARs. Initial launch downloads Minecraft, the selected loader, and Java runtime files as needed (Java 17 for 1.16.1, Java 21 for 1.21.1). New targets and their dependencies are defined in [minecraft-targets.json](minecraft-targets.json).

Choose a profile and select a saved instance or **Import modpack**. After Minecraft starts, press A on a controller to claim player one. Additional unassigned controllers pressing A can join the main player's singleplayer world. Closing the host world closes the guest processes.

See [PROTOTYPE.md](PROTOTYPE.md) for setup, controls, build order, IPC contracts, tests, and limitations. Game downloads, player directories, saves, logs, and build outputs stay local and are excluded from Git.
