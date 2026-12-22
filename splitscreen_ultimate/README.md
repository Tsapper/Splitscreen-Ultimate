# Splitscreen Ultimate mod

Client-side mod for Minecraft 1.21.1 Fabric/NeoForge (Java 21, Architectury) and 1.16.1 Fabric (Java 17). The build setup and source conventions follow the sibling Simple Controller Support project.

This project implements session coordination, controller assignment, and communication with the desktop app.

The intended integration is:

```text
.NET launcher/window host <--> Splitscreen Ultimate mod <--> Simple Controller Support
```

Each local player runs in a separate Minecraft process. The desktop app manages processes and windows. This mod coordinates sessions, and Simple Controller Support handles input.

## Development

Install a JDK compatible with the Gradle wrapper and Java 21 compilation, and set `JAVA_HOME`. Run commands from this directory:

```powershell
.\gradlew.bat build
.\gradlew.bat :fabric:runClient
.\gradlew.bat :neoforge:runClient
.\gradlew.bat '-PtargetMinecraft=1.16.1' build
```

Loader JARs are generated in `build/targets/<minecraft>/<loader>/libs`. Install the matching Simple Controller Support JAR and required dependencies listed in the root target catalog. Build and publish the controller artifact before building this project; `../Build-Mods.ps1` builds all targets in order.

See [ARCHITECTURE.md](ARCHITECTURE.md) for architecture and [AGENTS.md](AGENTS.md) for contribution guidance.
