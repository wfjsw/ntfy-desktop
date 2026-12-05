using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using System.Runtime.InteropServices;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using NtfyDesktop.Features.Connections;
using NtfyDesktop.Features.Notifications;

namespace NtfyDesktop.Features.Shell;

// Owns the system-tray icon: the app's bell glyph on a background coloured by
// connection status (green / amber / red), so health reads at a glance without
// opening the window. Pause is independent — it doesn't change the icon (sockets
// aren't unhealthy when paused); it only flips the menu item label and tooltip.
//
// The menu is a native popup (TrayMenu), not a WPF ContextMenu: see that class.
internal sealed class TrayIconHost : IDisposable
{
    private readonly App _app;
    private readonly TaskbarIcon _icon;
    private readonly TrayMenu _menu;

    // The tooltip is the app's own (H.NotifyIcon's custom tooltip), not the shell's szTip:
    // the standard tip is suppressed under NOTIFYICON_VERSION_4 and never renders for a
    // process with no foreground window, so with the main window closed (tray-only,
    // autostart) hovering showed nothing. A WPF ToolTip is its own popup window.
    private readonly ToolTip _tooltip;

    // Safety close for the tooltip, restarted on every mouse move over the icon.
    private readonly DispatcherTimer _tooltipClose = new() { Interval = TimeSpan.FromSeconds(30) };

    // The icon currently handed to the tray. H.NotifyIcon disposes the icon it's
    // given when a new one replaces it, so we hand it a *fresh* icon each render
    // and dispose the previous one ourselves — never reuse an instance.
    private System.Drawing.Icon? _activeIcon;

    private ConnectionStatus _lastConnection = ConnectionStatus.Disconnected;
    private NotificationStatus _lastNotifications = NotificationStatus.Active;
    private int _lastUnread;
    private DateTimeOffset? _snoozeUntil;
    private bool _focusAssist;

    public TrayIconHost(App app)
    {
        _app = app;
        _menu = new TrayMenu(app.UpdatesSupported);

        // Our own tooltip, and the standard one off: H.NotifyIcon then shows this WPF popup
        // on hover instead of the shell's szTip (see the field comment).
        _tooltip = new ToolTip { VerticalOffset = -28 };
        _icon = new TaskbarIcon
        {
            ToolTipText = App.NAME,
            TrayToolTip = _tooltip,
            LeftClickCommand = new RelayCommand(app.ShowMainWindow),
            NoLeftClickDelay = true,
        };
        _icon.TrayIcon.UseStandardTooltip = false;
        _icon.TrayRightMouseUp += (_, _) =>
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, ShowMenu);
        _icon.TrayIcon.MessageWindow.MouseEventReceived += (_, e) => OnTrayMouse(e.MouseEvent);
        _icon.TrayIcon.MessageWindow.ChangeToolTipStateRequest += (_, e) =>
        {
            App.Trace($"tray tip {e.IsVisible}");
            if (!e.IsVisible) CloseTooltip();
        };
        _tooltipClose.Tick += (_, _) => CloseTooltip();

        Render();
        CreateIcon();

