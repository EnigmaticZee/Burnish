using System;

namespace Burnish.Core
{
    /// <summary>
    /// Finds the colour an app's icon is known by, so the window can take a light tint of it. Only the hue is
    /// kept: how light and how strong the tint is are fixed, so the words on it stay readable for every app.
    /// Works in OKLCH, where equal steps look equal.
    /// </summary>
    public static class IconColour
    {
        const int Parts = 36;

        /// <param name="pixels">Blue, green, red and opacity for each pixel.</param>
        /// <returns>The hue in degrees, or null for an icon with no colour of its own.</returns>
        public static double? HueOf(byte[] pixels)
        {
            var weight = new double[Parts];
            var x = new double[Parts];
            var y = new double[Parts];
            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                if (pixels[i + 3] < 128) continue;
                ToLch(pixels[i + 2], pixels[i + 1], pixels[i], out double light, out double strength, out double hue);
                if (strength < 0.06) continue; // black, white or grey
                // Bright, strong pixels count more. A narrow red edge must not outvote a wide orange middle.
                double w = strength * light * light * light * Math.Max(0, Math.Min(1, (light - 0.35) / 0.2));
                int part = (int)(hue / 10) % Parts;
                weight[part] += w;
                x[part] += w * Math.Cos(hue * Math.PI / 180);
                y[part] += w * Math.Sin(hue * Math.PI / 180);
            }
            int best = 0;
            double most = -1;
            for (int part = 0; part < Parts; part++)
            {
                double sum = Around(weight, part);
                if (sum > most) { most = sum; best = part; }
            }
            // A few coloured specks don't make a coloured icon.
            if (most * 4 / Math.Max(1, pixels.Length) < 0.00025) return null;
            return Degrees(Around(y, best), Around(x, best));
        }

        /// <summary>The colour on a screen, as red, green and blue.</summary>
        public static byte[] ToRgb(double light, double strength, double hue)
        {
            double a = strength * Math.Cos(hue * Math.PI / 180), b = strength * Math.Sin(hue * Math.PI / 180);
            double l = Cube(light + 0.3963377774 * a + 0.2158037573 * b);
            double m = Cube(light - 0.1055613458 * a - 0.0638541728 * b);
            double s = Cube(light - 0.0894841775 * a - 1.291485548 * b);
            return new[]
            {
                ToByte(4.0767416621 * l - 3.3077115913 * m + 0.2309699292 * s),
                ToByte(-1.2684380046 * l + 2.6097574011 * m - 0.3413193965 * s),
                ToByte(-0.0041960863 * l - 0.7034186147 * m + 1.707614701 * s),
            };
        }

        /// <summary>A part and its three neighbours on both sides, going round the circle.</summary>
        static double Around(double[] parts, int middle)
        {
            double sum = 0;
            for (int i = -3; i <= 3; i++) sum += parts[(middle + i + Parts) % Parts];
            return sum;
        }

        static void ToLch(byte red, byte green, byte blue, out double light, out double strength, out double hue)
        {
            double r = Linear[red], g = Linear[green], b = Linear[blue];
            double l = Root(0.4122214708 * r + 0.5363325363 * g + 0.0514459929 * b);
            double m = Root(0.2119034982 * r + 0.6806995451 * g + 0.1073969566 * b);
            double s = Root(0.0883024619 * r + 0.2817188376 * g + 0.6299787005 * b);
            light = 0.2104542553 * l + 0.793617785 * m - 0.0040720468 * s;
            double x = 1.9779984951 * l - 2.428592205 * m + 0.4505937099 * s;
            double y = 0.0259040371 * l + 0.7827717662 * m - 0.808675766 * s;
            strength = Math.Sqrt(x * x + y * y);
            hue = Degrees(y, x);
        }

        static readonly double[] Linear = MakeLinear();
        static double[] MakeLinear()
        {
            var table = new double[256];
            for (int i = 0; i < 256; i++)
            {
                double c = i / 255.0;
                table[i] = c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
            }
            return table;
        }

        static byte ToByte(double linear)
        {
            double c = linear <= 0.0031308 ? 12.92 * linear : 1.055 * Math.Pow(linear, 1 / 2.4) - 0.055;
            return (byte)Math.Max(0, Math.Min(255, Math.Round(c * 255)));
        }

        static double Root(double v) => Math.Pow(v, 1.0 / 3);
        static double Cube(double v) => v * v * v;
        static double Degrees(double y, double x)
        {
            double angle = Math.Atan2(y, x) * 180 / Math.PI;
            return angle < 0 ? angle + 360 : angle;
        }
    }
}
