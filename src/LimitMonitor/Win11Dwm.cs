using System.Runtime.InteropServices;

namespace LimitMonitor;

internal static class Win11Dwm
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwaCaptionColor = 35;
    private const int DwmwaTextColor = 36;
    private const int DwmwcpRound = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    public static void ApplyToWindow(IntPtr handle, FluentTheme theme)
    {
        if (handle == IntPtr.Zero)
            return;

        try
        {
            var darkMode = theme.IsDark ? 1 : 0;
            _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                return;

            var corner = DwmwcpRound;
            _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corner, sizeof(int));

            var captionColor = ToColorRef(theme.WindowBackground);
            _ = DwmSetWindowAttribute(handle, DwmwaCaptionColor, ref captionColor, sizeof(int));

            var textColor = ToColorRef(theme.TextSecondary);
            _ = DwmSetWindowAttribute(handle, DwmwaTextColor, ref textColor, sizeof(int));

            var borderColor = ToColorRef(theme.WindowBorder);
            _ = DwmSetWindowAttribute(handle, DwmwaBorderColor, ref borderColor, sizeof(int));
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
        }
    }

    public static void ApplyToPopup(IntPtr handle, FluentTheme theme)
    {
        if (handle == IntPtr.Zero)
            return;

        try
        {
            var darkMode = theme.IsDark ? 1 : 0;
            _ = DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref darkMode, sizeof(int));

            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
                return;

            var corner = DwmwcpRound;
            _ = DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corner, sizeof(int));

            var borderColor = ToColorRef(theme.MenuBorder);
            _ = DwmSetWindowAttribute(handle, DwmwaBorderColor, ref borderColor, sizeof(int));
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or SEHException)
        {
        }
    }

    private static int ToColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);
}
