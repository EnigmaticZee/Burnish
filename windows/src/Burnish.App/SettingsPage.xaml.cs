using System;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using System.Windows.Controls;

namespace Burnish.App
{
    public partial class SettingsPage : UserControl
    {
        public SettingsPage()
        {
            InitializeComponent();
            Bell.Source = Icons.Logo;
            Groups.SelectionChanged += (s, e) => ShowGroup();
            ShowGroup();
        }

        void ShowGroup()
        {
            for (int i = 0; i < Panels.Children.Count; i++) Panels.Children[i].Visibility = i == Groups.SelectedIndex ? Visibility.Visible : Visibility.Collapsed;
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
