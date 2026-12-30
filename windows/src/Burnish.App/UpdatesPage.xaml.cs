using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Burnish.App
{
    public partial class UpdatesPage : UserControl
    {
        public UpdatesPage() => InitializeComponent();

        void OpenNotes(object sender, RoutedEventArgs e)
        {
            // Only ever a web page: the address comes from a catalogue, not from us.
            if (((FrameworkElement)sender).DataContext is AppItem item && Uri.TryCreate(item.NotesAddress, UriKind.Absolute, out var address)
                && address.Scheme == Uri.UriSchemeHttps)
                Process.Start(new ProcessStartInfo(address.AbsoluteUri) { UseShellExecute = true });
        }
    }
}
