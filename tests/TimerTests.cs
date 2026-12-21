using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using NullHour;

class TimerTests {
    static int checks;
    static void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
    static TimerEngine RoundTrip(TimerEngine timer) {
        using (var stream = new MemoryStream()) {
            var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
            serializer.WriteObject(stream, timer); stream.Position = 0;
            var restored = (TimerEngine)serializer.ReadObject(stream); restored.Normalize(); return restored;
        }
    }
    static void TestMultipleAlarms(DateTime now) {
        var timer = new TimerEngine();
        timer.SetDuration(5); timer.Toggle(now); timer.ToggleStopwatch(now);
        long first = timer.AddAlarm(now.AddMinutes(30), "delay", now);
        long second = timer.AddAlarm(now.AddMinutes(10), "clock", now);
        long third = timer.AddAlarm(now.AddMinutes(20), "delay", now);
        Check(first > 0 && second > first && third > second && timer.GetAlarms().Count == 3, "Each alarm has a stable, distinct ID");
        Check(timer.GetAlarm(second).Remaining(now.AddMinutes(2)) == 480, "Each alarm counts down independently");
        Check(timer.UpdateAlarm(third, now.AddMinutes(25), "delay", now) && timer.GetAlarm(first).Deadline == now.AddMinutes(30) &&
            timer.GetAlarm(second).Deadline == now.AddMinutes(10), "Editing one alarm preserves the others");
        Check(!timer.UpdateAlarm(second, now, "delay", now) && timer.AddAlarm(now, "delay", now) == 0 &&
            timer.GetAlarms().Count == 3, "Invalid deadlines leave all alarms intact");
        var restored = RoundTrip(timer);
        Check(restored.GetAlarms().Count == 3 && restored.GetAlarm(third).Deadline == now.AddMinutes(25) &&
            restored.GetAlarm(second).Kind == "clock", "All alarm deadlines and IDs survive saving");
        var due = restored.TakeDueAlarms(now.AddMinutes(10));
        Check(due.Count == 1 && due[0].Id == second && restored.GetAlarms().Count == 2 &&
            restored.TakeDueAlarms(now.AddMinutes(10)).Count == 0, "Only due alarms fire, once each");
        Check(restored.RemoveAlarm(first) && restored.PrimaryAlarmId == third && restored.GetAlarm(third).Deadline == now.AddMinutes(25),
            "Removing the primary alarm preserves the remaining alarm ID and deadline");
        Check(restored.Running && restored.StopwatchRunning && restored.TakeDueAlarms(now.AddMinutes(30)).Single().Id == third &&
            restored.GetAlarms().Count == 0, "Alarm completion leaves other clocks running");
        using (var stream = new MemoryStream()) {
            var old = new TimerEngine { DataVersion = 4 };
            old.SetAlarm(now.AddMinutes(7), "clock", now);
            var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
            serializer.WriteObject(stream, old);
            string json = System.Text.Encoding.UTF8.GetString(stream.ToArray());
            using (var legacy = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json.Replace("\"PrimaryAlarmId\":1", "\"PrimaryAlarmId\":0")))) {
                var migrated = (TimerEngine)serializer.ReadObject(legacy); migrated.Normalize();
                Check(migrated.DataVersion == 5 && migrated.PrimaryAlarmId > 0 && migrated.GetAlarms().Single().Deadline == now.AddMinutes(7),
                    "A version-four alarm receives an ID during migration");
            }
        }
    }
    static void TestLapDeletion(DateTime now) {
        foreach (bool paused in new[] { false, true }) {
            for (int removed = 0; removed < 3; removed++) {
                var timer = new TimerEngine();
                timer.SetDuration(5); timer.Toggle(now); timer.SetAlarm(now.AddMinutes(10), "delay", now);
                timer.ToggleStopwatch(now);
                foreach (int seconds in new[] { 10, 24, 40 }) timer.AddLap(now.AddSeconds(seconds));
                timer.RenameLap(timer.Laps[1], "Middle lap");
                if (paused) timer.ToggleStopwatch(now.AddSeconds(45));
                var originalStart = timer.StopwatchElapsedStartedUtc;
                double originalElapsed = timer.StopwatchElapsedBefore;
                var originalLaps = timer.Laps.ToArray();
                Check(timer.DeleteLap(originalLaps[removed]) && timer.Laps.Count == 2, "Delete removes the chosen lap");
                Check(!timer.DeleteLap(originalLaps[removed]) && !timer.DeleteLap(null) && !timer.DeleteLap(new Lap()),
                    "Invalid and repeated lap deletion leaves the session alone");
                Check(timer.StopwatchRunning == !paused && timer.StopwatchElapsedStartedUtc == originalStart &&
                    timer.StopwatchElapsedBefore == originalElapsed && timer.LastLapSeconds == 40,
                    "Deleting any lap preserves stopwatch state and the latest lap boundary");
                Check(timer.Running && timer.Deadline == now.AddMinutes(5) && timer.AlarmArmed && timer.AlarmDeadline == now.AddMinutes(10),
                    "Lap deletion preserves the independent Timer and Alarm");
                for (int i = 0; i < 3; i++) {
                    if (i == removed) continue;
                    var lap = originalLaps[i];
                    Check(timer.Laps.Contains(lap) && lap.Number == i + 1 &&
                        lap.TotalSeconds == new[] { 10, 24, 40 }[i] && lap.SplitSeconds == new[] { 10, 14, 16 }[i] &&
                        lap.Name == (i == 1 ? "Middle lap" : "Lap " + (i + 1).ToString("00")),
                        "Earlier and later laps keep their original numbers, names, totals, and splits");
                }
                var restored = RoundTrip(timer);
                for (int i = 0; i < timer.Laps.Count; i++) Check(restored.Laps[i].Number == timer.Laps[i].Number &&
                    restored.Laps[i].Name == timer.Laps[i].Name && restored.Laps[i].TotalSeconds == timer.Laps[i].TotalSeconds &&
                    restored.Laps[i].SplitSeconds == timer.Laps[i].SplitSeconds, "Deletion and retained lap values survive saving and reopening");
                if (paused) restored.ToggleStopwatch(now.AddSeconds(60));
                restored.AddLap(now.AddSeconds(paused ? 65 : 50));
                var next = restored.Laps[restored.Laps.Count - 1];
                Check(next.Number == 4 && next.Name == "Lap 04" && next.TotalSeconds == 50 && next.SplitSeconds == 10,
                    "The next lap uses the last recorded boundary after deletion and reopening");
            }
        }
        var empty = new TimerEngine(); empty.ToggleStopwatch(now);
        foreach (int seconds in new[] { 10, 24, 40 }) empty.AddLap(now.AddSeconds(seconds));
        foreach (var lap in empty.Laps.ToArray()) empty.DeleteLap(lap);
        empty = RoundTrip(empty); empty.AddLap(now.AddSeconds(55));
        Check(empty.StopwatchRunning && empty.Laps.Count == 1 && empty.Laps[0].Number == 4 &&
            empty.Laps[0].SplitSeconds == 15 && empty.Laps[0].TotalSeconds == 55,
            "Deleting every lap preserves future split timing and numbering across reopening");
        empty.ResetStopwatch(); empty.ToggleStopwatch(now); empty.AddLap(now.AddSeconds(5));
        Check(empty.Laps[0].Number == 1 && empty.Laps[0].Name == "Lap 01" && empty.Laps[0].SplitSeconds == 5,
            "Reset starts a fresh lap sequence");
    }
    static int Main() {
        try {
            var now = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);
            TestLapDeletion(now);
            TestMultipleAlarms(now);
            var timer = new TimerEngine();
            Check(timer.Settings.Theme == ThemeCatalog.DefaultId && ThemeCatalog.All.Length == 8, "Phosphor Green is the default among eight themes");
            foreach (var theme in ThemeCatalog.All) {
                Check(theme.Colors.Length == ThemeCatalog.ResourceKeys.Length, "Theme has every interface color: " + theme.Name);
                timer.Settings.Theme = theme.Id;
                Check(RoundTrip(timer).Settings.Theme == theme.Id, "Theme survives saving: " + theme.Name);
            }
            timer.Settings.Theme = "unknown"; timer.Settings.Validate();
            Check(timer.Settings.Theme == ThemeCatalog.DefaultId, "Unknown themes fall back to Phosphor Green");
            using (var oldSettings = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"Brightness\":0.7}"))) {
                var restored = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(oldSettings);
                restored.Validate(); Check(restored.Theme == ThemeCatalog.DefaultId, "Older settings default to Phosphor Green");
                Check(restored.Brightness == 0.7, "Saved phosphor intensity is restored");
            }
            using (var missingIntensity = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{}"))) {
                var restored = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(missingIntensity);
                restored.Validate(); Check(restored.Brightness == 1, "Missing intensity defaults to full brightness");
            }
            foreach (double value in new[] { double.NaN, double.PositiveInfinity, -1.0, 0.6, 2.0 }) {
                var settings = new Settings { Brightness = value }; settings.Validate();
                double expected = double.IsNaN(value) || double.IsInfinity(value) ? 1 : Math.Max(0.35, Math.Min(1, value));
                Check(settings.Brightness == expected, "Phosphor intensity is safely bounded");
            }
            Check(timer.Mode == "timer" && timer.Settings.DurationMinutes == 0 && timer.Remaining == 0 &&
                TimerEngine.FormatTimerClock(0) == "00:00", "New app opens with a zero-length Timer block");
            timer.Toggle(now);
            Check(!timer.Running && !timer.Tick(now.AddSeconds(1)), "A zero-length block cannot start or complete");
            using (var stream = new MemoryStream()) {
                var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
                serializer.WriteObject(stream, timer); stream.Position = 0;
                var restored = (TimerEngine)serializer.ReadObject(stream); restored.Normalize();
                Check(restored.Duration == 0 && restored.Remaining == 0 && !restored.Running, "Zero survives a saved-state round trip");
            }
            timer.SelectPreset(1);
            timer.Toggle(now);
            timer.Tick(now.AddSeconds(10));
            Check(timer.Remaining == 1490, "Countdown uses elapsed time");
            timer.Toggle(now.AddSeconds(30));
            Check(!timer.Running && timer.Remaining == 1470, "Pause captures precise remaining time");
            timer.Tick(now.AddHours(1));
            Check(timer.Remaining == 1470, "Paused clock stays paused");
            timer.Toggle(now.AddHours(1));
            Check(timer.Deadline == now.AddHours(1).AddSeconds(1470), "Resume establishes a new deadline");
            var deadline = timer.Deadline;
            Check(timer.Tick(deadline.AddHours(2)), "Overdue countdown completes on return");
            Check(!timer.Running && timer.Remaining == 0 && timer.Duration == 1500, "Time block stops cleanly at zero");
            Check(!timer.Tick(deadline.AddHours(3)), "Completion triggers once");
            timer.Toggle(now);
            Check(timer.Running && timer.Remaining == timer.Duration, "Starting after completion begins a fresh Timer block");
            timer.SetDuration(10);
            Check(!timer.Running && timer.Duration == 600 && timer.Remaining == 600, "Changing duration resets the timer");
            timer.SetDuration(50);
            Check(timer.Settings.DurationMinutes == 50 && timer.Remaining == 3000, "Quick duration resets countdown and updates preference");
            timer.SetDuration(0);
            Check(timer.Settings.DurationMinutes == 0 && timer.Remaining == 0, "Duration may be zero");
            timer.SetDuration(500);
            Check(timer.Settings.DurationMinutes == 500, "Durations above three hours are accepted");
            timer.SetDuration(int.MaxValue);
            Check(timer.Settings.DurationMinutes == 3661 && timer.Duration == 219660, "Duration upper bound is 60:60:60");
            timer.Settings.DurationMinutes = -1;
            timer.Settings.Validate();
            Check(timer.Settings.DurationMinutes == 0, "Corrupt durations have safe defaults");
            timer.Settings.DurationMinutes = 1; timer.Duration = 1500; timer.Remaining = 1500; timer.Running = false; timer.Normalize();
            Check(timer.Settings.DurationMinutes == 25, "Reset timer repairs a mismatched saved duration preference");
            timer.Settings.Validate();
            Check(timer.Settings.SelectedPreset == 1, "A 25-minute default selects the matching quick block");
            Check(timer.Preset(0) == 15 && timer.Preset(1) == 25 && timer.Preset(2) == 45 && timer.Preset(3) == 60, "Four time blocks have defaults");
            timer.SelectPreset(2);
            Check(timer.Settings.DurationMinutes == 45 && timer.Settings.SelectedPreset == 2, "Selecting a block updates the timer");
            timer.EditPreset(2, 35);
            Check(timer.Settings.Preset3 == 35 && timer.Settings.DurationMinutes == 35 && timer.Remaining == 2100, "Editing the selected block resets it to the new duration");
            timer.EditPreset(0, 20);
            Check(timer.Settings.Preset1 == 20 && timer.Settings.DurationMinutes == 35, "Editing a different block preserves the current countdown");

            int parsed;
            Check(TimerEngine.FormatTimerClock(10800) == "03:00:00" && TimerEngine.FormatTimerClock(69) == "01:09" &&
                TimerEngine.FormatTimerClock(1) == "00:01", "Clock formatting omits zero hours");
            Check(TimerEngine.TryParseTimeFields("01", "02", "03", out parsed) && parsed == 3723, "Separate fields combine without losing seconds");
            Check(TimerEngine.TryParseTimeFields("60", "60", "60", out parsed) && parsed == 219660 &&
                TimerEngine.FormatTimerClock(parsed) == "60:60:60", "Maximum duration round-trips through the clock fields");
            Check(TimerEngine.TryParseTimeFields("00", "60", "60", out parsed) && parsed == 3660, "Sixty minutes and seconds carry into larger units");
            Check(!TimerEngine.TryParseTimeFields("-1", "00", "00", out parsed) &&
                !TimerEngine.TryParseTimeFields("61", "00", "00", out parsed) &&
                !TimerEngine.TryParseTimeFields("00", "61", "00", out parsed) &&
                !TimerEngine.TryParseTimeFields("00", "00", "61", out parsed) &&
                !TimerEngine.TryParseTimeFields("", "00", "00", out parsed), "Invalid separated fields are rejected");
            Check(!TimerEngine.TryParseTimeFields("24", "00", "00", out parsed, true) &&
                !TimerEngine.TryParseTimeFields("00", "60", "00", out parsed, true) &&
                !TimerEngine.TryParseTimeFields("00", "00", "60", out parsed, true), "Time-of-day fields retain their clock limits");
            var clockTimer = new TimerEngine();
            Check(clockTimer.SetTimerClock(90) && clockTimer.Duration == 90 && clockTimer.Remaining == 90 &&
                clockTimer.Settings.SelectedPreset == -1, "Custom clock sets a precise block");
            clockTimer.Toggle(now); clockTimer.Tick(now.AddSeconds(12));
            var customDeadline = clockTimer.Deadline;
            Check(!clockTimer.SetTimerClock(120) && clockTimer.Running && clockTimer.Deadline == customDeadline, "A running clock cannot be edited");
            clockTimer.Toggle(now.AddSeconds(20));
            Check(clockTimer.SetTimerClock(75) && !clockTimer.Running && clockTimer.Remaining == 75 &&
                clockTimer.ElapsedBefore == 0, "Editing a paused clock starts a new ready block");
            clockTimer.Toggle(now); clockTimer.Tick(now.AddSeconds(10)); clockTimer.ResetTimer();
            Check(!clockTimer.Running && clockTimer.Duration == 75 && clockTimer.Remaining == 75, "Reset preserves the custom seconds");
            using (var stream = new MemoryStream()) {
                var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
                serializer.WriteObject(stream, clockTimer); stream.Position = 0;
                var restored = (TimerEngine)serializer.ReadObject(stream); restored.Normalize();
                Check(restored.Duration == 75 && restored.Remaining == 75 && restored.Settings.SelectedPreset == -1, "Custom seconds survive saved-state normalization");
            }
            Check(clockTimer.SetTimerClock(1500) && clockTimer.Settings.SelectedPreset == 1, "A matching whole-minute clock selects its preset");
            Check(clockTimer.SetTimerClock(TimerEngine.MaxTimerSeconds) && !clockTimer.SetTimerClock(TimerEngine.MaxTimerSeconds + 1), "Timer accepts the new maximum and rejects larger durations");
            using (var stream = new MemoryStream()) {
                var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
                serializer.WriteObject(stream, clockTimer); stream.Position = 0;
                var restored = (TimerEngine)serializer.ReadObject(stream); restored.Normalize();
                Check(restored.Duration == 219660 && restored.Remaining == 219660 && restored.Settings.DurationMinutes == 3661, "Maximum timer duration survives saved-state normalization");
            }

            var presetTimer = new TimerEngine();
            presetTimer.SelectPreset(1);
            presetTimer.Toggle(now);
            presetTimer.Tick(now.AddSeconds(12));
            var runningDeadline = presetTimer.Deadline;
            presetTimer.EditPreset(1, 25);
            Check(presetTimer.Running && presetTimer.Deadline == runningDeadline && presetTimer.Settings.SelectedPreset == 1, "An unchanged preset leaves the running timer alone");
            presetTimer.EditPreset(1, 30);
            Check(presetTimer.Settings.Preset2 == 30 && presetTimer.Running && presetTimer.Deadline == runningDeadline && presetTimer.Duration == 1500 && presetTimer.Settings.SelectedPreset == -1, "Editing a running preset preserves its countdown");
            presetTimer.SelectPreset(2);
            presetTimer.Toggle(now);
            presetTimer.Toggle(now.AddSeconds(8));
            presetTimer.EditPreset(2, 50);
            Check(!presetTimer.Running && presetTimer.Remaining == 2692 && presetTimer.Duration == 2700 && presetTimer.Settings.SelectedPreset == -1, "Editing a paused preset preserves its progress");

            timer.Toggle(now);
            timer.ToggleStopwatch(now);
            timer.AddLap(now.AddSeconds(10));
            timer.AddLap(now.AddSeconds(24));
            Check(timer.Laps.Count == 2 && timer.Laps[0].SplitSeconds == 10 && timer.Laps[1].SplitSeconds == 14, "Stopwatch lap records contain time between laps");
            Check(timer.Laps[1].TotalSeconds == 24 && timer.StopwatchElapsed(now.AddSeconds(24)) == 24, "Stopwatch lap records contain total elapsed time");
            var firstLap = timer.Laps[0];
            Check(timer.RenameLap(firstLap, "  First pass  ") && firstLap.Name == "First pass", "Lap names are trimmed and saved");
            Check(!timer.RenameLap(firstLap, "  ") && firstLap.Name == "First pass", "Blank names leave the lap unchanged");
            Check(!timer.RenameLap(firstLap, new string('x', Lap.MaxNameLength + 1)) && firstLap.Name == "First pass", "Overlong names are rejected");
            Check(!timer.RenameLap(new Lap(), "Other"), "A lap outside the current session cannot be renamed");
            Check(firstLap.TotalSeconds == 10 && firstLap.SplitSeconds == 10, "Renaming preserves lap timing");
            timer.ToggleStopwatch(now.AddSeconds(30));
            Check(!timer.StopwatchRunning && timer.StopwatchElapsed(now.AddMinutes(2)) == 30, "Stopwatch pause preserves elapsed time");
            timer.ToggleStopwatch(now.AddMinutes(2));
            Check(timer.StopwatchElapsed(now.AddMinutes(2).AddSeconds(5)) == 35, "Stopwatch resumes from its saved elapsed time");
            timer.ResetStopwatch();
            Check(!timer.StopwatchRunning && timer.StopwatchElapsed(now) == 0 && timer.Laps.Count == 0, "Stopwatch reset clears its elapsed time and laps");

            timer.SetAlarm(now.AddMinutes(30), "delay", now);
            Check(timer.AlarmArmed && timer.AlarmKind == "delay" && timer.AlarmDuration == 1800, "Relative alarm arms for its requested duration");
            Check(Math.Abs(timer.AlarmRemaining(now.AddMinutes(5)) - 1500) < 0.01, "Relative alarm counts down to its deadline");
            Check(!timer.TickAlarm(now.AddMinutes(29)), "Alarm does not fire early");
            Check(timer.TickAlarm(now.AddMinutes(30)) && !timer.AlarmArmed, "Alarm fires once at its deadline");
            timer.SetAlarm(now.AddHours(2), "clock", now);
            Check(timer.AlarmKind == "clock" && timer.AlarmDeadline == now.AddHours(2), "Specific-time alarm stores the chosen deadline");
            timer.CancelAlarm();
            Check(!timer.AlarmArmed, "Alarm can be cancelled");

            Check(TimerEngine.FormatAlarmTime(0) == "00:00:00", "Midnight shows hours, minutes, and seconds");
            Check(TimerEngine.FormatAlarmTime(77400) == "21:30:00" &&
                TimerEngine.FormatAlarmTime(9 * 3600) == "09:00:00", "Clock times use HH:mm:ss");
            Check(TimerEngine.FormatAlarmTime(34215) == "09:30:15", "Clock formatting preserves seconds");
            Check(TimerEngine.FormatAlarmDelay(5400) == "01:30:00", "Whole-minute delays retain seconds");
            Check(TimerEngine.FormatAlarmDelay(30) == "00:00:30", "Second-precision alarm delays remain available");
            Check(TimerEngine.FormatAlarmDelay(TimerEngine.MaxAlarmDelaySeconds) == "60:60:60", "Maximum alarm delay displays");
            Check(TimerEngine.FormatAlarmDelay(0) == "00:00:00", "Zero delay drafts display as hours, minutes, and seconds");
            timer.SetAlarm(now.AddSeconds(TimerEngine.MaxAlarmDelaySeconds + 1), "delay", now);
            Check(!timer.AlarmArmed, "A relative alarm cannot be armed beyond the maximum");
            timer.SetAlarm(now.AddSeconds(TimerEngine.MaxAlarmDelaySeconds), "delay", now);
            Check(timer.AlarmArmed && timer.AlarmDuration == 219660, "A maximum relative alarm can be armed");
            timer.CancelAlarm();
            var oldAlarm = new Settings { AlarmDelaySeconds = 365 * 86400 };
            oldAlarm.Validate();
            Check(oldAlarm.AlarmDelaySeconds == TimerEngine.MaxAlarmDelaySeconds, "A saved alarm delay above the new bound is clamped");
            var freshAlarm = new Settings();
            Check(freshAlarm.AlarmClockSeconds == 0 && freshAlarm.AlarmDelaySeconds == 0 &&
                TimerEngine.FormatAlarmTime(freshAlarm.AlarmClockSeconds) == "00:00:00" &&
                TimerEngine.FormatAlarmDelay(freshAlarm.AlarmDelaySeconds) == "00:00:00", "Both fresh alarm drafts display zero");
            freshAlarm.AlarmClockSeconds = 86400; freshAlarm.Validate();
            Check(freshAlarm.AlarmClockSeconds == 0, "Invalid clock-time drafts fall back to zero");
            using (var saved = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"AlarmClockSeconds\":32400,\"AlarmDelaySeconds\":219660}"))) {
                var restored = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(saved);
                restored.Validate();
                Check(restored.AlarmClockSeconds == 32400 && restored.AlarmDelaySeconds == TimerEngine.MaxAlarmDelaySeconds,
                    "Saved alarm drafts retain their values, including the maximum delay");
            }
            var alarmSettings = new Settings { AlarmClockSeconds = 0, AlarmDelaySeconds = 45, AlarmEntryMode = "delay", DragSensitivity = 8, StartupMode = "alarm" };
            Check(!alarmSettings.WindowSizeUnlocked && alarmSettings.WindowWidth == 380 && alarmSettings.WindowHeight == 510,
                "Window sizing is locked at the minimum width by default");
            alarmSettings.WindowSizeUnlocked = true; alarmSettings.WindowWidth = 640; alarmSettings.WindowHeight = 620;
            using (var stream = new MemoryStream()) {
                var serializer = new DataContractJsonSerializer(typeof(Settings));
                serializer.WriteObject(stream, alarmSettings); stream.Position = 0;
                var restored = (Settings)serializer.ReadObject(stream); restored.Validate();
                Check(restored.AlarmClockSeconds == 0 && restored.AlarmDelaySeconds == 45 && restored.AlarmEntryMode == "delay" && restored.DragSensitivity == 8, "Alarm drafts, mode, and drag sensitivity persist");
                Check(restored.WindowSizeUnlocked && restored.WindowWidth == 640 && restored.WindowHeight == 620, "Unlocked window size persists");
                Check(restored.StartupMode == "alarm", "Default startup page persists");
            }
            var invalidSize = new Settings { WindowWidth = double.NaN, WindowHeight = 100 };
            invalidSize.Validate();
            Check(invalidSize.WindowWidth == 380 && invalidSize.WindowHeight == 510, "Invalid saved window sizes use defaults");
            using (var legacy = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"Focus\":40,\"ShortBreak\":5,\"LongBreak\":15}"))) {
                var previous = (Settings)new DataContractJsonSerializer(typeof(Settings)).ReadObject(legacy);
                previous.Validate();
                Check(!previous.WindowSizeUnlocked && previous.WindowWidth == 380 && previous.WindowHeight == 510, "Older settings receive locked window defaults");
                Check(previous.DurationMinutes == 40, "Previous focus preference becomes a timer duration");
                Check(previous.AlarmClockSeconds == 0 && previous.AlarmDelaySeconds == 0 && previous.AlarmEntryMode == "clock", "Legacy settings receive alarm defaults");
                Check(previous.DragSensitivity == 5, "Legacy settings receive the standard drag sensitivity");
                Check(previous.StartupMode == "timer", "Existing installations default to the Timer page");
            }
            var sensitivity = new Settings { DragSensitivity = double.NaN }; sensitivity.Validate();
            Check(sensitivity.DragSensitivity == 5, "Invalid drag sensitivity falls back to the default");
            sensitivity.DragSensitivity = 100; sensitivity.Validate(); Check(sensitivity.DragSensitivity == 10, "Drag sensitivity is bounded");
            timer.SelectPreset(1); timer.Toggle(now); timer.AddLap(now.AddSeconds(50));
            timer.SetAlarm(now.AddMinutes(9), "delay", now);
            using (var stream = new MemoryStream()) {
                var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
                serializer.WriteObject(stream, timer); stream.Position = 0;
                var restored = (TimerEngine)serializer.ReadObject(stream); restored.Normalize();
                Check(restored.Deadline == timer.Deadline && restored.Running, "Running Timer block round-trips");
                Check(restored.AlarmArmed && restored.AlarmDeadline == timer.AlarmDeadline, "Armed alarm round-trips");
                Check(restored.Tick(restored.Deadline), "Restored countdown completes once");
            }
            timer.Mode = "stopwatch"; timer.ToggleStopwatch(now); timer.AddLap(now.AddSeconds(50)); timer.Laps[0].Name = "Warmup";
            using (var stream = new MemoryStream()) {
                var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
                serializer.WriteObject(stream, timer);
                Check(!System.Text.Encoding.UTF8.GetString(stream.ToArray()).Contains("\"Mode\""), "The last viewed page is omitted from saved state");
                stream.Position = 0;
                var restored = (TimerEngine)serializer.ReadObject(stream); restored.Normalize();
                Check(restored.StopwatchRunning && restored.StopwatchElapsed(now.AddSeconds(50)) == 50, "Stopwatch state round-trips independently");
                Check(restored.Laps.Count == 1 && restored.Laps[0].Name == "Warmup", "Named stopwatch laps round-trip");
            }
            using (var legacy = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"Mode\":\"timer\",\"Remaining\":1200,\"Duration\":1500,\"ElapsedBefore\":80,\"Laps\":[{\"Name\":\"Lap 01\",\"TotalSeconds\":60,\"SplitSeconds\":60}]}"))) {
                var oldTimer = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(legacy);
                oldTimer.Normalize();
                Check(oldTimer.DataVersion == 5 && oldTimer.Duration == 1500 && oldTimer.Remaining == 1200 &&
                    oldTimer.StopwatchElapsedBefore == 80 && oldTimer.LastLapSeconds == 60 && oldTimer.Laps.Count == 1,
                    "Legacy mode migration preserves countdown and stopwatch timing and laps");
                Check(oldTimer.Laps[0].Number == 1 && oldTimer.LapSequence == 1, "Existing saved laps receive stable lap numbers");
            }
            using (var legacy = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"DataVersion\":2,\"Mode\":\"timer\",\"Duration\":1500,\"Remaining\":1200,\"StopwatchElapsedBefore\":90}"))) {
                var serializer = new DataContractJsonSerializer(typeof(TimerEngine));
                var previous = (TimerEngine)serializer.ReadObject(legacy);
                previous.Normalize();
                Check(previous.DataVersion == 5 && previous.Duration == 1500 && previous.Remaining == 1200 &&
                    previous.StopwatchElapsedBefore == 90 && previous.PreferredMode(now) == "stopwatch",
                    "Version-two state keeps its sessions and selects a page from current activity");
                using (var updated = new MemoryStream()) {
                    serializer.WriteObject(updated, previous);
                    Check(!System.Text.Encoding.UTF8.GetString(updated.ToArray()).Contains("\"Mode\""),
                        "Migrating older state removes the retired page field from subsequent saves");
                }
            }
            var oneSecondDefault = new TimerEngine { DataVersion = 3 };
            oneSecondDefault.Settings.AlarmDelaySeconds = 1;
            oneSecondDefault.SetAlarm(now.AddMinutes(5), "delay", now);
            oneSecondDefault.Normalize();
            Check(oneSecondDefault.Settings.AlarmDelaySeconds == 0 && oneSecondDefault.AlarmArmed &&
                oneSecondDefault.AlarmDeadline == now.AddMinutes(5), "Old one-second defaults migrate to zero without changing an armed alarm");
            oneSecondDefault.Settings.AlarmDelaySeconds = 1; oneSecondDefault.Normalize();
            Check(oneSecondDefault.Settings.AlarmDelaySeconds == 1, "A deliberate one-second duration in the new version is retained");
            var work = new System.Drawing.Rectangle(0, 0, 1920, 1040);
            Check(DesktopIntegration.BottomRight(work, 460, 560) == new System.Drawing.Point(1460, 480), "Window sits flush above a bottom taskbar");
            Check(DesktopIntegration.BottomRight(new System.Drawing.Rectangle(-1920, 100, 1920, 1040), 420, 510) == new System.Drawing.Point(-420, 630), "Docking preserves negative coordinates on a secondary monitor");
            Check(DesktopIntegration.BottomRight(new System.Drawing.Rectangle(1920, -1200, 2560, 1360), 630, 765) == new System.Drawing.Point(3850, -605), "Docking uses native window size and work area on a scaled monitor");
            var adjustable = new TimerEngine();
            adjustable.SetTimerClock(1);
            adjustable.SetTimerClock(0);
            adjustable.Normalize(); Check(adjustable.Duration == 0 && adjustable.Remaining == 0 && !adjustable.Running, "Zero survives normalization");
            Check(adjustable.AdjustAlarmClock(0, 1, -1, true) && adjustable.Settings.AlarmClockSeconds == 86340, "Alarm minute dragging wraps across midnight");
            Check(adjustable.AdjustAlarmClock(23 * 3600, 0, 1, true) && adjustable.Settings.AlarmClockSeconds == 0, "Alarm hour dragging wraps across midnight");
            Check(adjustable.AdjustAlarmClock(1800, 0, 1, false) && adjustable.Settings.AlarmDelaySeconds == 5400, "Relative alarms can be dragged by hours");
            Check(adjustable.AdjustAlarmClock(1800, 1, -5, false) && adjustable.Settings.AlarmDelaySeconds == 1500, "Relative alarms can be dragged by minutes");
            Check(adjustable.AdjustAlarmClock(59, 2, 1, false) && adjustable.Settings.AlarmDelaySeconds == 60, "Dragging alarm seconds carries into minutes");
            Check(adjustable.AdjustAlarmClock(0, 2, -1, true) && adjustable.Settings.AlarmClockSeconds == 86399, "Alarm second dragging wraps across midnight");
            adjustable.AdjustAlarmClock(1, 1, -1, false); Check(adjustable.Settings.AlarmDelaySeconds == 0, "Delay dragging can reach zero");
            adjustable.AdjustAlarmClock(1800, 0, int.MaxValue, false); Check(adjustable.Settings.AlarmDelaySeconds == TimerEngine.MaxAlarmDelaySeconds, "Delay dragging respects the maximum");
            adjustable.SetAlarm(now.AddMinutes(2), "clock", now);
            Check(!adjustable.AdjustAlarmClock(0, 0, 1, true) && adjustable.AlarmArmed, "Armed alarms reject dragging");
            var routing = new TimerEngine { Mode = "alarm" };
            Check(routing.PreferredMode(now) == "timer", "An idle app opens Timer instead of the last viewed page");
            foreach (string mode in new[] { "timer", "stopwatch", "alarm" }) {
                routing.Settings.StartupMode = mode;
                Check(routing.PreferredMode(now) == mode, "An idle app respects the chosen default page");
            }
            routing.Settings.StartupMode = "timer";
            routing.SetAlarm(now.AddMinutes(10), "delay", now);
            Check(routing.PreferredMode(now) == "alarm", "A set alarm takes priority over an idle default page");
            routing.ToggleStopwatch(now);
            Check(routing.PreferredMode(now) == "stopwatch", "A running stopwatch takes priority over an alarm");
            routing.ToggleStopwatch(now.AddSeconds(5));
            Check(routing.PreferredMode(now) == "stopwatch", "A stopped stopwatch session retains priority over an alarm");
            routing.SetDuration(5); routing.Toggle(now);
            var routeDeadline = routing.Deadline;
            Check(routing.PreferredMode(now) == "timer" && routing.Deadline == routeDeadline, "A running Timer has first priority without restarting");
            routing.Toggle(now.AddSeconds(5));
            Check(routing.PreferredMode(now) == "timer", "A paused Timer retains first priority");
            routing.ResetTimer(); routing.ResetStopwatch();
            Check(routing.PreferredMode(now) == "alarm", "A ready Timer preset does not hide a set alarm");
            Check(routing.PreferredMode(now.AddHours(1)) == "timer", "An expired alarm does not override the default page");
            routing.CancelAlarm(); routing.SetAlarm(now, "delay", now);
            Check(!routing.AlarmArmed && !routing.TickAlarm(now), "A zero-length alarm cannot arm or fire");
            Check(DesktopIntegration.StartupCommand(@"C:\My Apps\NullHour.exe") == "\"C:\\My Apps\\NullHour.exe\" --startup", "Startup launches the app minimized");
            Console.WriteLine("Passed " + checks + " Timer, stopwatch, lap, alarm, and integration checks.");
            return 0;
        } catch (Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
    }
}
