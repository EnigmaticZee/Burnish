using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace Burnish.App
{
    /// <summary>Light or dark, following the Windows setting while Burnish runs.</summary>
    static class Theme
    {
        public static event Action Changed;
        public static bool IsDark { get; private set; }

        public static void Follow(Application app)
        {
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category == UserPreferenceCategory.General) app.Dispatcher.BeginInvoke(new Action(() => Apply(app)));
            };
            Apply(app);
        }

        static void Apply(Application app)
        {
            IsDark = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int light && light == 0;
            Set(app, "WindowBackground", IsDark ? "#202020" : "#F7F7F7");
            Set(app, "TextPrimary", IsDark ? "#FFFFFF" : "#1B1B1B");
            Changed?.Invoke();
        }

        static void Set(Application app, string key, string colour)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(colour));
            brush.Freeze();
            app.Resources[key] = brush;
        }

        /// <summary>Windows draws the title bar, so it has to be told about dark mode.</summary>
        public static void PaintTitleBar(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            int dark = IsDark ? 1 : 0;
            if (handle != IntPtr.Zero) DwmSetWindowAttribute(handle, 20, ref dark, sizeof(int)); // DWMWA_USE_IMMERSIVE_DARK_MODE
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
