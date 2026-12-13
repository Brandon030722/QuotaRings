using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Security.Cryptography;

namespace QuotaRings
{
    static class WindowsUpdates
    {
        static void Reject(Action body) {
            try { body(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid update accepted");
        }

        public static void Run()
        {
            var reminders = new UpdateReminders { Skip="1.6.8", Later="1.6.9", Until=100+UpdateReminders.Seconds };
            Storage.Save("updates", reminders);
            var policy = Storage.Load("updates", new UpdateReminders());
            if (policy.Show("1.6.8", false, 80000) || !policy.Show("1.6.8", true, 100) ||
                policy.Show("1.6.9", false, 21699) || !policy.Show("1.6.9",false,21700) ||
                !policy.Show("1.6.10",false,101)) throw new Exception("Reminder policy");
            const string doc = @"{""tag_name"":""v1.6.10"",""draft"":false,""prerelease"":false,
              ""body"":""### title\n[link](https://example.invalid)\n更新提示"",""assets"":[
              {""name"":""QuotaRings-Windows.exe"",""size"":100,""digest"":""sha256:HASH""},
              {""name"":""QuotaRings-Windows.exe.sig"",""size"":96}]}";
            string digest = DesktopUpdate.Hash(Encoding.UTF8.GetBytes("sample"));
            string json = doc.Replace("HASH", digest);
            var available = DesktopUpdate.Parse(json,"1.6.9");
            if (available.VersionName != "1.6.10" || available.Notes != "更新提示" ||
                DesktopUpdate.Parse(json,"1.6.10")!=null || DesktopUpdate.Parse(json,"1.7.0")!=null)
                throw new Exception("Version comparison");
            Reject(()=>DesktopUpdate.Parse(json.Replace("false","true"),"1.6.9"));
            Reject(()=>DesktopUpdate.Parse(json.Replace("1.6.10","1.6.010"),"1.6.9"));
            Reject(()=>DesktopUpdate.Parse(json.Replace(digest,"xyz"),"1.6.9"));
            foreach (string url in new[]{"https://release-assets.githubusercontent.com.invalid/", "http://objects.githubusercontent.com/",
                                         "https://objects.githubusercontent.com:8080/", "https://x@objects.githubusercontent.com/"})
                if (DesktopUpdate.IsDownload(new Uri(url))) throw new Exception("Unexpected redirect");
            using (var key = ECDsa.Create(ECCurve.NamedCurves.nistP256))
            {
                var q = key.ExportParameters(false).Q;
                byte[] point = q.X.Concat(q.Y).ToArray();
                string text = "1.6.10\n"+Convert.ToBase64String(key.SignData(
                    Encoding.ASCII.GetBytes("QuotaRings-Windows\n1.6.10\n"+digest+"\n"),HashAlgorithmName.SHA256))+"\n";
                if (DesktopUpdate.Authenticate(digest,text,point)!="1.6.10") throw new Exception("Signature");
                Reject(()=>DesktopUpdate.Authenticate(digest,text.Replace("1.6.10","1.6.11"),point));
                Reject(()=>DesktopUpdate.Authenticate(new string('0',64),text,point));
            }
            Console.WriteLine("PASS Windows reminder timing, metadata, origin checks, signature and tamper rejection");
        }
    }
}
