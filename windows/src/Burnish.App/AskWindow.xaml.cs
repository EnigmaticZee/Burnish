using System.Windows;

namespace Burnish.App
{
    /// <summary>Asked once, before the first update.</summary>
    public partial class AskWindow : Window
    {
        public AskWindow()
        {
            InitializeComponent();
            Bell.Source = Icons.Logo;
        }

        public bool RunInstallers => RunThem.IsChecked == true;

        void Continue(object sender, RoutedEventArgs e) => DialogResult = true;
    }
}
