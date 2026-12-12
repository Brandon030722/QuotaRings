// Run the production parser, archive and cost engine on a .NET 8 non-Windows development host.
// Only adapt .NET Framework's JSON facade. DPAPI is deliberately unavailable. No WPF in these tests.
#if PORTABLE_TEST
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace System.Security.Cryptography
{
    public enum DataProtectionScope { CurrentUser }
    static class ProtectedData
    {
        public static byte[] Protect(byte[] a, byte[] b, DataProtectionScope c) => throw new NotSupportedException();
        public static byte[] Unprotect(byte[] a, byte[] b, DataProtectionScope c) => throw new NotSupportedException();
    }
}
namespace System.Web.Script.Serialization
{
    sealed class JavaScriptSerializer
    {
        public int MaxJsonLength, RecursionLimit;
        static readonly JsonSerializerOptions Options = new JsonSerializerOptions { IncludeFields = true };
        static object Decode(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.Object: return element.EnumerateObject().ToDictionary(p => p.Name, p => Decode(p.Value));
                case JsonValueKind.Array: return element.EnumerateArray().Select(Decode).ToArray();
                case JsonValueKind.String: return element.GetString();
                case JsonValueKind.Number: return element.GetDouble();
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                default: return null;
            }
        }
        public T Deserialize<T>(string text)
        {
            try
            {
                if (typeof(T) == typeof(Dictionary<string,object>))
                {
                    using (var json = JsonDocument.Parse(text)) return (T)Decode(json.RootElement);
                }
                return JsonSerializer.Deserialize<T>(text, Options);
            }
            catch (JsonException e) { throw new ArgumentException("Invalid JSON", e); }
        }
        public string Serialize(object item) => JsonSerializer.Serialize(item,Options);
    }
}
#endif
