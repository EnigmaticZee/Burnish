using System;
using System.Windows;
using System.Windows.Media;
using Burnish.Core;
using Microsoft.Win32;

namespace Burnish.App
{
    /// <summary>
    /// Pale or dark, following the Windows setting unless the person fixed one. When Windows is in a
    /// high-contrast theme, its own colours are used instead.
    /// </summary>
    static class Theme
    {
        // Name, pale, dark, high contrast.
        static readonly (string Key, string Pale, string Dark, Func<Color> Contrast)[] Colours =
        {
            ("Surround", "#F1EFEB", "#151311", () => SystemColors.WindowColor),
            ("Sheet", "#FFFFFF", "#211E1A", () => SystemColors.WindowColor),
            ("Ink", "#241703", "#F6F1E8", () => SystemColors.WindowTextColor),
            ("Muted", "#5F5647", "#B8AFA1", () => SystemColors.WindowTextColor),
            ("Line", "#E8E3DA", "#38332B", () => SystemColors.WindowTextColor),
            ("Edge", "#CFC7BA", "#544C40", () => SystemColors.WindowTextColor),
            ("Selected", "#FBEFD9", "#3B2F1C", () => SystemColors.WindowColor),
            // Only seen in high contrast, where the background alone can't show what is selected.
            ("SelectedEdge", "#00000000", "#00000000", () => SystemColors.HighlightColor),
            ("Hover", "#0D000000", "#12FFFFFF", () => SystemColors.WindowColor),
            ("NavOn", "#12000000", "#1AFFFFFF", () => SystemColors.WindowColor),
            ("Link", "#8A4B0A", "#F0B557", () => SystemColors.HotTrackColor),
            ("Accent", "#A35F12", "#EFAE48", () => SystemColors.HighlightColor),
            ("OnAccent", "#FFFFFF", "#241703", () => SystemColors.HighlightTextColor),
            ("Primary", "#EFAE48", "#EFAE48", () => SystemColors.HighlightColor),
            ("OnPrimary", "#241703", "#241703", () => SystemColors.HighlightTextColor),
            ("Track", "#EFE9DE", "#3D372E", () => SystemColors.WindowColor),
            ("Progress", "#D98A1F", "#EFAE48", () => SystemColors.HighlightColor),
            ("Faint", "#9A9082", "#8D8375", () => SystemColors.WindowTextColor),
            ("SwitchOff", "#8F8778", "#6E6557", () => SystemColors.GrayTextColor),
        };

        static Look look;

        public static void Follow(Application app, Look chosen)
        {
            look = chosen;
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

        static void Apply(Application app)
        {
            bool dark = look == Look.Dark || (look == Look.SameAsWindows && WindowsIsDark());
            bool contrast = SystemParameters.HighContrast;
            foreach (var c in Colours)
            {
                var brush = new SolidColorBrush(contrast ? c.Contrast() : (Color)ColorConverter.ConvertFromString(dark ? c.Dark : c.Pale));
                brush.Freeze();
                app.Resources[c.Key] = brush;
            }
        }

        static bool WindowsIsDark() =>
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int light && light == 0;
    }
}
