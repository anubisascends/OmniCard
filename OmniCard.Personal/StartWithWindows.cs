using System.Runtime.Versioning;
using Microsoft.Win32;

namespace OmniCard.Personal;

/// <summary>"Start with Windows": the per-user Run key, pointing at this exe with
/// <see cref="Program.BackgroundArgument"/> (start in the tray without opening the browser). Velopack
/// keeps the installed exe's path the same across updates; uninstalling removes the entry.</summary>
[SupportedOSPlatform("windows")]
internal static class StartWithWindows
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "OmniCard Personal";

    public static string Command(string exePath) => $"\"{exePath}\" {Program.BackgroundArgument}";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(ValueName) is string value && value.Length > 0;
        }
    }

    public static void Set(bool enabled, string exePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled)
            key.SetValue(ValueName, Command(exePath));
        else if (key.GetValue(ValueName) is not null)
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>Points an existing entry at <paramref name="exePath"/> (a portable copy that was moved).</summary>
    public static void Refresh(string exePath)
    {
        if (IsEnabled)
            Set(true, exePath);
    }
}
