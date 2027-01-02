# Keeps Unity's loading windows ("Hold on...", "Reloading Domain", ...) away from the main monitor.
#   .\Tools\dev\quiet-unity.ps1                 # runs until Unity is closed (or Ctrl+C)
#   .\Tools\dev\quiet-unity.ps1 -Seconds 60     # only for a while
# The editors of Player 2/3/4 (Multiplayer Play Mode) open those windows in the middle of the main monitor and take the focus. As soon as one appears it is
# moved to the second monitor and the focus goes back to the window you were in. Only windows with a progress bar are touched: a real question of Unity is not.
param([int]$Seconds = 0)
Add-Type -ReferencedAssemblies System.Windows.Forms, System.Drawing @'
using System; using System.Text; using System.Diagnostics; using System.Runtime.InteropServices; using System.Windows.Forms;
public static class QuietUnity
{
    delegate void Hook(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time);
    delegate bool Each(IntPtr h, IntPtr l);
    [StructLayout(LayoutKind.Sequential)] struct R { public int l, t, r, b; }
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, Hook f, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
    [DllImport("user32.dll")] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint p);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out R r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
    [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr h, Each f, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool on);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    static Hook keep; static IntPtr last; public static int Moved, GivenBack;

    static string ClassOf(IntPtr h) { var s = new StringBuilder(64); GetClassName(h, s, 64); return s.ToString(); }

    static bool IsLoading(IntPtr h)
    {
        if (ClassOf(h) != "#32770") return false;
        uint p; GetWindowThreadProcessId(h, out p);
        try { if (Process.GetProcessById((int)p).ProcessName != "Unity") return false; } catch { return false; }
        bool bar = false; EnumChildWindows(h, (c, l) => { if (ClassOf(c) == "msctls_progress32") bar = true; return !bar; }, IntPtr.Zero);
        return bar;
    }

    static void Away(IntPtr h)
    {
        Screen other = null; foreach (var s in Screen.AllScreens) if (!s.Primary) { other = s; break; }
        R r; if (other == null || !GetWindowRect(h, out r) || r.l >= other.Bounds.Left && r.l < other.Bounds.Right) return;
        int w = r.r - r.l, t = r.b - r.t;
        SetWindowPos(h, IntPtr.Zero, other.WorkingArea.Right - w - 20, other.WorkingArea.Bottom - t - 20, 0, 0, 0x0001 | 0x0004 | 0x0010);   // no resize, no order, no activate
        Moved++;
    }

    static void GiveBack(IntPtr h)
    {
        if (last == IntPtr.Zero || !IsWindow(last) || GetForegroundWindow() != h) return;
        uint p, mine = GetCurrentThreadId(), theirs = GetWindowThreadProcessId(h, out p);
        AttachThreadInput(mine, theirs, true); bool ok = SetForegroundWindow(last); AttachThreadInput(mine, theirs, false);
        if (ok) GivenBack++;
    }

    static void On(IntPtr hook, uint ev, IntPtr h, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || h == IntPtr.Zero) return;
        if (ev == 0x0003) { if (IsLoading(h)) { Away(h); GiveBack(h); } else last = h; }   // a window came to the front
        else if (IsLoading(h)) Away(h);                                                    // a window was shown
    }

    public static void Run(int seconds)
    {
        last = GetForegroundWindow(); keep = On; var start = DateTime.Now;
        var a = SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, keep, 0, 0, 2); var b = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, keep, 0, 0, 2);
        var check = new Timer { Interval = 2000 };
        check.Tick += (s, e) => { if (seconds > 0 ? (DateTime.Now - start).TotalSeconds >= seconds : Process.GetProcessesByName("Unity").Length == 0) Application.ExitThread(); };
        check.Start(); Application.Run(); UnhookWinEvent(a); UnhookWinEvent(b);
    }
}
'@
[QuietUnity]::Run($Seconds)
"moved $([QuietUnity]::Moved), focus given back $([QuietUnity]::GivenBack)"
