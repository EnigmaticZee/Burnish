using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Burnish.Core;

namespace Burnish.App
{
    /// <summary>
    /// Saves a picture of every screen in pale and dark, with made-up apps, so a change to the look can be
    /// checked without a Windows PC: Burnish.exe --render-previews &lt;folder&gt;.
    /// </summary>
    static class Previews
    {
        public static int Render(string folder)
        {
            try
            {
                Directory.CreateDirectory(folder);
                Theme.Follow(Application.Current, Look.Pale, false);
                foreach (var look in new[] { Look.Pale, Look.Dark })
                {
                    Theme.Use(look);
                    string Name(string screen) => Path.Combine(folder, $"{screen}-{look.ToString().ToLowerInvariant()}.png");

                    var model = Sample();
                    var window = new MainWindow(model);
                    Offscreen(window);
                    foreach (var page in new[] { Page.Updates, Page.Installed, Page.Questions, Page.Skipped })
                    {
                        window.Open(page);
                        if (page == Page.Installed) model.InstalledApp = model.Installed.Single(i => i.Name == "Slow Radio");
                        Save(window, Name(page.ToString().ToLowerInvariant()));
                    }
                    foreach (var tab in new[] { Tab.Checks, Tab.Details, Tab.History })
                    {
                        window.Open(tab == Tab.History ? Page.Installed : Page.Updates);
                        model.Tab = tab;
                        model.Repaint();
                        Save(window, Name("tab-" + tab.ToString().ToLowerInvariant()));
                    }
                    model.Tab = Tab.Overview;
                    model.Repaint();
                    for (int group = 0; group < 4; group++)
                    {
                        window.OpenSettings(group);
                        Save(window, Name("settings-" + (group + 1)));
                    }
                    window.Open(Page.Updates);
                    model.Pretend(new SelfUpdate { Version = "1.1.0", Address = "", Page = "" });
                    Save(window, Name("new-burnish"));
                    window.OpenSettings(3);
                    Save(window, Name("new-burnish-about"));
                    model.Pretend(null);
                    window.Open(Page.Updates);
                    model.Run = SampleRun(model);
                    Save(window, Name("updating"));
                    model.Run.Selected = model.Run.Items[2];
                    model.Run.Selected.Ask("This version comes from github.com/harbour/light, and Burnish can't confirm that earlier ones did too. The file matches its published checksum.", "Install it", new System.Threading.Tasks.TaskCompletionSource<bool>());
                    Save(window, Name("needs-an-answer"));
                    var slow = model.Installed.Single(i => i.Name == "Slow Radio");
                    model.Run = new UpdateRun(new[] { new RunItem(slow, slow.Past[1].Of) });
                    model.Run.Selected.Ask("151.0.7922 goes in over 152.0.7961. Most settings stay, but some apps lose them or refuse to go back. Older versions also miss later security fixes.", "Go back", new System.Threading.Tasks.TaskCompletionSource<bool>());
                    Save(window, Name("go-back"));
                    model.Run = null;
                    model.Show(new List<AppItem>(), DateTime.UtcNow);
                    Save(window, Name("nothing-to-update"));
                    window.Close();

                    var popup = new TrayPopup(Sample(), () => { });
                    Offscreen(popup);
                    Save(popup, Name("pop-up"));
                    popup.Close();

                    var ask = new AskWindow { WindowStartupLocation = WindowStartupLocation.Manual };
                    Offscreen(ask);
                    Save(ask, Name("first-update"));
                    ask.Close();
                }
                return 0;
            }
            catch (Exception e)
            {
                File.WriteAllText(Path.Combine(folder, "failed.txt"), e.ToString());
                return 1;
            }
        }

        static void Offscreen(Window window)
        {
            window.ShowActivated = false;
            window.ShowInTaskbar = false;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = window.Top = -5000;
            window.Show();
        }

