using System;
using System.Windows;
using System.Windows.Media;
using Burnish.Core;
using Microsoft.Win32;

namespace Burnish.App
{
    /// <summary>
    /// Pale or dark, following the Windows setting unless the person fixed one, and with or without glass.
    /// When Windows is in a high-contrast theme, its own colours are used instead.
    /// </summary>
    static class Theme
    {
        sealed class Shade
        {
            public string Key, Pale, Dark, PaleGlass, DarkGlass;
            public Func<Color> Contrast;
        }

        static Shade S(string key, string pale, string dark, Func<Color> contrast, string paleGlass = null, string darkGlass = null) =>
            new Shade { Key = key, Pale = pale, Dark = dark, Contrast = contrast, PaleGlass = paleGlass, DarkGlass = darkGlass };

        static Color Back() => SystemColors.WindowColor;
        static Color Words() => SystemColors.WindowTextColor;
        static Color Strong() => SystemColors.HighlightColor;
        static Color OnStrong() => SystemColors.HighlightTextColor;

        // The last two are used by the big window when glass is on, where some of the desktop shows through.
        static readonly Shade[] Shades =
        {
            S("Win", "#FFFFFF", "#1B1815", Back, "#A8FFFFFF", "#B3181513"),
            S("Ink", "#20160A", "#F8F3EA", Words),
            S("Muted", "#6B6053", "#B3A898", Words, "#4A4036", "#CFC5B7"),
            S("BoxMuted", "#5A4F43", "#CFC5B7", Words, "#4A4036", "#CFC5B7"),
            S("Pill", "#F3F0EA", "#29241F", Back, "#80FFFFFF", "#1AFFFFFF"),
            S("PillOn", "#FFFFFF", "#443B32", Back, "#FFFFFF", "#2EFFFFFF"),
            S("Bar", "#20160A", "#F8F3EA", Back),
            S("BarInk", "#FFFFFF", "#20160A", Words),
            S("BarMuted", "#CDC2B2", "#6B6053", Words),
            S("BarButton", "#29FFFFFF", "#1A20160A", Back),
            S("Amber", "#F2AE43", "#F2AE43", Strong),
            S("OnAmber", "#20160A", "#20160A", OnStrong),
            S("Soft", "#FFFFFF", "#1FFFFFFF", Back, "#B3FFFFFF", "#1FFFFFFF"),
            S("Menu", "#FFFFFF", "#333130", Back),
            S("Outline", "#2920160A", "#00FFFFFF", Words),
            S("Line", "#1A20160A", "#1FFFFFFF", Words),
            S("Ring", "#83776A", "#A2968A", Words),
            S("SwitchOff", "#8C8174", "#7D7266", () => SystemColors.GrayTextColor),
            S("Track", "#2120160A", "#24FFFFFF", () => SystemColors.GrayTextColor),
            S("Progress", "#20160A", "#F2AE43", Strong),
            S("Box", "#F7F7F7", "#242322", Back, "#A8F7F7F7", "#9E242322"),
            S("BoxRow", "#ECECEC", "#333130", Back, "#B8FFFFFF", "#B3464442"),
            S("Rim", "#00FFFFFF", "#00FFFFFF", Words, "#BFFFFFFF", "#1FFFFFFF"),
            S("Hover", "#0D000000", "#12FFFFFF", Back),
            S("Edge", "#14000000", "#17FFFFFF", Words),
            // Only seen in high contrast, where the backgrounds alone can't show what is what.
            S("ContrastLine", "#00000000", "#00000000", Words),
            S("ContrastPicked", "#00000000", "#00000000", Strong),
        };

        static Look look;
        static bool glass, dark, contrast;

        /// <summary>Raised after the colours changed, on the window's thread.</summary>
        public static event Action Changed;
        /// <summary>Raised when glass was switched on or off, which needs a new window.</summary>
        public static event Action GlassSwitched;

        /// <summary>Windows 11 since its 2022 update can blur what is behind a window.</summary>
        public static bool CanGlass { get; } = Environment.OSVersion.Version.Build >= 22621;
        public static bool WantsGlass => glass && CanGlass;
        public static bool IsDark => dark;
        static bool ShowsGlass => WantsGlass && !contrast;

        public static void Follow(Application app, Look chosen, bool withGlass)
        {
            look = chosen;
            glass = withGlass;
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.Accessibility || e.Category == UserPreferenceCategory.Color)
                    app.Dispatcher.BeginInvoke(new Action(() => Apply(app)));
            };
            Apply(app);
        }

        public static void Use(Look chosen)
        {
            look = chosen;
            Apply(Application.Current);
        }

        public static void UseGlass(bool on)
        {
            if (glass == on) return;
            glass = on;
            Changed?.Invoke();
            GlassSwitched?.Invoke();
        }

        static void Apply(Application app)
        {
            dark = look == Look.Dark || (look == Look.SameAsWindows && WindowsIsDark());
            contrast = SystemParameters.HighContrast;
            foreach (var s in Shades) app.Resources[s.Key] = contrast ? Paint(s.Contrast()) : Paint(dark ? s.Dark : s.Pale);
            Changed?.Invoke();
        }

        /// <summary>Gives one window the glass colours, or takes them away again.</summary>
        public static void Dress(ResourceDictionary window)
        {
            foreach (var s in Shades)
            {
                string colour = dark ? s.DarkGlass : s.PaleGlass;
                if (ShowsGlass && colour != null) window[s.Key] = Paint(colour);
                else window.Remove(s.Key);
            }
        }

        // ---- The light tint of an app's icon. No hue gives a plain grey. ----
        public static Brush Box(double? hue) => dark ? Tint(0.240, 0.016, hue, 0.62) : Tint(0.985, 0.010, hue, 0.66);
        public static Brush Row(double? hue) => dark ? Tint(0.295, 0.030, hue, 0.80) : Tint(0.958, 0.026, hue, 0.80);
        /// <summary>The same as a row, for the pop-up, which is never glass.</summary>
        public static Brush Chip(double? hue) => dark ? Tint(0.295, 0.030, hue, 1) : Tint(0.958, 0.026, hue, 1);

        static Brush Tint(double light, double strength, double? hue, double onGlass)
        {
            if (contrast) return Paint(Back());
            var c = IconColour.ToRgb(light, hue == null ? 0 : strength, hue ?? 0);
            return Paint(Color.FromArgb((byte)(ShowsGlass ? onGlass * 255 : 255), c[0], c[1], c[2]));
        }

        static Brush Paint(string colour) => Paint((Color)ColorConverter.ConvertFromString(colour));
        static Brush Paint(Color colour)
        {
            var brush = new SolidColorBrush(colour);
            brush.Freeze();
            return brush;
        }

        static bool WindowsIsDark() =>
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int light && light == 0;
    }
}
