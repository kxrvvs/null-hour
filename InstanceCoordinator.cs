using System;
using System.Threading;

namespace NullHour {
    public sealed class InstanceCoordinator : IDisposable {
        readonly Mutex instance;
        readonly EventWaitHandle shutdown;
        bool ownsInstance;
        public EventWaitHandle Shutdown { get { return shutdown; } }

        InstanceCoordinator(string instanceName, string shutdownName) {
            instance = new Mutex(false, instanceName);
            shutdown = new EventWaitHandle(false, EventResetMode.AutoReset, shutdownName);
        }
        static bool WaitFor(Mutex mutex, int milliseconds) {
            try { return mutex.WaitOne(milliseconds); }
            catch (AbandonedMutexException) { return true; }
        }
        public static InstanceCoordinator TakeOver() {
            return TakeOver(AppIdentity.InstanceMutex, AppIdentity.LaunchMutex, AppIdentity.ShutdownEvent);
        }
        internal static InstanceCoordinator TakeOver(string instanceName, string launchName, string shutdownName) {
            var lease = new InstanceCoordinator(instanceName, shutdownName);
            try {
                using (var launch = new Mutex(false, launchName)) {
                    if (!WaitFor(launch, 30000)) throw new TimeoutException("Another launch is still in progress.");
                    try {
                        lease.ownsInstance = WaitFor(lease.instance, 0);
                        if (!lease.ownsInstance) {
                            lease.shutdown.Set();
                            lease.ownsInstance = WaitFor(lease.instance, 5000);
                            if (!lease.ownsInstance) throw new TimeoutException("The running copy could not be closed safely. Quit it from the tray and try again.");
                        }
                        lease.shutdown.Reset();
                    } finally { launch.ReleaseMutex(); }
                }
                return lease;
            } catch { lease.Dispose(); throw; }
        }
        public void Dispose() {
            if (ownsInstance) { instance.ReleaseMutex(); ownsInstance = false; }
            shutdown.Dispose(); instance.Dispose();
        }
    }
}
