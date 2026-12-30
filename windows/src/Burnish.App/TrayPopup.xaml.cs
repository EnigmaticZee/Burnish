using System;
using System.Windows;
using System.Windows.Input;

namespace Burnish.App
{
    /// <summary>The small list by the clock. It goes away as soon as the person clicks elsewhere.</summary>
    public partial class TrayPopup : Window
    {
        DateTime hidden;

        internal TrayPopup(Model model, Action open)
        {
            DataContext = model;
            InitializeComponent();
            OpenButton.Click += (s, e) => { Hide(); open(); };
            SizeChanged += (s, e) => Place();
            Deactivated += (s, e) => { hidden = DateTime.UtcNow; Hide(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Hide(); };
        }

        /// <summary>Clicking the bell opens it, and clicking again closes it.</summary>
        public void Toggle()
        {
            // That second click has already hidden it, by taking the focus away.
            if (IsVisible || DateTime.UtcNow - hidden < TimeSpan.FromMilliseconds(300)) { Hide(); return; }
            Show();
            Place();
            Activate();
        }

        void Place()
        {
            var area = SystemParameters.WorkArea; // the screen without the taskbar, wherever that is
            Left = area.Left > 0 ? area.Left + 12 : area.Right - ActualWidth - 12;
            Top = area.Top > 0 ? area.Top + 12 : area.Bottom - ActualHeight - 12;
        }
    }
}
