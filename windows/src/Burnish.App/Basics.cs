using System;
using System.Collections;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Windows;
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
}
