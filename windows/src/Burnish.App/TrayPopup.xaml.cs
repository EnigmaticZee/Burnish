using System;
using System.Windows;
using System.Windows.Input;

namespace Burnish.App
{
    /// <summary>The small list by the clock. It goes away as soon as the person clicks elsewhere.</summary>
    public partial class TrayPopup : Window
    {
        DateTime hidden;
        bool closing;

        internal TrayPopup(Model model, Action open)
        {
            DataContext = model;
            InitializeComponent();
            OpenButton.Click += (s, e) => { Hide(); open(); };
            SizeChanged += (s, e) => Place();
            // Alt+F4 really closes it, and a window on its way out can no longer be hidden.
            Closing += (s, e) => closing = true;
            Deactivated += (s, e) => { hidden = DateTime.UtcNow; if (!closing) Hide(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Hide(); };
        }

        /// <summary>Clicking the bell opens it, and clicking again closes it.</summary>
        public void Toggle()
        {
            // That second click has already hidden it, by taking the focus away.
            if (IsVisible || DateTime.UtcNow - hidden < TimeSpan.FromMilliseconds(300)) Hide();
            else Open();
        }

        public void Open()
        {
            Show();
            Place();
            Activate();
        }

        void Place()
        {
            var area = SystemParameters.WorkArea; // the screen without the taskbar, wherever that is
            // The room for its shadow is also the gap to the edge.
            Left = area.Left > 0 ? area.Left : area.Right - ActualWidth;
            Top = area.Top > 0 ? area.Top : area.Bottom - ActualHeight;
        }
    }
}
