using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string, object>;

namespace QuotaRings
{
    internal enum SyncErrorCode
    {
        NoReading,
        Limited,
        Busy,
        Server,
        Local
    }

    internal sealed class SyncError : Exception
    {
        public SyncErrorCode Code { get; }

        public SyncError(SyncErrorCode code) : base(Describe(code))
        {
            Code = code;
        }

        private static string Describe(SyncErrorCode code)
        {
            switch (code)
            {
                case SyncErrorCode.NoReading: return "请先等待桌面四环获取有效读数。";
                case SyncErrorCode.Limited: return "中转服务暂时限流，请稍后再试。";
                case SyncErrorCode.Busy: return "正在同步，请稍后再试。";
                case SyncErrorCode.Server: return "中转暂时不可用，请检查网络后重试。";
                default: return "无法启动同步，请检查本机存储权限。";
            }
        }
    }

    internal sealed class RelayLink
    {
        public const string DefaultRelayOrigin = "https://ntfy.sh";
        private static readonly Regex Hex32 = new Regex(@"^[0-9a-f]{32}\z");
        private static readonly Regex Hex64 = new Regex(@"^[0-9a-f]{64}\z");

        public string Channel { get; }
        public byte[] Secret { get; }

        public RelayLink()
        {
            Channel = Guid.NewGuid().ToString("N").ToLowerInvariant();
            Secret = new byte[32];
            using (var rng = RandomNumberGenerator.Create())
            {
                rng.GetBytes(Secret);
            }
        }

        public RelayLink(string channel, byte[] secret)
        {
            if (string.IsNullOrEmpty(channel) || !Hex32.IsMatch(channel))
                throw new SyncError(SyncErrorCode.Local);
            if (secret == null || secret.Length != 32)
                throw new SyncError(SyncErrorCode.Local);
            Channel = channel;
            Secret = new byte[32];
            Buffer.BlockCopy(secret, 0, Secret, 0, 32);
        }

        public static RelayLink ParsePairing(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("配对串为空");
            string trimmed = text.Trim();
            const string prefix = "scriptable:///run/QuotaRingsGo?link=";
            if (trimmed.StartsWith(prefix, StringComparison.Ordinal))
                trimmed = trimmed.Substring(prefix.Length);
            string[] parts = trimmed.Split('.');
            if (parts.Length < 2 || parts.Length > 3 || (parts.Length == 3 && !Hex32.IsMatch(parts[2])) || !Hex32.IsMatch(parts[0]) || !Hex64.IsMatch(parts[1]))
                throw new ArgumentException("配对串格式无效");
            byte[] key = new byte[32];
            for (int i = 0; i < 32; i++)
                key[i] = Convert.ToByte(parts[1].Substring(i * 2, 2), 16);
            return new RelayLink(parts[0], key);
        }

        public string Address => DefaultRelayOrigin + "/qrg_" + Channel;
        public string JoinAddress => DefaultRelayOrigin + "/qrg_join_" + Channel;

        public string PairingUri
        {
            get
            {
                var hex = new StringBuilder(64);
                for (int i = 0; i < Secret.Length; i++) hex.Append(Secret[i].ToString("x2", CultureInfo.InvariantCulture));
                return "scriptable:///run/QuotaRingsGo?link=" + Channel + "." + hex.ToString();
            }
        }

        public string PairingUriWithChallenge(string challenge)
        {
            if (string.IsNullOrEmpty(challenge) || !Hex32.IsMatch(challenge))
                throw new ArgumentException("Challenge 格式无效", nameof(challenge));
            return PairingUri + "." + challenge;
        }
    }

    internal sealed class SyncRing
    {
        public string Icon { get; set; }
        public double? Level { get; set; }
        public long? Time { get; set; }
        public long? Reset { get; set; }
        public double? Amount { get; set; }
        public string Unit { get; set; }

        public Map ToJsonMap()
        {
            // 仅序列化非空字段，避免旧端把 null 误判为有效字段（例如 Android JSONObject.has）
            var map = new Map { ["icon"] = Icon };
            if (Level.HasValue) map["level"] = Level.Value;
            if (Time.HasValue) map["time"] = Time.Value;
            if (Reset.HasValue) map["reset"] = Reset.Value;
            if (Amount.HasValue) map["amount"] = Amount.Value;
            if (!string.IsNullOrEmpty(Unit)) map["unit"] = Unit;
            return map;
        }
    }

