using System;
using System.IO;
using System.Linq;
using System.Windows;
using Microsoft.Win32;
using System.Windows.Controls;
using System.Windows.Media.Imaging;

namespace Burnish.App
{
    public partial class SettingsPage : UserControl
    {
        public SettingsPage()
        {
            InitializeComponent();
            // An .ico holds several sizes; take the largest instead of the first.
            var sizes = BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/Burnish.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames;
            Bell.Source = sizes.OrderByDescending(f => f.PixelWidth).First();
        }

        /// <summary>For the pictures: which group is open.</summary>
        internal void Open(int group) => Groups.SelectedIndex = group;

        // Checked, not Click: screen readers choose an answer without clicking it.
        void ChooseRun(object sender, RoutedEventArgs e) => ((Model)DataContext).Settings.ChooseInstaller(true);
        void ChooseShow(object sender, RoutedEventArgs e) => ((Model)DataContext).Settings.ChooseInstaller(false);

        void SaveDiagnostics(object sender, RoutedEventArgs e)
        {
            var dialog = new SaveFileDialog { FileName = "Burnish diagnostics.txt", Filter = "Text|*.txt" };
            if (dialog.ShowDialog() != true) return;
            try { File.WriteAllText(dialog.FileName, ((Model)DataContext).Diagnostics()); }
            catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
            {
                MessageBox.Show(Window.GetWindow(this), "Burnish couldn't save the file: " + problem.Message, "Burnish");
            }
        }
    }
}
