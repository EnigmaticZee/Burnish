using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;

namespace Burnish.App
{
    public partial class MainWindow : Window
    {
        const double Room = 28; // around the window, for its shadow
        const double HeaderHeight = 62;

        readonly Model model;
        readonly WindowChrome chrome;
        readonly Dictionary<Page, UserControl> pages = new Dictionary<Page, UserControl>();
        UpdatingPage updating;

        /// <summary>
        /// There are two kinds. The normal one is a see-through window with its own round corners and shadow
        /// drawn in it. Windows can't blur what is behind that kind, so the glass one is an ordinary window
        /// that Windows itself rounds, blurs and gives a shadow. Switching means making a new window.
        /// </summary>
        internal bool IsGlass { get; }
        double Around => IsGlass ? 0 : Room;

        internal MainWindow(Model model)
        {
            this.model = model;
            IsGlass = Theme.WantsGlass;
            DataContext = model;
            WindowStyle = WindowStyle.None; // or Windows draws its own buttons under the glass
            AllowsTransparency = !IsGlass;
            InitializeComponent();
            if (IsGlass) Shade.Visibility = Visibility.Collapsed;
            chrome = new WindowChrome { CornerRadius = new CornerRadius(0), UseAeroCaptionButtons = false, GlassFrameThickness = new Thickness(IsGlass ? -1 : 0) };
            WindowChrome.SetWindowChrome(this, chrome);
            // On a small screen, open as large as fits instead of running off the edge.
            var screen = SystemParameters.WorkArea;
            MinWidth = Math.Min(860 + 2 * Around, screen.Width);
            MinHeight = Math.Min(520 + 2 * Around, screen.Height);
            InnerSize = new Size(1000, 660);
            Dress();
            Shape();

            Theme.Changed += Dress;
            model.PropertyChanged += ModelChanged;
            StateChanged += (s, e) => Shape();
            SizeChanged += (s, e) => Shape();
            LocationChanged += (s, e) => Shape();
            Closed += (s, e) => { model.PropertyChanged -= ModelChanged; Theme.Changed -= Dress; };
            Open(model.Page);
            ShowPage();
        }

        /// <summary>The size of what the person sees, without the shadow.</summary>
        internal Size InnerSize
        {
            get => new Size(ActualWidth - 2 * Around, ActualHeight - 2 * Around);
            set
            {
                Width = Math.Min(value.Width + 2 * Around, SystemParameters.WorkArea.Width);
                Height = Math.Min(value.Height + 2 * Around, SystemParameters.WorkArea.Height);
            }
        }

        /// <summary>The top left corner of what the person sees.</summary>
        internal Point InnerPlace
        {
            get => new Point(Left + Around, Top + Around);
            set
            {
                WindowStartupLocation = WindowStartupLocation.Manual;
                Left = value.X - Around;
                Top = value.Y - Around;
            }
        }

        void ModelChanged(object sender, PropertyChangedEventArgs e)
        {
            if (!string.IsNullOrEmpty(e.PropertyName)) return;
            Open(model.Page); // the model may have turned to another one, for a question
            ShowPage();
        }

        void Dress()
        {
            if (!IsGlass) return;
            Theme.Dress(Resources);
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero) Tell(handle, 20, Theme.IsDark ? 1 : 0); // dark or light glass
        }

        /// <summary>Filling the screen or snapped to a side of it, the window is square and goes right to the edge.</summary>
        void Shape()
        {
            bool full = WindowState == WindowState.Maximized, flat = full || (!IsGlass && IsSnapped());
            // The edge that resizes and the bar that moves the window end together where the page begins, or they would take its clicks.
            chrome.ResizeBorderThickness = new Thickness(full ? 0 : flat ? 5 : Around + 5);
            chrome.CaptionHeight = full ? HeaderHeight : HeaderHeight - 5;
            if (IsGlass)
            {
                Face.CornerRadius = new CornerRadius(0);
                Face.BorderThickness = new Thickness(0);
                return;
            }
            Root.Margin = new Thickness(flat ? 0 : Room);
            Shade.Visibility = flat ? Visibility.Collapsed : Visibility.Visible;
            Face.CornerRadius = new CornerRadius(flat ? 0 : 28);
            Face.BorderThickness = new Thickness(full ? 0 : 1); // beside another window it still needs an edge
        }

