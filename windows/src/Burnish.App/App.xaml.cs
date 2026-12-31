using System;
using System.IO;
using System.Linq;
using System.Runtime;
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
            Theme.Follow(this, choices.Look, choices.Glass);
            model = new Model(choices, path) { AskHowToInstall = AskHowToInstall };
            Theme.Changed += model.Repaint;
            // Once the click on the switch is over: the window it is in goes away.
            Theme.GlassSwitched += () => Dispatcher.BeginInvoke(new Action(ChangeWindow));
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

        void ShowWindow() => ShowWindow(null);

        void ShowWindow(Action<MainWindow> prepare)
        {
            if (window == null)
            {
                window = new MainWindow(model);
                if (size.Width > 0) window.InnerSize = size;
                var mine = window;
                window.Closed += (s, e) =>
                {
                    if (mine.WindowState == WindowState.Normal) size = mine.InnerSize;
                    if (window == mine) window = null; // otherwise another has taken its place
                    // Hand the window's memory back once it has really gone.
                    Dispatcher.BeginInvoke(new Action(() => { GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce; GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }), DispatcherPriority.ApplicationIdle);
                };
                prepare?.Invoke(window);
            }
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        /// <summary>Glass needs another kind of window, so a new one takes the old one's place.</summary>
        void ChangeWindow()
        {
            if (window == null || window.IsGlass == Theme.WantsGlass) return;
            var old = window;
            if (old.WindowState == WindowState.Normal) size = old.InnerSize;
            window = null;
            var place = old.InnerPlace;
            var state = old.WindowState;
            ShowWindow(w => { w.InnerPlace = place; w.WindowState = state; });
            old.Close();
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
