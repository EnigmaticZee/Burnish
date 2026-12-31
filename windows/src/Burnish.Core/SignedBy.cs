using System.Text.RegularExpressions;

namespace Burnish.Core
{
    /// <summary>Reads who a certificate was given to.</summary>
    public static class SignedBy
    {
        // Part by part from the start, so a comma inside a quoted name can't pass for the next part.
        static readonly Regex Part = new Regex(@"\G(?:[,+]\s*)?([\w.]+)=(""(?:[^""]|"""")*""|[^,+""]*)", RegexOptions.CultureInvariant);

        /// <summary>The company in "CN=Sample, O=Sample Ltd, C=GB". Without one, a person's own name: "CN=Sam Sample". Otherwise null.</summary>
        public static string Company(string subject) => Find(subject, "O") ?? Find(subject, "CN");

        static string Find(string subject, string what)
        {
            for (var m = Part.Match(subject ?? ""); m.Success; m = m.NextMatch())
                if (m.Groups[1].Value == what) return m.Groups[2].Value.Trim().Trim('"').Replace("\"\"", "\"");
            return null;
        }
    }
}
