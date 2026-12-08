using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;

namespace GitForge.Desktop;

/// <summary>
/// Dark or light window frame (title bar and borders). Windows draws the frame of a WPF window light unless the window
/// opts in to the dark frame through DWM. On a Windows build without the setting, the frame stays light.
/// </summary>
internal static partial class WindowFrame
{
    // DWMWA_USE_IMMERSIVE_DARK_MODE: 20 from Windows 10 build 18985 (20H1); 19 on builds 17763 (1809) to 18985.
    private const int UseImmersiveDarkMode = 20;
    private const int UseImmersiveDarkModeBefore20H1 = 19;
    private const int WmNcActivate = 0x0086;

    /// <summary>True when Windows' app mode is Dark (Settings &gt; Personalization &gt; Colors).</summary>
    public static bool SystemUsesDarkMode()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int light && light == 0;
    }

    public static void SetDarkMode(Window window, bool dark)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == 0) return; // no native window yet

        var value = dark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, UseImmersiveDarkMode, ref value, sizeof(int)) < 0
            && DwmSetWindowAttribute(hwnd, UseImmersiveDarkModeBefore20H1, ref value, sizeof(int)) < 0)
        {
            return;
        }

        // Windows 11 repaints the frame at once. Windows 10 can keep the old frame until the activation changes, so repaint
        // it inactive and active (or the reverse), ending in the window's current state.
        if (window.IsVisible && !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            var active = window.IsActive;
            SendMessage(hwnd, WmNcActivate, active ? 0 : 1, 0);
            SendMessage(hwnd, WmNcActivate, active ? 1 : 0, 0);
        }
    }

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint hwnd, int attribute, ref int value, int size);

    [LibraryImport("user32.dll", EntryPoint = "SendMessageW")]
    private static partial nint SendMessage(nint hwnd, int message, nint wParam, nint lParam);
}
