using System.Windows;
using System.Windows.Controls;

namespace Burnish.App
{
    public partial class UpdatesPage : UserControl
    {
        public UpdatesPage() => InitializeComponent();

        void OpenNotes(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is AppItem item) WebPage.Open(item.NotesAddress);
        }
    }
}
