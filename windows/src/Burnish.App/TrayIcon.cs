using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows;
using Forms = System.Windows.Forms;

namespace Burnish.App
{
    /// <summary>The bell in the notification area: click for the updates, right-click for the menu.</summary>
    sealed class TrayIcon : IDisposable
    {
        readonly Forms.NotifyIcon icon;

        public TrayIcon(Action toggle, Action open, Action check, Action quit)
        {
            using (var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/Burnish.ico")).Stream)
                icon = new Forms.NotifyIcon { Icon = new Icon(stream, Forms.SystemInformation.SmallIconSize), Text = "Burnish" };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open Burnish", null, (s, e) => open());
            menu.Items.Add("Check for updates", null, (s, e) => check());
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit Burnish", null, (s, e) => quit());
            icon.ContextMenuStrip = menu;
            icon.MouseClick += (s, e) => { if (e.Button == Forms.MouseButtons.Left) toggle(); };
            icon.BalloonTipClicked += (s, e) => open();
            icon.Visible = true;
        }

        /// <summary>What pointing at the bell says.</summary>
        public void Say(string text) => icon.Text = text.Length > 60 ? text.Substring(0, 60) : text; // Windows allows 63

        public void Announce(List<AppItem> updates)
        {
            string names = updates[0].Name + (updates.Count == 1 ? " " + updates[0].NewVersion : updates.Count == 2 ? " and " + updates[1].Name
                : $", {updates[1].Name} and {updates.Count - 2} more");
            icon.ShowBalloonTip(10000, updates.Count == 1 ? "An update is ready" : updates.Count + " updates are ready", names, Forms.ToolTipIcon.None);
        }

        public void Tell(string title, string line) => icon.ShowBalloonTip(10000, title, line.Length > 250 ? line.Substring(0, 250) : line, Forms.ToolTipIcon.None);

        public void Dispose()
        {
            icon.Visible = false;
            icon.Dispose();
        }
    }
}
