using System.ComponentModel;
using System.Windows;

namespace Burnish.App
{
    public partial class MainWindow : Window
    {
        /// <summary>Closing hides the window to the tray unless Burnish is quitting.</summary>
        public bool AllowClose { get; set; }

        public MainWindow()
        {
            InitializeComponent();
            SourceInitialized += (s, e) => Theme.PaintTitleBar(this);
            Theme.Changed += () => Theme.PaintTitleBar(this);
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!AllowClose)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnClosing(e);
        }
    }
}