    internal sealed class SyncSnapshot
    {
        private static readonly HashSet<string> AllowedIcons = new HashSet<string>
        {
            "codex", "gemini", "partner", "claude", "gateway", "deepseek", "openRouter"
        };

        public int Version { get; } = 1;
        public SyncRing[] Rings { get; }
        public long? Sent { get; private set; }

        public SyncSnapshot(SyncRing[] rings, long? sent = null)
        {
            Rings = rings;
            Sent = sent;
        }

        public static string MapIcon(Profile profile)
        {
            if (profile == null) return "gateway";
            string raw = profile.Icon();
            if (raw == "openrouter") return "openRouter";
            if (AllowedIcons.Contains(raw)) return raw;
            return "gateway";
        }

        public static SyncSnapshot FromDesktop(Profile[] slots, Archive[] values, int[] order = null)
        {
            if (slots == null || values == null || slots.Length != 4 || values.Length != 4)
                throw new SyncError(SyncErrorCode.NoReading);

            var rings = new SyncRing[4];
            for (int column = 0; column < 4; column++)
            {
                int slotIndex = order != null && order.Length == 4 ? order[column] : column;
                Profile profile = slots[slotIndex];
                Archive archive = values[slotIndex];
                string icon = MapIcon(profile);

                if (profile == null || archive == null || archive.Updated <= 0)
                {
                    rings[column] = new SyncRing { Icon = icon };
                    continue;
                }

                if (archive.Unit == "¥" || archive.Unit == "$")
                {
                    double amount = double.IsNaN(archive.Value) || double.IsInfinity(archive.Value) ? 0.0 : archive.Value;
                    double level = amount > 0.0 ? 1.0 : 0.0;
                    rings[column] = new SyncRing
                    {
                        Icon = icon,
                        Time = archive.Updated,
                        Amount = amount,
                        Unit = archive.Unit == "¥" ? "CNY" : "USD",
                        Level = level
                    };
                }
                else
                {
                    double rawValue = double.IsNaN(archive.Value) || double.IsInfinity(archive.Value) ? 0.0 : archive.Value;
                    double level = Math.Max(0.0, Math.Min(1.0, rawValue / 100.0));
                    rings[column] = new SyncRing
                    {
                        Icon = icon,
                        Time = archive.Updated,
                        Level = level,
                        Reset = archive.ResetAt
                    };
                }
            }

            var snapshot = new SyncSnapshot(rings);
            snapshot.Validate(requireSent: false);
            return snapshot;
        }

        public void Validate(bool requireSent)
        {
            if (Version != 1 || Rings == null || Rings.Length != 4)
                throw new SyncError(SyncErrorCode.NoReading);

            if (requireSent && (!Sent.HasValue || Sent.Value <= 0))
                throw new SyncError(SyncErrorCode.NoReading);

            bool hasAnyReading = false;
            for (int i = 0; i < 4; i++)
            {
                SyncRing ring = Rings[i];
                if (ring == null || !AllowedIcons.Contains(ring.Icon))
                    throw new SyncError(SyncErrorCode.NoReading);
                if (ring.Unit != null && ring.Unit != "CNY" && ring.Unit != "USD")
                    throw new SyncError(SyncErrorCode.NoReading);
                if (ring.Level.HasValue && (double.IsNaN(ring.Level.Value) || double.IsInfinity(ring.Level.Value)
                    || ring.Level.Value < 0.0 || ring.Level.Value > 1.0))
                    throw new SyncError(SyncErrorCode.NoReading);
                if (ring.Amount.HasValue && (double.IsNaN(ring.Amount.Value) || double.IsInfinity(ring.Amount.Value)
                    || string.IsNullOrEmpty(ring.Unit)))
                    throw new SyncError(SyncErrorCode.NoReading);
                if (ring.Time.HasValue && ring.Level.HasValue)
                {
                    if (ring.Time.Value < 1) throw new SyncError(SyncErrorCode.NoReading);
                    hasAnyReading = true;
                }
            }

            if (!hasAnyReading) throw new SyncError(SyncErrorCode.NoReading);
        }

