using System;
using System.Linq;
using System.Threading;
using System.Windows;

namespace Burnish.App
{
    /// <summary>The shell: a tray icon and a window. The window is empty until its design is agreed.</summary>
    public partial class App : Application
    {
        Mutex instance;
        EventWaitHandle showSignal;
        TrayIcon tray;
        MainWindow window;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // One copy at a time: starting Burnish again brings the first copy's window forward.
            instance = new Mutex(true, "Burnish.SingleInstance", out bool first);
            showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Burnish.ShowWindow");
            if (!first)
            {
                showSignal.Set();
                Shutdown(0);
                return;
            }
            new Thread(() =>
            {
                while (showSignal.WaitOne()) Dispatcher.BeginInvoke(new Action(ShowWindow));
            }) { IsBackground = true }.Start();

            Theme.Follow(this);
            window = new MainWindow();
            tray = new TrayIcon(ShowWindow, Quit);
            // Starting with Windows (--minimized) stays quietly in the tray.
            if (!e.Args.Contains("--minimized")) ShowWindow();
        }

        void ShowWindow()
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        void Quit()
        {
            window.AllowClose = true;
            window.Close();
            Shutdown(0);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            tray?.Dispose();
            instance?.Dispose();
            base.OnExit(e);
        }
    }
}
