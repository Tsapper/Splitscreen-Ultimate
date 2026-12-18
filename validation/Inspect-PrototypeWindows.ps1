param([int]$Seconds = 90)
$ErrorActionPreference = 'Stop'
Add-Type -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
public static class PrototypeWindowInspection {
    public delegate bool EnumCallback(IntPtr hwnd, IntPtr parameter);
    [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] public struct Point { public int X, Y; }
    public record Info(int Pid, bool Visible, bool Enabled, int Left, int Top, int Width, int Height, bool FillsHost, string Geometry,
        IntPtr Root, int SurfaceLeft, int SurfaceTop, int SurfaceWidth, int SurfaceHeight);
    public record OverlayInfo(bool Visible, bool AboveOwner, bool NonActivating, bool ToolWindow, bool Topmost,
        int Left, int Top, int Width, int Height);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr parent, EnumCallback callback, IntPtr parameter);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref Point point);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int count);
    [DllImport("user32.dll", EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder text, int count);
    public static List<Info> Inspect(int[] pids) {
        // GetWindowRect is DPI-virtualized. Use the same coordinates as the PerMonitorV2 launcher.
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try { return InspectWindows(pids); }
        finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }
    private static List<Info> InspectWindows(int[] pids) {
        var result = new List<Info>();
        EnumCallback inspect = (hwnd, parameter) => {
            GetWindowThreadProcessId(hwnd, out int pid);
            if (Array.IndexOf(pids, pid) < 0) return true;
            var text = new StringBuilder(128); GetClassName(hwnd, text, 128);
            GetWindowRect(hwnd, out Rect r);
            if (text.ToString().StartsWith("GLFW") && r.Right-r.Left > 100 && r.Bottom-r.Top > 100) {
                IntPtr parent = GetAncestor(hwnd, 1);
                int style = GetWindowLong(hwnd, -16);
                int exStyle = GetWindowLong(hwnd, -20);
                bool haveHost = GetWindowRect(parent, out Rect host);
                bool haveClient = GetClientRect(hwnd, out Rect client);
                bool fills = haveHost && haveClient && (style & unchecked((int)0xC0CF0000)) == 0x40000000 &&
                    (exStyle & 0x00040309) == 0 &&
                    host.Left == r.Left && host.Top == r.Top && host.Right == r.Right && host.Bottom == r.Bottom &&
                    client.Right == r.Right-r.Left && client.Bottom == r.Bottom-r.Top;
                string geometry = $"pid {pid} style {style:X8}/{exStyle:X8} child ({r.Left},{r.Top})-({r.Right},{r.Bottom}) host ({host.Left},{host.Top})-({host.Right},{host.Bottom}) client {client.Right}x{client.Bottom}";
                IntPtr root = GetAncestor(hwnd, 2);
                GetClientRect(root, out Rect surface);
                var origin = new Point(); ClientToScreen(root, ref origin);
                result.Add(new Info(pid, IsWindowVisible(hwnd), IsWindowEnabled(hwnd), r.Left, r.Top, r.Right-r.Left, r.Bottom-r.Top, fills, geometry,
                    root, origin.X, origin.Y, surface.Right, surface.Bottom));
            }
            return true;
        };
        EnumWindows((hwnd, parameter) => { inspect(hwnd, parameter); EnumChildWindows(hwnd, inspect, parameter); return true; }, IntPtr.Zero);
        return result;
    }
    public static List<OverlayInfo> InspectOverlays(IntPtr root) {
        IntPtr previous = SetThreadDpiAwarenessContext(new IntPtr(-4));
        try {
            var result = new List<OverlayInfo>();
            var order = new List<IntPtr>();
            EnumWindows((hwnd, parameter) => { order.Add(hwnd); return true; }, IntPtr.Zero);
            foreach (IntPtr hwnd in order) {
                if (GetWindow(hwnd, 4) != root) continue; // GW_OWNER, not native parenting
                var text = new StringBuilder(128); GetWindowText(hwnd, text, 128);
                if (!text.ToString().StartsWith("Splitscreen overlay:")) continue;
                GetWindowRect(hwnd, out Rect rect);
                int exStyle = GetWindowLong(hwnd, -20);
                // Walk native z-order instead of relying on EnumWindows snapshot ordering.
                bool above = false;
                for (IntPtr preceding = GetWindow(root, 3); preceding != IntPtr.Zero; preceding = GetWindow(preceding, 3))
                    if (preceding == hwnd) { above = true; break; }
                result.Add(new OverlayInfo(IsWindowVisible(hwnd), above,
                    (exStyle & 0x08000000) != 0, (exStyle & 0x00040080) == 0x80, (exStyle & 8) != 0,
                    rect.Left, rect.Top, rect.Right-rect.Left, rect.Bottom-rect.Top));
            }
            return result;
        } finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }
}
'@
function Assert-Overlay($VisibleWindows, $Overlays) {
    $first = $VisibleWindows[0]
    if ($Overlays.Count -ne 1) { throw "Expected one launcher-owned status overlay, found $($Overlays.Count)." }
    $overlay = $Overlays[0]
    if (-not $overlay.Visible -or -not $overlay.AboveOwner -or -not $overlay.NonActivating -or
        -not $overlay.ToolWindow -or $overlay.Topmost) { throw "Invalid overlay visibility/z-order/styles: $overlay" }
    if ($overlay.Left -ne $first.SurfaceLeft -or $overlay.Top -ne $first.SurfaceTop -or
        $overlay.Width -ne $first.SurfaceWidth -or $overlay.Height -le 0 -or $overlay.Height -ge $first.SurfaceHeight) {
        throw "Overlay does not cover the top of the game surface: $overlay"
    }
    $left = ($VisibleWindows | Measure-Object Left -Minimum).Minimum
    $top = ($VisibleWindows | Measure-Object Top -Minimum).Minimum
    $right = ($VisibleWindows | ForEach-Object { $_.Left + $_.Width } | Measure-Object -Maximum).Maximum
    $bottom = ($VisibleWindows | ForEach-Object { $_.Top + $_.Height } | Measure-Object -Maximum).Maximum
    if ($left -ne $first.SurfaceLeft -or $top -ne $first.SurfaceTop -or
        $right -ne $first.SurfaceLeft + $first.SurfaceWidth -or $bottom -ne $first.SurfaceTop + $first.SurfaceHeight) {
        throw 'Game tiles do not cover the entire launcher client area underneath the overlay.'
    }
}
$logPath = Join-Path $PSScriptRoot '../Splitscreen Ultimate/prototype-session.log'
$deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
$sawFour = $false
$sawHidden = $false
$sawLoadingTile = $false
$sawFullscreen = $false
$sawRestored = $false
$sawOddWidth = $false
$previous = ''
while ([DateTime]::UtcNow -lt $deadline) {
    $lines = Get-Content -LiteralPath $logPath
    $lastSession = ($lines | Select-String 'Session started' | Select-Object -Last 1).LineNumber
    $owners = @{}
    $sessionLines = $lines | Select-Object -Skip $lastSession
    $guestStates = @{}
    foreach ($line in $sessionLines) {
        if ($line -match 'Player ([1-4]) process (\d+) started') { $owners[[int]$Matches[2]] = [int]$Matches[1] }
        if ($line -match 'Player ([234]) (loading|joined|left or failed) generation') {
            $guestStates[[int]$Matches[1]] = $Matches[2]
        }
        if ($line -match 'World generation \d+, private port 0$') { $guestStates.Clear() }
    }
    if ($owners.Count -gt 0) {
        $windows = @([PrototypeWindowInspection]::Inspect([int[]]@($owners.Keys)))
        $visible = @($windows | Where-Object Visible)
        $overlays = if ($visible.Count) { @([PrototypeWindowInspection]::InspectOverlays($visible[0].Root)) } else { @() }
        # Include owner and overlay geometry in stability detection. Fullscreen can move
        # the owner/overlay before Minecraft's child HWNDs receive their new layout.
        $signature = ($windows | Sort-Object Pid | ForEach-Object { "$($owners[$_.Pid]):$($_.Visible):$($_.Enabled):$($_.Width)x$($_.Height):$($_.FillsHost):surface=$($_.SurfaceLeft),$($_.SurfaceTop),$($_.SurfaceWidth)x$($_.SurfaceHeight)" }) -join ' '
        $signature += ' overlay=' + (($overlays | ForEach-Object { $_.ToString() }) -join ',')
        if ($signature -ne $previous) { Write-Output $signature }
        if (@($visible | Where-Object { $_.FillsHost -and -not $_.Enabled -and $guestStates[$owners[$_.Pid]] -eq 'loading' }).Count) {
            $sawLoadingTile = $true
        }
        if ($signature -eq $previous -and $visible.Count -eq 4) {
            Assert-Overlay $visible @($overlays)
            $widths = $visible | Measure-Object Width -Minimum -Maximum
            $heights = $visible | Measure-Object Height -Minimum -Maximum
            if ($widths.Maximum - $widths.Minimum -gt 1 -or $heights.Maximum - $heights.Minimum -gt 1) { throw 'Four-player native tiles are unequal.' }
            if (@($visible | Where-Object { $owners[$_.Pid] -gt 1 -and $_.Enabled }).Count) { throw 'Guest native window accepts physical input.' }
            $misfit = @($visible | Where-Object { -not $_.FillsHost })
            if ($misfit.Count) { throw ("Embedded window mismatch: " + ($misfit.Geometry -join '; ')) }
            $a, $b, $c, $d = $visible | Sort-Object Top, Left
            if ($a.Left + $a.Width -ne $b.Left -or $c.Left + $c.Width -ne $d.Left -or
                $a.Top + $a.Height -ne $c.Top -or $b.Top + $b.Height -ne $d.Top) {
                throw ("Four-player tiles have a gap or overlap: " + ($visible.Geometry -join '; '))
            }
            $state = ($sessionLines | Select-String 'Launcher window state:' | Select-Object -Last 1).Line
            if ($state -match 'FullScreen$') { $sawFullscreen = $true }
            if ($sawFullscreen -and $state -match 'Normal$') { $sawRestored = $true }
            if ($sawRestored -and ($a.Width + $b.Width) % 2 -eq 1) { $sawOddWidth = $true }
            $sawFour = $true
        }
        if ($signature -eq $previous -and $sawFour -and $visible.Count -eq 1 -and $owners[$visible[0].Pid] -eq 1) {
            Assert-Overlay $visible @($overlays)
            $sawHidden = $true
        }
        $previous = $signature
        if ($sawFour -and $sawHidden -and $sawLoadingTile -and $sawFullscreen -and $sawRestored -and $sawOddWidth) {
            Write-Output 'PASS: owned non-activating status overlay above full-area game tiles, visible loading tile, fullscreen and odd width, disabled guest windows, and main-only visibility after world exit.'
            exit 0
        }
    }
    Start-Sleep -Milliseconds 200
}
throw "Missing expected native states (four players=$sawFour, loading=$sawLoadingTile, fullscreen=$sawFullscreen, restored=$sawRestored, odd width=$sawOddWidth, world exit=$sawHidden)."
