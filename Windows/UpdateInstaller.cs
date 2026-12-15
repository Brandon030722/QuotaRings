using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace QuotaRings
{
    static class UpdateInstaller
    {
        const string Name = "QuotaRings-Windows.exe";
        static string Folder(string id) => Path.Combine(Path.GetDirectoryName(Program.Target), "Updates", id);
        static string Event(string id, string stage) => @"Local\QuotaRings.Update." + id + "." + stage;
        static bool Same(string a, string b) => String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        static bool Valid(string id) => Guid.TryParseExact(id, "N", out _);

        // Launch a verified helper first. Keep the old UI running if the helper cannot start.
        public static async Task Start(byte[] exe, string signature)
        {
            if (!Same(Assembly.GetExecutingAssembly().Location, Program.Target)) throw new IOException();
            var id = Guid.NewGuid().ToString("N");
            string dir = Folder(id), path = Path.Combine(dir, Name);
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(path, exe);
            File.WriteAllText(path + ".sig", signature);
            using (var readLock = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, Event(id, "ready")))
            {
                var version = DesktopUpdate.Validate(File.ReadAllBytes(path), signature);
                if (new Version(version) <= new Version(DesktopUpdate.Current) ||
                    AssemblyName.GetAssemblyName(path).Version.ToString(3) != version) throw new InvalidDataException();
                var args = "--apply-update " + id + " " + Process.GetCurrentProcess().Id;
                using (var helper = Process.Start(new ProcessStartInfo(path, args) { UseShellExecute = false }))
                {
                    bool ok = await Task.Run(() => ready.WaitOne(15000));
                    if (!ok || helper.HasExited) throw new IOException();
                }
            }
            if (Application.Current.MainWindow is Widget widget) widget.ExitWidget();
            else Application.Current.Shutdown();
        }

        // The new executable is its own installer. Never accept an arbitrary destination.
        public static int Apply(string id, string pid)
        {
            int parent;
            if (!Valid(id) || !Int32.TryParse(pid, out parent)) return 1;
            var path = Path.Combine(Folder(id), Name);
            if (!Same(Assembly.GetExecutingAssembly().Location, path)) return 1;
            bool exited = false;
            try
            {
                byte[] exe = File.ReadAllBytes(path);
                var version = DesktopUpdate.Validate(exe, File.ReadAllText(path + ".sig"));
                if (version != DesktopUpdate.Current || FileVersionInfo.GetVersionInfo(Program.Target).ProductName != "Quota Rings" ||
                    new Version(version) <= new Version(AssemblyName.GetAssemblyName(Program.Target).Version.ToString(3))) return 1;
                using (var previous = Process.GetProcessById(parent))
                using (var ready = EventWaitHandle.OpenExisting(Event(id, "ready")))
                {
                    if (!Same(previous.MainModule.FileName, Program.Target)) return 1;
                    ready.Set();
                    if (!previous.WaitForExit(30000)) return 1;
                    exited = true;
                }
                using (var shown = new EventWaitHandle(false, EventResetMode.ManualReset, Event(id, "shown")))
                {
                    Replace(Program.Target, exe, () => {
                        using (var app = Process.Start(new ProcessStartInfo(Program.Target, "--updated " + id) { UseShellExecute = false }))
                        {
                            for (int i = 0; i < 200 && !app.HasExited; i++)
                                if (shown.WaitOne(100)) return true;
                            if (app.HasExited) throw new IOException();
                            // A slow, still-running process might be showing an OS prompt. Keep its backup.
                            return false;
                        }
                    });
                }
                return 0;
            }
            catch
            {
                if (exited)
                {
                    try { Process.Start(Program.Target); } catch { }
                    MessageBox.Show("更新未完成，已保留原程序或备份。请重新打开 Quota Rings 检查。");
                }
                return 1;
            }
        }

        internal static void Replace(string target, byte[] bytes, Func<bool> launch)
        {
            string temp = target + "." + Guid.NewGuid().ToString("N"), backup = temp + ".previous";
            try
            {
                File.WriteAllBytes(temp, bytes);
                File.Replace(temp, target, backup);
                bool confirmed;
                try { confirmed = launch(); }
                catch { File.Replace(backup, target, null); throw; }
                if (confirmed) { try { File.Delete(backup); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static void Confirm(string id)
        {
            if (!Valid(id)) return;
            try { using (var shown = EventWaitHandle.OpenExisting(Event(id, "shown"))) shown.Set(); }
            catch (WaitHandleCannotBeOpenedException) { return; }
            Task.Run(async () => {
                var folder = Folder(id);
                var path = Path.Combine(folder, Name);
                for (int i = 0; i < 10; i++)
                {
                    await Task.Delay(1000);
                    try { File.Delete(path); File.Delete(path + ".sig"); Directory.Delete(folder); return; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { return; }
                }
            });
        }
    }
}
