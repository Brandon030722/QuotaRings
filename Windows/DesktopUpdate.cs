using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QuotaRings
{
    public sealed class UpdateReminders
    {
        public const int Seconds = 6 * 60 * 60;
        public string Skip, Later;
        public long Until;

        public bool Show(string version, bool manual, long now) =>
            manual || (Skip != version && (Later != version || now >= Until));
    }

    // GitHub's release number and the Windows binary version can differ on Mac-only releases.
    // The detached signature authenticates both the platform version and the executable digest.
    sealed class DesktopUpdate
    {
        const string Repo = "Brandon030722/QuotaRings";
        const string FileName = "QuotaRings-Windows.exe";
        static readonly HttpClient Client = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
        }) { Timeout = TimeSpan.FromSeconds(30) };

        public string VersionName { get; private set; }
        public string Notes { get; private set; }
        public string Signature { get; private set; }
        string url, digest;
        int size, signatureSize;

        public static string Current => typeof(DesktopUpdate).Assembly.GetName().Version.ToString(3);

        static Version Number(string text)
        {
            Version value;
            if (text == null || !Version.TryParse(text, out value) || value.Build < 0 || value.Revision != -1 ||
                value.ToString(3) != text) throw new InvalidDataException();
            return value;
        }

        public static DesktopUpdate Parse(string json, string current)
        {
            var release = Storage.Json().Deserialize<Map>(json);
            string tag = release["tag_name"] as string;
            if (!(release["draft"] is bool d) || d || !(release["prerelease"] is bool p) || p ||
                tag == null || !tag.StartsWith("v", StringComparison.Ordinal)) throw new InvalidDataException();
            if (Number(tag.Substring(1)) <= Number(current)) return null;
            var assets = ((IEnumerable)release["assets"]).Cast<Map>().ToList();
            var exe = assets.Single(a => (string)a["name"] == FileName);
            var sig = assets.Single(a => (string)a["name"] == FileName + ".sig");
            var result = new DesktopUpdate {
                url = "https://github.com/" + Repo + "/releases/download/" + tag + "/" + FileName,
                size = Convert.ToInt32(exe["size"], CultureInfo.InvariantCulture),
                signatureSize = Convert.ToInt32(sig["size"], CultureInfo.InvariantCulture)
            };
            var sha = (string)exe["digest"];
            if (result.size < 1 || result.size > 64 * 1024 * 1024 || result.signatureSize < 94 ||
                result.signatureSize > 150 || !Regex.IsMatch(sha, @"\Asha256:[0-9a-f]{64}\z"))
                throw new InvalidDataException();
            result.digest = sha.Substring(7);
            object body;
            release.TryGetValue("body", out body);
            var lines = (body as string ?? "").Split('\n').Select(s => s.Trim().Replace("**", ""))
                .Where(s => s.Length > 0 && !"#|[<!".Contains(s[0]) && !s.Contains("://")).Take(4);
            result.Notes = String.Join("\n", lines);
            if (result.Notes.Length == 0) result.Notes = "本次更新包含功能改进和问题修复。";
            if (result.Notes.Length > 400) result.Notes = result.Notes.Substring(0, 400) + "…";
            result.VersionName = tag.Substring(1);
            return result;
        }

        public static bool IsDownload(Uri url) => url != null && url.IsAbsoluteUri && url.Scheme == "https" &&
            url.IsDefaultPort && String.IsNullOrEmpty(url.UserInfo) &&
            (url.Host == "release-assets.githubusercontent.com" || url.Host == "objects.githubusercontent.com");

        static async Task<byte[]> Fetch(string url, int limit, CancellationToken token)
        {
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                timeout.CancelAfter(TimeSpan.FromSeconds(90));
                var uri = new Uri(url);
                for (int step = 0; step < 2; step++)
                {
                    using (var request = new HttpRequestMessage(HttpMethod.Get, uri))
                    {
                        request.Headers.UserAgent.ParseAdd("QuotaRings-Windows");
                        using (var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead,
                            timeout.Token).ConfigureAwait(false))
                        {
                            if (step == 0 && uri.Host == "github.com" && (int)response.StatusCode >= 300 &&
                                (int)response.StatusCode < 400 && IsDownload(response.Headers.Location))
                            { uri = response.Headers.Location; continue; }
                            if (response.StatusCode != HttpStatusCode.OK) throw new HttpRequestException();
                            if (response.Content.Headers.ContentLength > limit) throw new InvalidDataException();
                            using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                            using (var stop = timeout.Token.Register(stream.Dispose))
                            using (var bytes = new MemoryStream())
                            {
                                byte[] buffer = new byte[16384];
                                int n;
                                while ((n = await stream.ReadAsync(buffer, 0, buffer.Length, timeout.Token).ConfigureAwait(false)) > 0)
                                {
                                    if (bytes.Length + n > limit) throw new InvalidDataException();
                                    bytes.Write(buffer, 0, n);
                                }
                                return bytes.ToArray();
                            }
                        }
                    }
                }
                throw new InvalidDataException();
            }
        }

        public static async Task<DesktopUpdate> Latest(CancellationToken token)
        {
            var metadata = await Fetch("https://api.github.com/repos/" + Repo + "/releases/latest",
                1024 * 1024, token).ConfigureAwait(false);
            var update = Parse(Encoding.UTF8.GetString(metadata), Current);
            if (update == null) return null;
            var bytes = await Fetch(update.url + ".sig", update.signatureSize, token).ConfigureAwait(false);
            if (bytes.Length != update.signatureSize) throw new InvalidDataException();
            update.Signature = Encoding.ASCII.GetString(bytes);
            var version = Authenticate(update.digest, update.Signature, PublicKey());
            if (Number(version) > Number(update.VersionName)) throw new InvalidDataException();
            if (Number(version) <= Number(Current)) return null;
            update.VersionName = version;
            return update;
        }

        public async Task<byte[]> Download(CancellationToken token)
        {
            byte[] exe = await Fetch(url, size, token).ConfigureAwait(false);
            if (exe.Length != size || Hash(exe) != digest || Validate(exe, Signature) != VersionName)
                throw new InvalidDataException();
            return exe;
        }

        public static string Hash(byte[] data)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "").ToLowerInvariant();
        }

        static byte[] PublicKey()
        {
            using (var reader = new StreamReader(typeof(DesktopUpdate).Assembly.GetManifestResourceStream("UpdateKey.txt")))
                return Convert.FromBase64String(reader.ReadToEnd().Trim());
        }

        public static string Validate(byte[] exe, string signature) => Authenticate(Hash(exe), signature, PublicKey());

        internal static string Authenticate(string digest, string text, byte[] point)
        {
            var fields = text.Split('\n');
            if (fields.Length != 3 || fields[2].Length != 0 || point.Length != 64) throw new InvalidDataException();
            string version = Number(fields[0]).ToString(3);
            var signature = Convert.FromBase64String(fields[1]);
            if (signature.Length != 64) throw new InvalidDataException();
            var message = Encoding.ASCII.GetBytes("QuotaRings-Windows\n" + version + "\n" + digest + "\n");
            using (var sha = SHA256.Create())
#if PORTABLE_TEST
            using (var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256,
                Q = new ECPoint { X = point.Take(32).ToArray(), Y = point.Skip(32).ToArray() } }))
#else
            // CNG ECS1 public blob, followed by the two unsigned big-endian P-256 coordinates.
            using (var key = CngKey.Import(new byte[]{69,67,83,49,32,0,0,0}.Concat(point).ToArray(), CngKeyBlobFormat.EccPublicBlob))
            using (var verifier = new ECDsaCng(key))
#endif
            {
                if (!verifier.VerifyHash(sha.ComputeHash(message), signature)) throw new InvalidDataException();
            }
            return version;
        }
    }
}
