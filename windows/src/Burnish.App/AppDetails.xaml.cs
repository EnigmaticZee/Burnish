using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace Burnish.App
{
    public partial class AppDetails : UserControl
    {
        public AppDetails() => InitializeComponent();

        AppItem Item => DataContext as AppItem;

        void OpenNotes(object sender, RoutedEventArgs e) => WebPage.Open(Item?.NotesAddress);
        void SeeAll(object sender, RoutedEventArgs e) { if (Item != null) Item.IsChecks = true; }

        void OpenFolder(object sender, RoutedEventArgs e)
        {
            // Only ever a folder: Explorer would run anything else.
            if (Item?.Location is string folder && Directory.Exists(folder)) Process.Start("explorer.exe", "\"" + folder.TrimEnd('\\') + "\"")?.Dispose();
        }
    }
}
