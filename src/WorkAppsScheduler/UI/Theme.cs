using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace WorkAppsScheduler
{
    /// <summary>
    /// Windows 11 look: follows the system light/dark setting and accent color, and puts Mica behind the window.
    /// All styles use DynamicResource brushes set here, so a theme change in Settings updates the app live.
    /// </summary>
    public static class Theme
    {
        public static bool IsDark { get; private set; }
        public static bool DisableMica { get; set; }
        public static bool MicaSupported => !DisableMica && Environment.OSVersion.Version.Build >= 22621;

        /// <summary>For screenshots/tests: force "light" or "dark" instead of following Windows.</summary>
        public static string ForcedMode { get; set; }

        static readonly List<Window> Windows = new List<Window>();

        public static void Init()
        {
            Apply();
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category != UserPreferenceCategory.General && e.Category != UserPreferenceCategory.Color &&
                    e.Category != UserPreferenceCategory.VisualStyle) return;
                Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
                {
                    Apply();
                    foreach (var w in Windows) ApplyWindow(w);
                }));
            };
        }

        public static void Attach(Window w)
        {
            Windows.Add(w);
            w.SourceInitialized += (s, e) => ApplyWindow(w);
            w.Closed += (s, e) => Windows.Remove(w);
        }

        static bool ReadDark()
        {
            if (ForcedMode == "dark") return true;
            if (ForcedMode == "light") return false;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("AppsUseLightTheme") is int v && v == 0;
            }
            catch { return false; }
        }

        /// <summary>Accent palette from Windows: 0 Light3, 1 Light2, 2 Light1, 3 Base, 4 Dark1, 5 Dark2, 6 Dark3.</summary>
        static Color[] ReadAccentPalette()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                    if (k?.GetValue("AccentPalette") is byte[] b && b.Length >= 28)
                    {
                        var c = new Color[7];
                        for (int i = 0; i < 7; i++) c[i] = Color.FromRgb(b[i * 4], b[i * 4 + 1], b[i * 4 + 2]);
                        return c;
                    }
            }
            catch { }
            // Windows 11 default blue
            return new[] { "#99EBFF", "#4CC2FF", "#0091F8", "#0078D4", "#005FB8", "#004696", "#003073" }.ToColors();
        }

        static Color[] ToColors(this string[] hex)
        {
            var c = new Color[hex.Length];
            for (int i = 0; i < hex.Length; i++) c[i] = (Color)ColorConverter.ConvertFromString(hex[i]);
            return c;
        }

        static void Set(string key, string hex) => Set(key, (Color)ColorConverter.ConvertFromString(hex));
        static void Set(string key, Color c)
        {
            var b = new SolidColorBrush(c); b.Freeze();
            Application.Current.Resources[key] = b;
        }

        static Color WithAlpha(Color c, byte a) => Color.FromArgb(a, c.R, c.G, c.B);

        /// <summary>WinUI "elevation" border: a slightly darker line along the bottom edge.</summary>
        static void SetElevation(string key, string top, string bottom)
        {
            var b = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, 0), EndPoint = new Point(0, 3),
                RelativeTransform = new ScaleTransform(1, -1, 0.5, 0.5),
            };
            b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(bottom), 0.33));
            b.GradientStops.Add(new GradientStop((Color)ColorConverter.ConvertFromString(top), 1.0));
            b.Freeze();
            Application.Current.Resources[key] = b;
        }

        public static void Apply()
        {
            IsDark = ReadDark();
            var acc = ReadAccentPalette();
            bool d = IsDark;

            Set("WindowFallback",     d ? "#202020" : "#F3F3F3");
            Set("LayerBg",            d ? "#4C3A3A3A" : "#80FFFFFF");
            Set("CardBg",             d ? "#0DFFFFFF" : "#B3FFFFFF");
            Set("CardBgSecondary",    d ? "#08FFFFFF" : "#80F6F6F6");
            Set("CardBorder",         d ? "#19000000" : "#0F000000");
            Set("TextPrimary",        d ? "#FFFFFF" : "#E4000000");
            Set("TextSecondary",      d ? "#C5FFFFFF" : "#9E000000");
            Set("TextTertiary",       d ? "#87FFFFFF" : "#72000000");
            Set("TextDisabled",       d ? "#5DFFFFFF" : "#5C000000");
            Set("ControlFill",        d ? "#0FFFFFFF" : "#B3FFFFFF");
            Set("ControlFillHover",   d ? "#15FFFFFF" : "#80F9F9F9");
            Set("ControlFillPressed", d ? "#08FFFFFF" : "#4DF9F9F9");
            Set("ControlFillDisabled",d ? "#0BFFFFFF" : "#4DF9F9F9");
            Set("ControlStroke",      d ? "#12FFFFFF" : "#0F000000");
            SetElevation("ControlElevationBorder", d ? "#18FFFFFF" : "#0F000000", d ? "#12FFFFFF" : "#29000000");
            Set("TextControlBottom",  d ? "#8BFFFFFF" : "#72000000");
            Set("InputFillFocused",   d ? "#B31E1E1E" : "#FFFFFF");
            Set("SubtleHover",        d ? "#0FFFFFFF" : "#09000000");
            Set("SubtlePressed",      d ? "#0AFFFFFF" : "#06000000");
            Set("Divider",            d ? "#15FFFFFF" : "#0F000000");
            Set("FlyoutBg",           d ? "#2C2C2C" : "#F9F9F9");
            Set("FlyoutBorder",       d ? "#3A3A3A" : "#E0E0E0");
            Set("Smoke",              "#4D000000");
            Set("DialogBg",           d ? "#2B2B2B" : "#FFFFFF");
            Set("DialogFooterBg",     d ? "#202020" : "#F3F3F3");
            Set("DialogBorder",       d ? "#3A3A3A" : "#E0E0E0");
            Set("ToggleOffStroke",    d ? "#C5FFFFFF" : "#9E000000");
            Set("ToggleOffFill",      d ? "#0CFFFFFF" : "#06000000");
            Set("ScrollThumb",        d ? "#8BFFFFFF" : "#72000000");

            // Accent: darker shade on light theme, lighter shade on dark theme (as Windows 11 does)
            Color accent = d ? acc[1] : acc[4];
            Set("Accent", accent);
            Set("AccentHover", WithAlpha(accent, 0xE6));
            Set("AccentPressed", WithAlpha(accent, 0xCC));
            Set("AccentDisabled", d ? "#28FFFFFF" : "#37000000");
            Set("OnAccent", d ? "#000000" : "#FFFFFF");
            Set("OnAccentSecondary", d ? "#80000000" : "#B3FFFFFF");
            Set("OnAccentDisabled", d ? "#87FFFFFF" : "#FFFFFF");
            Set("AccentText", d ? acc[0] : acc[5]);
            SetElevation("AccentElevationBorder", "#14FFFFFF", d ? "#24000000" : "#66000000");

            Set("InfoSuccessBg",   d ? "#393D1B" : "#DFF6DD");
            Set("InfoSuccessIcon", d ? "#6CCB5F" : "#0F7B0F");
            Set("InfoWarningBg",   d ? "#433519" : "#FFF4CE");
            Set("InfoWarningIcon", d ? "#FCE100" : "#9D5D00");
            Set("InfoNeutralBg",   d ? "#08FFFFFF" : "#80F6F6F6");
            Set("InfoNeutralIcon", accent);
            Set("InfoErrorBg",     d ? "#442726" : "#FDE7E9");
            Set("InfoErrorIcon",   d ? "#FF99A4" : "#C42B1C");
        }

        // ------------------------------------------------------------------ DWM

        [StructLayout(LayoutKind.Sequential)]
        struct MARGINS { public int Left, Right, Top, Bottom; }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS m);

        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        const int DWMWA_SYSTEMBACKDROP_TYPE = 38;

        public static void ApplyWindow(Window w)
        {
            var hwnd = new WindowInteropHelper(w).Handle;
            if (hwnd == IntPtr.Zero) return;
            int dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, 4);
            int round = 2; // DWMWCP_ROUND
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, 4);

            if (MicaSupported)
            {
                var src = HwndSource.FromHwnd(hwnd);
                if (src?.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                var m = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
                DwmExtendFrameIntoClientArea(hwnd, ref m);
                int mica = 2; // DWMSBT_MAINWINDOW
                DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref mica, 4);
                w.Background = Brushes.Transparent;
            }
            else
            {
                w.SetResourceReference(Control.BackgroundProperty, "WindowFallback");
            }
        }
    }
}
