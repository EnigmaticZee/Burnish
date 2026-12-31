using System;
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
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

    /// <summary>The top of the big box: a large name, whatever goes under it, and the app's icon.</summary>
    public sealed class Hero : ContentControl
    {
        public Hero() => SizeChanged += (s, e) => { if (e.WidthChanged) Fit(this, default); };

        public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(nameof(Title), typeof(string), typeof(Hero), new PropertyMetadata("", Fit));
        public static readonly DependencyProperty LargestProperty = DependencyProperty.Register(nameof(Largest), typeof(double), typeof(Hero), new PropertyMetadata(54.0, Fit));
        public static readonly DependencyProperty TitleSizeProperty = DependencyProperty.Register(nameof(TitleSize), typeof(double), typeof(Hero), new PropertyMetadata(54.0));
        public static readonly DependencyProperty TitleLineProperty = DependencyProperty.Register(nameof(TitleLine), typeof(double), typeof(Hero), new PropertyMetadata(57.0));

        public string Title { get => (string)GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
        public double Largest { get => (double)GetValue(LargestProperty); set => SetValue(LargestProperty, value); }
        public double TitleSize { get => (double)GetValue(TitleSizeProperty); set => SetValue(TitleSizeProperty, value); }
        public double TitleLine { get => (double)GetValue(TitleLineProperty); set => SetValue(TitleLineProperty, value); }

        /// <summary>As large as fits: the longest word on one line, and all of it on about two.</summary>
        static void Fit(DependencyObject o, DependencyPropertyChangedEventArgs e)
        {
            var hero = (Hero)o;
            string title = hero.Title ?? "";
            const double wide = 0.56; // of the size, for an average letter
            double room = Math.Max(200, hero.ActualWidth - 194); // beside the icon
            double word = Math.Max(1, title.Split(' ').Max(w => w.Length)), all = Math.Max(1, title.Length);
            hero.TitleSize = Math.Round(Math.Max(26, Math.Min(hero.Largest, Math.Min(room / (word * wide), room * 1.8 / (all * wide)))));
            hero.TitleLine = Math.Round(hero.TitleSize * 1.06);
        }
    }
}
