using System;
using System.IO;
using System.Reflection;
using Microsoft.Win32;
using NetSparkleUpdater;
using NetSparkleUpdater.Enums;
using NetSparkleUpdater.SignatureVerifiers;

namespace Splitscreen_Ultimate.Launching;

internal static class LauncherUpdates
{
    private const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\SplitscreenUltimate.Inno_is1";
    private const string AppCast = "https://github.com/Tsapper/Splitscreen-Ultimate/releases/latest/download/appcast.xml";

    public static string Version => typeof(LauncherUpdates).Assembly.GetName().Version!.ToString(3);

    public static bool IsInstalled()
    {
        if (!OperatingSystem.IsWindows() || !Directory.Exists(Path.Combine(AppContext.BaseDirectory, "bundled-mods"))) return false;
        using var key = Registry.CurrentUser.OpenSubKey(UninstallKey);
        if (key?.GetValue("InstallLocation") is not string installedPath) return false;
        return string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(installedPath)),
            Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory), StringComparison.OrdinalIgnoreCase);
    }

    public static SparkleUpdater Create(Action close)
    {
        using var resource = typeof(LauncherUpdates).Assembly.GetManifestResourceStream("SplitscreenUltimate.UpdatePublicKey")
            ?? throw new InvalidOperationException("The release update public key is missing.");
        using var reader = new StreamReader(resource);
        var manager = new SparkleUpdater(AppCast, new Ed25519Checker(SecurityMode.Strict, reader.ReadToEnd().Trim())) {
            UIFactory = null,
            CheckServerFileName = false,
            RelaunchAfterUpdate = false,
            // Inno Setup remembers the user's chosen directory under the fixed AppId.
            CustomInstallerArguments = "/SP- /SILENT /SUPPRESSMSGBOXES /NORESTART /CURRENTUSER /UPDATE"
        };
        manager.CloseApplication += () => close();
        return manager;
    }
}
