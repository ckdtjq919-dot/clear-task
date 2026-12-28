using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ClearTask.App.Services;

/// <summary>
/// Synchronizes the native Windows 11/10 DWM title bar with the active Light/Dark theme.
/// </summary>
public static class WindowChromeHelper
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    public static void ApplyTitleBarTheme(Window window, bool dark)
    {
        try
        {
            var hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero)
                return;

            int value = dark ? 1 : 0;
            if (DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
                _ = DwmSetWindowAttribute(hwnd, DwmwaUseImmersiveDarkModeLegacy, ref value, sizeof(int));
        }
        catch
        {
            // Ignore on older Windows builds or headless test hosts.
        }
    }

    public static void ApplyToOpenWindows(bool dark)
    {
        var windows = Application.Current?.Windows;
        if (windows is null)
            return;

        foreach (Window window in windows)
            ApplyTitleBarTheme(window, dark);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
