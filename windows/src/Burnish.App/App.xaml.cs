using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.App
{
    /// <summary>Starts Burnish: the bell by the clock, its pop-up, the window, and the regular check.</summary>
    public partial class App : Application
    {
        Mutex instance;
        EventWaitHandle showSignal;
        TrayIcon tray;
        TrayPopup popup;
        MainWindow window; // null while closed, so a Burnish that only waits by the clock stays small
        Size size;
        Model model;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            if (e.Args.Length == 2 && e.Args[0] == "--render-previews")
            {
                Shutdown(Previews.Render(e.Args[1]));
                return;
            }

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

            string path = Path.Combine(Checker.DataFolder, "choices.json");
            var choices = Choices.Load(path);
            Theme.Follow(this, choices.Look);
            model = new Model(choices, path) { AskHowToInstall = AskHowToInstall };
            tray = new TrayIcon(() => (popup ?? (popup = new TrayPopup(model, ShowWindow))).Toggle(), ShowWindow, () => _ = model.CheckAsync(), Quit);
            model.News += tray.Announce;
            model.PropertyChanged += (s, args) => { if (string.IsNullOrEmpty(args.PropertyName)) tray.Say("Burnish: " + model.PopupTitle); };

            var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            clock.Tick += (s, args) =>
            {
                model.TimePassed();
                if (model.IsCheckDue) _ = model.CheckAsync();
            };
            clock.Start();
            if (model.IsCheckDue) _ = model.CheckAsync();

            // Starting with Windows (--minimized) stays quietly in the tray.
            if (!e.Args.Contains("--minimized")) ShowWindow();
        }

        bool AskHowToInstall()
        {
            ShowWindow();
            var ask = new AskWindow { Owner = window };
            if (ask.ShowDialog() != true) return false;
            model.Choices.RunInstallers = ask.RunInstallers;
            model.Save();
            return true;
        }

        void ShowWindow()
        {
            if (window == null)
            {
                window = new MainWindow(model);
                if (size.Width > 0) { window.Width = size.Width; window.Height = size.Height; }
                window.Closed += (s, e) =>
                {
                    if (window.WindowState == WindowState.Normal) size = new Size(window.ActualWidth, window.ActualHeight);
                    window = null;
                    // Hand the window's memory back once it has really gone.
                    Dispatcher.BeginInvoke(new Action(() => { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }), DispatcherPriority.ApplicationIdle);
                };
            }
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        void Quit() => Shutdown(0);

        protected override void OnExit(ExitEventArgs e)
        {
            tray?.Dispose();
            instance?.Dispose();
            base.OnExit(e);
        }
    }
}
