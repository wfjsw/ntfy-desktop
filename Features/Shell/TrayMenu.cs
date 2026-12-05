using System.Runtime.InteropServices;

namespace NtfyDesktop.Features.Shell;

// The tray menu is a native Win32 popup. A WPF ContextMenu costs a popup HWND, ten
// WPF-UI item templates and their UI Automation events on every open — 364 ms the first
// time, 28 ms warm — and plays an entrance animation on top. AppendMenu/TrackPopupMenu
// build and show in well under a millisecond and are what every tray app uses.
internal sealed class TrayMenu : IDisposable
{
    public enum Command
    {
        None = 0,
        Show = 1,
        Compose = 2,
        Pause = 3,
        SnoozeOff = 4,
        SnoozeHour = 5,
        SnoozeEight = 6,
        SnoozeTomorrow = 7,
        DisconnectAll = 8,
        ReconnectAll = 9,
        CheckUpdates = 10,
        Quit = 11,
    }

    private const uint MF_STRING = 0x0000;
    private const uint MF_SEPARATOR = 0x0800;
    private const uint MF_POPUP = 0x0010;
    private const uint MF_GRAYED = 0x0001;
    private const uint MF_BYCOMMAND = 0x0000;
    private const uint TPM_RETURNCMD = 0x0100;
    private const uint TPM_RIGHTBUTTON = 0x0002;
    private const uint WM_NULL = 0x0000;

    private IntPtr _menu;

    // Commands whose enabled state depends on the current notification state.
    private bool _snoozed;

    private readonly bool _updatesSupported;

    public TrayMenu(bool updatesSupported)
    {
        _updatesSupported = updatesSupported;
        Rebuild(false, false, "Snooze");
    }

    // Cheap enough to redo on every state change (a dozen AppendMenu calls): keep labels and
    // enabled state current instead of mutating individual items.
    public void Rebuild(bool paused, bool snoozed, string snoozeLabel)
    {
        Destroy();
        _snoozed = snoozed;
        _menu = CreatePopupMenu();

        Append(Command.Show, "Show");
        Append(Command.Compose, "Compose…");
        AppendSeparator();
        Append(Command.Pause, paused ? "Resume notifications" : "Pause notifications");
        AppendSubmenu(snoozeLabel);
        AppendSeparator();
        Append(Command.DisconnectAll, "Disconnect all");
        Append(Command.ReconnectAll, "Reconnect all");
        if (_updatesSupported)
        {
            AppendSeparator();
            Append(Command.CheckUpdates, "Check for updates");
        }
        AppendSeparator();
        Append(Command.Quit, "Quit");
    }

    // Shows the menu at screen coordinates and returns the chosen command (None if dismissed).
    public readonly record struct ShowResult(Command Command, int Error);

    public ShowResult Show(IntPtr owner)
    {
        GetCursorPos(out var cursor);
        SetForegroundWindow(owner);
        // Flush the click through the owner before tracking, or the first button message
        // still in flight dismisses the menu.
        PostMessage(owner, WM_NULL, IntPtr.Zero, IntPtr.Zero);
        var chosen = TrackPopupMenuEx(_menu,
            TPM_RETURNCMD | TPM_RIGHTBUTTON, cursor.X, cursor.Y, owner, IntPtr.Zero);
        // Captured before the PostMessage below clobbers the thread error.
        var error = Marshal.GetLastWin32Error();
        PostMessage(owner, WM_NULL, IntPtr.Zero, IntPtr.Zero);
        return new((Command)chosen, error);
    }

    private void Append(Command id, string text) => AppendMenu(_menu, MF_STRING, (nuint)id, text);

    private void AppendSeparator() => AppendMenu(_menu, MF_SEPARATOR, 0, null);

    private void AppendSubmenu(string label)
    {
        var submenu = CreatePopupMenu();
        var offFlags = MF_STRING | (_snoozed ? 0 : MF_GRAYED);
        AppendMenu(submenu, offFlags, (nuint)Command.SnoozeOff, "Off");
        AppendMenu(submenu, MF_STRING, (nuint)Command.SnoozeHour, "For 1 hour");
        AppendMenu(submenu, MF_STRING, (nuint)Command.SnoozeEight, "For 8 hours");
        AppendMenu(submenu, MF_STRING, (nuint)Command.SnoozeTomorrow, "Until tomorrow");
        AppendMenu(_menu, MF_POPUP, (nuint)submenu, label);
    }

    private void Destroy()
    {
        if (_menu == IntPtr.Zero) return;
        // DestroyMenu frees popup submenus it owns as well.
        DestroyMenu(_menu);
        _menu = IntPtr.Zero;
    }

    public void Dispose() => Destroy();

    [StructLayout(LayoutKind.Sequential)]
    private struct Point
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    private static extern bool DestroyMenu(IntPtr menu);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool AppendMenu(IntPtr menu, uint flags, nuint id, string? text);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint TrackPopupMenuEx(IntPtr menu, uint flags, int x, int y, IntPtr owner, IntPtr parameters);

    [DllImport("user32.dll")]
    private static extern bool GetCursorPos(out Point point);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    [DllImport("user32.dll")]
    private static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
