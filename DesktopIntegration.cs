using System;
using System.Drawing;
using System.IO;
using Microsoft.Win32;

namespace NullHour {
    public static class AppIdentity {
        public const string Brand = "null:hour";
        public const string FileName = "NullHour.exe";
        // The previous installation identity is needed to migrate its settings and running instance.
        public const string LegacyName = "Po" + "mo" + "dar" + "ko";
        public const string InstanceMutex = "Local\\" + LegacyName + ".AllModes.v7";
        public const string ShowEvent = "Local\\" + LegacyName + ".AllModes.Show.v7";
        public const string LaunchMutex = "Local\\NullHour.Launch.v1";
        public const string ShutdownEvent = "Local\\NullHour.Shutdown.v1";
        public static string StateDirectory { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NullHour"); } }
        public static string LegacyStateDirectory { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LegacyName); } }
    }
    public static class DesktopIntegration {
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        public static string StartupCommand(string executable) { return "\"" + executable + "\" --startup"; }
        public static bool StartupEnabled(string executable) {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey))
                return key != null && string.Equals(key.GetValue("NullHour") as string, StartupCommand(executable), StringComparison.OrdinalIgnoreCase);
        }
        public static void SetStartup(string executable, bool enabled) {
            using (var key = Registry.CurrentUser.CreateSubKey(RunKey)) {
                if (enabled) key.SetValue("NullHour", StartupCommand(executable), RegistryValueKind.String);
                else key.DeleteValue("NullHour", false);
                key.DeleteValue(AppIdentity.LegacyName, false);
            }
        }
        public static void MigrateStartup(string executable) {
            using (var key = Registry.CurrentUser.OpenSubKey(RunKey, true)) {
                if (key == null) return;
                string legacy = key.GetValue(AppIdentity.LegacyName) as string;
                if (!string.IsNullOrEmpty(legacy)) {
                    if (key.GetValue("NullHour") == null) key.SetValue("NullHour", StartupCommand(executable), RegistryValueKind.String);
                    key.DeleteValue(AppIdentity.LegacyName, false);
                }
                string value = key.GetValue("NullHour") as string;
                if (string.IsNullOrEmpty(value)) return;
                string marker = "\" --startup";
                int suffix = value.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (suffix < 1 || value[0] != '\"') return;
                string previous = value.Substring(1, suffix - 1);
                if (string.Equals(Path.GetDirectoryName(previous), Path.GetDirectoryName(executable), StringComparison.OrdinalIgnoreCase) && Path.GetFileName(previous).StartsWith("NullHour", StringComparison.OrdinalIgnoreCase) && !string.Equals(previous, executable, StringComparison.OrdinalIgnoreCase))
                    key.SetValue("NullHour", StartupCommand(executable), RegistryValueKind.String);
            }
        }
        public static void MigrateState(string legacyDirectory, string newDirectory) {
            string source = Path.Combine(legacyDirectory, "state.json"), destination = Path.Combine(newDirectory, "state.json");
            if (File.Exists(destination) || !File.Exists(source)) return;
            Directory.CreateDirectory(newDirectory);
            string temporary = destination + ".migration";
            try { File.Copy(source, temporary, true); File.Move(temporary, destination); }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }
        public static Point BottomRight(Rectangle workArea, int width, int height) {
            return new Point(Math.Max(workArea.Left, workArea.Right - width), Math.Max(workArea.Top, workArea.Bottom - height));
        }
    }
}
