using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;

namespace Burnish.App
{
    public partial class MainWindow : Window
    {
        readonly Model model;
        readonly Dictionary<Page, UserControl> pages = new Dictionary<Page, UserControl>();
        UpdatingPage updating;

        internal MainWindow(Model model)
        {
            this.model = model;
            DataContext = model;
            InitializeComponent();
            // On a small screen, open as large as fits instead of running off the edge.
            var screen = SystemParameters.WorkArea;
            MinWidth = Math.Min(MinWidth, screen.Width);
            MinHeight = Math.Min(MinHeight, screen.Height);
            Width = Math.Min(Width, screen.Width);
            Height = Math.Min(Height, screen.Height);
            // A maximised window reaches past the screen's edge by the width of its border.
            StateChanged += (s, e) =>
            {
                bool full = WindowState == WindowState.Maximized;
                Root.Margin = new Thickness(full ? 7 : 0);
                AutomationProperties.SetName(SizeButton, full ? "Restore" : "Maximise");
            };
            model.PropertyChanged += ModelChanged;
            Closed += (s, e) => model.PropertyChanged -= ModelChanged;
            Open(model.Page);
        }

        void ModelChanged(object sender, PropertyChangedEventArgs e) { if (string.IsNullOrEmpty(e.PropertyName)) ShowPage(); }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            // Rounded corners on Windows 11. Windows 10 has none and just says no.
            int round = 2;
            _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 33, ref round, sizeof(int));
        }

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        /// <summary>Opens a page as if it had been clicked.</summary>
        internal void Open(Page page) => ButtonFor(page).IsChecked = true;

        RadioButton ButtonFor(Page page) => page == Page.Updates ? UpdatesNav : page == Page.Installed ? InstalledNav
            : page == Page.Questions ? QuestionsNav : page == Page.Skipped ? SkippedNav : SettingsNav;

        void Go(object sender, RoutedEventArgs e) => model.Page = sender == UpdatesNav ? Page.Updates : sender == InstalledNav ? Page.Installed
            : sender == QuestionsNav ? Page.Questions : sender == SkippedNav ? Page.Skipped : Page.Settings;

        void ShowPage()
        {
            UserControl wanted;
            if (model.Page == Page.Updates && model.Run != null) wanted = updating ?? (updating = new UpdatingPage());
            else if (!pages.TryGetValue(model.Page, out wanted)) pages[model.Page] = wanted = NewPage(model.Page);
            if (Sheet.Content != wanted) Sheet.Content = wanted;
        }

        static UserControl NewPage(Page page)
        {
            switch (page)
            {
                case Page.Updates: return new UpdatesPage();
                case Page.Installed: return new InstalledPage();
                case Page.Questions: return new QuestionsPage();
                case Page.Skipped: return new SkippedPage();
                default: return new SettingsPage();
            }
        }

        /// <summary>For the pictures: opens one of the four groups in Settings.</summary>
        internal void OpenSettings(int group)
        {
            Open(Page.Settings);
            ((SettingsPage)pages[Page.Settings]).Open(group);
        }

        void MinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void SizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        void CloseClick(object sender, RoutedEventArgs e) => Close();
    }
}
