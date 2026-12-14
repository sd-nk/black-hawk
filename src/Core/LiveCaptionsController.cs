using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace LiveRomaji.Core;

/// Starts Windows LiveCaptions and hides/restores its window (same technique as LiveCaptions-Translator).
internal static class LiveCaptionsController
{
    private const string ClassName = "LiveCaptionsDesktopWindow";
    private const int GWL_EXSTYLE = -20;
    private const int WS_EX_TOOLWINDOW = 0x00000080;
    private const int SW_MINIMIZE = 6;
    private const int SW_RESTORE = 9;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "FindWindowW")]
    private static extern IntPtr FindWindow(string cls, string? title);
    [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] private static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] private static extern int SetWindowLong(IntPtr h, int idx, int val);
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] private static extern bool MoveWindow(IntPtr h, int x, int y, int w, int hh, bool repaint);

    public static IntPtr Find() => FindWindow(ClassName, null);

    public static async Task<IntPtr> EnsureAsync(CancellationToken ct)
    {
        var h = Find();
        if (h != IntPtr.Zero) return h;

        try { Process.Start("LiveCaptions"); }
        catch { try { Process.Start(new ProcessStartInfo("LiveCaptions") { UseShellExecute = true }); } catch { } }

        for (int i = 0; i < 80; i++)
        {
            await Task.Delay(250, ct);
            h = Find();
            if (h != IntPtr.Zero) return h;
        }
        return IntPtr.Zero;
    }

    public static void Fix(IntPtr h)
    {
        if (h == IntPtr.Zero) return;
        if (GetWindowRect(h, out var r))
        {
            int w = r.Right - r.Left, hh = r.Bottom - r.Top;
            if (r.Left < 0 || r.Top < 0 || w < 100 || hh < 100)
                MoveWindow(h, 800, 600, 600, 200, true);
        }
    }

    public static void Hide(IntPtr h)
    {
        if (h == IntPtr.Zero) return;
        Fix(h);
        ShowWindow(h, SW_MINIMIZE);
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TOOLWINDOW);
    }

    public static void Show(IntPtr h)
    {
        if (h == IntPtr.Zero) return;
        SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) & ~WS_EX_TOOLWINDOW);
        ShowWindow(h, SW_RESTORE);
        SetForegroundWindow(h);
    }
}