using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace QuotaRings
{
    // Project only the day's accounting fields. Never serialize profiles, archives or raw calls.
    static class ReceiptLedger
    {
        static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

        static bool Active(DailyUsage day) => day != null &&
            (day.Tokens > 0 || day.Requests > 0 || day.Calls.Count > 0 || day.Reported?.Value > 0);

        internal static string Snapshot(Profile[] slots, Archive[] values, RateBook prices, DateTimeOffset now,
                                        Func<string, Archive> loadLocal, bool storageError = false)
        {
            var sources = new List<Func<int, object>>();
            var used = new HashSet<int>();

            void Include(string name, bool gateway, Archive archive)
            {
                if (archive?.Days == null) { storageError = true; return; }
                // Merge by how many days ago an entry was, relative to its own
                // reporting zone. Sources idle today can still extend the streak.
                var today = SpendPeriod.InZone(archive, now).Date;
                var date = today.ToString("yyyy-MM-dd", Invariant);
                var active = new SortedDictionary<int, string>();
                foreach (var pair in archive.Days)
                {
                    if (!Active(pair.Value) || !DateTime.TryParseExact(pair.Key, "yyyy-MM-dd", Invariant,
                        DateTimeStyles.None, out var when) || when > today) continue;
                    int offset = (today - when).Days;
                    used.Add(offset);
                    active[offset] = pair.Key;
                }
                if (!active.ContainsKey(0)) return;
                sources.Add(days => Source(name, gateway, date, active.TakeWhile(entry => entry.Key < days)
                    .Select(entry => entry.Value).ToArray(), archive.Days[date], prices));
            }

            // The scanner also records sessions when their ring isn't assigned to a slot.
            foreach (string key in new[] { "codex", "claude", "gemini", "partner" })
            {
                int i = Array.FindIndex(slots, p => p?.Local == true && Storage.Key(p) == key);
                string name = key == "codex" ? "Codex" : key == "claude" ? "Claude Code" : Profile.Builtin(key).Name;
                try
                {
                    Include(name, false, i >= 0 ? values[i] : loadLocal(key));
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException ||
                    e is ArgumentException || e is InvalidOperationException)
                {
                    storageError = true;
                }
            }

            var seen = new HashSet<string>();
            for (int i = 0; i < slots.Length; i++)
            {
                var p = slots[i];
                if (p == null || p.Local || !seen.Add(Storage.Key(p))) continue;
                var label = SafeLabel(p.Name);
                if (label == p.SwitchId || label == p.Series || label == p.Server ||
                    (Uri.TryCreate(p.Server, UriKind.Absolute, out var server) &&
                     String.Equals(server.Host, label, StringComparison.OrdinalIgnoreCase))) label = null;
                Include(label ?? Numbered("Gateway", seen.Count), true, values[i]);
            }
            int streak = 0;
            while (used.Contains(streak)) streak++;
            return Storage.Json().Serialize(new {
                date = now.ToString("yyyy-MM-dd", Invariant), time = now.ToString("HH:mm", Invariant),
                streak, sources = sources.Select(build => build(streak)).ToArray(), storageError
            });
        }

        static object Source(string name, bool gateway, string day, string[] activeDays, DailyUsage usage, RateBook prices)
        {
            var billing = new DailySpend(usage, prices);
            return new {
                name, kind = gateway ? "gateway" : "local", day, activeDays,
                tokens = usage.Tokens, requests = usage.Requests, partial = billing.Partial,
                basis = billing.UseDaily ? "daily" : "models",
                amounts = billing.Total.Amounts().Select(Amount).ToArray(),
                models = billing.Models.Select((row, index) => {
                    var spend = row.Spend;
                    var parts = spend.Parts;
                    return new {
                        name = SafeLabel(row.Name, true) ?? Numbered("Model", index + 1),
                        tokens = row.Tokens, requests = row.Count, priced = spend.Priced,
                        amounts = spend.Amounts().Select(Amount).ToArray(),
                        parts = spend.SplitCount == 0 ? null : new {
                            input = parts.Input, output = parts.Output, cached = parts.Cached, written = parts.Written
                        },
                        splitCount = spend.SplitCount
                    };
                }).ToArray()
            };
        }

        static object Amount(Money m)
        {
            if ((m.Currency != "CNY" && m.Currency != "USD") || !(m.Value >= 0) || Double.IsInfinity(m.Value))
                throw new InvalidDataException();
            string origin;
            switch (m.Origin)
            {
                case Money.Charged: origin = "charged"; break;
                case Money.Gateway: origin = "gateway"; break;
                case Money.Custom: origin = "custom"; break;
                case Money.Api: origin = "api"; break;
                case Money.Proxy: origin = "proxy"; break;
                default: throw new InvalidDataException();
            }
            return new { origin, currency = m.Currency, value = m.Value };
        }

        static string Numbered(string label, int i) => label + " " + i.ToString("00", Invariant);

        // Gateway labels sometimes default to a hostname. Keep version dots only in
        // model labels and substitute neutral names for URLs, identifiers and keys.
        static string SafeLabel(string raw, bool model = false)
        {
            if (String.IsNullOrWhiteSpace(raw) || raw.Length > 128) return null;
            var label = raw.Normalize(NormalizationForm.FormKC).Trim();
            if (model) label = Regex.Replace(label, @"(?i)^(openai|anthropic|google|deepseek|qwen)/", "");
            if (label.Length == 0 || label.Length > (model ? 100 : 40) ||
                Regex.IsMatch(label, @"[^\p{L}\p{N} _·().+-]") ||
                Regex.IsMatch(label, model ? @"(?<![0-9])\.|\.(?![0-9])" : @"\.") ||
                Regex.IsMatch(label, @"(?i)sk[-_]|github_pat|gh[pousr]_|bearer|api[-_ ]?key|localhost|\d{7,}|\d+(\.\d+){3}|[a-z0-9]{24,}|[0-9a-f]{8}-[0-9a-f]{4}-"))
                return null;
            return label;
        }
    }
}
