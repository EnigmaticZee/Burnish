using System.Windows;
using System.Windows.Controls;

namespace Burnish.App
{
    public partial class UpdatingPage : UserControl
    {
        public UpdatingPage() => InitializeComponent();

        void OpenPage(object sender, RoutedEventArgs e)
        {
            if (((FrameworkElement)sender).DataContext is RunItem item) WebPage.Open(item.Page);
        }
    }
}
