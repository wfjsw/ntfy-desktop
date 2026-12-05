using System.IO;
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
    /// Keeps an enabled autostart entry usable and current:
    /// - an entry written before the tray-only flag gets the flag,
    /// - an entry whose exe has gone away is repointed at the running exe,
    /// - the installed build rewrites the entry on every start, so a version update can
    ///   never leave a stale path or a flag-less value behind.
    /// A dev, Debug or portable run leaves the registered path alone.
    /// </summary>
    public static void NormalizeIfEnabled()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(REGISTRY_KEY, writable: true);
            if (key?.GetValue(VALUE_NAME) is not string current) return;

            switch (Decide(current, IsInstalledCopy(), File.Exists))
            {
                case StartupEntryAction.Repoint:
                    Apply(true);
                    break;
                case StartupEntryAction.AppendFlag:
                    key.SetValue(VALUE_NAME, current.TrimEnd() + " " + STARTUP_ARGUMENT);
                    break;
            }
        }
        catch { /* best-effort */ }
    }

    internal enum StartupEntryAction
    {
        None,
        AppendFlag,
        Repoint,
    }

    /// <summary>What to do with an existing autostart value. Pure, so it is testable.</summary>
    internal static StartupEntryAction Decide(string? value, bool installedCopy, Func<string, bool> exists)
    {
        if (string.IsNullOrWhiteSpace(value)) return StartupEntryAction.None;

        var path = RegisteredPath(value);
        if (path.Length == 0 || !exists(path)) return StartupEntryAction.Repoint;
        if (installedCopy) return StartupEntryAction.Repoint;

        return value.Contains(STARTUP_ARGUMENT, StringComparison.Ordinal)
            ? StartupEntryAction.None
            : StartupEntryAction.AppendFlag;
    }

    /// <summary>Path part of a run value: up to the closing quote, else up to the first space.</summary>
    private static string RegisteredPath(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith('"'))
        {
            var end = trimmed.IndexOf('"', 1);
            return end > 1 ? trimmed[1..end] : string.Empty;
        }
        var space = trimmed.IndexOf(' ');
        return space > 0 ? trimmed[..space] : trimmed;
    }

    /// <summary>True when this process runs from the installed copy under %LOCALAPPDATA%.</summary>
    private static bool IsInstalledCopy()
    {
        var current = Environment.ProcessPath;
        if (string.IsNullOrEmpty(current)) return false;

        var installRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "NtfyDesktop");
        return current.StartsWith(installRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }
}
