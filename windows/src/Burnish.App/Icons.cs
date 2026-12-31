using System;
using System.IO;
using System.Linq;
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
        const int Size = 96, Large = 256; // small enough to keep a hundred of them, and the largest Windows has

        /// <summary>For the lists.</summary>
        public static ImageSource For(InstalledApp app) => Read(app, Size, out _);

        /// <summary>For the big box, with how large the app's own picture really is: Windows stretches a small one.</summary>
        public static ImageSource LargeFor(InstalledApp app, out int real) => Read(app, Large, out real);

        /// <summary>Burnish's own, from an .ico that holds several sizes.</summary>
        public static ImageSource Logo => logo.Value;
        static readonly Lazy<ImageSource> logo = new Lazy<ImageSource>(() =>
            BitmapDecoder.Create(new Uri("pack://application:,,,/Assets/Burnish.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First());

        /// <summary>The hue an icon is known by, or null.</summary>
        public static double? HueOf(ImageSource icon)
        {
            if (!(icon is BitmapSource picture)) return null;
            var source = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
            var pixels = new byte[source.PixelWidth * source.PixelHeight * 4];
            source.CopyPixels(pixels, source.PixelWidth * 4, 0);
            return IconColour.HueOf(pixels);
        }

        static ImageSource Read(InstalledApp app, int size, out int real)
        {
            real = size;
            try
            {
                string path = app.IconPath;
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    string kind = Path.GetExtension(path).ToLowerInvariant();
                    if (kind == ".png" || kind == ".jpg" || kind == ".jpeg") return Picture(path, size, out real);
                    if (FromFile(path, app.IconIndex, size, out real) is ImageSource icon) return icon;
                }
                if (app.ProgramPath != null && FromFile(app.ProgramPath, 0, size, out real) is ImageSource own) return own;
            }
            // One unreadable icon must never stop the list from showing.
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is ArgumentException
                || e is FormatException || e is OverflowException || e is ExternalException) { }
            real = Size;
            return Plain.Value;
        }

        static ImageSource Picture(string path, int size, out int real)
        {
            using (var file = File.OpenRead(path)) real = BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames[0].PixelWidth;
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.CacheOption = BitmapCacheOption.OnLoad; // don't keep the app's file open
            picture.UriSource = new Uri(path);
            picture.DecodePixelWidth = Math.Min(size, real);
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

        static ImageSource FromFile(string path, int index, int size, out int real)
        {
            var handles = new IntPtr[1];
            var ids = new uint[1];
            uint found = PrivateExtractIcons(path, index, size, size, handles, ids, 1, 0);
            real = size;
            if (found == 0 || found == uint.MaxValue || handles[0] == IntPtr.Zero) return null;
            if (size == Large) real = RealSize(path, ids[0]);
            return FromHandle(handles[0]);
        }

        /// <summary>How wide the picture in the file is, before Windows stretched it.</summary>
        static int RealSize(string path, uint id)
        {
            if (Path.GetExtension(path).Equals(".ico", StringComparison.OrdinalIgnoreCase))
            {
                using (var file = File.OpenRead(path)) return BitmapDecoder.Create(file, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None).Frames.Max(f => f.PixelWidth);
            }
            var module = LoadLibraryEx(path, IntPtr.Zero, 2); // as data: none of it runs
            if (module == IntPtr.Zero) return Large;
            try
            {
                var place = FindResource(module, new IntPtr((int)id), new IntPtr(3)); // one picture of an icon
                var data = place == IntPtr.Zero ? IntPtr.Zero : LockResource(LoadResource(module, place));
                if (data == IntPtr.Zero || SizeofResource(module, place) < 24) return Large;
                if (Marshal.ReadInt32(data) != 0x474E5089) return Marshal.ReadInt32(data, 4); // a bitmap: its width follows its header's size
                return (Marshal.ReadByte(data, 18) << 8) | Marshal.ReadByte(data, 19); // a PNG
            }
            finally { FreeLibrary(module); }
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
            FromFile(Path.Combine(Environment.SystemDirectory, "imageres.dll"), 11, Size, out _)
            ?? FromFile(Path.Combine(Environment.SystemDirectory, "shell32.dll"), 2, Size, out _));

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "PrivateExtractIconsW")]
        static extern uint PrivateExtractIcons(string file, int index, int width, int height, IntPtr[] icons, uint[] ids, uint count, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "LoadLibraryExW")]
        static extern IntPtr LoadLibraryEx(string file, IntPtr reserved, uint flags);
        [DllImport("kernel32.dll", EntryPoint = "FindResourceW")]
        static extern IntPtr FindResource(IntPtr module, IntPtr name, IntPtr type);
        [DllImport("kernel32.dll")]
        static extern uint SizeofResource(IntPtr module, IntPtr place);
        [DllImport("kernel32.dll")]
        static extern IntPtr LoadResource(IntPtr module, IntPtr place);
        [DllImport("kernel32.dll")]
        static extern IntPtr LockResource(IntPtr data);
        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool FreeLibrary(IntPtr module);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        static extern bool DestroyIcon(IntPtr icon);
    }
}