        static void Save(Window window, string path)
        {
            window.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); // let it draw first
            var content = (FrameworkElement)window.Content;
            if (window is MainWindow)
            {
                // The size the design was drawn at, with its shadow, however small this screen is.
                content.Measure(new Size(1056, 716));
                content.Arrange(new Rect(0, 0, 1056, 716));
                content.UpdateLayout();
            }
            var edge = content.Margin;
            int width = (int)Math.Ceiling(content.ActualWidth + edge.Left + edge.Right), height = (int)Math.Ceiling(content.ActualHeight + edge.Top + edge.Bottom);
            var picture = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
            picture.Render(content);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(picture));
            using (var file = File.Create(path)) png.Save(file);
        }

        // ---- Made-up apps ----
        static Model Sample()
        {
            var choices = new Choices { RunInstallers = true };
            var model = new Model(choices, null) { Updater = new NoUpdater() };
            var items = new List<AppItem>
            {
                Item(model, "Paper Kite", "161.0", "162.0.2", "29 December", "Notes keep their colour after a restart.", "Private windows open faster.", "Fixes a crash when printing long pages."),
                Item(model, "Little Lathe", "5.2.1", "5.3.0", "22 December", "Faster previews in large scenes.", "Fixes files that would not open from a network drive."),
                Item(model, "Corner Table", "1.0.9230", "1.0.9241", "28 December", "Fixes screen sharing on two monitors."),
                Item(model, "Blue Pencil", "4.51.80", "4.52.119", "16 December", "Search remembers your last filters."),
                Item(model, "Quiet Post", "6.4.1", "6.5.0", "27 December", "Folders can be reordered by dragging."),
                Item(model, "Harbour Light", "3.8.0", "4.0.0", "12 December", "A new home screen."),
                Item(model, "Wayfinder", "4.3.9", "5.1.0", "19 December", "Connects faster after the PC wakes up."),
                new AppItem(model, new CheckResult { App = App("Slow Radio", "152.0.7961"), Status = Status.UpToDate, Match = Sure("Slow Radio") }),
                new AppItem(model, new CheckResult { App = App("Desk Lamp Control", "2.4.1"), Status = Status.CantCheck, Reason = "Not in WinGet's catalogue" }),
                Unsure(model),
            };
            choices.Skip(items.Single(i => i.Name == "Wayfinder").Result);
            items.Single(i => i.Name == "Slow Radio").Use(new List<PastVersion>
            {
                new PastVersion { Version = "152.0.7961", Since = DateTime.UtcNow.AddDays(-1) },
                new PastVersion { Version = "151.0.7922", Since = DateTime.UtcNow.AddDays(-22), Again = new Installer() },
                new PastVersion { Version = "150.0.7871" },
            }, checksum => false);
            string[] colours = { "#E8762C", "#2F6FDE", "#7A4FD8", "#D6455D", "#1E9E8A", "#E0A100", "#4C5BD4", "#C2447F", "#6B6B6B", "#D9822B" };
            for (int i = 0; i < items.Count; i++) items[i].UsePicture(Picture(items[i].Name, colours[i % colours.Length]));
            model.Show(items, DateTime.UtcNow.AddMinutes(-7));
            return model;
        }

        /// <summary>An icon in one colour with a letter on it.</summary>
        static ImageSource Picture(string name, string colour)
        {
            var visual = new DrawingVisual();
            using (var draw = visual.RenderOpen())
            {
                var back = (Color)ColorConverter.ConvertFromString(colour);
                draw.DrawRoundedRectangle(new LinearGradientBrush(Color.Add(back, Color.FromRgb(30, 30, 30)), back, 90), null, new Rect(4, 4, 248, 248), 58, 58);
                var letter = new FormattedText(name.Substring(0, 1), System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    new Typeface((FontFamily)Application.Current.Resources["AppFont"], FontStyles.Normal, FontWeights.Bold, FontStretches.Normal), 150, Brushes.White, 1);
                draw.DrawText(letter, new Point(128 - letter.Width / 2, 128 - letter.Height / 2));
            }
            var picture = new RenderTargetBitmap(256, 256, 96, 96, PixelFormats.Pbgra32);
            picture.Render(visual);
            picture.Freeze();
            return picture;
        }

        static InstalledApp App(string name, string version) => new InstalledApp { Name = name, Publisher = name + " Ltd", ListedVersion = version };
        static Match Sure(string name) => new Match { Package = Listed(name, name.Replace(" ", ""), ""), Confidence = Confidence.High, Reason = "Same product code and name" };
        static Package Listed(string name, string id, string version) => new Package { Name = name, Id = "Sample." + id, LatestVersion = version };

        static AppItem Item(Model model, string name, string version, string next, string released, params string[] notes) =>
            new AppItem(model, new CheckResult { App = App(name, version), Status = Status.UpdateAvailable, Match = Sure(name), NewVersion = next, IsMajorUpgrade = version[0] != next[0] })
            {
                Released = released, Notes = notes.ToList(),
            };

        static AppItem Unsure(Model model)
        {
            var packages = new[] { Listed("Paper Lantern", "PaperLantern", "1.97.4"), Listed("Paper Lantern Beta", "PaperLantern.Beta", "1.98.2") };
            var item = new AppItem(model, new CheckResult
            {
                App = App("Paper Lantern", "1.97.1"), Status = Status.NeedsConfirmation,
                Match = new Match { Package = packages[0], Candidates = packages, Confidence = Confidence.Low },
            });
            item.Answers[0].Chosen = true;
            return item;
        }

        static UpdateRun SampleRun(Model model)
        {
            var run = new UpdateRun(model.Updates.Select(u => new RunItem(u)));
            foreach (var item in run.Items) { item.From = "the maker's own site"; item.Signer = item.Name + " Ltd"; }
            run.Items[0].Part = 1;
            run.Items[0].Stage = Stage.Updated;
            run.Items[1].Stage = Stage.Downloading;
            run.Items[1].Megabytes = 391;
            run.Items[1].Part = 0.62;
            run.Selected = run.Items[1];
            return run;
        }

        /// <summary>Makes the buttons look ready in the pictures. It installs nothing.</summary>
        sealed class NoUpdater : IUpdater
        {
            public PackageDetails DetailsOf(CheckResult result) => null;
            public System.Threading.Tasks.Task RunAsync(UpdateRun run, bool runInstallers, bool keep) => System.Threading.Tasks.Task.CompletedTask;
        }
    }
}