        bool IsSnapped()
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero || !GetWindowRect(handle, out var w) || !(ScreenOf(handle) is Screen screen)) return false;
            var area = screen.Work;
            bool top = w.Top == area.Top, bottom = w.Bottom == area.Bottom, side = w.Left == area.Left || w.Right == area.Right;
            return (top && bottom) || ((top || bottom) && side);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var source = (HwndSource)PresentationSource.FromVisual(this);
            if (IsGlass)
            {
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
                Tell(source.Handle, 33, 2); // round corners
                Tell(source.Handle, 38, 3); // blur what is behind it
                Dress();
            }
            else
            {
                Tell(source.Handle, 33, 1); // no corners from Windows: these are drawn
                Tell(source.Handle, 34, unchecked((int)0xFFFFFFFE)); // and no border
            }
            source.AddHook(KeepOffTheTaskbar);
        }

        /// <summary>A window without Windows' own frame would cover the taskbar when maximised.</summary>
        IntPtr KeepOffTheTaskbar(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message == 0x24 && ScreenOf(handle) is Screen screen) // WM_GETMINMAXINFO
            {
                var bar = new Bar { Size = Marshal.SizeOf<Bar>() };
                var sizes = Marshal.PtrToStructure<MinMax>(l);
                sizes.MaxPlace = new Pixel { X = screen.Work.Left - screen.All.Left, Y = screen.Work.Top - screen.All.Top };
                // A taskbar that hides itself only comes back when a window leaves it a line of the screen.
                bool hidesItself = screen.Work.Bottom == screen.All.Bottom && screen.Work.Top == screen.All.Top && (SHAppBarMessage(4, ref bar).ToInt64() & 1) != 0;
                sizes.MaxSize = new Pixel { X = screen.Work.Right - screen.Work.Left, Y = screen.Work.Bottom - screen.Work.Top - (hidesItself ? 1 : 0) };
                Marshal.StructureToPtr(sizes, l, false);
            }
            return IntPtr.Zero;
        }

        static Screen? ScreenOf(IntPtr window)
        {
            var screen = new Screen { Size = Marshal.SizeOf<Screen>() };
            return GetMonitorInfo(MonitorFromWindow(window, 2), ref screen) ? screen : (Screen?)null;
        }

        /// <summary>A wish about how Windows draws the window. Older versions just say no.</summary>
        static void Tell(IntPtr window, int what, int value) => _ = DwmSetWindowAttribute(window, what, ref value, sizeof(int));

        [StructLayout(LayoutKind.Sequential)]
        struct Pixel { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        struct Box { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)]
        struct MinMax { public Pixel Reserved, MaxSize, MaxPlace, MinTrack, MaxTrack; }
        [StructLayout(LayoutKind.Sequential)]
        struct Screen { public int Size; public Box All, Work; public int Flags; }
        [StructLayout(LayoutKind.Sequential)]
        struct Bar { public int Size; public IntPtr Window; public int Message, Edge; public Box Place; public IntPtr More; }

        [DllImport("shell32.dll")]
        static extern IntPtr SHAppBarMessage(int message, ref Bar bar);
        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetWindowRect(IntPtr window, out Box box);
        [DllImport("user32.dll")]
        static extern IntPtr MonitorFromWindow(IntPtr window, int otherwise);
        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool GetMonitorInfo(IntPtr monitor, ref Screen screen);

        /// <summary>Opens a page as if it had been clicked.</summary>
        internal void Open(Page page) => ButtonFor(page).IsChecked = true;

        RadioButton ButtonFor(Page page) => page == Page.Updates ? UpdatesNav : page == Page.Installed ? InstalledNav
            : page == Page.Questions ? QuestionsNav : page == Page.Skipped ? SkippedNav : SettingsNav;

        void Go(object sender, RoutedEventArgs e) => model.Page = sender == UpdatesNav ? Page.Updates : sender == InstalledNav ? Page.Installed
            : sender == QuestionsNav ? Page.Questions : sender == SkippedNav ? Page.Skipped : Page.Settings;

        void ShowPage()
        {
            UserControl wanted;
            if (model.Page == Page.Updates && model.Run != null) wanted = updating ?? (updating = new UpdatingPage());
            else if (!pages.TryGetValue(model.Page, out wanted)) pages[model.Page] = wanted = NewPage(model.Page);
            if (Sheet.Content != wanted) Sheet.Content = wanted;
        }

        static UserControl NewPage(Page page)
        {
            switch (page)
            {
                case Page.Updates: return new UpdatesPage();
                case Page.Installed: return new InstalledPage();
                case Page.Questions: return new QuestionsPage();
                case Page.Skipped: return new SkippedPage();
                default: return new SettingsPage();
            }
        }

        /// <summary>For the pictures: opens one of the four groups in Settings.</summary>
        internal void OpenSettings(int group)
        {
            Open(Page.Settings);
            ((SettingsPage)pages[Page.Settings]).Open(group);
        }

        void MinimizeClick(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
        void CloseClick(object sender, RoutedEventArgs e) => Close();
    }
}
