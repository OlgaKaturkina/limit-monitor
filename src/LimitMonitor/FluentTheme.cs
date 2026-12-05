using System.Drawing.Text;
using Microsoft.Win32;

namespace LimitMonitor;

internal sealed class FluentTheme
{
    public bool IsDark { get; }
    public Color WindowBackground { get; }
    public Color FooterBackground { get; }
    public Color CardBackground { get; }
    public Color CardHoverBackground { get; }
    public Color CardBorder { get; }
    public Color CardTopHighlight { get; }
    public Color Divider { get; }
    public Color WindowBorder { get; }
    public Color TextPrimary { get; }
    public Color TextSecondary { get; }
    public Color TextTertiary { get; }
    public Color StatusGood { get; }
    public Color StatusWarning { get; }
    public Color StatusCritical { get; }
    public Color ProgressTrack { get; }
    public Color InfoBarWarningBg { get; }
    public Color InfoBarWarningBorder { get; }
    public Color InfoBarWarningIcon { get; }
    public Color DisabledFill { get; }
    public Color DisabledText { get; }
    public Color MenuBackground { get; }
    public Color MenuBorder { get; }
    public Color MenuHover { get; }
    public Color MenuSeparator { get; }

    public Color AccentFill { get; }
    public Color AccentHover { get; }
    public Color AccentPressed { get; }
    public Color AccentText { get; }
    public Color AccentButtonText { get; }

    private FluentTheme(bool isDark, Color systemAccent)
    {
        IsDark = isDark;

        if (isDark)
        {
            WindowBackground = Color.FromArgb(0x20, 0x20, 0x20);
            FooterBackground = Color.FromArgb(0x1C, 0x1C, 0x1C);
            CardBackground = Color.FromArgb(0x2B, 0x2B, 0x2B);
            CardHoverBackground = Color.FromArgb(0x32, 0x32, 0x32);
            CardBorder = Color.FromArgb(0x38, 0x38, 0x38);
            CardTopHighlight = Color.FromArgb(0x43, 0x43, 0x43);
            Divider = Color.FromArgb(0x32, 0x32, 0x32);
            WindowBorder = Color.FromArgb(0x3E, 0x3E, 0x3E);
            TextPrimary = Color.FromArgb(0xF5, 0xF5, 0xF5);
            TextSecondary = Color.FromArgb(0xC2, 0xC2, 0xC2);
            TextTertiary = Color.FromArgb(0x96, 0x96, 0x96);
            StatusGood = Color.FromArgb(0x6C, 0xCB, 0x5F);
            StatusWarning = Color.FromArgb(0xF7, 0xB9, 0x55);
            StatusCritical = Color.FromArgb(0xFF, 0x99, 0xA4);
            ProgressTrack = Color.FromArgb(0x3E, 0x3E, 0x3E);
            InfoBarWarningBg = Color.FromArgb(0x38, 0x31, 0x21);
            InfoBarWarningBorder = Color.FromArgb(0x5C, 0x4D, 0x2B);
            InfoBarWarningIcon = Color.FromArgb(0xF7, 0xB9, 0x55);
            DisabledFill = Color.FromArgb(0x35, 0x35, 0x35);
            DisabledText = Color.FromArgb(0x7A, 0x7A, 0x7A);
            MenuBackground = Color.FromArgb(0x2C, 0x2C, 0x2C);
            MenuBorder = Color.FromArgb(0x40, 0x40, 0x40);
            MenuHover = Color.FromArgb(0x38, 0x38, 0x38);
            MenuSeparator = Color.FromArgb(0x3D, 0x3D, 0x3D);

            var (h, s, l) = RgbToHsl(systemAccent);
            var fillS = Math.Min(s, 0.85);
            var fillL = Math.Clamp(l, 0.60, 0.72);
            AccentFill = HslToRgb(h, fillS, fillL);
            AccentHover = HslToRgb(h, fillS, Math.Min(0.84, fillL + 0.05));
            AccentPressed = HslToRgb(h, fillS, Math.Max(0.45, fillL - 0.06));
            AccentText = HslToRgb(h, fillS, Math.Clamp(l, 0.68, 0.80));
            AccentButtonText = PickContrastText(AccentFill);
        }
        else
        {
            WindowBackground = Color.FromArgb(0xF3, 0xF3, 0xF3);
            FooterBackground = Color.FromArgb(0xEC, 0xEC, 0xEC);
            CardBackground = Color.FromArgb(0xFF, 0xFF, 0xFF);
            CardHoverBackground = Color.FromArgb(0xFB, 0xFB, 0xFB);
            CardBorder = Color.FromArgb(0xE5, 0xE5, 0xE5);
            CardTopHighlight = Color.FromArgb(0xFF, 0xFF, 0xFF);
            Divider = Color.FromArgb(0xE3, 0xE3, 0xE3);
            WindowBorder = Color.FromArgb(0xCC, 0xCC, 0xCC);
            TextPrimary = Color.FromArgb(0x1A, 0x1A, 0x1A);
            TextSecondary = Color.FromArgb(0x5C, 0x5C, 0x5C);
            TextTertiary = Color.FromArgb(0x76, 0x76, 0x76);
            StatusGood = Color.FromArgb(0x0F, 0x7B, 0x0F);
            StatusWarning = Color.FromArgb(0x9D, 0x5D, 0x00);
            StatusCritical = Color.FromArgb(0xC4, 0x2B, 0x1C);
            ProgressTrack = Color.FromArgb(0xE4, 0xE4, 0xE4);
            InfoBarWarningBg = Color.FromArgb(0xFF, 0xF4, 0xCE);
            InfoBarWarningBorder = Color.FromArgb(0xE2, 0xCA, 0x84);
            InfoBarWarningIcon = Color.FromArgb(0x9D, 0x5D, 0x00);
            DisabledFill = Color.FromArgb(0xE2, 0xE2, 0xE2);
            DisabledText = Color.FromArgb(0x9E, 0x9E, 0x9E);
            MenuBackground = Color.FromArgb(0xF9, 0xF9, 0xF9);
            MenuBorder = Color.FromArgb(0xDC, 0xDC, 0xDC);
            MenuHover = Color.FromArgb(0xEA, 0xEA, 0xEA);
            MenuSeparator = Color.FromArgb(0xE5, 0xE5, 0xE5);

            var (h, s, l) = RgbToHsl(systemAccent);
            var fillL = Math.Clamp(l, 0.34, 0.46);
            AccentFill = HslToRgb(h, s, fillL);
            AccentHover = HslToRgb(h, s, Math.Min(0.55, fillL + 0.05));
            AccentPressed = HslToRgb(h, s, Math.Max(0.22, fillL - 0.06));
            AccentText = HslToRgb(h, s, Math.Clamp(l, 0.30, 0.42));
            AccentButtonText = PickContrastText(AccentFill);
        }
    }

