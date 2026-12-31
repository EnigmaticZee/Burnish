using System;
using System.IO;
using System.Net;
using System.Reflection;
using Burnish.Core;

namespace Burnish.Windows
{
    /// <summary>Every request Burnish makes goes through here, always over HTTPS, wherever a server sends it on to.</summary>
    static class Web
    {
        static readonly string Name = "Burnish-Windows/" + Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

        static HttpWebResponse Ask(string address)
        {
            if (!Source.IsSecure(address)) throw new InvalidDataException("a server sent Burnish to an address that isn't secure");
            var request = WebRequest.CreateHttp(address);
            request.UserAgent = Name;
            request.AllowAutoRedirect = false; // each step is looked at first
            request.Timeout = request.ReadWriteTimeout = 30000; // for each step, so a connection that goes quiet can't hold things up for ever
            return (HttpWebResponse)request.GetResponse();
        }

        /// <summary>Where a server sends an address on to, or null when it doesn't.</summary>
        public static string Forward(string address)
        {
            using (var response = Ask(address))
                return (int)response.StatusCode >= 300 && Uri.TryCreate(new Uri(address), response.Headers["Location"], out var to) ? to.AbsoluteUri : null;
        }

        public static HttpWebResponse Open(string address)
        {
            for (int hops = 0; hops < 10; hops++)
            {
                var response = Ask(address);
                if (response.StatusCode == HttpStatusCode.OK || response.StatusCode == HttpStatusCode.NoContent) return response;
                int code = (int)response.StatusCode;
                string next = response.Headers["Location"];
                response.Dispose();
                if (code < 300 || code > 399 || !Uri.TryCreate(new Uri(address), next, out var to)) throw new IOException($"the server answered with code {code}");
                address = to.AbsoluteUri;
            }
            throw new IOException("the server sent Burnish round in circles");
        }

        /// <summary>Copies a stream, but never more than it should hold, whatever size it claims.</summary>
        public static void Copy(Stream from, Stream to, long most)
        {
            var buffer = new byte[65536];
            long done = 0;
            for (int read; (read = from.Read(buffer, 0, buffer.Length)) > 0; to.Write(buffer, 0, read))
                if ((done += read) > most) throw new InvalidDataException("The catalogue is far larger than expected");
        }
    }
}
