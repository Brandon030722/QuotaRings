using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Map = System.Collections.Generic.Dictionary<string, object>;
using static QuotaRings.Sources;

namespace QuotaRings
{
    public sealed class Money
    {
        public const string Charged = "实扣", Gateway = "网关折算", Custom = "自定估算", Api = "API 估算", Proxy = "代理估算";
        public string Origin, Currency;
        public double Value;

        public static string Format(double value, string unit)
        {
            string prefix = unit == "USD" ? "$" : "¥";
            if (value > 0 && value < 0.0001) return "<" + prefix + "0.0001";
            return prefix + value.ToString(value > 0 && value < 1 ? "0.0000" : "0.00", CultureInfo.InvariantCulture);
        }
        public string Label() => Origin + " " + Format(Value, Currency);

        public static Money Best(Money current, Money previous)
        {
            if (current == null || (previous?.Origin == Charged && current.Origin != Charged) ||
                (previous?.Origin == Gateway && current.Origin == Proxy)) return previous;
            return current;
        }

        public static Money Reported(Map row, string currency = null)
        {
            if (row == null) return null;
            string unit = (Field(row,"currency") as string ?? Field(row,"cost_currency") as string ?? currency)?.ToUpperInvariant();
            foreach (var name in new[] { "charged_usd","charged_cny","billed_cost_usd","billed_cost_cny","charged_amount",
                "billed_cost","cost_usd","total_cost_usd","cost_cny","total_cost_cny","cost","total_cost" })
            {
                var cur = name.EndsWith("_usd") ? "USD" : name.EndsWith("_cny") ? "CNY" : unit;
                if (cur != "USD" && cur != "CNY") continue;
                var n = Number(Field(row,name));
                if (n >= 0 && n <= 1e12) return new Money { Currency = cur, Value = n.Value,
                    Origin = name.StartsWith("charged_") || name.StartsWith("billed_") ? Charged : Gateway };
            }
            return null;
        }
    }

    public sealed class TokenParts
    {
        public long Input, Output, Cached, Written;
        public bool Valid() => Input >= 0 && Output >= 0 && Cached >= 0 && Written >= 0;
        public long Total() => Input + Output + Cached + Written;
        public string Key() => Input + "/" + Output + "/" + Cached + "/" + Written;

        static long Value(Map row, long fallback, params string[] keys)
        {
            foreach (var key in keys)
            {
                if (Field(row,key) == null) continue;
                var n = Count(row,key);
                return n.HasValue && n.Value <= 1000000000000L ? n.Value : -1;
            }
            return fallback;
        }

        public static TokenParts Read(Map row, bool inclusive = true)
        {
            if (row == null) return null;
            var p = new TokenParts {
                Input = Value(row,-1,"input_tokens","prompt_tokens","inputTokens"),
                Output = Value(row,-1,"output_tokens","completion_tokens","outputTokens"),
                Cached = Value(row,0,"cached_input_tokens","cached_tokens","cache_read_input_tokens","cacheReadTokens",
                    "prompt_tokens_details.cached_tokens","input_tokens_details.cached_tokens"),
                Written = Value(row,0,"cache_write_input_tokens","cache_creation_tokens","cache_creation_input_tokens","cacheWriteTokens")
            };
            if (inclusive) p.Input -= p.Cached + p.Written;
            return p.Valid() ? p : null;
        }
        public TokenParts Minus(TokenParts previous) => new TokenParts { Input = Input - previous.Input, Output = Output - previous.Output,
            Cached = Cached - previous.Cached, Written = Written - previous.Written };
        public void Add(TokenParts other)
        {
            Input += other.Input; Output += other.Output; Cached += other.Cached; Written += other.Written;
        }
    }

    public sealed class UsageBill
    {
        public Money Reported;
        public TokenParts Parts;
        public long? At;
    }

    public sealed class ModelRate
    {
        public string Currency;
        public double Input, Output, Cached, Written;
        public int Threshold;
        public double InputFactor = 1, OutputFactor = 1;
        public bool Valid() => (Currency == "CNY" || Currency == "USD") &&
            new[] {Input, Output, Cached, Written}.All(x => x >= 0 && x <= 1e7);

        public double Price(TokenParts p, double factor)
        {
            bool extended = Threshold > 0 && p.Total() - p.Output > Threshold;
            double prompt = p.Input * Input + p.Cached * Cached + p.Written * Written;
            return (prompt * (extended ? InputFactor : 1) + p.Output * Output * (extended ? OutputFactor : 1)) * factor / 1e6;
        }

