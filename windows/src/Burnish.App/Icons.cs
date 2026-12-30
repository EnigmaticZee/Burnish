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
            return OnBacking(picture);
        }

        /// <summary>Some Store apps only ship a white logo. It gets a dark square behind it, or it would vanish on the pale look.</summary>
        static ImageSource OnBacking(BitmapSource picture)
        {
            var source = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
            int width = source.PixelWidth, height = source.PixelHeight, stride = width * 4;
            var p = new byte[stride * height];
            source.CopyPixels(p, stride, 0);
            for (int i = 0; i < p.Length; i += 4)
                if (p[i + 3] > 40 && (p[i] < 235 || p[i + 1] < 235 || p[i + 2] < 235)) return picture; // it has a colour of its own
            byte[] back = { 0x47, 0x56, 0x5F }; // blue, green, red
            for (int i = 0; i < p.Length; i += 4)
            {
                for (int c = 0; c < 3; c++) p[i + c] = (byte)((p[i + c] * p[i + 3] + back[c] * (255 - p[i + 3])) / 255);
                p[i + 3] = 255;
            }
            var result = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, p, stride);
            result.Freeze();
            return result;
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
