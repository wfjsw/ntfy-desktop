using Microsoft.Win32;

namespace NtfyDesktop.Features.Settings;

public static class StartupManager
{
    private const string REGISTRY_KEY = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string VALUE_NAME = "Ntfy Desktop";

    // Sign-in start must leave the window closed: the app shows it, minimized, only when
    // this flag is present (see App.OnStartup / ShowMainWindowCore).
    private const string STARTUP_ARGUMENT = "--minimized";

    public static void Apply(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY, writable: true);
            if (key == null) return;

            if (enable)
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrEmpty(exePath)) return;
                key.SetValue(VALUE_NAME, $"\"{exePath}\" {STARTUP_ARGUMENT}");
            }
            else
            {
                key.DeleteValue(VALUE_NAME, throwOnMissingValue: false);
            }
        }
        catch { /* registry access failure is non-fatal */ }
    }

    public static bool IsEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY);
            return key?.GetValue(VALUE_NAME) != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Adds the tray-only flag to an autostart entry that predates it. Older builds stored the
    /// bare exe path, so those installs showed the window at every sign-in. The registered
    /// path is kept as-is — a dev or Debug run must not repoint an installed autostart entry.
    /// </summary>
    public static void NormalizeIfEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY, writable: true);
            if (key?.GetValue(VALUE_NAME) is not string current) return;
            if (current.Contains(STARTUP_ARGUMENT, StringComparison.Ordinal)) return;
            key.SetValue(VALUE_NAME, current.TrimEnd() + " " + STARTUP_ARGUMENT);
        }
        catch { /* best-effort */ }
    }
}
