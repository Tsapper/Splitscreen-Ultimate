using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Splitscreen_Ultimate.Native;

public static class WindowEmbedder
{
    private const int GwlStyle = -16, GwlExStyle = -20;
    private const int WsChild = 0x40000000, WsPopup = unchecked((int)0x80000000);
    private const int WsVisible = 0x10000000;
    private const int WsClipsiblings = 0x04000000, WsClipchildren = 0x02000000;
    private const int WsOverlappedWindow = 0x00CF0000;
    private const int WsExChrome = 0x00000301, WsExAppWindow = 0x00040000, WsExTopmost = 0x00000008;
    private const uint SwpNoZOrder = 0x0004, SwpNoActivate = 0x0010, SwpFrameChanged = 0x0020;
    private static readonly IntPtr HwndNotTopmost = new(-2);

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern IntPtr GetFocus();
    [DllImport("user32.dll")] private static extern IntPtr SetFocus(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")] private static extern bool EnableWindow(IntPtr hwnd, bool enabled);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetParent(IntPtr child, IntPtr parent);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW", SetLastError = true)]
    private static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetClientRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr hwnd, out Rect rect);
    [DllImport("user32.dll", SetLastError = true)] private static extern int MapWindowPoints(IntPtr from, IntPtr to, ref Rect rect, uint points);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

    public static bool BelongsToProcess(IntPtr hwnd, int? process) =>
        hwnd != IntPtr.Zero && GetWindowThreadProcessId(hwnd, out uint actual) != 0 && process == actual;

    // The launcher is the active top-level window; keyboard focus belongs to the main game child.
    public static void RestoreKeyboardFocus(IntPtr child, IntPtr root)
    {
        if (child != IntPtr.Zero && root != IntPtr.Zero && GetForegroundWindow() == root &&
            GetAncestor(child, 2) == root && IsWindowVisible(child) && IsWindowEnabled(child) &&
            GetFocus() != child) SetFocus(child);
    }

    public static void Hide(IntPtr hwnd)
    {
        if ((GetWindowLong(hwnd, GwlStyle) & WsVisible) != 0) ShowWindow(hwnd, 0);
        if (IsWindowEnabled(hwnd)) EnableWindow(hwnd, false);
    }

    public static void Detach(IntPtr child, IntPtr parent)
    {
        if (GetAncestor(child, 1) != parent) return;
        Hide(child);
        if (SetParent(child, IntPtr.Zero) == IntPtr.Zero) CheckError("SetParent");
        WriteStyle(child, GwlStyle, (ReadStyle(child, GwlStyle) & ~WsChild) | WsPopup);
    }

    // The host's actual client rectangle already includes native layout and DPI rounding.
    public static void Apply(IntPtr child, IntPtr parent, bool show, bool enable)
    {
        bool parentChanged = GetAncestor(child, 1) != parent; // GA_PARENT, excluding owners
        int style = ReadStyle(child, GwlStyle);
        int desired = (style & ~(WsPopup | WsOverlappedWindow)) | WsChild | WsClipsiblings | WsClipchildren;
        int exStyle = ReadStyle(child, GwlExStyle);
        int desiredEx = exStyle & ~(WsExChrome | WsExAppWindow);
        bool frameChanged = parentChanged || desired != style || desiredEx != exStyle;
        if (parentChanged || !show) Hide(child);
        // Hiding/disabling changes WS_VISIBLE and WS_DISABLED. Read the style again before writing it.
        if (desired != style) {
            style = ReadStyle(child, GwlStyle);
            WriteStyle(child, GwlStyle, (style & ~(WsPopup | WsOverlappedWindow)) | WsChild | WsClipsiblings | WsClipchildren);
        }
        if (desiredEx != exStyle) WriteStyle(child, GwlExStyle, desiredEx);
        if (parentChanged && SetParent(child, parent) == IntPtr.Zero) CheckError("SetParent");
        if (GetAncestor(child, 1) != parent) throw new InvalidOperationException("Minecraft window has the wrong parent");

        if (!GetClientRect(parent, out var target)) ThrowError("GetClientRect");
        if (!GetWindowRect(child, out var actual)) ThrowError("GetWindowRect");
        if (MapWindowPoints(IntPtr.Zero, parent, ref actual, 2) == 0) CheckError("MapWindowPoints");
        bool topmost = (exStyle & WsExTopmost) != 0;
        if (frameChanged || topmost || actual.Left != 0 || actual.Top != 0 ||
            actual.Right != target.Right || actual.Bottom != target.Bottom) {
            uint flags = SwpNoActivate | (topmost ? 0 : SwpNoZOrder) | (frameChanged ? SwpFrameChanged : 0);
            if (!SetWindowPos(child, topmost ? HwndNotTopmost : IntPtr.Zero, 0, 0,
                    target.Right, target.Bottom, flags)) ThrowError("SetWindowPos");
        }
        if ((ReadStyle(child, GwlStyle) & (WsChild | WsPopup | WsOverlappedWindow)) != WsChild)
            throw new InvalidOperationException("Minecraft window still has desktop window styles");
        if (IsWindowEnabled(child) != enable) EnableWindow(child, enable);
        // Read the child's own visibility bit so a minimized root doesn't trigger repeated ShowWindow calls.
        if (((ReadStyle(child, GwlStyle) & WsVisible) != 0) != show) ShowWindow(child, show ? 8 : 0);
    }

    private static int ReadStyle(IntPtr hwnd, int index)
    {
        int result = GetWindowLong(hwnd, index);
        if (result == 0) CheckError("GetWindowLong");
        return result;
    }

    private static void WriteStyle(IntPtr hwnd, int index, int value)
    {
        if (SetWindowLong(hwnd, index, value) == 0) CheckError("SetWindowLong");
    }

    private static void CheckError(string operation)
    {
        if (Marshal.GetLastPInvokeError() != 0) ThrowError(operation);
    }

    private static void ThrowError(string operation) =>
        throw new Win32Exception(Marshal.GetLastPInvokeError(), operation + " failed");
}
