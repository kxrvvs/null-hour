using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;

namespace NullHour.Tests {
    class InlineEditorTests {
        sealed class TestPresentationSource : PresentationSource {
            public override Visual RootVisual { get; set; }
            public override bool IsDisposed { get { return false; } }
            protected override CompositionTarget GetCompositionTargetCore() { return null; }
        }
        static int checks;
        static void Check(bool condition, string message) {
            checks++;
            if (!condition) throw new Exception(message);
        }
        static void SetField(object target, string name, object value) {
            target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        }
        static object Call(object target, string name, params object[] args) {
            return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
        }
        static Button Pencil(Grid row) { return row.Children.OfType<Button>().Single(button => Grid.GetColumn(button) == 1); }
        static Button DeleteButton(Grid row) { return row.Children.OfType<Button>().Single(button => Grid.GetColumn(button) == 5); }
        static TextBox Input(Grid row) { return row.Children.OfType<TextBox>().Single(); }
        static TextBlock Label(Grid row) { return row.Children.OfType<TextBlock>().Single(t => Grid.GetColumn(t) == 2 && Grid.GetRow(t) == 0); }
        static void Click(Button button) { button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); }
        static void ClickName(TextBlock label) {
            label.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        }
        static void KeyPress(TextBox input, Key key) {
            var args = new KeyEventArgs(Keyboard.PrimaryDevice, new TestPresentationSource(), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            input.RaiseEvent(args);
        }
        static T Named<T>(Window window, string name) where T : class { return window.FindName(name) as T; }
        static void MouseDown(UIElement element) {
            element.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent });
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);
        static void TestMonitorDocking(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory);
            SetField(desktop, "window", window);
            try {
                // Create the native handle without showing a window or moving the user's pointer.
                IntPtr handle = new WindowInteropHelper(window).EnsureHandle();
                foreach (var monitor in System.Windows.Forms.Screen.AllScreens) {
                    var bounds = monitor.Bounds; var work = monitor.WorkingArea;
                    System.Drawing.Point pointer;
                    if (work.Bottom < bounds.Bottom) pointer = new System.Drawing.Point(bounds.Left + bounds.Width / 2, work.Bottom + (bounds.Bottom - work.Bottom) / 2);
                    else if (work.Top > bounds.Top) pointer = new System.Drawing.Point(bounds.Left + bounds.Width / 2, bounds.Top + (work.Top - bounds.Top) / 2);
                    else if (work.Left > bounds.Left) pointer = new System.Drawing.Point(bounds.Left + (work.Left - bounds.Left) / 2, bounds.Top + bounds.Height / 2);
                    else if (work.Right < bounds.Right) pointer = new System.Drawing.Point(work.Right + (bounds.Right - work.Right) / 2, bounds.Top + bounds.Height / 2);
                    else pointer = new System.Drawing.Point(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
                    bool taskbarAvailable = (bool)Call(desktop, "IsTaskbarAtPoint", pointer);
                    if (work != bounds) Check(taskbarAvailable, "The taskbar can be identified on " + monitor.DeviceName);
                    Call(desktop, "CaptureRestoreMonitorAtPoint", pointer, !taskbarAvailable);
                    Call(desktop, "DockWindow");
                    NativeRect actual;
                    Check(GetWindowRect(handle, out actual) && actual.Right == work.Right && actual.Bottom == work.Bottom,
                        "Restoring docks above the selected taskbar on " + monitor.DeviceName);
                    Check(!window.IsVisible, "Monitor checks leave the window hidden");
                }
            } finally { window.Close(); }
        }
        static void TestInteractionsAndLayout(string markup, string directory, string renderDirectory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory);
            var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var trayPlay = new System.Windows.Forms.ToolStripMenuItem()) {
                SetField(desktop, "tray", tray); SetField(desktop, "trayPlay", trayPlay);
                Call(desktop, "Wire"); Call(desktop, "Render");
                var button = Named<Button>(window, "TimerClockButton");
                Click(button); TimeFields(window, false, "00", "03", "20"); MouseDown(Field(window, false, "Minutes"));
                Check(Editor(window, false).Visibility == Visibility.Visible, "Clicking inside a timer field keeps editing active");
                MouseDown(Named<TextBlock>(window, "TimerClockLabel"));
                Check(Editor(window, false).Visibility == Visibility.Collapsed && engine.Remaining == 200, "Clicking non-focusable text commits the clock");
                Click(Named<Button>(window, "EditPreset0Button"));
                var presetInput = Named<TextBox>(window, "Preset0Input"); presetInput.Text = "35";
                MouseDown(Named<Border>(window, "Preset0Frame"));
                Check(presetInput.Visibility == Visibility.Visible, "Clicking within a preset keeps its editor active");
                MouseDown(Named<Grid>(window, "MainContent"));
                Check(presetInput.Visibility == Visibility.Collapsed && engine.Preset(0) == 35, "Clicking blank space commits the preset");
                Click(button); TimeFields(window, false, "invalid", "00", "00"); MouseDown(Named<Grid>(window, "MainContent"));
                Check(Editor(window, false).Visibility == Visibility.Collapsed && engine.Remaining == 200, "Clicking away from invalid fields restores the clock");
                Call(desktop, "StartClockDrag", button, false, 1, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(100, 88));
                Check(engine.Remaining == 320, "Vertical dragging changes the chosen timer unit");
                Call(desktop, "UpdateClockDrag", new Point(100, 100));
                Check(engine.Remaining == 200, "Returning to the origin restores the clock");
                Call(desktop, "FinishClockDrag");
                Call(desktop, "StartClockDrag", button, false, 2, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(88, 100)); Call(desktop, "FinishClockDrag");
                Check(engine.Remaining == 198, "Dragging left lowers timer seconds");
                var preset = Named<Button>(window, "Preset0Button");
                Call(desktop, "StartPresetDrag", preset, 0, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(112, 100)); Call(desktop, "FinishClockDrag");
                Check(engine.Preset(0) == 37, "Dragging a preset right raises its minutes");
                engine.Settings.DragSensitivity = 1;
                Call(desktop, "StartPresetDrag", preset, 0, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(112, 100)); Call(desktop, "FinishClockDrag");
                Check(engine.Preset(0) == 37, "Slow sensitivity requires more movement");
                engine.Settings.DragSensitivity = 10;
                Call(desktop, "StartClockDrag", button, false, 2, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(112, 100)); Call(desktop, "FinishClockDrag");
                Check(engine.Remaining == 202, "Fast sensitivity applies to the main clock");
                Call(desktop, "StartPresetDrag", preset, 0, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(100, 112)); Call(desktop, "FinishClockDrag");
                Check(engine.Preset(0) == 33, "The same sensitivity applies to preset dragging");
                using (var file = File.OpenRead(Path.Combine(directory, "state.json"))) {
                    var saved = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file);
                    Check(saved.Settings.DragSensitivity == 10 && saved.Preset(0) == 33, "Dragged values and sensitivity persist");
                }
                engine.Toggle(DateTime.UtcNow); var deadline = engine.Deadline;
                Call(desktop, "StartClockDrag", button, false, 2, new Point(100, 100)); Call(desktop, "UpdateClockDrag", new Point(112, 100));
                Check(engine.Running && engine.Deadline == deadline, "Running timers reject main clock dragging");
                Call(desktop, "StartPresetDrag", preset, 0, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(112, 100)); Call(desktop, "FinishClockDrag");
                Check(engine.Running && engine.Deadline == deadline && engine.Preset(0) == 37, "Preset dragging preserves an active countdown");
                engine.ResetTimer();
                var alarmButton = Named<Button>(window, "AlarmClockButton");
                engine.Settings.AlarmClockSeconds = 23 * 3600;
                Call(desktop, "StartClockDrag", alarmButton, true, 0, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(106, 100)); Call(desktop, "FinishClockDrag");
                Check(engine.Settings.AlarmClockSeconds == 3600 && !engine.AlarmArmed, "Horizontal alarm dragging uses global sensitivity and wraps midnight");
                Call(desktop, "SetAlarmInputMode", "delay");
                Call(desktop, "StartClockDrag", alarmButton, true, 1, new Point(100, 100));
                Call(desktop, "UpdateClockDrag", new Point(100, 94)); Call(desktop, "FinishClockDrag");
                Check(engine.Settings.AlarmDelaySeconds == 120, "Vertical alarm dragging shares the sensitivity setting");
                var stopwatch = Named<Button>(window, "StopwatchClockButton");
                DoubleClick(stopwatch);
                Check(engine.StopwatchRunning, "Double-clicking the stopwatch display starts it");
                DoubleClick(stopwatch);
                Check(engine.StopwatchRunning, "Double-clicking a running stopwatch keeps it running");
                engine.ToggleStopwatch(DateTime.UtcNow);
                Click(Named<Button>(window, "StopwatchPlayButton")); DoubleClick(Named<Button>(window, "StopwatchPlayButton"));
                Check(engine.StopwatchRunning, "Double-clicking stopwatch Start does not pause it again");
                Call(desktop, "Render");
                Check((string)Named<Button>(window, "StopwatchPlayButton").Content == "■  STOP", "Running stopwatch shows Stop");
                engine.ResetStopwatch();
                Check((string)Named<Button>(window, "PinButton").Content == "LOCK", "Unlocked window shows Lock");
                Click(Named<Button>(window, "PinButton"));
                Check((string)Named<Button>(window, "PinButton").Content == "LOCKED" && window.Topmost, "Locked window stays on top");
                Click(Named<Button>(window, "PinButton"));
                engine.Settings.DragSensitivity = 8; Call(desktop, "OpenSettings");
                Check(Named<Slider>(window, "DragSensitivitySlider").Value == 8, "Configuration displays the saved drag sensitivity");
                Call(desktop, "CloseOverlay");
                Call(desktop, "SetAlarmInputMode", "clock");
                engine.Settings.AlarmClockSeconds = 9 * 3600;
                engine.StopwatchElapsedBefore = 65;
                var root = (FrameworkElement)window.Content;
                var selector = Named<ComboBox>(window, "ModeSelector");
                string[] clocks = { "TimerText", "StopwatchText", "AlarmClockText" };
                string[] buttons = { "TimerPlayButton", "StopwatchPlayButton", "SetAlarmButton" };
                foreach (Size size in new[] { new Size(380, 390), new Size(380, 510), new Size(420, 510), new Size(600, 700) }) {
                    double clockY = 0, timerActionY = 0, presetWidth = 0;
                    for (int i = 0; i < 3; i++) {
                        selector.SelectedIndex = i;
                        Call(desktop, "Render");
                        root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                        var title = selector.TransformToAncestor(root).TransformBounds(new Rect(selector.RenderSize));
                        var windowButtons = Named<StackPanel>(window, "WindowButtons");
                        var controls = windowButtons.TransformToAncestor(root).TransformBounds(new Rect(windowButtons.RenderSize));
                        var appTitle = Named<TextBlock>(window, "AppTitle");
                        var appTitleBounds = appTitle.TransformToAncestor(root).TransformBounds(new Rect(appTitle.RenderSize));
                        Check(title.Top >= appTitleBounds.Bottom && title.Right <= size.Width && controls.Right <= size.Width,
                            "Mode dropdown fits beneath the restored app title at " + size);
                        var clock = Named<TextBlock>(window, clocks[i]);
                        var action = Named<Button>(window, buttons[i]);
                        double actualClockY = clock.TransformToAncestor(root).Transform(new Point()).Y;
                        double actualActionY = action.TransformToAncestor(root).Transform(new Point()).Y;
                        if (i == 0) {
                            clockY = actualClockY; timerActionY = actualActionY;
                            presetWidth = Named<Border>(window, "Preset0Frame").ActualWidth;
                        }
                        Check(Math.Abs(actualClockY - clockY) < 1, "Clocks align across modes at " + size);
                        if (i == 2) {
                            Check(Math.Abs(actualActionY - timerActionY) < 1, "Alarm actions align with Timer actions at " + size);
                            var mode = Named<Button>(window, "AlarmClockModeButton");
                            Check(mode.TransformToAncestor(root).Transform(new Point()).Y > actualActionY + action.ActualHeight,
                                "Alarm mode buttons sit below Set and Cancel at " + size);
                        }
                        var content = Named<Grid>(window, "MainContent");
                        var contentTop = content.TransformToAncestor(root).Transform(new Point());
                        double bottom = contentTop.Y + content.ActualHeight;
                        string[] bottomControls = i == 0 ? new[] { "Preset0Frame", "Preset1Frame", "Preset2Frame", "Preset3Frame" } :
                            i == 1 ? new[] { "StopwatchPlayButton", "LapButton", "StopwatchResetButton", "SaveSessionButton" } :
                            new[] { "AlarmClockModeButton", "AlarmDelayModeButton" };
                        double firstWidth = Named<FrameworkElement>(window, bottomControls[0]).ActualWidth;
                        for (int j = 0; j < bottomControls.Length; j++) {
                            var control = Named<FrameworkElement>(window, bottomControls[j]);
                            var point = control.TransformToAncestor(root).Transform(new Point());
                            Check(Math.Abs(point.Y + control.ActualHeight - bottom) < 0.1 && Math.Abs(control.ActualHeight - 36) < 0.1,
                                "Bottom controls share the page bottom and height at " + size);
                            Check(Math.Abs(control.ActualWidth - firstWidth) < 0.1, "Buttons share equal widths within each row at " + size);
                            if (j == 0) Check(Math.Abs(point.X - contentTop.X) < 0.1, "Button rows start at the page left edge");
                            if (j == bottomControls.Length - 1) Check(Math.Abs(point.X + control.ActualWidth - contentTop.X - content.ActualWidth) < 0.1,
                                "Button rows end at the page right edge");
                        }
                        if (i == 1) Check(Math.Abs(firstWidth - presetWidth) < 0.1, "Stopwatch actions match Timer preset widths");
                        if (i != 1) {
                            var secondary = Named<Button>(window, i == 0 ? "TimerResetButton" : "CancelAlarmButton");
                            Check(Math.Abs(action.ActualWidth - secondary.ActualWidth) < 0.1 && Math.Abs(action.ActualHeight - 36) < 0.1,
                                "Main actions use matching sizes");
                        }
                        var position = action.TransformToAncestor(root).Transform(new Point());
                        Check(position.Y + action.ActualHeight < size.Height && position.X >= 0,
                            "Actions stay inside the page at " + size);
                        if (renderDirectory != null && size.Height == 510 && size.Width <= 420) {
                            Directory.CreateDirectory(renderDirectory);
                            SavePreview(root, size, Path.Combine(renderDirectory, "mode-" + i + "-" + size.Width + ".png"));
                            if (i != 1) {
                                Click(Named<Button>(window, i == 0 ? "TimerClockButton" : "AlarmClockButton"));
                                root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                                SavePreview(root, size, Path.Combine(renderDirectory, "editor-" + i + "-" + size.Width + ".png"));
                                KeyPress(Field(window, i == 2, "Hours"), Key.Escape);
                            }
                        }
                    }
                }
            }
        }
        static void SavePreview(FrameworkElement root, Size size, string path) {
            var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
            encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using (var file = File.Create(path)) encoder.Save(file);
        }
        static TextBox Field(Window window, bool alarm, string unit) { return Named<TextBox>(window, (alarm ? "Alarm" : "Timer") + unit + "Input"); }
        static StackPanel Editor(Window window, bool alarm) { return Named<StackPanel>(window, alarm ? "AlarmClockEditor" : "TimerClockEditor"); }
        static void TimeFields(Window window, bool alarm, string hours, string minutes, string seconds) {
            Field(window, alarm, "Hours").Text = hours; Field(window, alarm, "Minutes").Text = minutes;
            if (!alarm) Field(window, false, "Seconds").Text = seconds;
        }
        static void DoubleClick(UIElement area) {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
            typeof(MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true).Invoke(args, new object[] { 2 });
            area.RaiseEvent(args);
        }
        static void TestAlarmClock(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var trayPlay = new System.Windows.Forms.ToolStripMenuItem()) {
                SetField(desktop, "tray", tray); SetField(desktop, "trayPlay", trayPlay);
                Call(desktop, "Wire"); Call(desktop, "Render");
                var button = Named<Button>(window, "AlarmClockButton"); var label = Named<TextBlock>(window, "AlarmClockText");
                var error = Named<TextBlock>(window, "AlarmClockError");
                Check(label.Text == "09:00" && Editor(window, true).Visibility == Visibility.Collapsed, "The idle alarm shows its editable time");
                Click(button); TimeFields(window, true, "25", "00", "00"); KeyPress(Field(window, true, "Minutes"), Key.Enter);
                Check(!engine.AlarmArmed && error.Visibility == Visibility.Visible, "Invalid alarm hours remain inline");
                Click(Named<Button>(window, "SetAlarmButton"));
                Check(!engine.AlarmArmed, "Invalid alarm fields cannot arm an old draft");
                KeyPress(Field(window, true, "Hours"), Key.Escape);
                Check(Editor(window, true).Visibility == Visibility.Collapsed && label.Text == "09:00", "Escape cancels the alarm edit");
                Click(button); TimeFields(window, true, "21", "30", "00"); Call(desktop, "Render");
                KeyPress(Field(window, true, "Hours"), Key.Enter);
                Check(Editor(window, true).Visibility == Visibility.Visible && !engine.AlarmArmed, "Enter from hours advances without arming");
                Check((int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 1, "Enter selects alarm minutes");
                Call(desktop, "MoveClockField", true, 1, true);
                Check((int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 0, "Backward navigation selects alarm hours");
                KeyPress(Field(window, true, "Minutes"), Key.Enter);
                Check(engine.AlarmArmed && engine.AlarmDeadline.ToLocalTime().TimeOfDay == new TimeSpan(21, 30, 0), "Enter from minutes arms the entered alarm");
                Check(!button.IsEnabled, "Armed alarms cannot be edited");
                Click(Named<Button>(window, "CancelAlarmButton"));
                Click(Named<Button>(window, "AlarmDelayModeButton"));
                Check(label.Text == "00:00:00" && engine.Settings.AlarmDelaySeconds == 0, "Delay mode defaults to zero");
                DoubleClick(Named<Button>(window, "AlarmDelayModeButton"));
                Check(!engine.AlarmArmed && !engine.TickAlarm(DateTime.UtcNow.AddSeconds(1)), "Starting a zero delay cannot arm or fire an alarm");
                Click(button); TimeFields(window, true, "01", "45", "00");
                DoubleClick(Field(window, true, "Minutes"));
                Check(engine.AlarmArmed && engine.AlarmKind == "delay" && engine.AlarmDuration == 6300, "Double-clicking the alarm fields commits and starts the duration");
                Click(Named<Button>(window, "CancelAlarmButton"));
                DoubleClick(Named<Button>(window, "AlarmClockModeButton"));
                Check(engine.AlarmArmed && engine.AlarmKind == "clock" && engine.Settings.AlarmClockSeconds == 77400, "Double-clicking AT A TIME starts the chosen clock draft");
                var deadline = engine.AlarmDeadline;
                DoubleClick(Named<Button>(window, "AlarmClockModeButton"));
                Check(engine.AlarmDeadline == deadline, "Repeating the start gesture leaves an armed alarm intact");
                Click(Named<Button>(window, "CancelAlarmButton"));
                DoubleClick(Named<Button>(window, "AlarmDelayModeButton"));
                Check(engine.AlarmArmed && engine.AlarmKind == "delay" && engine.AlarmDuration == 6300, "Double-clicking IN A WHILE starts its duration draft");
                Click(Named<Button>(window, "CancelAlarmButton"));
                Call(desktop, "SetAlarmInputMode", "clock"); engine.Settings.AlarmClockSeconds = 34215; Call(desktop, "Render");
                Click(button); KeyPress(Field(window, true, "Minutes"), Key.Enter);
                Check(engine.AlarmDeadline.ToLocalTime().TimeOfDay == new TimeSpan(9, 30, 15), "Unchanged alarm fields preserve legacy seconds");
                Click(Named<Button>(window, "CancelAlarmButton"));
                Click(button); TimeFields(window, true, "00", "00", "00");
                Field(window, true, "Minutes").RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, Field(window, true, "Minutes"), null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                Check(!engine.AlarmArmed && engine.Settings.AlarmClockSeconds == 0, "Leaving valid alarm fields saves without arming");
                DoubleClick(button);
                Check(engine.AlarmArmed && engine.AlarmKind == "clock", "Double-clicking the alarm display starts the chosen alarm");
                Click(Named<Button>(window, "CancelAlarmButton"));
                Click(Named<Button>(window, "AlarmDelayModeButton"));
                Click(button); TimeFields(window, true, "00", "00", "00");
                KeyPress(Field(window, true, "Minutes"), Key.Enter);
                Check(!engine.AlarmArmed && engine.Settings.AlarmDelaySeconds == 0 && label.Text == "00:00:00" &&
                    Editor(window, true).Visibility == Visibility.Collapsed, "Inline editing can return a delay to zero");
                using (var file = File.OpenRead(Path.Combine(directory, "state.json"))) {
                    var restored = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file); restored.Normalize();
                    Check(restored.Settings.AlarmDelaySeconds == 0, "Zero alarm delays survive saved-state normalization");
                }
                engine.Settings.AlarmDelaySeconds = 1; Call(desktop, "Render");
                Click(button); TimeFields(window, true, "00", "00", "00"); KeyPress(Field(window, true, "Minutes"), Key.Enter);
                Check(engine.Settings.AlarmDelaySeconds == 0 && label.Text == "00:00:00" && !engine.AlarmArmed,
                    "Entering zero replaces an old one-second delay without retaining hidden seconds");
                var cancelOrReset = Named<Button>(window, "CancelAlarmButton");
                engine.Settings.AlarmDelaySeconds = 6300; engine.Settings.AlarmClockSeconds = 77400; Call(desktop, "Render");
                Check(cancelOrReset.IsEnabled && (string)cancelOrReset.Content == "RESET", "An idle alarm offers an enabled Reset button");
                Click(button); TimeFields(window, true, "invalid", "00", "00"); Click(cancelOrReset);
                Check(engine.Settings.AlarmDelaySeconds == 0 && engine.Settings.AlarmClockSeconds == 77400 && !engine.AlarmArmed &&
                    label.Text == "00:00:00" && Editor(window, true).Visibility == Visibility.Collapsed,
                    "Reset clears the delay and any inline editor without changing the clock-time draft");
                engine.Settings.AlarmDelaySeconds = 90;
                Click(Named<Button>(window, "AlarmClockModeButton")); Click(Named<Button>(window, "SetAlarmButton"));
                Check(engine.AlarmArmed && (string)cancelOrReset.Content == "CANCEL", "An armed alarm offers Cancel");
                Click(cancelOrReset);
                Check(!engine.AlarmArmed && engine.Settings.AlarmClockSeconds == 77400 && (string)cancelOrReset.Content == "RESET",
                    "Cancel stops the alarm and switches the button to Reset");
                Click(cancelOrReset);
                Check(engine.Settings.AlarmClockSeconds == 0 && engine.Settings.AlarmDelaySeconds == 90 && label.Text == "00:00" && !engine.AlarmArmed,
                    "Reset clears the clock-time draft and preserves the separate delay draft");
            }
        }
        static void TestLapDeletion(string markup, string directory, string renderDirectory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine { Mode = "stopwatch" };
            var start = DateTime.UtcNow.AddSeconds(-80);
            engine.ToggleStopwatch(start);
            foreach (int seconds in new[] { 10, 20, 30 }) engine.AddLap(start.AddSeconds(seconds));
            engine.SetDuration(5); engine.Toggle(DateTime.UtcNow);
            engine.SetAlarm(DateTime.UtcNow.AddMinutes(10), "delay", DateTime.UtcNow);
            var timerDeadline = engine.Deadline; var alarmDeadline = engine.AlarmDeadline;
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var trayPlay = new System.Windows.Forms.ToolStripMenuItem()) {
                SetField(desktop, "tray", tray); SetField(desktop, "trayPlay", trayPlay);
                Call(desktop, "Wire"); Call(desktop, "UpdateModeView"); Call(desktop, "RenderLaps");
                var panel = Named<StackPanel>(window, "LapsPanel");
                var first = engine.Laps[0]; var middle = engine.Laps[1];
                Click(Pencil((Grid)panel.Children[1])); Input((Grid)panel.Children[1]).Text = "Keep this edit";
                Click(DeleteButton((Grid)panel.Children[0]));
                Check(panel.Children.Count == 2 && !engine.Laps.Contains(first) && middle.Name == "Keep this edit",
                    "Deleting another lap preserves the current inline name edit");
                Check(engine.StopwatchRunning && engine.StopwatchElapsedStartedUtc == start && engine.LastLapSeconds == 30 &&
                    engine.Running && engine.Deadline == timerDeadline && engine.AlarmArmed && engine.AlarmDeadline == alarmDeadline,
                    "The delete button preserves the stopwatch, Timer, and Alarm");
                Check(((Grid)panel.Children[0]).Children.OfType<TextBlock>().Single(text => Grid.GetColumn(text) == 0).Text == "02",
                    "Lap numbers remain stable after deleting an earlier lap");
                Click(DeleteButton((Grid)panel.Children[1]));
                Check(engine.Laps.Count == 1 && engine.Laps[0] == middle && middle.TotalSeconds == 20 && middle.SplitSeconds == 10,
                    "Deleting the newest lap preserves earlier lap times");
                engine.AddLap(start.AddSeconds(70)); Call(desktop, "RenderLaps");
                Check(engine.Laps[1].Number == 4 && engine.Laps[1].SplitSeconds == 40, "New laps continue from the last recorded lap mark");
                if (renderDirectory != null) {
                    var root = (FrameworkElement)window.Content; var size = new Size(380, 510);
                    root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                    Directory.CreateDirectory(renderDirectory);
                    SavePreview(root, size, Path.Combine(renderDirectory, "lap-delete-380.png"));
                }
                engine.ToggleStopwatch(start.AddSeconds(80));
                Click(Pencil((Grid)panel.Children[0])); Input((Grid)panel.Children[0]).Text = "Discard this edit";
                Click(DeleteButton((Grid)panel.Children[0]));
                Check(engine.Laps.Count == 1 && engine.Laps[0].Number == 4 && !engine.StopwatchRunning &&
                    engine.StopwatchElapsedBefore == 80, "Deleting the edited lap works while stopped without changing elapsed time");
                Click(DeleteButton((Grid)panel.Children[0]));
                using (var file = File.OpenRead(Path.Combine(directory, "state.json"))) {
                    var restored = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file); restored.Normalize();
                    Check(panel.Children.Count == 0 && restored.Laps.Count == 0 && restored.LapSequence == 4 &&
                        restored.LastLapSeconds == 70 && restored.StopwatchElapsedBefore == 80,
                        "Deleting every row saves an intact stopped session and lap history");
                }
            }
        }
        static void TestModeSummaries(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            engine.Settings.AlarmClockSeconds = 0;
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            window.TaskbarItemInfo = new TaskbarItemInfo();
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var trayPlay = new System.Windows.Forms.ToolStripMenuItem()) {
                SetField(desktop, "tray", tray); SetField(desktop, "trayPlay", trayPlay);
                Call(desktop, "Wire"); Call(desktop, "UpdateModeView"); Call(desktop, "Render");
                var selector = Named<ComboBox>(window, "ModeSelector"); selector.ApplyTemplate();
                string[] modes = { "TIMER", "STOPWATCH", "ALARM" };
                for (int i = 0; i < 3; i++) Check((string)((ComboBoxItem)selector.Items[i]).Content == modes[i] + "://NULL",
                    "Clocks with no time retain NULL in the mode menu");
                Check(window.Title == "null:hour" && tray.Text == "null:hour" && window.TaskbarItemInfo.Description == "null:hour",
                    "Idle taskbar and tray show only the app name");
                engine.SetTimerClock(90); engine.StopwatchElapsedBefore = 65; engine.Settings.AlarmClockSeconds = 9 * 3600;
                Call(desktop, "Render");
                Check((string)selector.SelectionBoxItem == "TIMER://01:30", "The selected mode title updates when its clock changes");
                string[] clocks = { "TimerText", "StopwatchText", "AlarmClockText" };
                for (int i = 0; i < 3; i++) {
                    selector.SelectedIndex = i;
                    Check((string)selector.SelectionBoxItem == modes[i] + "://" + Named<TextBlock>(window, clocks[i]).Text,
                        "Mode titles match their main clocks, including saved values");
                    Check(selector.Items.Cast<ComboBoxItem>().Count(item => item.Visibility == Visibility.Visible) == 2,
                        "The dropdown still offers exactly two other modes");
                }
                for (int mask = 0; mask < 8; mask++) {
                    var now = DateTime.UtcNow;
                    engine.Running = (mask & 1) != 0; engine.Deadline = now.AddSeconds(90);
                    engine.StopwatchRunning = (mask & 2) != 0; engine.StopwatchElapsedStartedUtc = now;
                    engine.AlarmArmed = (mask & 4) != 0; engine.AlarmDeadline = now.AddMinutes(10); engine.AlarmDuration = 600;
                    Call(desktop, "Render");
                    var activeClocks = new System.Collections.Generic.List<string>();
                    if (engine.Running) activeClocks.Add("TIMER " + Named<TextBlock>(window, "TimerText").Text);
                    if (engine.StopwatchRunning) activeClocks.Add("STOPWATCH " + Named<TextBlock>(window, "StopwatchText").Text);
                    if (engine.AlarmArmed) activeClocks.Add("ALARM " + Named<TextBlock>(window, "AlarmClockText").Text);
                    string expected = activeClocks.Count == 0 ? "null:hour" : string.Join(" / ", activeClocks);
                    Check(window.Title == expected && tray.Text == expected && window.TaskbarItemInfo.Description == expected,
                        "Taskbar and tray include exactly the running services for combination " + mask);
                }
                engine.Running = false; engine.StopwatchRunning = false; engine.AlarmArmed = false;
                selector.SelectedIndex = 0; Click(Named<Button>(window, "TimerClockButton"));
                Field(window, false, "Minutes").Text = "12";
                Call(desktop, "Render");
                Check(Editor(window, false).Visibility == Visibility.Visible && Field(window, false, "Minutes").Text == "12",
                    "Updating live titles preserves inline edits");
                Call(desktop, "FinishTimerClockEdit", false, false);
                Call(desktop, "SelectPreferredMode");
                Check(engine.Mode == "stopwatch" && Named<Grid>(window, "StopwatchPanel").Visibility == Visibility.Visible,
                    "Restoring shows a stopped Stopwatch session before the default page");
                engine.ResetStopwatch(); engine.SetAlarm(DateTime.UtcNow.AddMinutes(10), "delay", DateTime.UtcNow);
                Call(desktop, "SelectPreferredMode");
                Check(engine.Mode == "alarm" && selector.SelectedIndex == 2, "Restoring shows a set alarm when no Timer or Stopwatch session is active");
                engine.Toggle(DateTime.UtcNow); var deadline = engine.Deadline;
                Call(desktop, "SelectPreferredMode");
                Check(engine.Mode == "timer" && selector.SelectedIndex == 0 && engine.Running && engine.Deadline == deadline,
                    "Restoring shows the active Timer without changing its deadline");
                engine.ResetTimer(); engine.CancelAlarm(); engine.Settings.StartupMode = "alarm";
                Call(desktop, "SelectPreferredMode"); Call(desktop, "OpenSettings");
                Check(engine.Mode == "alarm" && (string)Named<ComboBox>(window, "StartupModeSelector").SelectedValue == "alarm",
                    "Restoring and configuration reflect the chosen default page");
            }
        }
        static void TestWindowSizing(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            var chrome = new WindowChrome { ResizeBorderThickness = new Thickness(0) };
            WindowChrome.SetWindowChrome(window, chrome);
            Call(desktop, "ApplyWindowSizing");
            Check(window.Width == window.MinWidth && window.Height == Settings.DefaultWindowHeight && window.ResizeMode == ResizeMode.NoResize &&
                chrome.ResizeBorderThickness.Left == 0, "Window starts locked at its minimum width");
            engine.Settings.WindowSizeUnlocked = true; engine.Settings.WindowWidth = 640; engine.Settings.WindowHeight = 620;
            Call(desktop, "ApplyWindowSizing");
            Check(window.Width == 640 && window.Height == 620 && window.ResizeMode == ResizeMode.CanResizeWithGrip &&
                chrome.ResizeBorderThickness.Left > 0, "Unlocking restores the saved size and resize edges");
            engine.Settings.WindowSizeUnlocked = false; Call(desktop, "ApplyWindowSizing");
            Check(window.Width == 380 && window.Height == 510 && window.ResizeMode == ResizeMode.NoResize &&
                engine.Settings.WindowWidth == 640, "Locking restores the default size and remembers the unlocked size");
            Call(desktop, "OpenSettings");
            Check(Named<CheckBox>(window, "WindowSizeCheck").IsChecked == false, "Settings shows the current window lock state");
        }
        static void TestTimerClock(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var trayPlay = new System.Windows.Forms.ToolStripMenuItem()) {
                SetField(desktop, "tray", tray); SetField(desktop, "trayPlay", trayPlay); Call(desktop, "Wire"); Call(desktop, "Render");
                var button = Named<Button>(window, "TimerClockButton");
                Click(button); TimeFields(window, false, "01", "02", "03"); Call(desktop, "Render");
                KeyPress(Field(window, false, "Hours"), Key.Tab);
                Check(Editor(window, false).Visibility == Visibility.Visible && !engine.Running, "Tab between timer fields keeps editing active");
                Check((int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 1, "Tab selects timer minutes");
                Call(desktop, "MoveClockField", false, 1, true);
                Check((int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 0, "Shift+Tab navigation returns to timer hours");
                KeyPress(Field(window, false, "Hours"), Key.Enter);
                Check(Editor(window, false).Visibility == Visibility.Visible, "Enter from timer hours advances to minutes");
                KeyPress(Field(window, false, "Minutes"), Key.Enter);
                Check(engine.Duration == 3723 && Named<TextBlock>(window, "TimerText").Text == "01:02:03", "Separate timer fields preserve hours, minutes, and seconds");
                Click(button); TimeFields(window, false, "03", "01", "00"); KeyPress(Field(window, false, "Minutes"), Key.Enter);
                Check(Editor(window, false).Visibility == Visibility.Visible && engine.Duration == 3723, "Invalid timer fields leave its countdown unchanged");
                KeyPress(Field(window, false, "Hours"), Key.Escape);
                Click(button); TimeFields(window, false, "00", "01", "30"); MouseDown(Named<Grid>(window, "MainContent"));
                Check(engine.Duration == 90 && Editor(window, false).Visibility == Visibility.Collapsed, "Clicking away commits all timer fields");
                Click(button); TimeFields(window, false, "00", "00", "00"); KeyPress(Field(window, false, "Minutes"), Key.Enter);
                Check(engine.Duration == 0 && Named<TextBlock>(window, "TimerText").Text == "00:00" &&
                    !Named<Button>(window, "TimerPlayButton").IsEnabled, "Zero is accepted and cannot start a countdown");
                Click(button); TimeFields(window, false, "00", "01", "30"); KeyPress(Field(window, false, "Minutes"), Key.Enter);
                var now = DateTime.UtcNow; engine.Toggle(now.AddSeconds(-10)); engine.Tick(now); Call(desktop, "Render");
                Click(button); Check(Editor(window, false).Visibility == Visibility.Collapsed, "A running timer rejects inline editing");
                Click(Named<Button>(window, "TimerPlayButton")); double paused = engine.Remaining;
                Click(button); KeyPress(Field(window, false, "Minutes"), Key.Enter);
                Check(engine.Remaining == paused, "Unchanged paused fields preserve progress");
                Click(button); TimeFields(window, false, "00", "00", "45"); KeyPress(Field(window, false, "Seconds"), Key.Enter);
                Check(engine.Remaining == 45 && engine.Duration == 45, "Editing seconds sets an exact timer block");
                Click(Named<Button>(window, "TimerPlayButton")); Click(Named<Button>(window, "TimerResetButton"));
                Check(engine.Remaining == 45 && !engine.Running, "Reset retains the edited time");
                Click(Named<Button>(window, "TimerResetButton"));
                Check(engine.Remaining == 0 && engine.Duration == 0 && Named<TextBlock>(window, "TimerText").Text == "00:00" &&
                    !engine.Running, "A second consecutive Reset clears the Timer clock");
                Click(Named<Button>(window, "Preset1Button")); Click(Named<Button>(window, "TimerResetButton"));
                Check(engine.Remaining == 1500, "Selecting a preset starts a new Reset sequence");
                MouseDown(Named<Grid>(window, "MainContent")); Click(Named<Button>(window, "TimerResetButton"));
                Check(engine.Remaining == 1500, "Clicking elsewhere breaks a consecutive Reset sequence");
            }
        }
        static void TestPresets(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory);
            var engine = new TimerEngine();
            engine.SelectPreset(1);
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var trayPlay = new System.Windows.Forms.ToolStripMenuItem()) {
                SetField(desktop, "tray", tray); SetField(desktop, "trayPlay", trayPlay);
                Call(desktop, "Wire"); Call(desktop, "UpdatePresetControls");
                for (int i = 0; i < 4; i++) {
                    var frame = Named<Border>(window, "Preset" + i + "Frame");
                    var pencil = Named<Button>(window, "EditPreset" + i + "Button");
                    var value = Named<Button>(window, "Preset" + i + "Button");
                    var input = Named<TextBox>(window, "Preset" + i + "Input");
                    Check(pencil.Parent == value.Parent && value.Parent == input.Parent && ((FrameworkElement)pencil.Parent).Parent == frame &&
                        Grid.GetColumn(pencil) < Grid.GetColumn(value), "Preset pencil is inside the box, left of its value");
                    Check(input.Visibility == Visibility.Collapsed, "Preset input starts hidden");
                }
                Click(Named<Button>(window, "EditPreset0Button"));
                var editor = Named<TextBox>(window, "Preset0Input");
                Check(editor.Visibility == Visibility.Visible && Named<Button>(window, "Preset0Button").Visibility == Visibility.Collapsed, "Pencil opens the value inline");
                editor.Text = "33"; Call(desktop, "Render");
                Check(editor.Text == "33" && editor.Visibility == Visibility.Visible, "Timer refresh leaves the inline edit intact");
                KeyPress(editor, Key.Enter);
                Check(engine.Preset(0) == 33 && engine.Settings.SelectedPreset == 1 && editor.Visibility == Visibility.Collapsed, "Enter saves only the edited preset");
                Click(Named<Button>(window, "EditPreset1Button"));
                editor = Named<TextBox>(window, "Preset1Input"); editor.Text = "30"; KeyPress(editor, Key.Enter);
                Check(engine.Preset(1) == 30 && engine.Duration == 1800 && engine.Settings.SelectedPreset == 1, "Editing a ready selected block updates the clock");
                using (var file = File.OpenRead(Path.Combine(directory, "state.json"))) {
                    var saved = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file);
                    Check(saved.Preset(0) == 33 && saved.Preset(1) == 30, "Edited presets persist");
                }
                Click(Named<Button>(window, "EditPreset1Button"));
                editor.Text = "181"; KeyPress(editor, Key.Enter);
                Check(editor.Visibility == Visibility.Visible && Named<TextBlock>(window, "PresetEditError").Visibility == Visibility.Visible, "Out-of-range values show validation");
                editor.Text = "0"; KeyPress(editor, Key.Enter);
                Check(engine.Preset(1) == 30, "Invalid values leave the preset unchanged");
                KeyPress(editor, Key.Escape);
                Check(editor.Visibility == Visibility.Collapsed && engine.Preset(1) == 30, "Escape cancels the preset edit");
                Click(Named<Button>(window, "EditPreset1Button")); editor.Text = "abc";
                editor.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, editor, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                Check(editor.Visibility == Visibility.Collapsed && engine.Preset(1) == 30, "Leaving an invalid value restores the original");
                Click(Named<Button>(window, "EditPreset2Button"));
                editor = Named<TextBox>(window, "Preset2Input"); editor.Text = "50";
                editor.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, editor, null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                Check(engine.Preset(2) == 50 && editor.Visibility == Visibility.Collapsed, "Leaving the field saves the preset");
                Click(Named<Button>(window, "Preset2Button"));
                Check(engine.Settings.SelectedPreset == 2 && engine.Duration == 3000, "The value button selects its block");
                var now = DateTime.UtcNow;
                engine.Toggle(now); engine.Tick(now.AddSeconds(12));
                var deadline = engine.Deadline;
                Click(Named<Button>(window, "EditPreset2Button"));
                editor = Named<TextBox>(window, "Preset2Input"); editor.Text = "55"; KeyPress(editor, Key.Enter);
                Check(engine.Preset(2) == 55 && engine.Running && engine.Deadline == deadline && engine.Duration == 3000 &&
                    engine.Settings.SelectedPreset == -1, "Editing a running block preserves its countdown");
                Click(Named<Button>(window, "EditPreset0Button"));
                Named<TextBox>(window, "Preset0Input").Text = "34";
                Click(Named<Button>(window, "EditPreset3Button"));
                Check(engine.Preset(0) == 34 && Named<TextBox>(window, "Preset3Input").Visibility == Visibility.Visible, "Switching editors saves the previous block");
                KeyPress(Named<TextBox>(window, "Preset3Input"), Key.Escape);
                for (int i = 0; i < 4; i++) {
                    var preset = Named<Button>(window, "Preset" + i + "Button");
                    Click(preset); DoubleClick(preset);
                    Check(engine.Running && engine.Duration == engine.Preset(i) * 60 && engine.Settings.SelectedPreset == i,
                        "Double-clicking preset " + i + " selects and starts its saved duration");
                }
            }
        }
        [STAThread]
        static int Main(string[] args) {
            string directory = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(args[0])), ".lap-test-" + Guid.NewGuid().ToString("N"));
            try {
                Window window;
                using (var stream = File.OpenRead(args[0])) window = (Window)XamlReader.Load(stream);
                var desktop = new Desktop(null, false, directory);
                var engine = new TimerEngine();
                var now = DateTime.UtcNow;
                engine.ToggleStopwatch(now);
                engine.AddLap(now.AddSeconds(10));
                engine.AddLap(now.AddSeconds(20));
                SetField(desktop, "window", window); SetField(desktop, "engine", engine);
                Call(desktop, "Wire"); Call(desktop, "RenderLaps");
                var panel = (StackPanel)window.FindName("LapsPanel");
                var row = (Grid)panel.Children[0];
                Check(Grid.GetColumn(Pencil(row)) < Grid.GetColumn(Label(row)), "Pencil sits left of the lap name");
                Check(Input(row).Visibility == Visibility.Collapsed, "Editor starts hidden");
                Click(Pencil(row));
                Check(Input(row).Visibility == Visibility.Visible && Label(row).Visibility == Visibility.Collapsed, "Pencil opens the inline editor");
                Input(row).Text = "  Warmup  ";
                KeyPress(Input(row), Key.Enter);
                Check(engine.Laps[0].Name == "Warmup" && Label(row).Text == "Warmup" && Input(row).Visibility == Visibility.Collapsed, "Enter saves the trimmed name inline");
                if (!File.Exists(Path.Combine(directory, "state.json"))) {
                    using (var memory = new MemoryStream()) new DataContractJsonSerializer(typeof(TimerEngine)).WriteObject(memory, engine);
                    throw new Exception("State file missing after save. Directory exists: " + Directory.Exists(directory));
                }
                using (var file = File.OpenRead(Path.Combine(directory, "state.json"))) {
                    var saved = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file);
                    Check(saved.Laps[0].Name == "Warmup" && saved.Laps[0].SplitSeconds == 10, "Rename persists without changing lap timing");
                }
                Click(Pencil(row)); Input(row).Text = "Discard me"; KeyPress(Input(row), Key.Escape);
                Check(engine.Laps[0].Name == "Warmup" && Label(row).Text == "Warmup", "Escape cancels the edit");
                Click(Pencil(row)); Input(row).Text = "  "; KeyPress(Input(row), Key.Enter);
                var error = row.Children.OfType<TextBlock>().Single(t => Grid.GetRow(t) == 1);
                Check(Input(row).Visibility == Visibility.Visible && error.Visibility == Visibility.Visible, "Blank names show inline validation");
                Input(row).Text = "Second pass";
                Check(error.Visibility == Visibility.Collapsed, "Typing clears validation");
                Input(row).RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, Input(row), null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                Check(engine.Laps[0].Name == "Second pass" && Input(row).Visibility == Visibility.Collapsed, "Leaving the field saves the name");
                ClickName(Label(row));
                Check(Input(row).Visibility == Visibility.Visible, "Clicking the name also opens the editor");
                Input(row).Text = " ";
                Input(row).RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, Input(row), null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                Check(engine.Laps[0].Name == "Second pass" && Label(row).Text == "Second pass", "Leaving a blank name preserves the original");
                Click(Pencil(row)); Input(row).Text = "First lap";
                var secondRow = (Grid)panel.Children[1]; Click(Pencil(secondRow));
                Check(engine.Laps[0].Name == "First lap" && Input(secondRow).Visibility == Visibility.Visible, "Switching editors saves the previous lap");
                KeyPress(Input(secondRow), Key.Escape);
                Click(Pencil(row)); Input(row).Text = "Before new lap";
                engine.AddLap(now.AddSeconds(30)); Call(desktop, "RenderLaps");
                Check(engine.Laps[0].Name == "Before new lap" && panel.Children.Count == 3, "Adding a lap preserves the active edit");
                row = (Grid)panel.Children[1]; Click(Pencil(row)); Input(row).Text = "Discard after reset";
                engine.ResetStopwatch(); Call(desktop, "RenderLaps");
                Check(panel.Children.Count == 0 && engine.Laps.Count == 0, "Reset clears laps and stale editors");
                TestPresets(args[0], directory);
                TestWindowSizing(args[0], directory);
                TestLapDeletion(args[0], directory, args.Length > 1 ? args[1] : null);
                TestModeSummaries(args[0], directory);
                TestTimerClock(args[0], directory);
                TestAlarmClock(args[0], directory);
                TestInteractionsAndLayout(args[0], directory, args.Length > 1 ? args[1] : null);
                TestMonitorDocking(args[0], directory);
                Console.WriteLine("Passed " + checks + " inline clock, alarm, lap, and preset editor checks.");
                return 0;
            } catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
            finally {
                if (Directory.Exists(directory)) {
                    foreach (string name in new[] { "state.json", "state.json.bak", "state.json.tmp" }) {
                        string path = Path.Combine(directory, name);
                        if (File.Exists(path)) File.Delete(path);
                    }
                    Directory.Delete(directory);
                }
            }
        }
    }
}
