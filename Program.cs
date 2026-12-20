using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace NullHour {
    public class Program {
        [STAThread]
        public static void Main(string[] args) {
            bool startup = args.Any(a => a == "--startup");
            try {
                using (var instance = InstanceCoordinator.TakeOver()) {
                    DesktopIntegration.MigrateState(AppIdentity.LegacyStateDirectory, AppIdentity.StateDirectory);
                    string folder = Path.GetDirectoryName(typeof(Program).Assembly.Location);
                    foreach (string retired in new[] { AppIdentity.LegacyName + "-AllModes.previous", "NullHour.previous", "NullHour.legacy" }) {
                        try { File.Delete(Path.Combine(folder, retired)); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                    new Desktop(instance.Show, instance.Shutdown, startup).Run();
                }
            } catch (Exception ex) { System.Windows.MessageBox.Show("null:hour couldn't start.\n\n" + ex.Message, AppIdentity.Brand); }
        }
    }

    public class Desktop {
        readonly string directory;
        readonly EventWaitHandle signal;
        readonly EventWaitHandle shutdown;
        readonly bool startup;
        readonly string executable = typeof(Program).Assembly.Location;
        readonly Random random = new Random();
        TimerEngine engine;
        Window window;
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem trayPlay;
        DispatcherTimer timer;
        IntPtr handle;
        bool quitting, loading, firstHide = true, applyingWindowSizing, windowSizeChanged;
        string persistenceError;
        DateTime savedAt, glitchedAt;
        int iconMinute = -1;
        ThumbButtonInfo thumbPlay;
        HwndSource source;
        int editingPreset = -1;
        bool presetInvalid;
        bool timerResetOnce;
        bool editingTimerClock;
        int initialTimerClock;
        bool editingAlarmClock;
        int initialAlarmClock;
        int clockEditField;
        bool changingClockFields;
        sealed class ClockDrag {
            public Button Button;
            public bool Moved;
            public int Steps, Axis;
            public Point Start;
            public Action<int> Apply;
        }
        ClockDrag clockDrag;
        string restoreMonitor;
        sealed class LapEdit {
            public Lap Lap;
            public Button Pencil;
            public TextBlock Label;
            public TextBox Input;
            public TextBlock Error;
        }
        LapEdit activeLapEdit;
        string alarmInputMode = "clock";
        struct NativePoint { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativePoint point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        public Desktop(EventWaitHandle signal, EventWaitHandle shutdown, bool startup)
            : this(signal, startup, AppIdentity.StateDirectory) { this.shutdown = shutdown; }
        internal Desktop(EventWaitHandle signal, bool startup, string directory) {
            this.signal = signal; this.startup = startup; this.directory = directory;
        }
        T Find<T>(string name) where T : class { return window.FindName(name) as T; }
        void Click(string name, Action action) { Find<Button>(name).Click += delegate { action(); }; }

        public void Run() {
            engine = ReadState();
            engine.Mode = engine.PreferredMode(DateTime.UtcNow);
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            using (var stream = typeof(Program).Assembly.GetManifestResourceStream("MainWindow.xaml")) window = (Window)XamlReader.Load(stream);
            WindowChrome.SetWindowChrome(window, new WindowChrome {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
                NonClientFrameEdges = NonClientFrameEdges.None, UseAeroCaptionButtons = false
            });
            ApplyWindowSizing();
            window.SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                if (applyingWindowSizing || !window.IsLoaded || !engine.Settings.WindowSizeUnlocked || window.WindowState != WindowState.Normal) return;
                if (e.NewSize.Width < Settings.DefaultWindowWidth || e.NewSize.Height < Settings.MinimumWindowHeight) return;
                if (Math.Abs(engine.Settings.WindowWidth - e.NewSize.Width) < 0.1 && Math.Abs(engine.Settings.WindowHeight - e.NewSize.Height) < 0.1) return;
                engine.Settings.WindowWidth = e.NewSize.Width; engine.Settings.WindowHeight = e.NewSize.Height;
                windowSizeChanged = true;
            };
            application.MainWindow = window;
            Wire();
            SetAlarmInputMode(engine.AlarmArmed ? engine.AlarmKind : engine.Settings.AlarmEntryMode);
            CreateTray();
            window.Topmost = engine.Settings.StayOnTop;
            UpdatePin();
            if (!engine.Settings.StartupConfigured) {
                try { DesktopIntegration.SetStartup(executable, true); engine.Settings.StartupConfigured = true; Save(); }
                catch { SetStatus("Could not enable Windows startup"); }
            } else try { DesktopIntegration.MigrateStartup(executable); } catch { SetStatus("Could not update Windows startup path"); }
            if (startup) { window.ShowActivated = false; window.WindowState = WindowState.Minimized; }
            window.Loaded += delegate { window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(DockWindow)); };
            window.ContentRendered += delegate { DockWindow(); };
            var previousWindowState = window.WindowState;
            window.StateChanged += delegate {
                bool restoring = previousWindowState == WindowState.Minimized;
                previousWindowState = window.WindowState;
                if (window.WindowState == WindowState.Normal) {
                    if (restoring) SelectPreferredMode();
                    CaptureRestoreMonitor(false);
                    window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(DockWindow));
                }
            };
            window.SourceInitialized += delegate {
                handle = new WindowInteropHelper(window).Handle;
                source = HwndSource.FromHwnd(handle);
                source.AddHook(Hook);
                CreateTaskbar();
            };
            window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                FinishClockDrag();
                if (!quitting) { e.Cancel = true; Hide(); }
                else { FinishAlarmClockEdit(true, false); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishLapEdit(true, false); }
            };
            window.Deactivated += delegate {
                FinishClockDrag();
                if (!quitting && !window.Topmost && window.IsVisible && !IsTaskbarUnderPointer()) Hide();
            };
            window.Closed += delegate {
                timer.Stop(); Save();
                if (source != null) source.RemoveHook(Hook);
                tray.Visible = false;
                if (tray.Icon != null) tray.Icon.Dispose();
                tray.Dispose(); application.Shutdown();
            };
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += delegate { Tick(true); };
            Find<ComboBox>("ModeSelector").SelectedIndex = ModeIndex(engine.Mode);
            UpdateModeView(); Render(); RenderLaps();
            ApplyDisplay(); Tick(false); timer.Start();
            application.SessionEnding += delegate { FinishAlarmClockEdit(true, false); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishLapEdit(true, false); Save(); };
            application.Run(window);
        }
        void Wire() {
            window.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e) {
                var target = e.OriginalSource as DependencyObject;
                if (!Within(target, Find<Button>("TimerResetButton"))) timerResetOnce = false;
                FinishOutsideTimerEdit(target);
            };
            Find<System.Windows.Controls.Border>("TitleBar").MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                var target = e.OriginalSource as DependencyObject;
                if (e.ClickCount == 1 && !Within(target, Find<ComboBox>("ModeSelector")) && !Within(target, Find<StackPanel>("WindowButtons"))) window.DragMove();
            };
            Click("MinButton", delegate { window.WindowState = WindowState.Minimized; });
            Click("CloseButton", Hide);
            Click("PinButton", delegate { window.Topmost = !window.Topmost; engine.Settings.StayOnTop = window.Topmost; UpdatePin(); Save(); SetStatus(window.Topmost ? "Stay on top enabled" : "Stay on top disabled"); });
            Click("TimerPlayButton", ToggleTimer);
            Click("TimerResetButton", ResetTimer);
            Click("TimerClockButton", BeginTimerClockEdit);
            WireClockDrag("TimerClockButton", "TimerText", false);
            WireClockFields(false);
            Click("StopwatchPlayButton", ToggleStopwatch);
            WireDoubleClick(Find<Button>("StopwatchClockButton"), StartStopwatch);
            WireDoubleClick(Find<Button>("StopwatchPlayButton"), StartStopwatch);
            Click("StopwatchResetButton", delegate { engine.ResetStopwatch(); Save(); Render(); RenderLaps(); });
            Click("LapButton", delegate { engine.AddLap(DateTime.UtcNow); Save(); RenderLaps(); });
            Click("SaveSessionButton", SaveSession);
            Click("SettingsButton", OpenSettings);
            Click("BackButton", CloseOverlay);
            Click("SaveButton", SaveSettings);
            Click("AlarmClockModeButton", delegate { SelectAlarmInputMode("clock"); });
            Click("AlarmDelayModeButton", delegate { SelectAlarmInputMode("delay"); });
            WireDoubleClick(Find<Button>("AlarmClockModeButton"), delegate { StartAlarmOption("clock"); });
            WireDoubleClick(Find<Button>("AlarmDelayModeButton"), delegate { StartAlarmOption("delay"); });
            Click("AlarmClockButton", BeginAlarmClockEdit);
            WireClockDrag("AlarmClockButton", "AlarmClockText", true);
            WireClockFields(true);
            WireDoubleClick((UIElement)Find<Button>("AlarmClockButton").Parent, SetAlarm);
            Click("SetAlarmButton", SetAlarm);
            Click("CancelAlarmButton", CancelOrResetAlarm);
            for (int i = 0; i < 4; i++) {
                int slot = i;
                Click("Preset" + slot + "Button", delegate { timerResetOnce = false; FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); engine.SelectPreset(slot); Save(); Render(); });
                WireDoubleClick(Find<Button>("Preset" + slot + "Button"), delegate { StartTimerPreset(slot); });
                Click("EditPreset" + slot + "Button", delegate { BeginPresetEdit(slot); });
                WirePresetDrag(slot);
                var input = Find<TextBox>("Preset" + slot + "Input");
                input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.Key == Key.Enter && editingPreset == slot) {
                        e.Handled = true;
                        if (FinishPresetEdit(true, true)) Find<Button>("EditPreset" + slot + "Button").Focus();
                    }
                };
                input.LostKeyboardFocus += delegate { if (editingPreset == slot) FinishPresetEdit(true, false); };
                input.TextChanged += delegate {
                    if (editingPreset == slot) {
                        presetInvalid = false;
                        Find<TextBlock>("PresetEditError").Visibility = Visibility.Collapsed;
                        UpdatePresetControls();
                    }
                };
            }
            Find<ComboBox>("ModeSelector").SelectionChanged += delegate {
                var item = Find<ComboBox>("ModeSelector").SelectedItem as ComboBoxItem;
                if (item == null) return;
                engine.Mode = item.Tag as string ?? "timer";
                timerResetOnce = false;
                FinishAlarmClockEdit(true, false);
                FinishTimerClockEdit(true, false);
                FinishPresetEdit(true, false);
                UpdateModeView(); Save(); Render(); RenderLaps();
            };
            window.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) {
                if (e.Key == Key.Escape) {
                    if (editingAlarmClock) {
                        FinishAlarmClockEdit(false, false); Find<Button>("AlarmClockButton").Focus();
                    } else if (editingTimerClock) {
                        FinishTimerClockEdit(false, false); Find<Button>("TimerClockButton").Focus();
                    } else if (activeLapEdit != null) {
                        var pencil = activeLapEdit.Pencil;
                        FinishLapEdit(false, false); pencil.Focus();
                    } else if (editingPreset >= 0) {
                        int slot = editingPreset;
                        FinishPresetEdit(false, false); Find<Button>("EditPreset" + slot + "Button").Focus();
                    } else CloseOverlay();
                    e.Handled = true;
                }
            };
        }
        void ToggleTimer() { timerResetOnce = false; FinishTimerClockEdit(true, false); engine.Toggle(DateTime.UtcNow); Save(); Render(); }
        void StartTimerPreset(int slot) {
            timerResetOnce = false;
            FinishTimerClockEdit(true, false); FinishPresetEdit(true, false);
            engine.SelectPreset(slot); engine.Toggle(DateTime.UtcNow); Save(); Render();
        }
        void ResetTimer() {
            FinishTimerClockEdit(true, false);
            if (timerResetOnce) engine.SetTimerClock(0);
            else engine.ResetTimer();
            timerResetOnce = !timerResetOnce;
            Save(); Render();
        }
        void ToggleStopwatch() { engine.ToggleStopwatch(DateTime.UtcNow); Save(); Render(); }
        void StartStopwatch() { if (!engine.StopwatchRunning) { engine.ToggleStopwatch(DateTime.UtcNow); Save(); Render(); } }
        void WireDoubleClick(UIElement area, Action action) {
            area.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ChangedButton != MouseButton.Left || e.ClickCount != 2) return;
                e.Handled = true; FinishClockDrag(); action();
            };
        }
        bool SelectAlarmInputMode(string mode) {
            if (engine.AlarmArmed || !FinishAlarmClockEdit(true, true)) return false;
            SetAlarmInputMode(mode); Save(); Render(); return true;
        }
        void StartAlarmOption(string mode) { if (SelectAlarmInputMode(mode)) SetAlarm(); }
        TextBox[] ClockFields(bool alarm) {
            string prefix = alarm ? "Alarm" : "Timer";
            return (alarm ? new[] { "Hours", "Minutes" } : new[] { "Hours", "Minutes", "Seconds" })
                .Select(unit => Find<TextBox>(prefix + unit + "Input")).ToArray();
        }
        void WireClockFields(bool alarm) {
            var fields = ClockFields(alarm);
            var editor = Find<StackPanel>(alarm ? "AlarmClockEditor" : "TimerClockEditor");
            for (int i = 0; i < fields.Length; i++) {
                int index = i; var input = fields[i];
                input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    HandleClockFieldKey(alarm, index, e);
                };
                input.LostKeyboardFocus += delegate(object sender, KeyboardFocusChangedEventArgs e) {
                    if (changingClockFields || Within(e.NewFocus as DependencyObject, editor)) return;
                    if (alarm && editingAlarmClock) FinishAlarmClockEdit(true, true);
                    if (!alarm && editingTimerClock) FinishTimerClockEdit(true, false);
                };
                input.TextChanged += delegate {
                    if (alarm && index == 0) input.Width = Math.Max(72, input.Text.Length * 36);
                    input.BorderBrush = Brush("#678771");
                    Find<TextBlock>(alarm ? "AlarmClockError" : "TimerClockError").Visibility = Visibility.Collapsed;
                };
                input.GotKeyboardFocus += delegate { input.SelectAll(); };
            }
        }
        void HandleClockFieldKey(bool alarm, int index, KeyEventArgs e) {
            if (!(alarm ? editingAlarmClock : editingTimerClock)) return;
            if (e.Key == Key.Tab) {
                e.Handled = MoveClockField(alarm, index, (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
            } else if (e.Key == Key.Enter) {
                e.Handled = true;
                if (index == 0) FocusClockField(alarm, 1);
                else if (alarm) SetAlarm();
                else if (FinishTimerClockEdit(true, true)) Find<Button>("TimerClockButton").Focus();
            }
        }
        bool MoveClockField(bool alarm, int index, bool backwards) {
            int next = index + (backwards ? -1 : 1);
            if (next < 0 || next >= ClockFields(alarm).Length) return false;
            FocusClockField(alarm, next); return true;
        }
        void FocusClockField(bool alarm, int index) {
            clockEditField = index;
            var field = ClockFields(alarm)[index];
            changingClockFields = true;
            try { field.Focus(); field.SelectAll(); } finally { changingClockFields = false; }
        }
        void ToggleActive() {
            if (engine.Mode == "timer") ToggleTimer();
            else if (engine.Mode == "stopwatch") ToggleStopwatch();
        }
        static bool Within(DependencyObject target, DependencyObject area) {
            for (var current = target; current != null;) {
                if (current == area) return true;
                var content = current as FrameworkContentElement;
                current = content != null ? content.Parent : current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
            }
            return false;
        }
        void FinishOutsideTimerEdit(DependencyObject target) {
            bool finished = false;
            if (editingTimerClock && !Within(target, Find<StackPanel>("TimerClockEditor"))) {
                FinishTimerClockEdit(true, false); finished = true;
            }
            if (editingPreset >= 0 && !Within(target, Find<Border>("Preset" + editingPreset + "Frame"))) {
                FinishPresetEdit(true, false); finished = true;
            }
            if (finished) Keyboard.ClearFocus();
        }
        void WireClockDrag(string buttonName, string labelName, bool alarm) {
            var button = Find<Button>(buttonName);
            var label = Find<TextBlock>(labelName);
            WireDragEvents(button, delegate(MouseButtonEventArgs e) {
                int character = label.ActualWidth > 0 ? (int)(Math.Max(0, e.GetPosition(label).X) / label.ActualWidth * label.Text.Length) : 0;
                clockEditField = label.Text.Take(Math.Min(character, label.Text.Length)).Count(c => c == ':');
                if (alarm) clockEditField = Math.Min(1, clockEditField);
                else if (label.Text.Count(c => c == ':') == 1) clockEditField++;
                StartClockDrag(button, alarm, clockEditField, e.GetPosition(window));
            });
        }
        void WirePresetDrag(int slot) {
            var button = Find<Button>("Preset" + slot + "Button");
            button.ToolTip = "Click to select. Drag up/right to increase, down/left to decrease.";
            WireDragEvents(button, delegate(MouseButtonEventArgs e) { StartPresetDrag(button, slot, e.GetPosition(window)); });
        }
        void WireDragEvents(Button button, Action<MouseButtonEventArgs> begin) {
            button.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (!e.Handled) begin(e);
            };
            button.PreviewMouseMove += delegate(object sender, MouseEventArgs e) {
                if (clockDrag == null || clockDrag.Button != button) return;
                if (e.LeftButton != MouseButtonState.Pressed) { FinishClockDrag(); return; }
                UpdateClockDrag(e.GetPosition(window));
                if (clockDrag != null && clockDrag.Moved) e.Handled = true;
            };
            button.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (clockDrag == null || clockDrag.Button != button) return;
                bool moved = clockDrag.Moved;
                FinishClockDrag();
                if (moved) e.Handled = true;
            };
            button.LostMouseCapture += delegate { if (clockDrag != null && clockDrag.Button == button) FinishClockDrag(); };
        }
        void StartClockDrag(Button button, bool alarm, int field, Point point) {
            if ((alarm && engine.AlarmArmed) || (!alarm && engine.Running)) return;
            FinishClockDrag();
            FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishAlarmClockEdit(true, false);
            bool timeOfDay = alarmInputMode == "clock";
            int initial = alarm ? (timeOfDay ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds) : (int)Math.Ceiling(engine.Remaining);
            int unit = field == 0 ? 3600 : field == 1 ? 60 : 1;
            clockDrag = new ClockDrag { Button = button, Start = point, Apply = delegate(int steps) {
                if (alarm) engine.AdjustAlarmClock(initial, field == 0, steps, timeOfDay);
                else engine.SetTimerClock((int)Math.Max(0, Math.Min(TimerEngine.MaxTimerSeconds, initial + (long)steps * unit)));
            } };
        }
        void StartPresetDrag(Button button, int slot, Point point) {
            FinishClockDrag(); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false);
            int initial = engine.Preset(slot);
            clockDrag = new ClockDrag { Button = button, Start = point, Apply = delegate(int steps) {
                engine.EditPreset(slot, (int)Math.Max(1, Math.Min(180, initial + (long)steps)));
            } };
        }
        void UpdateClockDrag(Point point) {
            var drag = clockDrag;
            if (drag == null) return;
            double x = point.X - drag.Start.X, y = drag.Start.Y - point.Y;
            if (drag.Axis == 0) {
                if (Math.Max(Math.Abs(x), Math.Abs(y)) < 4) return;
                drag.Axis = Math.Abs(x) > Math.Abs(y) ? 1 : 2;
                drag.Moved = true;
                drag.Button.Cursor = drag.Axis == 1 ? Cursors.SizeWE : Cursors.SizeNS;
            }
            int steps = (int)((drag.Axis == 1 ? x : y) * engine.Settings.DragSensitivity / 30);
            if (steps == drag.Steps) return;
            drag.Steps = steps;
            drag.Apply(steps);
            Render();
        }
        void FinishClockDrag() {
            var drag = clockDrag;
            if (drag == null) return;
            clockDrag = null;
            drag.Button.ClearValue(FrameworkElement.CursorProperty);
            if (drag.Button.IsMouseCaptured) drag.Button.ReleaseMouseCapture();
            if (drag.Moved) Save();
        }
        void Hide() {
            FinishClockDrag();
            FinishAlarmClockEdit(true, false); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishLapEdit(true, false); Save(); window.Hide();
            if (firstHide) { firstHide = false; tray.ShowBalloonTip(2200, "null:hour is in your system tray", "Click the green icon to return.", Forms.ToolTipIcon.Info); }
        }
        void Show() {
            CaptureRestoreMonitor(true);
            if (!window.IsVisible || window.WindowState == WindowState.Minimized) SelectPreferredMode();
            window.ShowActivated = true; window.Show(); window.WindowState = WindowState.Normal; DockWindow(); window.Activate();
        }
        void SelectPreferredMode() {
            timerResetOnce = false;
            FinishAlarmClockEdit(true, false); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishLapEdit(true, false);
            engine.Mode = engine.PreferredMode(DateTime.UtcNow);
            CloseOverlay(); UpdateModeView(); Render(); RenderLaps(); Save();
        }
        void CaptureRestoreMonitor(bool fromPointer) {
            NativePoint point;
            if (GetCursorPos(out point)) CaptureRestoreMonitorAtPoint(new Drawing.Point(point.X, point.Y), fromPointer);
        }
        void CaptureRestoreMonitorAtPoint(Drawing.Point point, bool fromPointer) {
            if (fromPointer || IsTaskbarAtPoint(point)) restoreMonitor = Forms.Screen.FromPoint(point).DeviceName;
        }
        bool IsTaskbarUnderPointer() {
            NativePoint point; if (!GetCursorPos(out point)) return false;
            return IsTaskbarAtPoint(new Drawing.Point(point.X, point.Y));
        }
        bool IsTaskbarAtPoint(Drawing.Point pointer) {
            NativePoint point = new NativePoint { X = pointer.X, Y = pointer.Y };
            IntPtr hit = WindowFromPoint(point); if (hit == IntPtr.Zero) return false;
            IntPtr root = GetAncestor(hit, 2);
            var name = new StringBuilder(256);
            GetClassName(root != IntPtr.Zero ? root : hit, name, name.Capacity);
            return name.ToString() == "Shell_TrayWnd" || name.ToString() == "Shell_SecondaryTrayWnd";
        }
        void BeginTimerClockEdit() {
            if (engine.Running || editingTimerClock) return;
            timerResetOnce = false;
            FinishPresetEdit(true, false);
            editingTimerClock = true;
            initialTimerClock = (int)Math.Ceiling(engine.Remaining);
            FillClockFields(false, initialTimerClock);
            Find<Button>("TimerClockButton").Visibility = Visibility.Collapsed;
            Find<StackPanel>("TimerClockEditor").Visibility = Visibility.Visible;
            FocusClockField(false, Math.Min(2, clockEditField));
        }
        void FillClockFields(bool alarm, int seconds) {
            var fields = ClockFields(alarm);
            fields[0].Text = (seconds / 3600).ToString("00"); fields[1].Text = (seconds / 60 % 60).ToString("00");
            if (!alarm) fields[2].Text = (seconds % 60).ToString("00");
            foreach (var field in fields) field.BorderBrush = Brush("#678771");
        }
        bool FinishTimerClockEdit(bool save, bool stayOnInvalid) {
            if (!editingTimerClock) return true;
            var fields = ClockFields(false);
            int seconds;
            bool valid = TimerEngine.TryParseTimeFields(fields[0].Text, fields[1].Text, fields[2].Text, out seconds) && seconds >= 0 && seconds <= TimerEngine.MaxTimerSeconds;
            if (save && !valid && stayOnInvalid) {
                foreach (var field in fields) field.BorderBrush = Brush("#FFB17C");
                var error = Find<TextBlock>("TimerClockError");
                error.Text = "Choose 00:00:00 to 03:00:00. Minutes and seconds must be 0–59.";
                error.Visibility = Visibility.Visible;
                return false;
            }
            editingTimerClock = false;
            Find<StackPanel>("TimerClockEditor").Visibility = Visibility.Collapsed;
            Find<Button>("TimerClockButton").Visibility = Visibility.Visible;
            Find<TextBlock>("TimerClockError").Visibility = Visibility.Collapsed;
            if (save && valid && seconds != initialTimerClock && engine.SetTimerClock(seconds)) { Save(); Render(); }
            return true;
        }
        void BeginPresetEdit(int index) {
            timerResetOnce = false;
            FinishTimerClockEdit(true, false);
            if (editingPreset != index) {
                FinishPresetEdit(true, false);
                editingPreset = index; presetInvalid = false;
                var input = Find<TextBox>("Preset" + index + "Input");
                input.Text = engine.Preset(index).ToString(System.Globalization.CultureInfo.InvariantCulture);
                input.Visibility = Visibility.Visible;
                Find<Button>("Preset" + index + "Button").Visibility = Visibility.Collapsed;
                UpdatePresetControls();
            }
            var editor = Find<TextBox>("Preset" + index + "Input");
            editor.Focus(); editor.SelectAll();
        }
        bool FinishPresetEdit(bool save, bool stayOnInvalid) {
            if (editingPreset < 0) return true;
            int index = editingPreset, minutes;
            var input = Find<TextBox>("Preset" + index + "Input");
            bool valid = int.TryParse(input.Text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out minutes) && minutes >= 1 && minutes <= 180;
            if (save && !valid && stayOnInvalid) {
                presetInvalid = true;
                var error = Find<TextBlock>("PresetEditError");
                error.Text = "Choose a whole number from 1 to 180 minutes.";
                error.Visibility = Visibility.Visible;
                UpdatePresetControls();
                return false;
            }
            editingPreset = -1; presetInvalid = false;
            input.Visibility = Visibility.Collapsed;
            Find<Button>("Preset" + index + "Button").Visibility = Visibility.Visible;
            Find<TextBlock>("PresetEditError").Visibility = Visibility.Collapsed;
            if (save && valid && engine.Preset(index) != minutes) { engine.EditPreset(index, minutes); Save(); }
            UpdatePresetControls();
            return true;
        }
        void UpdatePresetControls() {
            for (int i = 0; i < 4; i++) {
                var button = Find<Button>("Preset" + i + "Button");
                button.Content = engine.Preset(i) + "m";
                button.ToolTip = "Select " + engine.Preset(i) + "-minute block. Double-click to start. Drag up/right to increase, down/left to decrease.";
                Find<System.Windows.Controls.Border>("Preset" + i + "Frame").BorderBrush = Brush(
                    editingPreset == i ? (presetInvalid ? "#FFB17C" : "#BEFFCB") :
                    engine.Settings.SelectedPreset == i ? "#9BFFAF" : "#294332");
                Find<Button>("EditPreset" + i + "Button").ToolTip = "Edit " + engine.Preset(i) + "-minute block";
            }
        }
        void SetAlarmInputMode(string mode) {
            FinishAlarmClockEdit(true, false);
            alarmInputMode = mode == "clock" ? "clock" : "delay";
            engine.Settings.AlarmEntryMode = alarmInputMode;
            Find<Button>("AlarmClockModeButton").BorderBrush = Brush(alarmInputMode == "clock" ? "#9BFFAF" : "#294332");
            Find<Button>("AlarmDelayModeButton").BorderBrush = Brush(alarmInputMode == "delay" ? "#9BFFAF" : "#294332");
        }
        string AlarmDraftText() {
            return alarmInputMode == "clock" ? TimerEngine.FormatAlarmTime(engine.Settings.AlarmClockSeconds) :
                TimerEngine.FormatAlarmDelay(engine.Settings.AlarmDelaySeconds);
        }
        void BeginAlarmClockEdit() {
            if (engine.AlarmArmed || editingAlarmClock) return;
            editingAlarmClock = true;
            initialAlarmClock = alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
            FillClockFields(true, initialAlarmClock);
            Find<Button>("AlarmClockButton").Visibility = Visibility.Collapsed;
            Find<StackPanel>("AlarmClockEditor").Visibility = Visibility.Visible;
            FocusClockField(true, Math.Min(1, clockEditField));
        }
        bool FinishAlarmClockEdit(bool save, bool stayOnInvalid) {
            if (!editingAlarmClock) return true;
            var fields = ClockFields(true);
            int seconds;
            bool valid = TimerEngine.TryParseTimeFields(fields[0].Text, fields[1].Text, "00", out seconds);
            if (valid && seconds / 60 == initialAlarmClock / 60 &&
                (alarmInputMode == "clock" || seconds > 0)) seconds = initialAlarmClock;
            valid = valid && (alarmInputMode == "clock" ? seconds < 86400 : seconds >= 0 && seconds <= TimerEngine.MaxAlarmDelaySeconds);
            if (save && !valid && stayOnInvalid) {
                foreach (var field in fields) field.BorderBrush = Brush("#FFB17C");
                var error = Find<TextBlock>("AlarmClockError");
                error.Text = alarmInputMode == "clock" ? "Hours must be 0–23 and minutes 0–59." :
                    "Choose a duration up to 365 days. Minutes must be 0–59.";
                error.Visibility = Visibility.Visible;
                return false;
            }
            editingAlarmClock = false;
            Find<StackPanel>("AlarmClockEditor").Visibility = Visibility.Collapsed;
            Find<Button>("AlarmClockButton").Visibility = Visibility.Visible;
            Find<TextBlock>("AlarmClockError").Visibility = Visibility.Collapsed;
            if (save && valid) {
                int previous = alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
                if (previous != seconds) {
                    if (alarmInputMode == "clock") engine.Settings.AlarmClockSeconds = seconds;
                    else engine.Settings.AlarmDelaySeconds = seconds;
                    Save(); Render();
                }
            }
            return true;
        }
        void CancelOrResetAlarm() {
            FinishAlarmClockEdit(false, false);
            if (engine.AlarmArmed) engine.CancelAlarm();
            else if (alarmInputMode == "clock") engine.Settings.AlarmClockSeconds = 0;
            else engine.Settings.AlarmDelaySeconds = 0;
            Save(); Render();
        }
        void SetAlarm() {
            if (engine.AlarmArmed || !FinishAlarmClockEdit(true, true)) return;
            if (alarmInputMode == "delay" && engine.Settings.AlarmDelaySeconds == 0) { Render(); return; }
            DateTime now = DateTime.Now, whenUtc;
            if (alarmInputMode == "clock") {
                DateTime when = now.Date.AddSeconds(engine.Settings.AlarmClockSeconds);
                if (when <= now) when = when.AddDays(1);
                whenUtc = when.ToUniversalTime();
            } else {
                whenUtc = now.ToUniversalTime().AddSeconds(engine.Settings.AlarmDelaySeconds);
            }
            engine.SetAlarm(whenUtc, alarmInputMode, now.ToUniversalTime());
            Save(); Render();
        }
        void UpdateModeView() {
            Find<Grid>("TimerPanel").Visibility = engine.Mode == "timer" ? Visibility.Visible : Visibility.Collapsed;
            Find<Grid>("StopwatchPanel").Visibility = engine.Mode == "stopwatch" ? Visibility.Visible : Visibility.Collapsed;
            Find<Grid>("AlarmPanel").Visibility = engine.Mode == "alarm" ? Visibility.Visible : Visibility.Collapsed;
            Find<StackPanel>("PresetBar").Visibility = engine.Mode == "timer" ? Visibility.Visible : Visibility.Collapsed;
            Find<UniformGrid>("TimerActions").Visibility = engine.Mode == "timer" ? Visibility.Visible : Visibility.Collapsed;
            Find<UniformGrid>("AlarmActions").Visibility = engine.Mode == "alarm" ? Visibility.Visible : Visibility.Collapsed;
            Find<UniformGrid>("AlarmModeBar").Visibility = engine.Mode == "alarm" ? Visibility.Visible : Visibility.Collapsed;
            Find<UniformGrid>("StopwatchActions").Visibility = engine.Mode == "stopwatch" ? Visibility.Visible : Visibility.Collapsed;
            Find<ComboBox>("ModeSelector").SelectedIndex = ModeIndex(engine.Mode);
        }
        static int ModeIndex(string mode) { return mode == "stopwatch" ? 1 : mode == "alarm" ? 2 : 0; }
        void RenderLaps() {
            FinishLapEdit(true, false);
            var panel = Find<StackPanel>("LapsPanel"); panel.Children.Clear();
            for (int i = 0; i < engine.Laps.Count; i++) {
                var lap = engine.Laps[i];
                var row = new Grid { Margin = new Thickness(0, 3, 0, 0) };
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                row.Children.Add(new TextBlock { Text = lap.Number.ToString("00"), Foreground = Brush("#678771"), VerticalAlignment = VerticalAlignment.Center });
                var edit = new LapEdit {
                    Lap = lap,
                    Pencil = new Button { Content = "✎", FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 10, Padding = new Thickness(1, 2, 1, 2), BorderThickness = new Thickness(0), Foreground = Brush("#678771"), ToolTip = "Edit lap name" },
                    Label = new TextBlock { Text = string.IsNullOrWhiteSpace(lap.Name) ? "Lap" : lap.Name, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), Cursor = Cursors.IBeam, ToolTip = lap.Name },
                    Input = new TextBox { MaxLength = Lap.MaxNameLength, Padding = new Thickness(3, 1, 3, 1), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed, ToolTip = "Enter to save, Esc to cancel" },
                    Error = new TextBlock { Foreground = Brush("#FFB17C"), FontSize = 10, TextWrapping = TextWrapping.Wrap, Visibility = Visibility.Collapsed }
                };
                System.Windows.Automation.AutomationProperties.SetName(edit.Pencil, "Edit lap " + (i + 1) + " name");
                System.Windows.Automation.AutomationProperties.SetName(edit.Input, "Lap " + (i + 1) + " name");
                edit.Pencil.Click += delegate { BeginLapEdit(edit); };
                edit.Label.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { BeginLapEdit(edit); e.Handled = true; };
                edit.Input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.Key == Key.Enter && activeLapEdit == edit) {
                        e.Handled = true;
                        if (FinishLapEdit(true, true)) edit.Pencil.Focus();
                    }
                };
                edit.Input.LostKeyboardFocus += delegate { if (activeLapEdit == edit) FinishLapEdit(true, false); };
                edit.Input.TextChanged += delegate { edit.Input.BorderBrush = Brush("#294332"); edit.Error.Visibility = Visibility.Collapsed; };
                Grid.SetColumn(edit.Pencil, 1); row.Children.Add(edit.Pencil);
                Grid.SetColumn(edit.Label, 2); row.Children.Add(edit.Label);
                Grid.SetColumn(edit.Input, 2); row.Children.Add(edit.Input);
                var split = new TextBlock { Text = "+" + FormatElapsed(lap.SplitSeconds), Foreground = Brush("#678771"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0) };
                Grid.SetColumn(split, 3); row.Children.Add(split);
                var total = new TextBlock { Text = FormatElapsed(lap.TotalSeconds), Foreground = Brush("#9BFFAF"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), ToolTip = "Elapsed since start" };
                Grid.SetColumn(total, 4); row.Children.Add(total);
                var delete = new Button { Content = "×", FontSize = 14, Width = 22, Height = 22, Padding = new Thickness(0), BorderThickness = new Thickness(0), Foreground = Brush("#678771"), ToolTip = "Delete lap" };
                System.Windows.Automation.AutomationProperties.SetName(delete, "Delete lap " + lap.Number.ToString("00"));
                delete.Click += delegate { DeleteLap(lap); };
                Grid.SetColumn(delete, 5); row.Children.Add(delete);
                Grid.SetRow(edit.Error, 1); Grid.SetColumn(edit.Error, 2); Grid.SetColumnSpan(edit.Error, 3); row.Children.Add(edit.Error);
                panel.Children.Add(row);
            }
        }
        void DeleteLap(Lap lap) {
            FinishLapEdit(activeLapEdit == null || activeLapEdit.Lap != lap, false);
            if (!engine.DeleteLap(lap)) return;
            Save(); RenderLaps(); Render();
        }
        static string FormatElapsed(double seconds) {
            long total = (long)Math.Max(0, seconds);
            return string.Format("{0:00}:{1:00}:{2:00}", total / 3600, (total / 60) % 60, total % 60);
        }
        void BeginLapEdit(LapEdit edit) {
            if (activeLapEdit != edit) {
                FinishLapEdit(true, false);
                activeLapEdit = edit;
                edit.Input.Text = edit.Lap.Name ?? "";
                edit.Label.Visibility = Visibility.Collapsed;
                edit.Input.Visibility = Visibility.Visible;
            }
            edit.Input.Focus(); edit.Input.SelectAll();
        }
        bool FinishLapEdit(bool save, bool stayOnInvalid) {
            var edit = activeLapEdit;
            if (edit == null) return true;
            string name = edit.Input.Text.Trim();
            if (save && stayOnInvalid && (name.Length == 0 || name.Length > Lap.MaxNameLength)) {
                edit.Input.BorderBrush = Brush("#FFB17C");
                edit.Error.Text = "Enter a name of 1 to " + Lap.MaxNameLength + " characters.";
                edit.Error.Visibility = Visibility.Visible;
                return false;
            }
            activeLapEdit = null;
            if (save && !string.Equals(edit.Lap.Name, name, StringComparison.Ordinal) && engine.RenameLap(edit.Lap, name)) Save();
            edit.Label.Text = string.IsNullOrWhiteSpace(edit.Lap.Name) ? "Lap" : edit.Lap.Name;
            edit.Label.ToolTip = edit.Lap.Name;
            edit.Input.Visibility = Visibility.Collapsed;
            edit.Error.Visibility = Visibility.Collapsed;
            edit.Label.Visibility = Visibility.Visible;
            return true;
        }
        void SaveSession() {
            FinishLapEdit(true, false);
            var dialog = new Forms.SaveFileDialog { Title = "Save stopwatch session", Filter = "Text files (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true, FileName = "NullHour-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt", InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) };
            if (dialog.ShowDialog() != Forms.DialogResult.OK) return;
            try {
                var lines = new System.Collections.Generic.List<string>();
                lines.Add("null:hour STOPWATCH SESSION");
                lines.Add("Date  " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
                lines.Add("Elapsed " + FormatElapsed(engine.StopwatchElapsed(DateTime.UtcNow)));
                lines.Add("Laps  " + engine.Laps.Count);
                foreach (var lap in engine.Laps) lines.Add(string.Format("{0} | split +{1} | elapsed {2}", lap.Name, FormatElapsed(lap.SplitSeconds), FormatElapsed(lap.TotalSeconds)));
                File.WriteAllText(dialog.FileName, string.Join(Environment.NewLine, lines) + Environment.NewLine, new System.Text.UTF8Encoding(false));
                SetStatus("Session saved");
            } catch (Exception ex) { System.Windows.MessageBox.Show("The session could not be saved.\n\n" + ex.Message, AppIdentity.Brand, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
        void UpdatePin() {
            var button = Find<Button>("PinButton");
            button.Content = window.Topmost ? "LOCKED" : "LOCK";
            button.ToolTip = window.Topmost ? "Stay on top is on. Click to turn off." : "Stay on top is off. Click to turn on.";
            button.BorderThickness = new Thickness(window.Topmost ? 1 : 0);
            System.Windows.Automation.AutomationProperties.SetName(button, "Stay on top " + (window.Topmost ? "on" : "off"));
        }
        void DockWindow() {
            if (window.WindowState != WindowState.Normal) return;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) return;
            var monitor = Forms.Screen.AllScreens.FirstOrDefault(s => s.DeviceName == restoreMonitor) ?? Forms.Screen.FromHandle(hwnd);
            NativeRect bounds;
            if (!GetWindowRect(hwnd, out bounds)) return;
            var point = DesktopIntegration.BottomRight(monitor.WorkingArea, bounds.Right - bounds.Left, bounds.Bottom - bounds.Top);
            // Screen rectangles and SetWindowPos both use native pixels, including negative monitor coordinates.
            if (SetWindowPos(hwnd, IntPtr.Zero, point.X, point.Y, 0, 0, 0x0001 | 0x0004 | 0x0010)) restoreMonitor = null;
        }
        IntPtr Hook(IntPtr hwnd, int msg, IntPtr wparam, IntPtr lparam, ref bool handled) {
            if (msg == 0x0232 && windowSizeChanged) Save(); // End of a window move or resize.
            if ((msg == 0x0112 && (wparam.ToInt64() & 0xFFF0) == 0xF120) ||
                (msg == 0x0006 && (wparam.ToInt64() & 0xFFFF) != 0 && (window.WindowState == WindowState.Minimized || !window.IsVisible))) {
                CaptureRestoreMonitor(false);
                window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate { SelectPreferredMode(); DockWindow(); }));
            }
            if (msg == 0x007E || msg == 0x001A) window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(DockWindow));
            return IntPtr.Zero;
        }
        void CreateTaskbar() {
            var info = new TaskbarItemInfo();
            thumbPlay = new ThumbButtonInfo { Description = "Start / pause", ImageSource = Glyph("▶") };
            thumbPlay.Click += delegate { ToggleActive(); };
            info.ThumbButtonInfos.Add(thumbPlay); window.TaskbarItemInfo = info;
        }
        ImageSource Glyph(string text) {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen()) dc.DrawText(new FormattedText(text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Consolas"), 18, Brush("#9BFFAF"), 1.0), new Point(0, 0));
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap(24, 24, 96, 96, PixelFormats.Pbgra32); bitmap.Render(visual); bitmap.Freeze(); return bitmap;
        }
        void CreateTray() {
            tray = new Forms.NotifyIcon { Visible = true, Text = AppIdentity.Brand };
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open null:hour", null, delegate { Show(); });
            trayPlay = (Forms.ToolStripMenuItem)menu.Items.Add("Start", null, delegate { ToggleActive(); });
            menu.Items.Add("Reset Timer block", null, delegate { ResetTimer(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Quit", null, delegate { Quit(); });
            tray.ContextMenuStrip = menu;
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Show(); };
            tray.BalloonTipClicked += delegate { Show(); };
            UpdateIcon(25);
        }
        void UpdateIcon(int minutes) {
            if (minutes == iconMinute) return;
            iconMinute = minutes;
            using (var bitmap = new Drawing.Bitmap(32, 32)) {
                using (var graphics = Drawing.Graphics.FromImage(bitmap)) {
                    graphics.Clear(Drawing.Color.Black);
                    using (var pen = new Drawing.Pen(Drawing.Color.FromArgb(110, 220, 140), 2)) graphics.DrawRectangle(pen, 1, 1, 29, 29);
                    using (var font = new Drawing.Font("Consolas", minutes > 99 ? 13 : 17, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel))
                    using (var brush = new Drawing.SolidBrush(Drawing.Color.FromArgb(155, 255, 175)))
                    using (var format = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center }) graphics.DrawString(minutes.ToString(), font, brush, new Drawing.RectangleF(0, 0, 32, 32), format);
                }
                var native = bitmap.GetHicon();
                try {
                    var previous = tray.Icon;
                    using (var borrowed = Drawing.Icon.FromHandle(native)) tray.Icon = (Drawing.Icon)borrowed.Clone();
                    if (previous != null) previous.Dispose();
                    if (window.Icon == null) window.Icon = Imaging.CreateBitmapSourceFromHIcon(native, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                } finally { DestroyIcon(native); }
            }
        }
        void Tick(bool processCommands) {
            if (processCommands && shutdown != null && shutdown.WaitOne(0)) { Quit(); return; }
            if (processCommands && signal != null && signal.WaitOne(0)) Show();
            CompleteIfNeeded(); CompleteAlarm(); Render();
            if ((DateTime.UtcNow - savedAt).TotalSeconds >= 10) Save();
            var glitch = engine.Mode == "stopwatch" ? Find<TextBlock>("StopwatchGlitchText") : Find<TextBlock>("GlitchText");
            Find<TextBlock>("GlitchText").Opacity = 0; Find<TextBlock>("StopwatchGlitchText").Opacity = 0;
            if (engine.Settings.Effects && window.IsVisible && (DateTime.UtcNow - glitchedAt).TotalSeconds > 9 && random.Next(8) == 0) { glitch.Opacity = 0.3; glitchedAt = DateTime.UtcNow; }
        }
        void Quit() { if (quitting) return; quitting = true; window.Close(); }
        void CompleteIfNeeded() {
            bool completed = engine.Tick(DateTime.UtcNow);
            if (!completed) return;
            Save();
            tray.ShowBalloonTip(8000, "null:hour / Timer block complete", "Your time block is complete.", Forms.ToolTipIcon.Info);
            if (engine.Settings.Sound) System.Media.SystemSounds.Asterisk.Play();
        }
        void CompleteAlarm() {
            if (!engine.TickAlarm(DateTime.UtcNow)) return;
            Save();
            string kind = engine.AlarmKind == "clock" ? "Alarm time reached" : "Alarm countdown finished";
            tray.ShowBalloonTip(10000, "null:hour / " + kind, "Your alarm is ringing.", Forms.ToolTipIcon.Info);
            if (engine.Settings.Sound) { System.Media.SystemSounds.Exclamation.Play(); System.Media.SystemSounds.Asterisk.Play(); }
        }
        void Render() {
            DateTime now = DateTime.UtcNow;
            int seconds = (int)Math.Ceiling(engine.Remaining);
            string timerClock = TimerEngine.FormatTimerClock(seconds);
            double stopwatchElapsed = engine.StopwatchElapsed(now);
            string stopwatchClock = FormatElapsed(stopwatchElapsed);
            string alarmClock = engine.AlarmArmed ? FormatElapsed(Math.Ceiling(engine.AlarmRemaining(now))) : "--:--";
            Find<TextBlock>("TimerText").Text = timerClock; Find<TextBlock>("GlitchText").Text = timerClock;
            var clockButton = Find<Button>("TimerClockButton");
            clockButton.IsEnabled = !engine.Running;
            clockButton.ToolTip = engine.Running ? "Pause to edit the Timer clock" : "Drag hours, minutes or seconds up/right to increase, down/left to decrease. Click to type.";
            Find<TextBlock>("StopwatchText").Text = stopwatchClock; Find<TextBlock>("StopwatchGlitchText").Text = stopwatchClock;
            var alarmText = Find<TextBlock>("AlarmClockText");
            string alarmDisplay = engine.AlarmArmed ? alarmClock : AlarmDraftText();
            alarmText.Text = alarmDisplay;
            var selector = Find<ComboBox>("ModeSelector");
            ((ComboBoxItem)selector.Items[0]).Content = "TIMER://" + (seconds > 0 ? timerClock : "NULL");
            ((ComboBoxItem)selector.Items[1]).Content = "STOPWATCH://" + (stopwatchElapsed >= 1 ? stopwatchClock : "NULL");
            double alarmSeconds = engine.AlarmArmed ? engine.AlarmRemaining(now) :
                alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
            ((ComboBoxItem)selector.Items[2]).Content = "ALARM://" + (alarmSeconds > 0 ? alarmDisplay : "NULL");
            alarmText.FontSize = alarmDisplay.Length > 8 ? 44 : 64;
            var alarmButton = Find<Button>("AlarmClockButton");
            alarmButton.IsEnabled = !engine.AlarmArmed;
            alarmButton.ToolTip = engine.AlarmArmed ? "Cancel the alarm to edit it" : "Drag hours or minutes. Click to edit, double-click to set the alarm.";
            Find<Button>("AlarmClockModeButton").IsEnabled = !engine.AlarmArmed;
            Find<Button>("AlarmDelayModeButton").IsEnabled = !engine.AlarmArmed;
            Find<Button>("SetAlarmButton").IsEnabled = !engine.AlarmArmed && (alarmInputMode == "clock" || engine.Settings.AlarmDelaySeconds > 0 || editingAlarmClock);
            var cancelOrReset = Find<Button>("CancelAlarmButton");
            cancelOrReset.IsEnabled = true;
            cancelOrReset.Content = engine.AlarmArmed ? "CANCEL" : "RESET";
            cancelOrReset.ToolTip = engine.AlarmArmed ? "Cancel the current alarm" : "Reset the selected alarm clock to zero";
            Find<TextBlock>("AlarmStatusLabel").Text = engine.AlarmArmed ? "ALARM SET / " +
                engine.AlarmDeadline.ToLocalTime().ToString("ddd hh:mm tt", System.Globalization.CultureInfo.InvariantCulture) : "NO ALARM SET";
            bool ready = !engine.Running && Math.Abs(engine.Remaining - engine.Duration) < 0.5;
            Find<Button>("TimerPlayButton").Content = engine.Running ? "Ⅱ  PAUSE" : ready ? "▶  START" : "▶  RESUME";
            Find<Button>("TimerPlayButton").IsEnabled = engine.Duration > 0 || editingTimerClock;
            Find<Button>("StopwatchPlayButton").Content = engine.StopwatchRunning ? "■  STOP" : stopwatchElapsed > 0.5 ? "▶  RESUME" : "▶  START";
            double progress = engine.Duration > 0 ? Math.Max(0, Math.Min(1, 1 - engine.Remaining / engine.Duration)) : 0;
            int blocks = (int)(progress * 24);
            Find<TextBlock>("TimerProgress").Text = "[" + new string('█', blocks) + new string('░', 24 - blocks) + "]";
            double alarmProgress = engine.AlarmArmed && engine.AlarmDuration > 0 ? Math.Max(0, Math.Min(1, 1 - engine.AlarmRemaining(DateTime.UtcNow) / engine.AlarmDuration)) : 0;
            int alarmBlocks = (int)(alarmProgress * 24);
            Find<TextBlock>("AlarmProgress").Text = "[" + new string('█', alarmBlocks) + new string('░', 24 - alarmBlocks) + "]";
            Find<Button>("LapButton").IsEnabled = engine.StopwatchRunning;
            UpdatePresetControls();
            var preview = new System.Collections.Generic.List<string>();
            if (engine.Running) preview.Add("TIMER " + timerClock);
            if (engine.StopwatchRunning) preview.Add("STOPWATCH " + stopwatchClock);
            if (engine.AlarmArmed) preview.Add("ALARM " + alarmClock);
            string previewSummary = preview.Count == 0 ? "null:hour" : string.Join(" / ", preview);
            window.Title = previewSummary;
            string traySummary = previewSummary.Length <= 63 ? previewSummary : previewSummary.Replace(" / ", " ");
            tray.Text = traySummary.Substring(0, Math.Min(63, traySummary.Length));
            bool activeRunning = engine.Mode == "stopwatch" ? engine.StopwatchRunning : engine.Mode == "timer" && engine.Running;
            trayPlay.Text = engine.Mode == "alarm" ? "Alarm mode" : activeRunning ? (engine.Mode == "stopwatch" ? "Stop" : "Pause") : "Start / resume";
            trayPlay.Enabled = engine.Mode == "stopwatch" || (engine.Mode == "timer" && engine.Duration > 0);
            UpdateIcon((int)Math.Ceiling((engine.Mode == "stopwatch" ? stopwatchElapsed : engine.Mode == "alarm" ? engine.AlarmRemaining(DateTime.UtcNow) : engine.Remaining) / 60));
            if (window.TaskbarItemInfo != null) {
                bool alarmProgressVisible = engine.Mode == "alarm" && engine.AlarmArmed;
                double taskbarProgress = engine.Mode == "timer" ? progress : alarmProgressVisible ? alarmProgress : 0;
                window.TaskbarItemInfo.ProgressState = engine.Mode == "stopwatch" || (engine.Mode == "alarm" && !engine.AlarmArmed) ? TaskbarItemProgressState.None : activeRunning || alarmProgressVisible ? TaskbarItemProgressState.Normal : ready ? TaskbarItemProgressState.None : TaskbarItemProgressState.Paused;
                window.TaskbarItemInfo.ProgressValue = taskbarProgress;
                window.TaskbarItemInfo.Description = previewSummary;
            }
        }
        static SolidColorBrush Brush(string color) { var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush; }
        void SetStatus(string message) {
            string status = persistenceError ?? message;
            if (tray != null) { string label = "null:hour / " + status; tray.Text = label.Substring(0, Math.Min(63, label.Length)); }
        }
        void ApplyDisplay() {
            Find<Grid>("MainContent").Opacity = engine.Settings.Brightness;
            Find<System.Windows.Controls.Border>("Overlay").Opacity = engine.Settings.Brightness;
            var glow = engine.Settings.Effects ? new System.Windows.Media.Effects.DropShadowEffect { Color = (Color)ColorConverter.ConvertFromString("#59FF8D"), BlurRadius = 22, ShadowDepth = 0, Opacity = 0.23 } : null;
            Find<TextBlock>("TimerText").Effect = glow;
            Find<TextBlock>("StopwatchText").Effect = glow;
        }
        void OpenSettings() {
            FinishAlarmClockEdit(true, false); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishLapEdit(true, false);
            loading = true;
            Find<TextBlock>("OverlayTitle").Text = "SYSTEM CONFIG";
            Find<StackPanel>("ConfigPanel").Visibility = Visibility.Visible;
            Find<Button>("SaveButton").Visibility = Visibility.Visible;
            Find<CheckBox>("SoundCheck").IsChecked = engine.Settings.Sound; Find<CheckBox>("EffectsCheck").IsChecked = engine.Settings.Effects;
            Find<CheckBox>("WindowSizeCheck").IsChecked = engine.Settings.WindowSizeUnlocked;
            Find<ComboBox>("StartupModeSelector").SelectedValue = engine.Settings.StartupMode;
            Find<Slider>("BrightnessSlider").Value = engine.Settings.Brightness;
            Find<Slider>("DragSensitivitySlider").Value = engine.Settings.DragSensitivity;
            try { Find<CheckBox>("StartupCheck").IsChecked = DesktopIntegration.StartupEnabled(executable); }
            catch { Find<CheckBox>("StartupCheck").IsChecked = false; }
            Find<TextBlock>("ConfigError").Text = "";
            Find<System.Windows.Controls.Border>("Overlay").Visibility = Visibility.Visible;
            Find<Grid>("MainContent").Visibility = Visibility.Hidden;
            loading = false;
        }
        void SaveSettings() {
            if (loading) return;
            try { DesktopIntegration.SetStartup(executable, Find<CheckBox>("StartupCheck").IsChecked == true); engine.Settings.StartupConfigured = true; }
            catch { Find<TextBlock>("ConfigError").Text = "Could not update Windows startup. Your config has not been saved."; return; }
            engine.Settings.Sound = Find<CheckBox>("SoundCheck").IsChecked == true; engine.Settings.Effects = Find<CheckBox>("EffectsCheck").IsChecked == true;
            engine.Settings.Brightness = Find<Slider>("BrightnessSlider").Value;
            engine.Settings.DragSensitivity = Find<Slider>("DragSensitivitySlider").Value;
            engine.Settings.StartupMode = Find<ComboBox>("StartupModeSelector").SelectedValue as string ?? "timer";
            bool unlocked = Find<CheckBox>("WindowSizeCheck").IsChecked == true;
            if (engine.Settings.WindowSizeUnlocked != unlocked) {
                engine.Settings.WindowSizeUnlocked = unlocked;
                ApplyWindowSizing();
                window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(DockWindow));
            }
            ApplyDisplay(); Save(); CloseOverlay(); Render();
        }
        void ApplyWindowSizing() {
            bool unlocked = engine.Settings.WindowSizeUnlocked;
            double width = unlocked ? engine.Settings.WindowWidth : Settings.DefaultWindowWidth;
            double height = unlocked ? engine.Settings.WindowHeight : Settings.DefaultWindowHeight;
            applyingWindowSizing = true;
            try {
                window.ResizeMode = unlocked ? ResizeMode.CanResizeWithGrip : ResizeMode.NoResize;
                var chrome = WindowChrome.GetWindowChrome(window);
                if (chrome != null) chrome.ResizeBorderThickness = new Thickness(unlocked ? 8 : 0);
                window.Width = width; window.Height = height;
            } finally { applyingWindowSizing = false; }
        }
        void CloseOverlay() { Find<System.Windows.Controls.Border>("Overlay").Visibility = Visibility.Collapsed; Find<Grid>("MainContent").Visibility = Visibility.Visible; }
        TimerEngine ReadState() {
            string path = Path.Combine(directory, "state.json");
            if (!File.Exists(path)) { var fresh = new TimerEngine(); fresh.Normalize(); return fresh; }
            try {
                using (var file = File.OpenRead(path)) {
                    var state = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file);
                    state.Normalize(); return state;
                }
            } catch {
                try { File.Copy(path, path + ".corrupt-" + DateTime.Now.ToString("yyyyMMddHHmmss"), false); } catch { }
                persistenceError = "Saved state unreadable / started fresh";
                var fresh = new TimerEngine(); fresh.Normalize(); return fresh;
            }
        }
        void Save() {
            try {
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, "state.json"), temp = path + ".tmp";
                using (var file = File.Create(temp)) new DataContractJsonSerializer(typeof(TimerEngine)).WriteObject(file, engine);
                if (File.Exists(path)) File.Replace(temp, path, path + ".bak"); else File.Move(temp, path);
                persistenceError = null; windowSizeChanged = false;
            } catch { persistenceError = "Save failed / check disk access"; SetStatus(persistenceError); }
            savedAt = DateTime.UtcNow;
        }
    }
}
