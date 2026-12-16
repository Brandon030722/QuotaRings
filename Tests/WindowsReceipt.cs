using System;
using System.IO;
using System.Linq;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace QuotaRings
{
    static class WindowsReceipt
    {
        static int passed;
        static void Check(bool value, string message)
        {
            if (!value) throw new Exception("receipt: " + message);
            passed++;
        }

        internal static void Run()
        {
            Ledger();
            Preview();
            Console.WriteLine("PASS " + passed + " Windows receipt ledger and single-use preview checks");
        }

        static Money Charge(double amount, string currency = "USD", string origin = Money.Charged) =>
            new Money { Currency = currency, Value = amount, Origin = origin };

        static void Ledger()
        {
            var at = new DateTimeOffset(2026, 12, 16, 0, 3, 0, TimeSpan.FromHours(8));
            const string day = "2026-12-16", utc = "2026-12-15";
            var prices = new RateBook();
            prices.Set("自定义", new ModelRate { Currency = "CNY", Input = 3, Output = 4, Cached = 1, Written = 2 }, false);
            var codex = new Archive { Model = "private label" };
            var gateway = new Archive { Zone = "UTC", Label = "private profile" };
            var claude = new Archive { Zone = "Asia/Shanghai" };
            var other = new Archive { Updated = 5, Value = 71 };
            var p = new Profile { Name = "private.invalid", Server = "https://private.invalid",
                SwitchId = "private id", Series = "private series", Secret = "private value" };
            var slots = new[] { Profile.Builtin("codex"), p, p, null };
            var archives = new[] { codex, gateway, gateway, other };
            string Snapshot() => ReceiptLedger.Snapshot(slots, archives, prices, at, key => key == "claude" ? claude : other);
            JsonElement Sources()
            {
                using (var doc = JsonDocument.Parse(Snapshot())) return doc.RootElement.GetProperty("sources").Clone();
            }
            gateway.Days[day] = new DailyUsage { Tokens = 12, Reported = Charge(1234) };
            other.Days[day] = new DailyUsage { Requests = 0, Reported = Charge(0) };
            Check(Sources().GetArrayLength() == 0, "balances, inactive days and out-of-zone usage excluded");

            var local = codex.Days[day] = new DailyUsage { Requests = 3, Tokens = 1120 };
            local.AddCall("private request", new UsageCall { Model = "openai/gpt-5.4", Tokens = 1000,
                Bill = new UsageBill { Parts = new TokenParts { Input = 1000 } } });
            local.AddCall("private request2", new UsageCall { Model = "自定义", Tokens = 110,
                Bill = new UsageBill { Parts = new TokenParts { Input = 90, Output = 10, Cached = 8, Written = 2 } } });
            local.AddCall("private request3", new UsageCall { Model = "person@private.invalid", Tokens = 10 });
            claude.Days[day] = new DailyUsage { Tokens = 42, Reported = Charge(.01, "USD", Money.Proxy) };
            var remote = gateway.Days[utc] = new DailyUsage { Tokens = 100, Requests = 1,
                Reported = Charge(2, "CNY", Money.Gateway) };
            remote.AddCall("private-id", new UsageCall { Model = "sk-private", Tokens = 100,
                Bill = new UsageBill { Reported = Charge(1.25) } });
            gateway.Days["2026-12-14"] = new DailyUsage { Requests = 2 };
            gateway.Days["2026-12-13"] = new DailyUsage();
            gateway.Days["private"] = new DailyUsage { Requests = 50 };
            gateway.Days["2026-12-11"] = new DailyUsage { Reported = Charge(39) };
            other.Days["2026-12-14"] = new DailyUsage { Requests = 1 }; // yesterday's source is idle today
            other.Days["2026-12-13"] = new DailyUsage { Requests = 1 };
            other.Days["2026-12-10"] = new DailyUsage { Requests = 1 };
            string json = Snapshot();
            using (var doc = JsonDocument.Parse(json))
            {
                var result = doc.RootElement;
                Check(result.GetProperty("streak").GetInt32() == 5, "source-relative streak includes idle sources, ends at first gap");
                Check(result.GetProperty("date").GetString() == day && result.GetProperty("time").GetString() == "00:03" &&
                    !result.GetProperty("storageError").GetBoolean(), "local top-level timestamp");
                Check(!json.Contains("private") && !json.Contains("1234"), "no secrets, host, account, raw IDs or wrong-date charges");
            }
            var sources = Sources();
            Check(sources.GetArrayLength() == 3 && sources[1].GetProperty("name").GetString() == "Claude Code",
                "count off-ring conversations once, eliminate duplicate slots");
            var source = sources[0];
            var models = source.GetProperty("models");
            var amounts = source.GetProperty("amounts");
            Check(source.GetProperty("kind").GetString() == "local" && source.GetProperty("partial").GetBoolean() &&
                source.GetProperty("tokens").GetInt64() == 1120, "unpriced request marked partial");
            Check(amounts.GetArrayLength() == 2 && amounts[0].GetProperty("origin").GetString() == "custom" &&
                amounts[0].GetProperty("currency").GetString() == "CNY" && amounts[0].GetProperty("value").GetDouble() == .000322 &&
                amounts[1].GetProperty("origin").GetString() == "api" && amounts[1].GetProperty("currency").GetString() == "USD" &&
                amounts[1].GetProperty("value").GetDouble() == .0025, "custom and catalog prices retain currency and precision");
            Check(models[0].GetProperty("name").GetString() == "gpt-5.4" &&
                models[1].GetProperty("parts").GetProperty("cached").GetInt32() == 8 &&
                models[1].GetProperty("parts").GetProperty("written").GetInt32() == 2 &&
                models[1].GetProperty("splitCount").GetInt32() == 1, "model and split counts");
            Check(models[2].GetProperty("parts").ValueKind == JsonValueKind.Null &&
                models[2].GetProperty("priced").GetInt32() == 0 &&
                sources[1].GetProperty("requests").ValueKind == JsonValueKind.Null, "unknown fields stay unknown");
            var item = sources[2];
            Check(item.GetProperty("activeDays").EnumerateArray().Select(v => v.GetString())
                .SequenceEqual(new[] { utc, "2026-12-14", "2026-12-11" }), "only real active dates through source-local today");
            Check(item.GetProperty("name").GetString() == "Gateway 01" && item.GetProperty("kind").GetString() == "gateway" &&
                item.GetProperty("day").GetString() == utc && item.GetProperty("models")[0].GetProperty("name").GetString() == "Model 01",
                "neutral names, UTC day");
            Check(item.GetProperty("basis").GetString() == "models" && item.GetProperty("amounts").GetArrayLength() == 1 &&
                item.GetProperty("amounts")[0].GetProperty("value").GetDouble() == 1.25 &&
                new SpendPeriod(gateway, prices, 1, at).Totals == Charge(1.25).Label(),
                "receipt and inspector favor complete charges over daily estimate without adding both");
            p.Server = "https://workstation";
            p.Name = "WorkStation";
            Check(Sources()[2].GetProperty("name").GetString() == "Gateway 01", "single-label internal host withheld");
            p.Name = "办公网关";
            Check(Sources()[2].GetProperty("name").GetString() == "办公网关", "plain alias retained");
            remote.Requests = 2;
            Check(Sources()[2].GetProperty("basis").GetString() == "daily" &&
                new SpendPeriod(gateway, prices, 1, at).Totals == remote.Reported.Label(), "incomplete lines keep daily total");
            remote.Requests = 1;
            remote.Reported = Charge(1.17);
            Check(Sources()[2].GetProperty("amounts")[0].GetProperty("value").GetDouble() == 1.17 &&
                new DailySpend(remote, prices).Label() == remote.Reported.Label(), "daily charge has priority");
            remote.Reported = Charge(0);
            Check(Sources()[2].GetProperty("amounts")[0].GetProperty("value").GetDouble() == 0,
                "zero daily debit is not an unknown estimate");
            remote.Reported = null;
            remote.LoggedOnly = true;
            Check(Sources()[2].GetProperty("partial").GetBoolean(), "logged requests only are marked partial");
            using (var doc = JsonDocument.Parse(ReceiptLedger.Snapshot(slots, archives, prices, at, key => throw new IOException())))
                Check(doc.RootElement.GetProperty("storageError").GetBoolean() &&
                    doc.RootElement.GetProperty("sources").GetArrayLength() == 2, "unreadable archives preserve successful sources");
        }

        static string Request(Uri target, string path, string host, string method = "GET")
        {
            using (var client = new TcpClient(target.Host, target.Port) { ReceiveTimeout = 2500 })
            using (var stream = client.GetStream())
            {
                var bytes = Encoding.ASCII.GetBytes(method + " " + path + " HTTP/1.1\r\nHost: " + host + "\r\n\r\n");
                stream.Write(bytes, 0, bytes.Length);
                using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
            }
        }

        static void Preview()
        {
            const string data = "{\"name\":\"今日 AI 账单 </script>\"}", marker = "__QUOTA_RECEIPT_DATA__";
            string html = ReceiptPreview.Render("<script>const value = \"" + marker + "\";</script>", data);
            Check(!html.Contains(data) && html.Contains(Convert.ToBase64String(Encoding.UTF8.GetBytes(data))),
                "UTF-8 data cannot close script");
            bool refused = false;
            try { ReceiptPreview.Render(marker + marker, data); } catch (InvalidDataException) { refused = true; }
            Check(refused, "ambiguous template rejected");

            var opened = new TaskCompletionSource<Uri>();
            var show = Task.Run(() => ReceiptPreview.Show(html, url => opened.SetResult(new Uri(url)), TimeSpan.FromSeconds(8)));
            if (!opened.Task.Wait(3000)) { if (show.IsFaulted) throw show.Exception; throw new Exception("preview startup"); }
            Uri target = opened.Task.Result;
            string path = target.AbsolutePath, host = target.Authority;
            Check(target.Host == "127.0.0.1" && path.Length == 65 && target.Query == "", "loopback, opaque per-click address");
            Check(Request(target, path, "example.invalid").StartsWith("HTTP/1.1 404") &&
                Request(target, path, host, "POST").StartsWith("HTTP/1.1 404") &&
                Request(target, path + "?x", host).StartsWith("HTTP/1.1 404") &&
                !Request(target, "/", host).Contains(html), "strict GET, path and host, invalid requests leave ticket intact");
            string response = Request(target, path, host);
            Check(response.Contains("Cache-Control: no-store") && response.Contains("Referrer-Policy: no-referrer") &&
                response.Contains("default-src 'none'") && response.EndsWith(html), "no-store local page");
            Check(show.Wait(2000) && show.Result, "valid GET shuts down listener");
            bool closed = false;
            // The OS may reject connect(), or reset a socket that was queued during shutdown.
            try { Request(target, path, host); }
            catch (SocketException) { closed = true; }
            catch (IOException ex) when (ex.InnerException is SocketException) { closed = true; }
            Check(closed, "URL cannot be reused");
            Check(!ReceiptPreview.Show(html, url => {}, TimeSpan.FromMilliseconds(20)), "abandoned preview expires");
        }
    }
}
