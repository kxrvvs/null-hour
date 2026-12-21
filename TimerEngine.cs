using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.Serialization;

namespace NullHour {
    [DataContract]
    public class Settings {
        public const double DefaultWindowWidth = 380;
        public const double DefaultWindowHeight = 510;
        public const double MinimumWindowHeight = 390;
        [DataMember] public int DurationMinutes;
        [DataMember(Name = "Focus", EmitDefaultValue = false)] public int? LegacyFocus;
        [DataMember] public int Preset1 = 15;
        [DataMember] public int Preset2 = 25;
        [DataMember] public int Preset3 = 45;
        [DataMember] public int Preset4 = 60;
        [DataMember] public int SelectedPreset = -1;
        [DataMember] public bool Sound = true;
        [DataMember] public bool Effects = true;
        [DataMember] public double Brightness = 1;
        [DataMember] public string Theme = ThemeCatalog.DefaultId;
        [DataMember] public double DragSensitivity = 5;
        [DataMember] public bool StartupConfigured;
        [DataMember] public string StartupMode = "timer";
        [DataMember] public bool StayOnTop;
        [DataMember] public bool WindowSizeUnlocked;
        [DataMember] public double WindowWidth = DefaultWindowWidth;
        [DataMember] public double WindowHeight = DefaultWindowHeight;
        [DataMember] public int AlarmClockSeconds = 0;
        [DataMember] public int AlarmDelaySeconds = 0;
        [DataMember] public string AlarmEntryMode = "clock";
        [OnDeserializing]
        void SetAlarmDefaults(StreamingContext context) {
            AlarmClockSeconds = 0; AlarmDelaySeconds = 0; AlarmEntryMode = "clock";
            DragSensitivity = 5;
            WindowWidth = DefaultWindowWidth; WindowHeight = DefaultWindowHeight;
            StartupMode = "timer";
            Theme = ThemeCatalog.DefaultId;
            Brightness = 1;
        }
        public void Validate() {
            if (DurationMinutes <= 0 && LegacyFocus.HasValue && LegacyFocus.Value > 0) DurationMinutes = LegacyFocus.Value;
            DurationMinutes = Math.Max(0, Math.Min(TimerEngine.MaxTimerMinutes, DurationMinutes));
            if (Preset1 <= 0) Preset1 = 15; if (Preset2 <= 0) Preset2 = 25;
            if (Preset3 <= 0) Preset3 = 45; if (Preset4 <= 0) Preset4 = 60;
            Preset1 = Math.Max(1, Math.Min(TimerEngine.MaxTimerMinutes, Preset1)); Preset2 = Math.Max(1, Math.Min(TimerEngine.MaxTimerMinutes, Preset2));
            Preset3 = Math.Max(1, Math.Min(TimerEngine.MaxTimerMinutes, Preset3)); Preset4 = Math.Max(1, Math.Min(TimerEngine.MaxTimerMinutes, Preset4));
            int[] values = { Preset1, Preset2, Preset3, Preset4 };
            if (SelectedPreset < 0 || SelectedPreset > 3 || values[SelectedPreset] != DurationMinutes) {
                SelectedPreset = Array.IndexOf(values, DurationMinutes);
            }
            Theme = ThemeCatalog.Find(Theme).Id;
            Brightness = double.IsNaN(Brightness) || double.IsInfinity(Brightness) ? 1 : Math.Max(0.35, Math.Min(1, Brightness));
            DragSensitivity = double.IsNaN(DragSensitivity) || double.IsInfinity(DragSensitivity) || DragSensitivity <= 0 ? 5 : Math.Max(1, Math.Min(10, DragSensitivity));
            if (double.IsNaN(WindowWidth) || double.IsInfinity(WindowWidth) || WindowWidth < DefaultWindowWidth || WindowWidth > 32767) WindowWidth = DefaultWindowWidth;
            if (double.IsNaN(WindowHeight) || double.IsInfinity(WindowHeight) || WindowHeight < MinimumWindowHeight || WindowHeight > 32767) WindowHeight = DefaultWindowHeight;
            if (AlarmClockSeconds < 0 || AlarmClockSeconds >= 86400) AlarmClockSeconds = 0;
            AlarmDelaySeconds = Math.Max(0, Math.Min(TimerEngine.MaxAlarmDelaySeconds, AlarmDelaySeconds));
            if (AlarmEntryMode != "clock" && AlarmEntryMode != "delay") AlarmEntryMode = "clock";
            if (StartupMode != "timer" && StartupMode != "stopwatch" && StartupMode != "alarm") StartupMode = "timer";
        }
    }
    [DataContract]
    public class Lap {
        public const int MaxNameLength = 48;
        [DataMember] public int Number;
        [DataMember] public string Name;
        [DataMember] public double TotalSeconds;
        [DataMember] public double SplitSeconds;
    }
    [DataContract]
    public class AlarmEntry {
        [DataMember] public long Id;
        [DataMember] public DateTime Deadline;
        [DataMember] public double Duration;
        [DataMember] public string Kind;
        public double Remaining(DateTime now) { return Math.Max(0, (Deadline - now).TotalSeconds); }
    }
    [DataContract]
    public class TimerEngine {
        const int MaxHours = 60;
        const int MaxMinutesOrSeconds = 60;
        public const int MaxTimerSeconds = MaxHours * 3600 + MaxMinutesOrSeconds * 60 + MaxMinutesOrSeconds;
        public const int MaxTimerMinutes = MaxTimerSeconds / 60;
        public const int MaxAlarmDelaySeconds = MaxTimerSeconds;
        [DataMember] public int DataVersion = 5;
        [DataMember] public Settings Settings = new Settings();
        public string Mode = "timer";
        [DataMember(Name = "Mode", EmitDefaultValue = false)] private string legacyMode;
        [DataMember] public bool Running;
        [DataMember] public double Remaining;
        [DataMember] public double Duration;
        [DataMember] public DateTime Deadline;
        [DataMember] public double ElapsedBefore;
        [DataMember] public DateTime ElapsedStartedUtc;
        [DataMember] public bool StopwatchRunning;
        [DataMember] public double StopwatchElapsedBefore;
        [DataMember] public DateTime StopwatchElapsedStartedUtc;
        [DataMember] public double LastLapSeconds;
        [DataMember] public int LapSequence;
        [DataMember] public List<Lap> Laps = new List<Lap>();
        [DataMember] public bool AlarmArmed;
        [DataMember] public DateTime AlarmDeadline;
        [DataMember] public double AlarmDuration;
        [DataMember] public string AlarmKind = "delay";
        [DataMember] public long PrimaryAlarmId;
        [DataMember] public long AlarmSequence;
        [DataMember] public List<AlarmEntry> AdditionalAlarms = new List<AlarmEntry>();
        public void Normalize() {
            if (Settings == null) Settings = new Settings();
            Settings.Validate();
            if (Laps == null) Laps = new List<Lap>();
            int previousLapNumber = 0;
            foreach (var lap in Laps) {
                if (lap.Number <= previousLapNumber) lap.Number = previousLapNumber + 1;
                previousLapNumber = lap.Number;
            }
            LapSequence = Math.Max(LapSequence, previousLapNumber);
            if (DataVersion < 2 && legacyMode == "timer") {
                StopwatchElapsedBefore = Math.Max(0, ElapsedBefore + (Running ? Math.Max(0, (DateTime.UtcNow - ElapsedStartedUtc).TotalSeconds) : 0));
                if (Laps.Count > 0) LastLapSeconds = Math.Max(0, Laps[Laps.Count - 1].TotalSeconds);
            }
            legacyMode = null;
            if (DataVersion < 4) {
                if (Settings.AlarmDelaySeconds == 1) Settings.AlarmDelaySeconds = 0;
            }
            if (DataVersion < 5) DataVersion = 5;
            if (Mode != "timer" && Mode != "stopwatch" && Mode != "alarm") Mode = "timer";
            if (Duration < 0 || Duration > MaxTimerSeconds || double.IsNaN(Duration) || double.IsInfinity(Duration)) Duration = Settings.DurationMinutes * 60;
            Duration = Math.Round(Duration, MidpointRounding.AwayFromZero);
            SyncDurationSettings();
            if (double.IsNaN(Remaining) || double.IsInfinity(Remaining)) Remaining = Duration;
            Remaining = Math.Max(0, Math.Min(Duration, Remaining));
            if (Duration == 0) { Running = false; ElapsedBefore = 0; }
            if (double.IsNaN(ElapsedBefore) || double.IsInfinity(ElapsedBefore) || ElapsedBefore < 0) ElapsedBefore = 0;
            ElapsedBefore = Math.Min(ElapsedBefore, 31536000);
            if (double.IsNaN(StopwatchElapsedBefore) || double.IsInfinity(StopwatchElapsedBefore) || StopwatchElapsedBefore < 0) StopwatchElapsedBefore = 0;
            StopwatchElapsedBefore = Math.Min(StopwatchElapsedBefore, 31536000);
            if (double.IsNaN(LastLapSeconds) || double.IsInfinity(LastLapSeconds) || LastLapSeconds < 0) LastLapSeconds = 0;
            LastLapSeconds = Math.Min(LastLapSeconds, StopwatchElapsedBefore + (StopwatchRunning ? 31536000 : 0));
            if (AlarmKind != "clock" && AlarmKind != "delay") AlarmKind = "delay";
            if (double.IsNaN(AlarmDuration) || double.IsInfinity(AlarmDuration) || AlarmDuration < 0) AlarmDuration = 0;
            if (AdditionalAlarms == null) AdditionalAlarms = new List<AlarmEntry>();
            AdditionalAlarms.RemoveAll(a => a == null || a.Deadline == default(DateTime));
            var ids = new HashSet<long>();
            if (AlarmArmed) {
                if (PrimaryAlarmId <= 0) PrimaryAlarmId = 1;
                ids.Add(PrimaryAlarmId); AlarmSequence = Math.Max(AlarmSequence, PrimaryAlarmId);
            } else PrimaryAlarmId = 0;
            foreach (var alarm in AdditionalAlarms) {
                if (alarm.Id <= 0 || !ids.Add(alarm.Id)) {
                    do { alarm.Id = ++AlarmSequence; } while (!ids.Add(alarm.Id));
                }
                AlarmSequence = Math.Max(AlarmSequence, alarm.Id);
                if (alarm.Kind != "clock") alarm.Kind = "delay";
                if (double.IsNaN(alarm.Duration) || double.IsInfinity(alarm.Duration) || alarm.Duration < 0) alarm.Duration = 0;
            }
            if (!AlarmArmed && AdditionalAlarms.Count > 0) PromoteAlarm();
        }
        void SyncDurationSettings() {
            int seconds = (int)Duration;
            Settings.DurationMinutes = (seconds + 59) / 60;
            int selected = Settings.SelectedPreset;
            if (seconds % 60 != 0) { Settings.SelectedPreset = -1; return; }
            if (selected >= 0 && selected < 4 && Preset(selected) * 60 == seconds) return;
            Settings.SelectedPreset = -1;
            for (int i = 0; i < 4; i++) if (Preset(i) * 60 == seconds) { Settings.SelectedPreset = i; break; }
        }
        void SetDurationSeconds(int seconds) {
            Duration = seconds; SyncDurationSettings(); ResetTimer();
        }
        public void SetDuration(int minutes) {
            SetDurationSeconds(Math.Max(0, Math.Min(MaxTimerMinutes, minutes)) * 60);
        }
        public bool SetTimerClock(int seconds) {
            if (Running || seconds < 0 || seconds > MaxTimerSeconds) return false;
            SetDurationSeconds(seconds); return true;
        }
        public bool AdjustAlarmClock(int initialSeconds, int field, int steps, bool timeOfDay) {
            if (AlarmArmed) return false;
            AdjustAlarmDraft(initialSeconds, field, steps, timeOfDay); return true;
        }
        public void AdjustAlarmDraft(int initialSeconds, int field, int steps, bool timeOfDay) {
            long adjusted = initialSeconds + (long)steps * (field == 0 ? 3600 : field == 1 ? 60 : 1);
            if (timeOfDay) Settings.AlarmClockSeconds = (int)((adjusted % 86400 + 86400) % 86400);
            else Settings.AlarmDelaySeconds = (int)Math.Max(0, Math.Min(MaxAlarmDelaySeconds, adjusted));
        }
        public void ResetTimer() {
            Running = false; Remaining = Duration; ElapsedBefore = 0;
        }
        public string PreferredMode(DateTime now) {
            if ((Running && Deadline > now) || (!Running && ElapsedBefore > 0 && Remaining > 0)) return "timer";
            if (StopwatchRunning || StopwatchElapsedBefore > 0 || Laps.Count > 0) return "stopwatch";
            if (GetAlarms().Exists(a => a.Deadline > now)) return "alarm";
            return Settings.StartupMode;
        }
        public static string FormatTimerClock(int seconds) {
            seconds = Math.Max(0, seconds);
            if (seconds < 3600) return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}", seconds / 60, seconds % 60);
            return FormatDurationClock(seconds);
        }
        public static string FormatDurationClock(int seconds) {
            seconds = Math.Max(0, seconds);
            int hours = seconds / 3600;
            // Keep the editable fields within 60:60:60 near the upper bound.
            if (seconds <= MaxTimerSeconds) hours = Math.Min(MaxHours, hours);
            int remainder = seconds - hours * 3600;
            int minutes = Math.Min(MaxMinutesOrSeconds, remainder / 60);
            return string.Format(CultureInfo.InvariantCulture, "{0:00}:{1:00}:{2:00}", hours, minutes, remainder - minutes * 60);
        }
        public static bool TryParseTimeFields(string hours, string minutes, string seconds, out int total, bool timeOfDay = false) {
            total = 0;
            int h, m, s;
            int maxHours = timeOfDay ? 23 : MaxHours, maxMinutesOrSeconds = timeOfDay ? 59 : MaxMinutesOrSeconds;
            if (string.IsNullOrWhiteSpace(hours) || hours.Length > 2 || string.IsNullOrWhiteSpace(minutes) || minutes.Length > 2 || string.IsNullOrWhiteSpace(seconds) || seconds.Length > 2 ||
                !int.TryParse(hours, NumberStyles.None, CultureInfo.InvariantCulture, out h) ||
                !int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out m) ||
                !int.TryParse(seconds, NumberStyles.None, CultureInfo.InvariantCulture, out s) || h > maxHours || m > maxMinutesOrSeconds || s > maxMinutesOrSeconds) return false;
            total = h * 3600 + m * 60 + s; return true;
        }
        public int Preset(int index) { return index == 0 ? Settings.Preset1 : index == 1 ? Settings.Preset2 : index == 2 ? Settings.Preset3 : Settings.Preset4; }
        public void SelectPreset(int index) {
            Settings.SelectedPreset = Math.Max(0, Math.Min(3, index));
            SetDuration(Preset(Settings.SelectedPreset));
        }
        public void EditPreset(int index, int minutes) {
            index = Math.Max(0, Math.Min(3, index)); minutes = Math.Max(1, Math.Min(MaxTimerMinutes, minutes));
            if (Preset(index) == minutes) return;
            if (index == 0) Settings.Preset1 = minutes; else if (index == 1) Settings.Preset2 = minutes; else if (index == 2) Settings.Preset3 = minutes; else Settings.Preset4 = minutes;
            if (Settings.SelectedPreset == index) {
                if (!Running && Remaining == Duration && ElapsedBefore == 0) SetDuration(minutes);
                else Settings.SelectedPreset = -1;
            }
        }
        public void Toggle(DateTime now) {
            if (Running) {
                Remaining = Math.Max(0, (Deadline - now).TotalSeconds);
                ElapsedBefore = TimerElapsed(now); Running = false;
            } else {
                if (Duration <= 0) return;
                if (Remaining <= 0) { Remaining = Duration; ElapsedBefore = 0; }
                Deadline = now.AddSeconds(Remaining); ElapsedStartedUtc = now; Running = true;
            }
        }
        public double TimerElapsed(DateTime now) { return ElapsedBefore + (Running ? Math.Max(0, (now - ElapsedStartedUtc).TotalSeconds) : 0); }
        public void ToggleStopwatch(DateTime now) {
            if (StopwatchRunning) { StopwatchElapsedBefore = StopwatchElapsed(now); StopwatchRunning = false; }
            else { StopwatchElapsedStartedUtc = now; StopwatchRunning = true; }
        }
        public void ResetStopwatch() { StopwatchRunning = false; StopwatchElapsedBefore = 0; LastLapSeconds = 0; LapSequence = 0; Laps.Clear(); }
        public double StopwatchElapsed(DateTime now) { return StopwatchElapsedBefore + (StopwatchRunning ? Math.Max(0, (now - StopwatchElapsedStartedUtc).TotalSeconds) : 0); }
        public void AddLap(DateTime now) {
            if (!StopwatchRunning) return;
            double total = StopwatchElapsed(now);
            int number = ++LapSequence;
            Laps.Add(new Lap { Number = number, Name = "Lap " + number.ToString("00"), TotalSeconds = total, SplitSeconds = Math.Max(0, total - LastLapSeconds) });
            LastLapSeconds = total;
        }
        public bool DeleteLap(Lap lap) {
            return lap != null && Laps.Remove(lap);
        }
        public bool RenameLap(Lap lap, string name) {
            if (lap == null || !Laps.Contains(lap) || string.IsNullOrWhiteSpace(name)) return false;
            name = name.Trim();
            if (name.Length > Lap.MaxNameLength) return false;
            lap.Name = name;
            return true;
        }
        public static string FormatAlarmTime(int seconds) {
            seconds = Math.Max(0, Math.Min(86399, seconds));
            return DateTime.Today.AddSeconds(seconds).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        }
        public static string FormatAlarmDelay(int seconds) {
            seconds = Math.Max(0, Math.Min(MaxAlarmDelaySeconds, seconds));
            return FormatDurationClock(seconds);
        }
        public void SetAlarm(DateTime when, string kind, DateTime now) {
            double duration = (when - now).TotalSeconds;
            if (duration <= 0 || (kind != "clock" && duration > MaxAlarmDelaySeconds)) return;
            if (!AlarmArmed) PrimaryAlarmId = ++AlarmSequence;
            AlarmDeadline = when; AlarmDuration = Math.Max(1, duration); AlarmKind = kind == "clock" ? "clock" : "delay"; AlarmArmed = true;
        }
        public List<AlarmEntry> GetAlarms() {
            var alarms = new List<AlarmEntry>();
            if (AlarmArmed) alarms.Add(new AlarmEntry { Id = PrimaryAlarmId, Deadline = AlarmDeadline, Duration = AlarmDuration, Kind = AlarmKind });
            if (AdditionalAlarms != null) alarms.AddRange(AdditionalAlarms);
            return alarms;
        }
        public AlarmEntry GetAlarm(long id) { return id > 0 ? GetAlarms().Find(a => a.Id == id) : null; }
        public long AddAlarm(DateTime when, string kind, DateTime now) {
            double duration = (when - now).TotalSeconds;
            if (duration <= 0 || (kind != "clock" && duration > MaxAlarmDelaySeconds)) return 0;
            if (!AlarmArmed) { SetAlarm(when, kind, now); return PrimaryAlarmId; }
            if (AdditionalAlarms == null) AdditionalAlarms = new List<AlarmEntry>();
            var alarm = new AlarmEntry { Id = ++AlarmSequence, Deadline = when, Duration = Math.Max(1, duration), Kind = kind == "clock" ? "clock" : "delay" };
            AdditionalAlarms.Add(alarm); return alarm.Id;
        }
        public bool UpdateAlarm(long id, DateTime when, string kind, DateTime now) {
            double duration = (when - now).TotalSeconds;
            if (duration <= 0 || (kind != "clock" && duration > MaxAlarmDelaySeconds) || GetAlarm(id) == null) return false;
            if (id == PrimaryAlarmId) { SetAlarm(when, kind, now); return true; }
            var alarm = AdditionalAlarms.Find(a => a.Id == id);
            alarm.Deadline = when; alarm.Duration = Math.Max(1, duration); alarm.Kind = kind == "clock" ? "clock" : "delay";
            return true;
        }
        void PromoteAlarm() {
            var next = AdditionalAlarms[0]; AdditionalAlarms.RemoveAt(0);
            PrimaryAlarmId = next.Id; AlarmDeadline = next.Deadline; AlarmDuration = next.Duration; AlarmKind = next.Kind; AlarmArmed = true;
        }
        public bool RemoveAlarm(long id) {
            if (id <= 0) return false;
            if (AlarmArmed && id == PrimaryAlarmId) {
                AlarmArmed = false; PrimaryAlarmId = 0;
                if (AdditionalAlarms != null && AdditionalAlarms.Count > 0) PromoteAlarm();
                return true;
            }
            return AdditionalAlarms != null && AdditionalAlarms.RemoveAll(a => a.Id == id) > 0;
        }
        public void CancelAlarm() { RemoveAlarm(PrimaryAlarmId); }
        public double AlarmRemaining(DateTime now) { return AlarmArmed ? Math.Max(0, (AlarmDeadline - now).TotalSeconds) : 0; }
        public List<AlarmEntry> TakeDueAlarms(DateTime now) {
            var due = GetAlarms().FindAll(a => a.Deadline <= now);
            foreach (var alarm in due) RemoveAlarm(alarm.Id);
            return due;
        }
        public bool TickAlarm(DateTime now) {
            return TakeDueAlarms(now).Count > 0;
        }
        public bool Tick(DateTime now) {
            if (!Running) return false;
            Remaining = Math.Max(0, (Deadline - now).TotalSeconds);
            if (Remaining > 0) return false;
            Remaining = 0; ElapsedBefore = Duration; Running = false; return true;
        }
    }
}
