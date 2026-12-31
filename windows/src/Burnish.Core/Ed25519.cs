using System.Numerics;
using System.Security.Cryptography;

namespace Burnish.Core
{
    /// <summary>
    /// Checks an Ed25519 signature (RFC 8032). .NET Framework has none of its own. It never signs anything, so it
    /// handles no secret and needs no protection against being timed.
    /// </summary>
    public static class Ed25519
    {
        // In this order: each is made from the ones above it.
        static readonly BigInteger Prime = BigInteger.Pow(2, 255) - 19;
        static readonly BigInteger Order = BigInteger.Pow(2, 252) + BigInteger.Parse("27742317777372353535851937790883648493");
        static readonly BigInteger Curve = Wrap(-121665 * Invert(121666));
        static readonly BigInteger RootOfMinusOne = BigInteger.ModPow(2, (Prime - 1) / 4, Prime);
        static readonly Point Base = PointAt(Wrap(4 * Invert(5)), false);

        /// <summary>x = X/Z, y = Y/Z, xy = T/Z.</summary>
        sealed class Point { public BigInteger X, Y, Z, T; }

        public static bool IsSigned(byte[] message, byte[] signature, byte[] key)
        {
            if (key?.Length != 32 || signature?.Length != 64) return false;
            var owner = Decode(key, 0);
            var once = Decode(signature, 0);
            var s = Number(signature, 32, 32);
            if (owner == null || once == null || s >= Order) return false;
            BigInteger k;
            using (var sha = SHA512.Create())
            {
                sha.TransformBlock(signature, 0, 32, null, 0);
                sha.TransformBlock(key, 0, 32, null, 0);
                sha.TransformFinalBlock(message, 0, message.Length);
                k = Number(sha.Hash, 0, 64) % Order;
            }
            Point left = Times(Base, s), right = Plus(once, Times(owner, k));
            return Wrap(left.X * right.Z - right.X * left.Z).IsZero && Wrap(left.Y * right.Z - right.Y * left.Z).IsZero;
        }

        /// <summary>The smallest number comes first. The extra zero keeps it from reading as negative.</summary>
        static BigInteger Number(byte[] bytes, int from, int count)
        {
            var copy = new byte[count + 1];
            System.Buffer.BlockCopy(bytes, from, copy, 0, count);
            return new BigInteger(copy);
        }

        static BigInteger Wrap(BigInteger n) => (n %= Prime).Sign < 0 ? n + Prime : n;
        static BigInteger Invert(BigInteger n) => BigInteger.ModPow(Wrap(n), Prime - 2, Prime);

        static Point Decode(byte[] bytes, int from)
        {
            var y = Number(bytes, from, 32);
            bool odd = y >> 255 == 1;
            return PointAt(odd ? y - BigInteger.Pow(2, 255) : y, odd);
        }

        /// <summary>The point at this height, or null when the curve doesn't pass there.</summary>
        static Point PointAt(BigInteger y, bool odd)
        {
            if (y >= Prime) return null;
            var square = Wrap((y * y - 1) * Invert(Curve * y * y + 1));
            var x = BigInteger.ModPow(square, (Prime + 3) / 8, Prime);
            if (Wrap(x * x) != square) x = Wrap(x * RootOfMinusOne);
            if (Wrap(x * x) != square || (x.IsZero && odd)) return null;
            if (x.IsEven == odd) x = Prime - x;
            return new Point { X = x, Y = y, Z = 1, T = Wrap(x * y) };
        }

        static Point Plus(Point p, Point q)
        {
            var a = Wrap((p.Y - p.X) * (q.Y - q.X));
            var b = Wrap((p.Y + p.X) * (q.Y + q.X));
            var c = Wrap(2 * p.T * q.T * Curve);
            var d = Wrap(2 * p.Z * q.Z);
            return new Point { X = Wrap((b - a) * (d - c)), Y = Wrap((d + c) * (b + a)), Z = Wrap((d - c) * (d + c)), T = Wrap((b - a) * (b + a)) };
        }

        static Point Times(Point p, BigInteger n)
        {
            var sum = new Point { X = 0, Y = 1, Z = 1, T = 0 };
            for (; n.Sign > 0; n >>= 1, p = Plus(p, p))
                if (!n.IsEven) sum = Plus(sum, p);
            return sum;
        }
    }
}
