using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace QuotaRings
{
    // Hand a single immutable document to the default browser without writing
    // account usage to a temporary HTML file or registering an HTTP.sys prefix.
    static class ReceiptPreview
    {
        internal static string Render(string template, string json)
        {
            const string marker = "__QUOTA_RECEIPT_DATA__";
            int index = template.IndexOf(marker, StringComparison.Ordinal);
            if (index < 0 || index != template.LastIndexOf(marker, StringComparison.Ordinal))
                throw new InvalidDataException();
            return template.Replace(marker, Convert.ToBase64String(Encoding.UTF8.GetBytes(json)));
        }

        internal static bool Show(string html, Action<string> launch, TimeSpan lifetime)
        {
            var bytes = Encoding.UTF8.GetBytes(html);
            var random = new byte[32];
            using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(random);
            var path = "/" + BitConverter.ToString(random).Replace("-", "");
            var listener = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
            try
            {
                var socket = listener.Server; // Obtain before binding with ExclusiveAddressUse.
                listener.Start(4);
                string host = listener.LocalEndpoint.ToString();
                var elapsed = Stopwatch.StartNew();
                launch("http://" + host + path);
                while (elapsed.Elapsed < lifetime)
                {
                    if (!socket.Poll(100000, SelectMode.SelectRead)) continue;
                    using (var client = listener.AcceptTcpClient())
                    {
                        try
                        {
                            client.SendTimeout = 3000;
                            client.ReceiveTimeout = 1200;
                            using (var stream = client.GetStream())
                            {
                                if (!Matches(stream, host, path) || elapsed.Elapsed >= lifetime)
                                {
                                    Header(stream, "404 Not Found", 0);
                                    continue;
                                }
                                Header(stream, "200 OK", bytes.Length);
                                stream.Write(bytes, 0, bytes.Length);
                                return true;
                            }
                        }
                        catch (IOException) { }     // Browser dropped a speculative connection.
                        catch (SocketException) { }
                    }
                }
                return false;
            }
            finally { listener.Stop(); }
        }

        static bool Matches(NetworkStream stream, string host, string path)
        {
            var buffer = new byte[16384];
            var timer = Stopwatch.StartNew();
            int count = 0;
            while (count < buffer.Length && timer.ElapsedMilliseconds < 2000)
            {
                int n = stream.Read(buffer, count, buffer.Length - count);
                if (n == 0) return false;
                count += n;
                if (count < 4 || buffer[count - 4] != 13 || buffer[count - 3] != 10 ||
                    buffer[count - 2] != 13 || buffer[count - 1] != 10) continue;
                var lines = Encoding.ASCII.GetString(buffer, 0, count).Split(new[] { "\r\n" }, StringSplitOptions.None);
                if (lines[0] != "GET " + path + " HTTP/1.1") return false;
                bool found = false;
                for (int i = 1; i < lines.Length - 2; i++)
                {
                    if (lines[i].Length == 0 || Char.IsWhiteSpace(lines[i][0])) return false;
                    if (!lines[i].StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) continue;
                    if (found || lines[i].Substring(5).Trim() != host) return false;
                    found = true;
                }
                return found;
            }
            return false;
        }

        static void Header(NetworkStream stream, string status, int length)
        {
            var header = Encoding.ASCII.GetBytes("HTTP/1.1 " + status + "\r\n" +
                "Content-Type: text/html; charset=utf-8\r\nContent-Length: " + length + "\r\n" +
                "Cache-Control: no-store\r\nReferrer-Policy: no-referrer\r\nX-Content-Type-Options: nosniff\r\n" +
                "Content-Security-Policy: default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; " +
                "img-src data: blob:; font-src data:; base-uri 'none'; frame-ancestors 'none'; form-action 'none'\r\n" +
                "Connection: close\r\n\r\n");
            stream.Write(header, 0, header.Length);
        }
    }
}