        public string ToJson(long sentSeconds)
        {
            Validate(requireSent: false);
            var list = new object[4];
            for (int i = 0; i < 4; i++) list[i] = Rings[i].ToJsonMap();
            var root = new Map
            {
                ["version"] = 1,
                ["rings"] = list,
                ["sent"] = sentSeconds
            };
            return Storage.Json().Serialize(root);
        }

        public string Encrypt(RelayLink link, long? sentSeconds = null, byte[] fixedNonce = null)
        {
            if (link == null) throw new ArgumentNullException(nameof(link));
            long sent = sentSeconds ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            string json = ToJson(sent);
            byte[] plaintext = Encoding.UTF8.GetBytes(json);

            byte[] nonce;
            if (fixedNonce != null)
            {
                if (fixedNonce.Length != ChaCha20Poly1305.NonceSize)
                    throw new ArgumentException("Nonce 长度必须为 12 字节", nameof(fixedNonce));
                nonce = fixedNonce;
            }
            else
            {
                nonce = new byte[ChaCha20Poly1305.NonceSize];
                using (var rng = RandomNumberGenerator.Create()) rng.GetBytes(nonce);
            }

            byte[] combined = ChaCha20Poly1305.SealCombined(link.Secret, nonce, plaintext);
            string body = "qrg1." + Convert.ToBase64String(combined);
            if (Encoding.UTF8.GetByteCount(body) >= 4000)
                throw new SyncError(SyncErrorCode.NoReading);
            return body;
        }

        public static SyncSnapshot DecryptEnvelope(string envelopeJson, RelayLink link, long nowSeconds)
        {
            if (link == null) throw new ArgumentNullException(nameof(link));
            if (string.IsNullOrWhiteSpace(envelopeJson) || envelopeJson.Length > 8192)
                throw new InvalidDataException("信封格式无效");

            var envelope = Storage.Json().Deserialize<Map>(envelopeJson.Trim());
            if (envelope == null
                || !Equals(Sources.Field(envelope, "event"), "message")
                || !Equals(Sources.Field(envelope, "topic"), "qrg_" + link.Channel))
                throw new InvalidDataException("信封主题或事件无效");

            var message = Sources.Field(envelope, "message") as string;
            if (string.IsNullOrEmpty(message) || !message.StartsWith("qrg1.", StringComparison.Ordinal) || message.Length > 4000)
                throw new InvalidDataException("密文负载格式无效");

            byte[] combined = Convert.FromBase64String(message.Substring(5));
            byte[] plain = ChaCha20Poly1305.OpenCombined(link.Secret, combined);
            var map = Storage.Json().Deserialize<Map>(Encoding.UTF8.GetString(plain));
            if (map == null) throw new InvalidDataException("快照 JSON 无效");

            long? version = Sources.Count(map, "version");
            long? sent = Sources.Count(map, "sent");
            if (version != 1 || !sent.HasValue || sent.Value <= 0 || sent.Value > nowSeconds + 300)
                throw new InvalidDataException("快照版本或时间戳无效");

            var rawRings = Sources.Field(map, "rings") as System.Collections.IList;
            if (rawRings == null || rawRings.Count != 4) throw new InvalidDataException("四环数组数量无效");

            var rings = new SyncRing[4];
            for (int i = 0; i < 4; i++)
            {
                var item = rawRings[i] as Map;
                if (item == null) throw new InvalidDataException("环对象无效");
                rings[i] = new SyncRing
                {
                    Icon = Sources.Field(item, "icon") as string,
                    Level = Sources.Number(Sources.Field(item, "level")),
                    Time = Sources.Count(item, "time"),
                    Reset = Sources.Count(item, "reset"),
                    Amount = Sources.Number(Sources.Field(item, "amount")),
                    Unit = Sources.Field(item, "unit") as string
                };
            }

            var snapshot = new SyncSnapshot(rings, sent);
            snapshot.Validate(requireSent: true);
            return snapshot;
        }

