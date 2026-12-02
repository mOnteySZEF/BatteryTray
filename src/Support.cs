using System;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace BatteryTray
{
    internal static class Log
    {
        public static readonly string Dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BatteryTray");
        static readonly object Gate = new object();

        public static void Write(string msg)
        {
            try
            {
                lock (Gate)
                {
                    Directory.CreateDirectory(Dir);
                    string f = Path.Combine(Dir, "log.txt");
                    var fi = new FileInfo(f);
                    if (fi.Exists && fi.Length > 256 * 1024)
                    {
                        File.Copy(f, f + ".old", true);
                        File.Delete(f);
                    }
                    File.AppendAllText(f, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {msg}\r\n");
                }
            }
            catch
            {
                // logging must never crash the app
            }
        }
    }

    internal static class Settings
    {
        const string KeyPath = @"Software\BatteryTray";

        public static int GetInt(string name, int def)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(KeyPath))
                    return k?.GetValue(name) is int v ? v : def;
            }
            catch { return def; }
        }

        public static void SetInt(string name, int value)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(KeyPath))
                    k?.SetValue(name, value, RegistryValueKind.DWord);
            }
            catch { }
        }

        /// <summary>0 = widget embedded in the taskbar (default), 1 = one tray icon per device.</summary>
        public static bool UseWidget
        {
            get => GetInt("DisplayMode", 0) == 0;
            set => SetInt("DisplayMode", value ? 0 : 1);
        }

        /// <summary>Devices the user removed from the taskbar (menu "Show on taskbar").</summary>
        public static bool IsHidden(string deviceId) => GetInt("Hidden_" + deviceId, 0) == 1;

        public static void SetHidden(string deviceId, bool hidden) => SetInt("Hidden_" + deviceId, hidden ? 1 : 0);
    }

    internal static class Autostart
    {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string ValueName = "BatteryTray";

        static string Command => "\"" + Application.ExecutablePath + "\"";

        public static bool IsEnabled
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                        return k?.GetValue(ValueName) is string;
                }
                catch { return false; }
            }
        }

        public static void Set(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(ValueName, Command, RegistryValueKind.String);
                    else k.DeleteValue(ValueName, false);
                }
                Settings.SetInt("Autostart", on ? 1 : 0);
                Log.Write(on ? "Autostart on: " + Command : "Autostart off");
            }
            catch (Exception ex)
            {
                Log.Write("Autostart: " + ex.Message);
            }
        }

        /// <summary>Enabled by default; refreshes the path in case the exe was moved. Respects "off".</summary>
        public static void ApplyOnStartup()
        {
            if (Settings.GetInt("Autostart", -1) == 0) return;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunKey))
                    if (k?.GetValue(ValueName) as string == Command) return;
            }
            catch { }
            Set(true);
        }
    }

    internal static class Theme
    {
        public static bool TaskbarIsLight()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                    return k?.GetValue("SystemUsesLightTheme") is int v && v == 1;
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// Windows 11 hides new tray icons in the overflow ("^") menu. On first run we mark our own
    /// icons as visible on the taskbar (same as dragging them out). Done once per icon, so if the
    /// user hides them later, that choice is kept.
    /// </summary>
    internal static class TrayPromoter
    {
        public static void Run()
        {
            try
            {
                string exe = Application.ExecutablePath;
                string exeName = Path.GetFileName(exe);
                using (var root = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings"))
                {
                    if (root == null) return;
                    foreach (var sub in root.GetSubKeyNames())
                    {
                        using (var k = root.OpenSubKey(sub, true))
                        {
                            if (!(k?.GetValue("ExecutablePath") is string p)) continue;
                            bool match = string.Equals(p, exe, StringComparison.OrdinalIgnoreCase)
                                         || (p.StartsWith("{") && p.EndsWith("\\" + exeName, StringComparison.OrdinalIgnoreCase));
                            if (!match) continue;
                            string flag = "Promoted_" + sub;
                            if (Settings.GetInt(flag, 0) == 1) continue;
                            k.SetValue("IsPromoted", 1, RegistryValueKind.DWord);
                            Settings.SetInt(flag, 1);
                            Log.Write("Tray icon pinned to the taskbar (" + sub + ")");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Write("TrayPromoter: " + ex.Message);
            }
        }
    }
}
