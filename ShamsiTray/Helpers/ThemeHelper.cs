using Microsoft.Win32;

namespace ShamsiTray.Helpers;

public static class ThemeHelper
{
    private const string PersonalizeKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    /// <summary>
    /// Returns true if the Windows 11 Taskbar / System uses Light theme.
    /// </summary>
    public static bool IsSystemTaskbarLight()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(PersonalizeKeyPath);
            if (key?.GetValue("SystemUsesLightTheme") is int value)
            {
                return value == 1;
            }
        }
        catch
        {
            // Default to dark taskbar if registry unavailable
        }

        return false;
    }
}