        public string Fingerprint()
        {
            var sb = new StringBuilder();
            for (int i = 0; i < Rings.Length; i++)
            {
                SyncRing r = Rings[i];
                if (i > 0) sb.Append('\n');
                sb.Append(r.Icon ?? "");
                sb.Append('|');
                sb.Append(r.Level.HasValue ? r.Level.Value.ToString("R", CultureInfo.InvariantCulture) : "");
                sb.Append('|');
                sb.Append(r.Reset.HasValue ? r.Reset.Value.ToString(CultureInfo.InvariantCulture) : "");
                sb.Append('|');
                sb.Append(r.Amount.HasValue ? r.Amount.Value.ToString("R", CultureInfo.InvariantCulture) : "");
                sb.Append('|');
                sb.Append(r.Unit ?? "");
            }
            return Storage.Hash(sb.ToString());
        }
    }

    internal sealed class SyncBudget
    {
        public int Remaining { get; }
        public long Reset { get; }

        public SyncBudget(int remaining, long reset)
        {
            Remaining = remaining;
            Reset = reset;
        }

        public static SyncBudget Parse(string header, long nowSeconds)
        {
            if (string.IsNullOrWhiteSpace(header)) return null;
            string policy = header.Split(',')
                .Select(part => part.Trim())
                .FirstOrDefault(part => part.StartsWith("\"messages\";", StringComparison.Ordinal));
            if (policy == null) return null;

            int? remaining = null;
            long? delay = null;
            foreach (string rawField in policy.Split(';'))
            {
                string field = rawField.Trim();
                if (field.StartsWith("r=", StringComparison.Ordinal))
                {
                    int r;
                    if (int.TryParse(field.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out r) && r >= 0)
                        remaining = r;
                }
                else if (field.StartsWith("t=", StringComparison.Ordinal))
                {
                    long t;
                    if (long.TryParse(field.Substring(2), NumberStyles.Integer, CultureInfo.InvariantCulture, out t)
                        && t >= 0 && t <= 86400)
                        delay = t;
                }
            }

            if (!remaining.HasValue || !delay.HasValue) return null;
            return new SyncBudget(remaining.Value, nowSeconds + delay.Value);
        }
    }

    public class DeliveryRecord
    {
        public string Fingerprint { get; set; }
        public long Sent { get; set; }
        public int? BudgetRemaining { get; set; }
        public long? BudgetReset { get; set; }
        public bool Failed { get; set; }

        internal const int IntervalSeconds = 300;

        public bool ShouldSend(string nextFingerprint, long nowSeconds)
        {
            long elapsed = nowSeconds - Sent;
            if (elapsed < 0) return true;

            double tick = IntervalSeconds;
            if (BudgetRemaining.HasValue && BudgetReset.HasValue && BudgetReset.Value > nowSeconds)
            {
                if (BudgetRemaining.Value <= 5) return false;
                double spacing = (double)(BudgetReset.Value - Sent) / (BudgetRemaining.Value - 5);
                if (spacing >= 2.0 * tick - 30.0 && elapsed < Math.Max(2.0 * tick, spacing) - 30.0)
                    return false;
            }

            long targetInterval = string.Equals(nextFingerprint, Fingerprint, StringComparison.Ordinal)
                ? 2L * IntervalSeconds
                : IntervalSeconds;
            return elapsed >= targetInterval - 30;
        }
    }

    public class RelayLinkRecord
    {
        public string Channel { get; set; }
        public string ProtectedSecret { get; set; }
    }

    internal static class PhoneRelay
    {
        private const string LinkStorageName = "phone-relay";
        private const string DeliveryStorageName = "phone-delivery";

        private static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);
        private static readonly HttpClient Http;

