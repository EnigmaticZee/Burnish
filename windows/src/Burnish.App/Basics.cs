using System;
using System.Collections;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace Burnish.App
{
    /// <summary>Tells the window when something it shows has changed.</summary>
    abstract class Observable : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected void Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            Changed(name);
        }

        /// <summary>An empty name means everything.</summary>
        protected void Changed(string name = "") => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    /// <summary>A button's action. The parameter is the thing the button belongs to.</summary>
    sealed class Do : ICommand
    {
        readonly Action<object> action;
        public Do(Action action) => this.action = _ => action();
        public Do(Action<object> action) => this.action = action;
        public event EventHandler CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object parameter) => true;
        public void Execute(object parameter) => action(parameter);
    }

    static class WebPage
    {
        /// <summary>Only ever a web page: the address comes from a catalogue, not from us.</summary>
        public static void Open(string address)
        {
            if (!Core.Source.IsSecure(address)) return;
            try { Process.Start(new ProcessStartInfo(new Uri(address).AbsoluteUri) { UseShellExecute = true }); }
            catch (Win32Exception) { /* a PC without a browser */ }
        }
    }

    static class Memory
    {
        /// <summary>Hands back what a finished check or a closed window leaves behind. The next one may be a day away.</summary>
        public static void GiveBack()
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        /// <summary>For when only the bell is left: Windows also takes back what was needed to start and draw, until it's needed again.</summary>
        public static void Rest()
        {
            GiveBack();
            using (var me = Process.GetCurrentProcess()) SetProcessWorkingSetSize(me.Handle, new IntPtr(-1), new IntPtr(-1));
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool SetProcessWorkingSetSize(IntPtr process, IntPtr least, IntPtr most);
    }

    /// <summary>Shows something only when there is something to show; with "not", only when there isn't.</summary>
    public sealed class Show : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool something = value is bool yes ? yes : value is int number ? number > 0 : value is string text ? text.Length > 0
                : value is ICollection list ? list.Count > 0 : value != null;
            return something != (parameter as string == "not") ? Visibility.Visible : Visibility.Collapsed;
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }

    /// <summary>How round a button, tab or row is.</summary>
    public static class Round
    {
        public static readonly DependencyProperty CornerProperty = DependencyProperty.RegisterAttached("Corner", typeof(CornerRadius), typeof(Round), new PropertyMetadata(new CornerRadius(22)));
        public static CornerRadius GetCorner(DependencyObject o) => (CornerRadius)o.GetValue(CornerProperty);
        public static void SetCorner(DependencyObject o, CornerRadius value) => o.SetValue(CornerProperty, value);
    }

    /// <summary>
    /// A soft shadow made of thin lines that fade out. WPF's own shadow keeps pictures as large as the window
    /// in memory, which is too much for an app that mostly waits by the clock.
    /// </summary>
    public sealed class Shadow : FrameworkElement
    {
        public double Corner { get; set; }
        public double Spread { get; set; }

        protected override void OnRender(DrawingContext draw)
        {
            double drop = Spread / 5; // it hangs a little lower than the window
            for (double away = -drop; away < Spread; away++)
            {
                double left = (Spread - away) / (Spread + drop);
                var brush = new SolidColorBrush(Color.FromArgb((byte)(30 * left * left), 0x1E, 0x12, 0x06));
                var pen = new Pen(brush, 1);
                brush.Freeze();
                pen.Freeze();
                var line = new Rect(0, drop, ActualWidth, ActualHeight);
                line.Inflate(away + 0.5, away + 0.5);
                draw.DrawRoundedRectangle(null, pen, line, Corner + away, Corner + away);
            }
        }
    }

    /// <summary>The top of the big box: the name, whatever goes under it, and the app's icon.</summary>
    public sealed class Hero : ContentControl
    {
        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(Hero), new PropertyMetadata(""));
        public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    }

    /// <summary>The sign before a check.</summary>
    public sealed class MarkSign : Control
    {
        public static readonly DependencyProperty KindProperty = DependencyProperty.Register(nameof(Kind), typeof(MarkKind), typeof(MarkSign), new PropertyMetadata(MarkKind.Known));
        public MarkKind Kind { get => (MarkKind)GetValue(KindProperty); set => SetValue(KindProperty, value); }
    }

    /// <summary>Known already, checked once the file is here, or something to mind.</summary>
    public enum MarkKind { Known, Later, Mind }
}
