using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace NullHour {
    public sealed class InstanceCoordinator : IDisposable {
        readonly Mutex instance;
        readonly EventWaitHandle show;
        readonly EventWaitHandle shutdown;
        bool ownsInstance;
        public EventWaitHandle Show { get { return show; } }
        public EventWaitHandle Shutdown { get { return shutdown; } }

        InstanceCoordinator(string instanceName, string showName, string shutdownName) {
            instance = new Mutex(false, instanceName);
            show = new EventWaitHandle(false, EventResetMode.AutoReset, showName);
            shutdown = new EventWaitHandle(false, EventResetMode.AutoReset, shutdownName);
        }
        static bool WaitFor(Mutex mutex, int milliseconds) {
            try { return mutex.WaitOne(milliseconds); }
            catch (AbandonedMutexException) { return true; }
        }
        public static InstanceCoordinator TakeOver() {
            return TakeOver(AppIdentity.InstanceMutex, AppIdentity.LaunchMutex, AppIdentity.ShowEvent, AppIdentity.ShutdownEvent, true);
        }
        internal static InstanceCoordinator TakeOver(string instanceName, string launchName, string showName, string shutdownName, bool allowLegacyStop) {
            var lease = new InstanceCoordinator(instanceName, showName, shutdownName);
            try {
                using (var launch = new Mutex(false, launchName)) {
                    if (!WaitFor(launch, 30000)) throw new TimeoutException("Another launch is still in progress.");
                    try {
                        lease.ownsInstance = WaitFor(lease.instance, 0);
                        if (!lease.ownsInstance) {
                            lease.shutdown.Set();
                            lease.ownsInstance = WaitFor(lease.instance, 5000);
                            if (!lease.ownsInstance && allowLegacyStop && StopVerifiedWindow())
                                lease.ownsInstance = WaitFor(lease.instance, 5000);
                            if (!lease.ownsInstance) throw new TimeoutException("The running copy could not be closed safely. Quit it from the tray and try again.");
                        }
                        lease.shutdown.Reset();
                        lease.show.Reset();
                    } finally { launch.ReleaseMutex(); }
                }
                return lease;
            } catch { lease.Dispose(); throw; }
        }
        public void Dispose() {
            if (ownsInstance) { instance.ReleaseMutex(); ownsInstance = false; }
            shutdown.Dispose(); show.Dispose(); instance.Dispose();
        }

        // Older builds cannot receive the shutdown event. Only stop a process with a matching
        // executable name and a matching WPF window title after the graceful handoff times out.
        delegate bool WindowVisitor(IntPtr window, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumWindows(WindowVisitor visitor, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref uint size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool TerminateProcess(IntPtr process, uint exitCode);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
        static bool MatchesWindowTitle(string title) {
            return title == AppIdentity.Brand || title.StartsWith(AppIdentity.Brand + " / ", StringComparison.Ordinal) ||
                title == AppIdentity.LegacyName || title.StartsWith(AppIdentity.LegacyName + " / ", StringComparison.Ordinal);
        }
        static bool MatchesImage(string path) {
            string name = Path.GetFileName(path);
            return string.Equals(name, AppIdentity.FileName, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "NullHour.previous", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, "NullHour.legacy", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, AppIdentity.LegacyName + "-AllModes.exe", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(name, AppIdentity.LegacyName + "-AllModes.previous", StringComparison.OrdinalIgnoreCase);
        }
        static bool StopVerifiedWindow() {
            var candidates = new HashSet<uint>();
            EnumWindows(delegate(IntPtr window, IntPtr data) {
                var title = new StringBuilder(512); var className = new StringBuilder(256); uint processId;
                GetWindowText(window, title, title.Capacity); GetClassName(window, className, className.Capacity);
                GetWindowThreadProcessId(window, out processId);
                if (processId != 0 && processId != GetCurrentProcessId() && className.ToString().StartsWith("HwndWrapper", StringComparison.Ordinal) && MatchesWindowTitle(title.ToString()))
                    candidates.Add(processId);
                return true;
            }, IntPtr.Zero);
            if (candidates.Count != 1) return false;
            foreach (uint processId in candidates) {
                const uint queryAndTerminate = 0x1000 | 0x0001;
                IntPtr process = OpenProcess(queryAndTerminate, false, processId);
                if (process == IntPtr.Zero) return false;
                try {
                    var path = new StringBuilder(32768); uint size = (uint)path.Capacity;
                    return QueryFullProcessImageName(process, 0, path, ref size) && MatchesImage(path.ToString()) && TerminateProcess(process, 0);
                } finally { CloseHandle(process); }
            }
            return false;
        }
    }
}
