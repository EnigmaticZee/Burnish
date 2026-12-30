using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Burnish.Core;

namespace Burnish.App
{
    /// <summary>An installed app's own icon, large enough to look sharp, or Windows' plain one.</summary>
    static class Icons
    {
        const int Size = 128; // sharp where it's shown largest, and small enough to keep a hundred of them

        public static ImageSource For(InstalledApp app)
        {
            try
            {
                string path = app.IconPath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string kind = Path.GetExtension(path).ToLowerInvariant();
                    if (kind == ".png" || kind == ".jpg" || kind == ".jpeg") return Picture(path);
                    if (FromFile(path, app.IconIndex) is ImageSource icon) return icon;
                }
                if (app.ProgramPath != null && FromFile(app.ProgramPath, 0) is ImageSource own) return own;
            }
            // One unreadable icon must never stop the list from showing.
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is ArgumentException
                || e is FormatException || e is ExternalException) { }
            return Plain.Value;
        }

        static ImageSource Picture(string path)
        {
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad; // don't keep the app's file open
            picture.UriSource = new Uri(path);
            picture.DecodePixelWidth = Size;
            picture.EndInit();
            picture.Freeze();
            return picture;
        }

        static ImageSource FromFile(string path, int index)
        {
            var handles = new IntPtr[1];
            uint found = PrivateExtractIcons(path, index, Size, Size, handles, null, 1, 0);
            return found == 0 || found == uint.MaxValue || handles[0] == IntPtr.Zero ? null : FromHandle(handles[0]);
        }

        static ImageSource FromHandle(IntPtr handle)
        {
            try
            {
                var image = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            finally { DestroyIcon(handle); }
        }

        /// <summary>The icon Windows gives a program that has none.</summary>
        static readonly Lazy<ImageSource> Plain = new Lazy<ImageSource>(() =>
            FromFile(Path.Combine(Environment.SystemDirectory, "imageres.dll"), 11)
            ?? FromFile(Path.Combine(Environment.SystemDirectory, "shell32.dll"), 2));

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "PrivateExtractIconsW")]
        static extern uint PrivateExtractIcons(string file, int index, int width, int height, IntPtr[] icons, uint[] ids, uint count, uint flags);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool DestroyIcon(IntPtr icon);
    }
}
