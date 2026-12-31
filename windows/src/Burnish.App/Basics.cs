using System;
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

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

    /// <summary>The top of the big box: a large name, whatever goes under it, and the app's icon.</summary>
    public sealed class Hero : ContentControl
    {
        const double Room = 400; // beside the icon, in the window's normal size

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
            double word = Math.Max(1, title.Split(' ').Max(w => w.Length)), all = Math.Max(1, title.Length);
            hero.TitleSize = Math.Round(Math.Max(26, Math.Min(hero.Largest, Math.Min(Room / (word * wide), Room * 1.8 / (all * wide)))));
            hero.TitleLine = Math.Round(hero.TitleSize * 1.06);
        }
    }
}