        static PhoneRelay()
        {
            EnsureTls();
            Http = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseCookies = false,
                UseDefaultCredentials = false
            })
            {
                Timeout = TimeSpan.FromSeconds(12),
                MaxResponseContentBufferSize = 8192
            };
        }

        internal static void EnsureTls()
        {
            try
            {
                // 绕过无 TargetFramework 特性时的 .NET 4.0 TLS 兼容模式，强制启用 TLS 1.2 / TLS 1.3
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | (SecurityProtocolType)12288;
            }
            catch (Exception)
            {
                try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; }
                catch (Exception) { }
            }
        }

        private static string LinkFilePath => Path.Combine(Storage.Folder, LinkStorageName + ".json");
        private static string DeliveryFilePath => Path.Combine(Storage.Folder, DeliveryStorageName + ".json");

        public static bool IsConnected()
        {
            return File.Exists(LinkFilePath);
        }

        private static byte[] Entropy(string channel)
        {
            return Encoding.UTF8.GetBytes("QuotaRings.PhoneRelay." + channel);
        }

        public static RelayLink LoadLink()
        {
            if (!File.Exists(LinkFilePath)) throw new SyncError(SyncErrorCode.Local);
            try
            {
                var record = Storage.Load<RelayLinkRecord>(LinkStorageName, null);
                if (record == null || string.IsNullOrEmpty(record.Channel) || string.IsNullOrEmpty(record.ProtectedSecret))
                    throw new SyncError(SyncErrorCode.Local);
                byte[] cipher = Convert.FromBase64String(record.ProtectedSecret);
                byte[] secret = ProtectedData.Unprotect(cipher, Entropy(record.Channel), DataProtectionScope.CurrentUser);
                return new RelayLink(record.Channel, secret);
            }
            catch (SyncError) { throw; }
            catch (Exception) { throw new SyncError(SyncErrorCode.Local); }
        }

        public static void SaveLink(RelayLink link)
        {
            if (link == null) throw new ArgumentNullException(nameof(link));
            try
            {
                byte[] protectedBytes = ProtectedData.Protect(link.Secret, Entropy(link.Channel), DataProtectionScope.CurrentUser);
                var record = new RelayLinkRecord
                {
                    Channel = link.Channel,
                    ProtectedSecret = Convert.ToBase64String(protectedBytes)
                };
                Storage.Save(LinkStorageName, record);
            }
            catch (Exception) { throw new SyncError(SyncErrorCode.Local); }
        }

        public static DeliveryRecord LoadDelivery()
        {
            try
            {
                return File.Exists(DeliveryFilePath) ? Storage.Load<DeliveryRecord>(DeliveryStorageName, null) : null;
            }
            catch (Exception) { return null; }
        }

        private static void SaveDelivery(DeliveryRecord record)
        {
            Storage.Save(DeliveryStorageName, record);
        }

        private static void MarkFailed()
        {
            try
            {
                DeliveryRecord record = LoadDelivery() ?? new DeliveryRecord();
                record.Failed = true;
                SaveDelivery(record);
            }
            catch (Exception) { }
        }

        public static async Task<DeliveryRecord> PostSnapshotAsync(SyncSnapshot snapshot, RelayLink link)
        {
            string body = snapshot.Encrypt(link);
            using (var request = new HttpRequestMessage(HttpMethod.Post, link.Address))
            {
                request.Headers.Add("Firebase", "no");
                request.Content = new StringContent(body, new UTF8Encoding(false), "text/plain");
                var result = await PerformAsync(request).ConfigureAwait(false);
                Map reply = result.Item1;
                string rateLimit = result.Item2;
                if (reply == null || !Equals(Sources.Field(reply, "topic"), "qrg_" + link.Channel)
                    || !Equals(Sources.Field(reply, "message"), body))
                    throw new SyncError(SyncErrorCode.Server);

                long now = Sources.Now;
                SyncBudget budget = SyncBudget.Parse(rateLimit, now);
                return new DeliveryRecord
                {
                    Fingerprint = snapshot.Fingerprint(),
                    Sent = now,
                    BudgetRemaining = budget?.Remaining,
                    BudgetReset = budget?.Reset,
                    Failed = false
                };
            }
        }

        public static async Task<bool> CheckJoinedAsync(RelayLink link, string challenge)
        {
            string url = link.JoinAddress + "/json?poll=1&since=latest";
            using (var request = new HttpRequestMessage(HttpMethod.Get, url))
            {
                request.Headers.Add("Cache-Control", "no-cache");
                var result = await PerformAsync(request).ConfigureAwait(false);
                Map reply = result.Item1;
                return reply != null && Equals(Sources.Field(reply, "topic"), "qrg_join_" + link.Channel)
                    && Equals(Sources.Field(reply, "message"), "join1." + challenge);
            }
        }

        private static async Task<Tuple<Map, string>> PerformAsync(HttpRequestMessage request)
        {
            try
            {
                using (HttpResponseMessage response = await Http.SendAsync(request).ConfigureAwait(false))
                {
                    if (response.StatusCode == (HttpStatusCode)429)
                        throw new SyncError(SyncErrorCode.Limited);
                    if (response.StatusCode != HttpStatusCode.OK)
                        throw new SyncError(SyncErrorCode.Server);

                    byte[] bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
                    if (bytes.Length >= 8192) throw new SyncError(SyncErrorCode.Server);

                    string rateLimit = null;
                    IEnumerable<string> rateValues;
                    if (response.Headers.TryGetValues("RateLimit", out rateValues))
                        rateLimit = string.Join(", ", rateValues);

                    if (bytes.Length == 0) return Tuple.Create<Map, string>(null, rateLimit);

                    string text = Encoding.UTF8.GetString(bytes).Trim();
                    if (string.IsNullOrEmpty(text)) return Tuple.Create<Map, string>(null, rateLimit);

                    Map reply = Storage.Json().Deserialize<Map>(text);
                    if (reply == null || !Equals(Sources.Field(reply, "event"), "message"))
                        throw new SyncError(SyncErrorCode.Server);

                    return Tuple.Create(reply, rateLimit);
                }
            }
            catch (SyncError) { throw; }
            catch (ArgumentException) { throw new SyncError(SyncErrorCode.Server); }
            catch (Exception) { throw new SyncError(SyncErrorCode.Server); }
        }

        public static async Task StartAsync(RelayLink link, SyncSnapshot snapshot)
        {
            if (IsConnected()) throw new SyncError(SyncErrorCode.Local);
            if (!Gate.Wait(0)) throw new SyncError(SyncErrorCode.Busy);
            try
            {
                snapshot.Validate(requireSent: false);
                DeliveryRecord delivery = await PostSnapshotAsync(snapshot, link).ConfigureAwait(false);
                SaveLink(link);
                try
                {
                    SaveDelivery(delivery);
                }
                catch (Exception)
                {
                    try { if (File.Exists(LinkFilePath)) File.Delete(LinkFilePath); } catch (Exception) { }
                    throw new SyncError(SyncErrorCode.Local);
                }
            }
            finally { Gate.Release(); }
        }

        public static async Task<bool> SendAsync(SyncSnapshot snapshot, bool automatic)
        {
            if (!Gate.Wait(0))
            {
                if (automatic) return false;
                throw new SyncError(SyncErrorCode.Busy);
            }
            try
            {
                RelayLink link = LoadLink();
                snapshot.Validate(requireSent: false);
                string nextFingerprint = snapshot.Fingerprint();

                if (automatic)
                {
                    DeliveryRecord previous = LoadDelivery();
                    if (previous != null && !previous.ShouldSend(nextFingerprint, Sources.Now))
                        return false;
                }

                try
                {
                    DeliveryRecord delivery = await PostSnapshotAsync(snapshot, link).ConfigureAwait(false);
                    if (IsConnected() && LoadLink().Channel == link.Channel)
                        SaveDelivery(delivery);
                    return true;
                }
                catch (Exception)
                {
                    if (automatic && IsConnected()) MarkFailed();
                    throw;
                }
            }
            finally { Gate.Release(); }
        }

        public static void Stop()
        {
            if (!Gate.Wait(0)) throw new SyncError(SyncErrorCode.Busy);
            try
            {
                if (File.Exists(LinkFilePath)) File.Delete(LinkFilePath);
                if (File.Exists(DeliveryFilePath)) File.Delete(DeliveryFilePath);
            }
            catch (SyncError) { throw; }
            catch (Exception) { throw new SyncError(SyncErrorCode.Local); }
            finally { Gate.Release(); }
        }
    }
}