        public static string Canonical(string model)
        {
            string key = Regex.Replace(model.ToLowerInvariant().Trim(), @"^(openai|google|anthropic|deepseek|qwen)/", "");
            key = Regex.Replace(key, @"[\s_()]+", "-").Trim('-');
            if (key.StartsWith("gemini-")) key = Regex.Replace(key, @"-(tiered-)?(high|low|medium|minimal|thinking)$", "");
            if (key.StartsWith("claude-")) key = Regex.Replace(key.Replace('.','-'), @"-(thinking|[0-9]{8})$", "");
            return key;
        }
        public static readonly Dictionary<string, ModelRate> Catalog = ReadCatalog();
        static Dictionary<string, ModelRate> ReadCatalog()
        {
            var table = new Dictionary<string, ModelRate>();
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("ModelRates.tsv"))
            {
                if (stream == null) return table;
                using (var reader = new StreamReader(stream))
                {
                    string row;
                    while ((row = reader.ReadLine()) != null)
                    {
                        var cells = row.Split('\t');
                        if (row.StartsWith("#") || (cells.Length != 6 && cells.Length != 9)) continue;
                        var p = cells.Skip(2).Select(s => Number(s)).ToArray();
                        if (p.Any(x => !x.HasValue)) continue;
                        var rate = new ModelRate { Currency = cells[1], Input = p[0].Value, Output = p[1].Value,
                            Cached = p[2].Value, Written = p[3].Value };
                        if (p.Length == 7)
                        {
                            rate.Threshold = (int)p[4].Value; rate.InputFactor = p[5].Value; rate.OutputFactor = p[6].Value;
                        }
                        if (rate.Valid()) table[cells[0]] = rate;
                    }
                }
            }
            return table;
        }
    }

    public sealed class RateBook
    {
        const string FileName = "model-rates-v1";
        readonly Dictionary<string, ModelRate> custom = new Dictionary<string, ModelRate>();
        public static RateBook Load()
        {
            var book = new RateBook();
            var rates = Storage.Load(FileName, new Dictionary<string, ModelRate>());
            if (rates != null) foreach (var item in rates)
                if (item.Value?.Valid() == true) book.custom[item.Key] = item.Value;
            return book;
        }

        public void Set(string model, ModelRate rate, bool persist = true)
        {
            if (rate != null && !rate.Valid()) return;
            var key = model.ToLowerInvariant();
            var updated = new Dictionary<string, ModelRate>(custom);
            if (rate == null) updated.Remove(key); else updated[key] = rate;
            if (persist) Storage.Save(FileName,updated);
            if (rate == null) custom.Remove(key); else custom[key] = rate;
        }
        public ModelRate Override(string model)
        {
            ModelRate result;
            return custom.TryGetValue(model.ToLowerInvariant(),out result) ? result : null;
        }
        public ModelRate Lookup(string model)
        {
            ModelRate result;
            return Override(model) ?? (ModelRate.Catalog.TryGetValue(ModelRate.Canonical(model), out result) ? result : null);
        }
        public Money Resolve(UsageCall call)
        {
            var bill = call.Bill;
            if (bill?.Reported != null && bill.Reported.Origin != Money.Proxy) return bill.Reported;
            var key = ModelRate.Canonical(call.Model);
            var rate = Override(call.Model);
            bool user = rate != null;
            if (!user && !ModelRate.Catalog.TryGetValue(key, out rate)) return bill?.Reported;
            var p = bill?.Parts;
            if (user && p == null && rate.Input == rate.Output && rate.Cached == rate.Input && rate.Written == rate.Input)
                p = new TokenParts { Input = call.Tokens };
            if (p == null || !p.Valid()) return bill?.Reported;
            double factor = 1;
            if (!user && key.StartsWith("deepseek-") && bill.At.HasValue)
            {
                long hour = bill.At.Value / 3600 % 24, weekday = (bill.At.Value / 86400 + 3) % 7;
                if (weekday < 5 && ((hour >= 1 && hour < 4) || (hour >= 6 && hour < 10))) factor = 2;
            }
            return new Money { Currency = rate.Currency, Origin = user ? Money.Custom : Money.Api, Value = rate.Price(p,factor) };
        }
    }

    public sealed class Spend
    {
        readonly Dictionary<string,double> items = new Dictionary<string,double>();
        public int Priced, SplitCount;
        public TokenParts Parts = new TokenParts();
        public void Add(Money amount, TokenParts tokens = null)
        {
            if (tokens != null) { Parts.Add(tokens); SplitCount++; }
            if (amount == null) return;
            var key = amount.Origin + "|" + amount.Currency;
            double sum;
            items.TryGetValue(key,out sum);
            items[key] = sum + amount.Value;
            Priced++;
        }
        internal IEnumerable<Money> Amounts()
        {
            foreach (var origin in new[] { Money.Charged, Money.Gateway, Money.Custom, Money.Api, Money.Proxy })
                foreach (var currency in new[] { "CNY", "USD" })
                {
                    double amount;
                    if (items.TryGetValue(origin + "|" + currency, out amount))
                        yield return new Money { Origin = origin, Currency = currency, Value = amount };
                }
        }

        public string Label(int count, bool partial = false, bool compact = false)
        {
            var results = Amounts().Select(m => m.Label()).ToList();
            if (results.Count == 0) return "暂无法计价";
            return (partial || Priced < count ? "部分 · " : "") +
                (compact && results.Count > 1 ? results[0] + " 等 " + results.Count + " 项" : String.Join(" · ", results));
        }

        public static IEnumerable<ModelCount> Rows(IEnumerable<UsageCall> calls, RateBook book)
        {
            return calls.GroupBy(c => c.Model).Select(g => {
                var row = new ModelCount { Name = g.Key, Tokens = g.Sum(c => c.Tokens), Count = g.Count() };
                if (book != null) foreach (var c in g) row.Spend.Add(book.Resolve(c), c.Bill?.Parts);
                return row;
            }).OrderByDescending(m => m.Tokens).ThenBy(m => m.Name);
        }
    }

    // Model rows are a breakdown of the day. When a daily total exists, only a
    // complete set of itemized charges may replace an estimated daily amount.
    sealed class DailySpend
    {
        internal readonly List<ModelCount> Models;
        internal readonly bool Partial, UseDaily;
        internal readonly Spend Total = new Spend();

        internal DailySpend(DailyUsage usage, RateBook prices)
        {
            Models = usage.Models(prices).ToList();
            int calls = Models.Sum(m => m.Count);
            Partial = usage.LoggedOnly || usage.Tokens != Models.Sum(m => m.Tokens) ||
                (usage.Requests.HasValue && usage.Requests != calls) || calls > Models.Sum(m => m.Spend.Priced);
            var items = Models.SelectMany(m => m.Spend.Amounts()).ToList();
            bool charged = !Partial && usage.Requests.HasValue && calls > 0 && items.Count > 0 &&
                items.All(m => m.Origin == Money.Charged);
            UseDaily = usage.Reported != null && (usage.Reported.Origin == Money.Charged || !charged);
            if (UseDaily) Total.Add(usage.Reported);
            else foreach (var amount in items) Total.Add(amount);
        }

        internal string Label() => Total.Label(Total.Priced, Partial && !UseDaily, true);
    }

    public sealed class SpendPeriod
    {
        public List<ModelCount> Models;
        public string Title, Totals;
        public bool Partial, HasRecords;

        internal static DateTimeOffset InZone(Archive archive, DateTimeOffset at)
        {
            if (archive.Zone == "Asia/Shanghai") return at.ToOffset(TimeSpan.FromHours(8));
            return archive.Zone == "UTC" ? at.ToUniversalTime() : at;
        }

        public SpendPeriod(Archive archive, RateBook book, int days, DateTimeOffset? now = null)
        {
            var at = InZone(archive, now ?? DateTimeOffset.Now);
            string start = at.AddDays(1-days).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            string end = at.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            var data = archive.Days.Where(p => String.CompareOrdinal(p.Key,start) >= 0 && String.CompareOrdinal(p.Key,end) <= 0)
                .Select(p => p.Value).ToList();
            Models = Spend.Rows(data.SelectMany(d => d.Calls.Values), book).ToList();
            HasRecords = data.Count > 0;
            var sum = new Spend();
            bool missing = false;
            foreach (var day in data)
            {
                var billing = new DailySpend(day, book);
                foreach (var amount in billing.Total.Amounts()) sum.Add(amount);
                Partial |= billing.Partial;
                missing |= billing.Partial && !billing.UseDaily;
            }
            Title = HasRecords ? sum.Label(sum.Priced,missing,true) : "暂无用量";
            Totals = HasRecords ? sum.Label(sum.Priced,missing) : "本期暂无用量";
        }
    }
}