        // NTFY_OPEN_MENU=1 opens the menu once shortly after start. The icon usually sits
        // in the tray overflow, which makes it awkward to hit from a script.
        if (Environment.GetEnvironmentVariable("NTFY_OPEN_MENU") == "1")
            _ = OpenMenuSoonAsync();
    }

    private async Task OpenMenuSoonAsync()
    {
        await Task.Delay(5000).ConfigureAwait(true);
        ShowMenu();
    }

    // A sign-in start can beat the shell's tray. Create() then throws, the ctor would die
    // before _trayIcon is assigned, and every later update (tooltip included) is lost with
    // no icon to talk to. Keep retrying until the tray exists; TaskbarIcon also re-creates
    // the icon on the TaskbarCreated broadcast.
    private void CreateIcon()
    {
        try
        {
            _icon.ForceCreate();
        }
        catch (InvalidOperationException) when (!_icon.IsCreated)
        {
            _ = Application.Current.Dispatcher.InvokeAsync(async () =>
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
                if (!_icon.IsCreated) CreateIcon();
            });
        }
    }

    // The shell's popup notifications stall once the process has no foreground window: it
    // keeps believing the popup is open (it never sees the pointer leave) and stops sending
    // NIN_POPUPOPEN, so a hover after the window closed showed nothing. Drive the tooltip
    // from the mouse moves the icon keeps receiving instead; a button or the timer closes it.
    private void OnTrayMouse(MouseEvent mouseEvent)
    {
        if (mouseEvent == MouseEvent.MouseMove)
        {
            if (!_tooltip.IsOpen) _tooltip.IsOpen = true;
            _tooltipClose.Stop();
            _tooltipClose.Start();
            return;
        }

        CloseTooltip();
    }

    private void CloseTooltip()
    {
        _tooltipClose.Stop();
        if (_tooltip.IsOpen) _tooltip.IsOpen = false;
    }

    public void SetConnectionStatus(ConnectionStatus status)
    {
        if (status == _lastConnection) return; // avoid reloading the icon on no-op updates
        _lastConnection = status;
        Render();
    }

    public void SetNotificationStatus(NotificationStatus status)
    {
        if (status == _lastNotifications) return; // avoid reloading the icon on no-op updates
        _lastNotifications = status;
        Render();
    }

    public void SetSnoozeUntil(DateTimeOffset? until)
    {
        if (until == _snoozeUntil) return;
        _snoozeUntil = until;
        Render();
    }

    public void SetFocusAssist(bool active)
    {
        if (active == _focusAssist) return;
        _focusAssist = active;
        Render();
    }

    public void SetUnreadCount(int count)
    {
        if (count == _lastUnread) return; // avoid rebuilding the icon on no-op updates
        _lastUnread = count;
        Render();
    }

    internal void ShowMenu()
    {
        App.Trace("tray right-up");

        // The popup needs a live owner window. The icon never sits in a visual tree (so
        // PresentationSource is always null) and MainWindow's handle is 0 once the window
        // is closed, which used to end the call with nothing shown. The foreground window
        // (the shell window the click came through) is the right owner; the tray's
        // message-only window is a fallback, though it cannot take the foreground itself.
        var owner = _icon.TrayIcon.WindowHandle;
        if (owner == IntPtr.Zero) owner = GetForegroundWindow();
        if (owner == IntPtr.Zero)
        {
            App.Trace("tray menu: no owner window");
            return;
        }

        var command = _menu.Show(owner);
        App.Trace($"tray menu {command}");
        if (command == TrayMenu.Command.None) return;

        // Deferred so the menu has torn down before a command (Show/Quit) takes over.
        Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.Normal, () => Dispatch(command));
    }

    private void Dispatch(TrayMenu.Command command)
    {
        switch (command)
        {
            case TrayMenu.Command.Show:            _app.ShowMainWindow(); break;
            case TrayMenu.Command.Compose:         _app.ShowCompose(); break;
            case TrayMenu.Command.Pause:           _app.TogglePause(); break;
            case TrayMenu.Command.SnoozeOff:       _app.UnsnoozeAll(); break;
            case TrayMenu.Command.SnoozeHour:      _app.SnoozeAll(TimeSpan.FromHours(1)); break;
            case TrayMenu.Command.SnoozeEight:     _app.SnoozeAll(TimeSpan.FromHours(8)); break;
            case TrayMenu.Command.SnoozeTomorrow:  _app.SnoozeAllUntilTomorrow(); break;
            case TrayMenu.Command.DisconnectAll:   _app.DisconnectAllConnections(); break;
            case TrayMenu.Command.ReconnectAll:    _app.ReconnectAllConnections(); break;
            case TrayMenu.Command.CheckUpdates:    _app.CheckForUpdates(); break;
            case TrayMenu.Command.Quit:            _app.QuitApp(); break;
        }
    }

    private void Render()
    {
        var (file, connectionWord) = _lastConnection switch
        {
            ConnectionStatus.Connected    => ("tray-connected.ico",    "connected"),
            ConnectionStatus.Degraded     => ("tray-degraded.ico",     "reconnecting"),
            ConnectionStatus.Disconnected => ("tray-disconnected.ico", "disconnected"),
            _                             => ("tray-disconnected.ico", "—"),
        };

        var unreadWord = _lastUnread > 0 ? $", {_lastUnread} unread" : string.Empty;
        var focusWord = _focusAssist ? ", Focus Assist on (silent)" : string.Empty;
        var snoozed = _lastNotifications == NotificationStatus.Snoozed;
        var tip = _lastNotifications switch
        {
            NotificationStatus.Paused =>
                $"{App.NAME} — {connectionWord}, ",
            NotificationStatus.Snoozed =>
                $"{App.NAME} — {connectionWord}, snoozed until {NotificationGate.FormatUntil(_snoozeUntil)}{unreadWord}{focusWord}",
            _ => $"{App.NAME} — {connectionWord}{unreadWord}{focusWord}",
        };

        // Before the icon swap: a failed icon update must not leave a stale tooltip.
        _tooltip.Content = tip;
        _icon.ToolTipText = tip;

        // Fresh icon each time; dispose the one we previously handed off.
        var fresh = LoadIcon(file);
        _icon.Icon = fresh;
        _activeIcon?.Dispose();
        _activeIcon = fresh;

        _menu.Rebuild(
            paused: _lastNotifications is NotificationStatus.Paused or NotificationStatus.Snoozed,
            snoozed: snoozed,
            snoozeLabel: snoozed
                ? $"Snoozed until {NotificationGate.FormatUntil(_snoozeUntil)}"
                : "Snooze");
    }

    private static System.Drawing.Icon LoadIcon(string fileName)
    {
        var uri = new Uri($"pack://application:,,,/assets/{fileName}", UriKind.Absolute);
        using var stream = Application.GetResourceStream(uri)!.Stream;
        // Pick the 32px frame — crisp at the DPI scales the tray typically uses.
        return new System.Drawing.Icon(stream, new System.Drawing.Size(32, 32));
    }

    public void Dispose()
    {
        CloseTooltip();
        _icon.Dispose();
        _activeIcon?.Dispose();
        _menu.Dispose();
    }

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    private sealed class RelayCommand(Action execute) : ICommand
    {
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
        public event EventHandler? CanExecuteChanged
        {
            add { /* always executable */ }
            remove { /* always executable */ }
        }
    }
}
