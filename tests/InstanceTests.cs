using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using NullHour;

namespace NullHour.Tests {
    class InstanceTests {
        static InstanceCoordinator Acquire(string id) {
            return InstanceCoordinator.TakeOver(id + ".instance", id + ".launch", id + ".shutdown");
        }
        static int Main(string[] args) {
            if (args.Length == 3 && args[0] == "owner") {
                using (var lease = Acquire(args[1]))
                using (var ready = EventWaitHandle.OpenExisting(args[1] + ".ready")) {
                    ready.Set();
                    if (!lease.Shutdown.WaitOne(15000)) return 2;
                    File.WriteAllText(args[2], "saved");
                }
                return 0;
            }
            string id = "Local\\NullHour.Test." + Guid.NewGuid().ToString("N");
            string directory = Path.Combine(args[0], ".nullhour-instance-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string marker = Path.Combine(directory, "saved.txt");
            Process child = null;
            try {
                using (var ready = new EventWaitHandle(false, EventResetMode.AutoReset, id + ".ready")) {
                    child = Process.Start(new ProcessStartInfo {
                        FileName = Assembly.GetExecutingAssembly().Location,
                        Arguments = "owner " + id + " \"" + marker + "\"", UseShellExecute = false, CreateNoWindow = true
                    });
                    if (!ready.WaitOne(10000)) throw new Exception("Test owner did not start.");
                    using (var replacement = Acquire(id)) {
                        if (!File.Exists(marker) || File.ReadAllText(marker) != "saved") throw new Exception("Replacement started before state was saved.");
                        if (!child.WaitForExit(5000) || child.ExitCode != 0) throw new Exception("Test owner did not exit cleanly.");
                    }
                }
                Console.WriteLine("Passed instance handoff checks.");
                return 0;
            } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally {
                if (child != null) { if (!child.HasExited) { child.Kill(); child.WaitForExit(); } child.Dispose(); }
                if (File.Exists(marker)) File.Delete(marker);
                Directory.Delete(directory);
            }
        }
    }
}
