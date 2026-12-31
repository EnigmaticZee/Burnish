using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Burnish.Core;
using Burnish.Windows;

namespace Burnish.App
{
    /// <summary>Starts Burnish: the bell by the clock, its pop-up, the window, and the regular check.</summary>
    public partial class App : Application
    {
        Mutex instance;
        EventWaitHandle showSignal, quitSignal;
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

            if (e.Args.Contains("--quit")) // from Burnish's own installer, which can't replace a program that is running
            {
                try { if (EventWaitHandle.TryOpenExisting("Burnish.Quit", out var quit)) quit.Set(); }
                catch (UnauthorizedAccessException) { /* it runs as administrator; the installer says that it's still open */ }
                Shutdown(0);
                return;
            }

            // One copy at a time: starting Burnish again brings the first copy's window forward.
            try
            {
                instance = new Mutex(true, "Burnish.SingleInstance", out bool first);
                showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Burnish.ShowWindow");
                quitSignal = new EventWaitHandle(false, EventResetMode.AutoReset, "Burnish.Quit");
                if (!first)
                {
                    AllowSetForegroundWindow(-1); // this copy was clicked, so only it may let the other come forward
                    showSignal.Set();
                    Shutdown(0);
                    return;
                }
            }
            catch (UnauthorizedAccessException) // the first copy runs as administrator and can't be reached from here
            {
                Shutdown(0);
                return;
            }
            new Thread(() =>
            {
                while (true)
                    if (WaitHandle.WaitAny(new WaitHandle[] { showSignal, quitSignal }) == 0) Dispatcher.BeginInvoke(new Action(ShowWindow));
                    else Dispatcher.BeginInvoke(new Action(() => { if (model?.IsBusy != true) Shutdown(0); }));
            }) { IsBackground = true }.Start();

            string path = Path.Combine(Checker.DataFolder, "choices.json");
            Choices choices = null;
            // A backup or a virus scanner may have the file for a moment.
            for (int tries = 0; choices == null; tries++)
                try { choices = Choices.Load(path); }
                catch (Exception problem) when (problem is IOException || problem is UnauthorizedAccessException)
                {
                    if (tries < 8) { Thread.Sleep(250); continue; }
                    // Start all the same, and don't write over what is in it.
                    choices = new Choices();
                    path = null;
                }
            Theme.Follow(this, choices.Look, choices.Glass);
            ChooseDrawing();
            model = new Model(choices, path) { AskHowToInstall = AskHowToInstall, Updater = new Updating(), Quit = () => Shutdown(0) };
            Theme.Changed += model.Repaint;
            // Once the click on the switch is over: the window it is in goes away.
            Theme.GlassSwitched += () => Dispatcher.BeginInvoke(new Action(ChangeWindow));
            tray = new TrayIcon(TogglePopup, ShowWindow, () => { ShowPopup(); _ = model.CheckAsync(); }, Quit);
            model.News += tray.Announce;
            model.Told += (title, line) => { if (window == null || !window.IsActive) tray.Tell(title, line); };
            model.PropertyChanged += (s, args) => { if (string.IsNullOrEmpty(args.PropertyName) || args.PropertyName == nameof(Model.PopupTitle)) tray.Say("Burnish: " + model.PopupTitle); };

            if (path == null) tray.Tell("Burnish can't read your settings", "Another program is using the file. Until Burnish starts again, nothing you change is saved.");
            else if (choices.ToldAboutBurnish == SettingsModel.VersionNumber)
            {
                tray.Tell("Burnish is updated", "This is " + SettingsModel.VersionNumber + ".");
                choices.ToldAboutBurnish = null;
                model.Save();
            }

            if (Past.Unfinished is string unfinished)
            {
                Past.Unfinished = null;
                Dispatcher.BeginInvoke(new Action(() => MessageBox.Show(unfinished, "Burnish", MessageBoxButton.OK, MessageBoxImage.Warning)));
            }

            var clock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
            clock.Tick += (s, args) =>
            {
                model.TimePassed();
                if (model.IsCheckDue) _ = model.CheckAsync(true);
                model.LookForBurnishIfDue();
            };
            clock.Start();
            if (model.IsCheckDue) _ = model.CheckAsync(true);
            model.LookForBurnishIfDue();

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

        TrayPopup Popup()
        {
            model.CheckForSomebodyLooking();
            if (popup == null)
            {
                popup = new TrayPopup(model, ShowWindow);
                popup.Closed += (s, e) => popup = null;
            }
            return popup;
        }
        void TogglePopup() => Popup().Toggle();
        void ShowPopup() => Popup().Open();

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
                    if (window != mine) return; // another has taken its place
                    window = null;
                    model.DropLargeIcons();
                    // Once the window has really gone.
                    Dispatcher.BeginInvoke(new Action(Memory.Rest), DispatcherPriority.ApplicationIdle);
                };
                prepare?.Invoke(window);
            }
            model.CheckForSomebodyLooking();
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }

        /// <summary>
        /// The normal window is mostly still, and drawing it without the graphics card keeps the card's driver
        /// out of memory. Glass is Windows' own effect and needs the ordinary way.
        /// </summary>
        static void ChooseDrawing() => RenderOptions.ProcessRenderMode = Theme.WantsGlass ? RenderMode.Default : RenderMode.SoftwareOnly;

        /// <summary>Glass needs another kind of window, so a new one takes the old one's place.</summary>
        void ChangeWindow()
        {
            if (window == null || window.IsGlass == Theme.WantsGlass) return;
            ChooseDrawing();
            var old = window;
            if (old.WindowState == WindowState.Normal) size = old.InnerSize;
            window = null;
            var place = old.InnerPlace;
            var state = old.WindowState;
            ShowWindow(w => { w.InnerPlace = place; w.WindowState = state; });
            old.Close();
        }

        /// <summary>Stopping half way could leave an app removed and not yet put back.</summary>
        void Quit()
        {
            if (model.IsBusy && MessageBox.Show("Burnish is in the middle of an update. Quitting now could leave an app half installed.\n\nQuit anyway?", "Burnish",
                MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            Shutdown(0);
        }

        protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
        {
            if (model?.IsBusy == true) e.Cancel = true; // Windows then says what it's waiting for, and the person can still go on
            base.OnSessionEnding(e);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool AllowSetForegroundWindow(int process);

        protected override void OnExit(ExitEventArgs e)
        {
            tray?.Dispose();
            instance?.Dispose();
            base.OnExit(e);
        }
    }
}