    public static FluentTheme FromWindows()
    {
        var isDark = DetectDarkMode("AppsUseLightTheme");
        var accent = DetectAccentColor(isDark);
        return new FluentTheme(isDark, accent);
    }

    public static FluentTheme FromWindowsTaskbar()
    {
        var isDark = DetectDarkMode("SystemUsesLightTheme");
        var accent = DetectAccentColor(isDark);
        return new FluentTheme(isDark, accent);
    }

    private static bool DetectDarkMode(string valueName)
    {
        try
        {
            var value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                valueName,
                0);
            return value is int intValue ? intValue == 0 : true;
        }
        catch
        {
            return true;
        }
    }

    private static Color DetectAccentColor(bool isDark)
    {
        var fallback = isDark
            ? Color.FromArgb(0x60, 0xCD, 0xFF)
            : Color.FromArgb(0x00, 0x5F, 0xB8);
        try
        {
            var value = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM",
                "AccentColor",
                null);
            if (value is not int raw)
                return fallback;

            var r = raw & 0xFF;
            var g = (raw >> 8) & 0xFF;
            var b = (raw >> 16) & 0xFF;
            return Color.FromArgb(r, g, b);
        }
        catch
        {
            return fallback;
        }
    }

    private static (double H, double S, double L) RgbToHsl(Color c)
    {
        var r = c.R / 255.0;
        var g = c.G / 255.0;
        var b = c.B / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2.0;

        if (Math.Abs(max - min) < 1e-6)
            return (0, 0, l);

        var d = max - min;
        var s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);

        double h;
        if (Math.Abs(max - r) < 1e-6)
            h = (g - b) / d + (g < b ? 6.0 : 0.0);
        else if (Math.Abs(max - g) < 1e-6)
            h = (b - r) / d + 2.0;
        else
            h = (r - g) / d + 4.0;

        return (h / 6.0, s, l);
    }

    private static Color HslToRgb(double h, double s, double l)
    {
        if (s <= 1e-6)
        {
            var gray = ClampByte(l * 255.0);
            return Color.FromArgb(gray, gray, gray);
        }

        var q = l < 0.5 ? l * (1.0 + s) : l + s - l * s;
        var p = 2.0 * l - q;
        var r = HueToRgb(p, q, h + 1.0 / 3.0);
        var g = HueToRgb(p, q, h);
        var b = HueToRgb(p, q, h - 1.0 / 3.0);
        return Color.FromArgb(ClampByte(r * 255.0), ClampByte(g * 255.0), ClampByte(b * 255.0));
    }

    private static double HueToRgb(double p, double q, double t)
    {
        if (t < 0) t += 1.0;
        if (t > 1) t -= 1.0;
        if (t < 1.0 / 6.0) return p + (q - p) * 6.0 * t;
        if (t < 1.0 / 2.0) return q;
        if (t < 2.0 / 3.0) return p + (q - p) * (2.0 / 3.0 - t) * 6.0;
        return p;
    }

    private static int ClampByte(double value) => (int)Math.Clamp(Math.Round(value), 0, 255);

    private static Color PickContrastText(Color background)
    {
        var bgL = RelativeLuminance(background);
        var darkText = Color.FromArgb(0x0D, 0x0D, 0x0D);
        var lightText = Color.White;
        var darkContrast = (bgL + 0.05) / (RelativeLuminance(darkText) + 0.05);
        var lightContrast = (1.0 + 0.05) / (bgL + 0.05);
        return lightContrast >= darkContrast ? lightText : darkText;
    }

    private static double RelativeLuminance(Color c)
    {
        static double Linearize(byte channel)
        {
            var v = channel / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Linearize(c.R) + 0.7152 * Linearize(c.G) + 0.0722 * Linearize(c.B);
    }
}

