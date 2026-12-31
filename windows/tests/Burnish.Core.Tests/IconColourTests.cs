using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Burnish.Core.Tests
{
    [TestClass]
    public class IconColourTests
    {
        /// <summary>An icon made of plain areas: how many pixels, then red, green, blue and opacity.</summary>
        static byte[] Icon(params (int Count, byte R, byte G, byte B, byte A)[] areas) =>
            areas.SelectMany(a => Enumerable.Repeat(new[] { a.B, a.G, a.R, a.A }, a.Count)).SelectMany(p => p).ToArray();

        static void IsNear(double expected, double? hue)
        {
            Assert.IsNotNull(hue);
            double apart = Math.Abs(hue.Value - expected) % 360;
            Assert.IsTrue(Math.Min(apart, 360 - apart) < 8, $"wanted about {expected}, got {hue}");
        }

        [TestMethod]
        public void APlainIconGivesItsOwnHue()
        {
            IsNear(29, IconColour.HueOf(Icon((4096, 255, 0, 0, 255))));
            IsNear(142, IconColour.HueOf(Icon((4096, 0, 255, 0, 255))));
            IsNear(264, IconColour.HueOf(Icon((4096, 0, 0, 255, 255))));
        }

        [TestMethod]
        public void BlackWhiteGreyAndSeeThroughDontCount()
        {
            Assert.IsNull(IconColour.HueOf(Icon((2000, 0, 0, 0, 255), (1000, 255, 255, 255, 255), (1096, 120, 120, 120, 255))));
            Assert.IsNull(IconColour.HueOf(Icon((4096, 255, 0, 0, 40))));
            Assert.IsNull(IconColour.HueOf(new byte[0]));
            IsNear(264, IconColour.HueOf(Icon((3500, 255, 255, 255, 255), (596, 0, 0, 255, 255))));
        }

        [TestMethod]
        public void AFewSpecksDontColourAnIcon() =>
            Assert.IsNull(IconColour.HueOf(Icon((4093, 255, 255, 255, 255), (3, 255, 0, 0, 255))));

        [TestMethod]
        public void AWideOrangeBeatsANarrowRedEdge() =>
            IsNear(60, IconColour.HueOf(Icon((500, 255, 20, 60, 255), (1500, 255, 140, 0, 255))));

        [TestMethod]
        public void TheTintsAreTheOnesInTheDesign()
        {
            string Hex(double light, double strength, double hue) => string.Concat(IconColour.ToRgb(light, strength, hue).Select(c => c.ToString("X2")));
            Assert.AreEqual("FFF8F4", Hex(0.985, 0.010, 50));
            Assert.AreEqual("FFEDE2", Hex(0.958, 0.026, 50));
            Assert.AreEqual("261D19", Hex(0.240, 0.016, 50));
            Assert.AreEqual("39281F", Hex(0.295, 0.030, 50));
            Assert.AreEqual("F7FAFF", Hex(0.985, 0.010, 270));
            Assert.AreEqual("272C3C", Hex(0.295, 0.030, 270));
        }
    }
}
