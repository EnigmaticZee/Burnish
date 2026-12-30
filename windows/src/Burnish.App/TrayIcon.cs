using System;
using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Burnish.App
{
    /// <summary>The bell in the notification area: open the window, or quit.</summary>
    sealed class TrayIcon : IDisposable
    {
        readonly Forms.NotifyIcon icon;

        public TrayIcon(Action open, Action quit)
        {
            using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Burnish.ico")).Stream)
                icon = new Forms.NotifyIcon { Icon = new Icon(stream, Forms.SystemInformation.SmallIconSize), Text = "Burnish" };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open Burnish", null, (s, e) => open());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit Burnish", null, (s, e) => quit());
            icon.ContextMenuStrip = menu;
            icon.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) open(); };
            icon.Visible = true;
        }

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
        }
    }
}