internal sealed class FluentFonts : IDisposable
{
    public Font SectionTitle { get; }
    public Font CardTitle { get; }
    public Font CardValue { get; }
    public Font CardDetail { get; }
    public Font CompactCardTitle { get; }
    public Font CompactCardValue { get; }
    public Font CompactCardDetail { get; }
    public Font WidgetPrimary { get; }
    public Font WidgetSecondary { get; }
    public Font Status { get; }
    public Font Button { get; }
    public Font Menu { get; }
    public Font? SectionIcon { get; }
    public Font? SmallIcon { get; }

    public FluentFonts()
    {
        using var installed = new InstalledFontCollection();
        var names = new HashSet<string>(installed.Families.Select(f => f.Name), StringComparer.OrdinalIgnoreCase);

        var bodyFamily = names.Contains("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
        string semiboldFamily;
        FontStyle semiboldStyle;

        if (names.Contains("Segoe UI Variable Text Semibold"))
        {
            semiboldFamily = "Segoe UI Variable Text Semibold";
            semiboldStyle = FontStyle.Regular;
        }
        else if (names.Contains("Segoe UI Semibold"))
        {
            semiboldFamily = "Segoe UI Semibold";
            semiboldStyle = FontStyle.Regular;
        }
        else
        {
            semiboldFamily = "Segoe UI";
            semiboldStyle = FontStyle.Bold;
        }

        var iconFamily = names.Contains("Segoe Fluent Icons")
            ? "Segoe Fluent Icons"
            : names.Contains("Segoe MDL2 Assets")
                ? "Segoe MDL2 Assets"
                : null;

        SectionTitle = new Font(semiboldFamily, 10f, semiboldStyle);
        CardTitle = new Font(semiboldFamily, 9.75f, semiboldStyle);
        CardValue = new Font(semiboldFamily, 9.75f, semiboldStyle);
        CardDetail = new Font(bodyFamily, 8.75f, FontStyle.Regular);
        CompactCardTitle = new Font(semiboldFamily, 8.75f, semiboldStyle);
        CompactCardValue = new Font(semiboldFamily, 9.5f, semiboldStyle);
        CompactCardDetail = new Font(bodyFamily, 8.25f, FontStyle.Regular);
        WidgetPrimary = new Font(semiboldFamily, 9f, semiboldStyle);
        WidgetSecondary = new Font(bodyFamily, 8f, FontStyle.Regular);
        Status = new Font(bodyFamily, 8.5f, FontStyle.Regular);
        Button = new Font(semiboldFamily, 9.5f, semiboldStyle);
        Menu = new Font(bodyFamily, 9.5f, FontStyle.Regular);

        if (iconFamily is not null)
        {
            SectionIcon = new Font(iconFamily, 11f, FontStyle.Regular);
            SmallIcon = new Font(iconFamily, 10f, FontStyle.Regular);
        }
    }

    public void Dispose()
    {
        SectionTitle.Dispose();
        CardTitle.Dispose();
        CardValue.Dispose();
        CardDetail.Dispose();
        CompactCardTitle.Dispose();
        CompactCardValue.Dispose();
        CompactCardDetail.Dispose();
        WidgetPrimary.Dispose();
        WidgetSecondary.Dispose();
        Status.Dispose();
        Button.Dispose();
        Menu.Dispose();
        SectionIcon?.Dispose();
        SmallIcon?.Dispose();
    }
}
