using System;
using System.IO;
using System.Linq;
using System.Reflection;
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
        static TimerEngine SavedState(string directory) {
            using (var file = File.OpenRead(Path.Combine(directory, "state.json")))
                return (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file);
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
                    // A reserved work area can belong to another desktop component, and
                    // taskbars can be hidden or covered. Exercise docking on every screen.
                    if (!taskbarAvailable)
                        Console.WriteLine("Taskbar not visible at the sample point on " + monitor.DeviceName + "; testing docking directly.");
                    SetField(desktop, "restoreMonitor", null);
                    Call(desktop, "CaptureRestoreMonitorAtPoint", pointer, false);
                    var monitorField = desktop.GetType().GetField("restoreMonitor", BindingFlags.Instance | BindingFlags.NonPublic);
                    Check((string)monitorField.GetValue(desktop) == (taskbarAvailable ? monitor.DeviceName : null),
                        "Only visible taskbars select a monitor during ordinary pointer capture");
                    Call(desktop, "CaptureRestoreMonitorAtPoint", pointer, true);
                    Call(desktop, "DockWindow");
                    NativeRect actual;
                    Check(GetWindowRect(handle, out actual) && actual.Right == work.Right && actual.Bottom == work.Bottom,
                        "Restoring docks above the selected taskbar on " + monitor.DeviceName);
                    Check(!window.IsVisible, "Monitor checks leave the window hidden");
                }
            } finally { window.Close(); }
        }
        static void TestClockMouseRelease(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory);
            var engine = new TimerEngine();
            engine.SetTimerClock(90);
            SetField(desktop, "window", window);
            SetField(desktop, "engine", engine);
            var root = (FrameworkElement)window.Content;
            window.Content = null;
            root.Resources = window.Resources;
            var parameters = new HwndSourceParameters("null:hour mouse regression") {
                Width = 420, Height = 510, WindowStyle = unchecked((int)0x80000000)
            };
            using (var source = new HwndSource(parameters))
            using (var tray = new System.Windows.Forms.NotifyIcon())
            {
                source.RootVisual = root;
                SetField(desktop, "tray", tray);

                foreach (bool alarm in new[] { false, true }) {
                    engine.Mode = alarm ? "alarm" : "timer";
                    Call(desktop, "UpdateModeView"); Call(desktop, "Render");
                    root.Measure(new Size(420, 510)); root.Arrange(new Rect(0, 0, 420, 510)); root.UpdateLayout();
                    var button = Named<Button>(window, alarm ? "AlarmClockButton" : "TimerClockButton");
                    int initialSeconds = alarm ? engine.Settings.AlarmClockSeconds : (int)engine.Remaining;
                    int clicks = 0;
                    button.Click += delegate {
                        clicks++;
                        Call(desktop, alarm ? "BeginAlarmClockEdit" : "BeginTimerClockEdit");
                    };
                    Action<MouseButtonEventArgs> begin = delegate {
                        Call(desktop, "StartClockDrag", button, alarm, 1, new Point(100, 100));
                    };
                    Call(desktop, "WireDragEvents", button, begin);
                    foreach (int movement in new[] { 0, 2, 12 }) {
                        Check(button.CaptureMouse() && button.IsMouseCaptured, "The hidden input test can capture the clock button");
                        begin(null);
                        typeof(ButtonBase).GetMethod("SetIsPressed", BindingFlags.Instance | BindingFlags.NonPublic)
                            .Invoke(button, new object[] { true });
                        Call(desktop, "UpdateClockDrag", new Point(100 + movement, 100));
                        var release = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) {
                            RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent
                        };
                        button.RaiseEvent(release);
                        if (movement < 4) {
                            Check(!release.Handled && button.IsMouseCaptured && button.IsPressed,
                                "A click or small pointer movement preserves capture until ButtonBase handles release" +
                                " (alarm=" + alarm + ", movement=" + movement + ", handled=" + release.Handled +
                                ", captured=" + button.IsMouseCaptured + ", pressed=" + button.IsPressed + ", clicks=" + clicks + ")");
                            typeof(ButtonBase).GetMethod("OnMouseLeftButtonUp", BindingFlags.Instance | BindingFlags.NonPublic)
                                .Invoke(button, new object[] { release });
                            Check(Editor(window, alarm).Visibility == Visibility.Visible,
                                "The ordinary clock mouse click opens inline editing");
                            int editedSeconds = initialSeconds + clicks * 60;
                            TimeFields(window, alarm, (editedSeconds / 3600).ToString("00"),
                                (editedSeconds / 60 % 60).ToString("00"), (editedSeconds % 60).ToString("00"));
                            Call(desktop, alarm ? "FinishAlarmClockEdit" : "FinishTimerClockEdit", true, false);
                            Check(alarm ? engine.Settings.AlarmClockSeconds == editedSeconds : engine.Remaining == editedSeconds,
                                "Typing into the editor opened by a mouse click updates the selected clock");
                        } else {
                            Check(release.Handled && !button.IsMouseCaptured && !button.IsPressed,
                                "A completed clock drag releases capture and suppresses Click");
                        }
                    }
                    Check(clicks == 2, "Only ordinary mouse releases raise clock clicks");
                    Check(alarm ? engine.Settings.AlarmClockSeconds == initialSeconds + 240 : engine.Remaining == initialSeconds + 240,
                        "Dragging still adjusts the selected clock field");
                }
            }
        }
        static void CheckDragPath(Desktop desktop, Func<int> readValue, int initial, int unit, string name) {
            Point[] positions = {
                new Point(106, 100), new Point(106, 94), new Point(109, 97),
                new Point(100, 88), new Point(94, 94), new Point(97, 103),
                new Point(100, 100), new Point(103, 97)
            };
            int[] steps = { 1, 2, 2, 2, 0, -1, 0, 1 };
            for (int i = 0; i < positions.Length; i++) {
                Call(desktop, "UpdateClockDrag", positions[i]);
                Check(readValue() == initial + steps[i] * unit,
                    name + " responds continuously to diagonal movement and changes of direction at step " + i);
            }
            Call(desktop, "FinishClockDrag");
        }
        static void TestOmnidirectionalDragging(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory);
            var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon()) {
                SetField(desktop, "tray", tray);
                Call(desktop, "Wire"); Call(desktop, "Render");
                var origin = new Point(100, 100);
                var timer = Named<Button>(window, "TimerClockButton");
                var alarm = Named<Button>(window, "AlarmClockButton");
                var preset = Named<Button>(window, "Preset0Button");
                int[] units = { 3600, 60, 1 };
                for (int field = 0; field < units.Length; field++) {
                    engine.SetTimerClock(3600);
                    Call(desktop, "StartClockDrag", timer, false, field, origin);
                    CheckDragPath(desktop, () => (int)engine.Remaining, 3600, units[field], "Timer field " + field);
                }
                Call(desktop, "SetAlarmInputMode", "clock");
                for (int field = 0; field < 3; field++) {
                    engine.Settings.AlarmClockSeconds = 9 * 3600;
                    Call(desktop, "StartClockDrag", alarm, true, field, origin);
                    CheckDragPath(desktop, () => engine.Settings.AlarmClockSeconds, 9 * 3600, units[field], "Time-of-day alarm field " + field);
                }
                Call(desktop, "SetAlarmInputMode", "delay");
                for (int field = 0; field < 3; field++) {
                    engine.Settings.AlarmDelaySeconds = 5 * 3600;
                    Call(desktop, "StartClockDrag", alarm, true, field, origin);
                    CheckDragPath(desktop, () => engine.Settings.AlarmDelaySeconds, 5 * 3600, units[field], "Relative alarm field " + field);
                }
                for (int slot = 0; slot < 4; slot++) {
                    var target = Named<Button>(window, "Preset" + slot + "Button");
                    int index = slot;
                    Call(desktop, "StartPresetDrag", target, slot, origin);
                    CheckDragPath(desktop, () => engine.Preset(index), engine.Preset(slot), 1, "Preset " + slot);
                }
                engine.SetTimerClock(90);
                Call(desktop, "StartClockDrag", timer, false, 2, origin);
                Call(desktop, "UpdateClockDrag", new Point(103, 97));
                Check(engine.Remaining == 91, "Starting diagonally crosses the movement threshold and uses both axes");
                Call(desktop, "UpdateClockDrag", new Point(100, 94));
                Check(engine.Remaining == 91, "Turning from a diagonal to a straight direction at the same displacement does not jump");
                Call(desktop, "UpdateClockDrag", new Point(106, 94));
                Check(engine.Remaining == 92, "Horizontal movement contributes after a vertical movement");
                Call(desktop, "FinishClockDrag");
                Check(SavedState(directory).Remaining == 92, "The final drag value is saved on release");

                Call(desktop, "StartPresetDrag", preset, 0, origin);
                Call(desktop, "UpdateClockDrag", new Point(100, 94));
                Call(desktop, "UpdateClockDrag", new Point(112, 94));
                Call(desktop, "FinishClockDrag");
                DoubleClick(preset);
                Check(!engine.Running, "A rapid press after dragging a preset is not mistaken for double-click to start");
                MouseDown(preset); DoubleClick(preset);
                Check(engine.Running, "A deliberate double-click still starts the preset");
                engine.ResetTimer();

                Call(desktop, "SetAlarmInputMode", "clock");
                engine.Settings.AlarmClockSeconds = 23 * 3600;
                Call(desktop, "StartClockDrag", alarm, true, 0, origin);
                Call(desktop, "UpdateClockDrag", new Point(106, 94));
                Check(engine.Settings.AlarmClockSeconds == 3600, "Diagonal hour dragging still wraps midnight");
                Call(desktop, "FinishClockDrag");
                DoubleClick(alarm);
                Check(!engine.AlarmArmed, "A rapid press after dragging an alarm is not mistaken for double-click to arm");
                MouseDown(alarm); DoubleClick(alarm);
                Check(engine.AlarmArmed, "A deliberate alarm double-click still arms the alarm");
                engine.CancelAlarm();

                engine.SetTimerClock(1);
                Call(desktop, "StartClockDrag", timer, false, 2, origin);
                Call(desktop, "UpdateClockDrag", new Point(40, 160));
                Check(engine.Remaining == 0, "Diagonal dragging respects the Timer's lower bound");
                Call(desktop, "UpdateClockDrag", origin);
                Check(engine.Remaining == 1, "Returning to the origin restores the initial time after reaching a limit");
                Call(desktop, "FinishClockDrag");
                engine.SetTimerClock(TimerEngine.MaxTimerSeconds - 1);
                Call(desktop, "StartClockDrag", timer, false, 2, origin);
                Call(desktop, "UpdateClockDrag", new Point(112, 100));
                Check(engine.Remaining == TimerEngine.MaxTimerSeconds, "Dragging the Timer respects the upper bound");
                Call(desktop, "FinishClockDrag");
                if (tray.Icon != null) tray.Icon.Dispose();
            }
        }
        static void TestInteractionsAndLayout(string markup, string directory, string renderDirectory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory);
            var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            {
                SetField(desktop, "tray", tray);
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
                var settingsRoot = (FrameworkElement)window.Content;
                var settingsSize = new Size(380, 510);
                settingsRoot.Measure(settingsSize); settingsRoot.Arrange(new Rect(new Point(), settingsSize)); settingsRoot.UpdateLayout();
                string[] settingsRows = { "StartupPageRow", "StartupCheck", "WindowSizeCheck", "SoundCheck", "EffectsCheck" };
                double previousBottom = 0;
                foreach (string rowName in settingsRows) {
                    var row = Named<FrameworkElement>(window, rowName);
                    var bounds = row.TransformToAncestor(settingsRoot).TransformBounds(new Rect(row.RenderSize));
                    Check(Math.Abs(bounds.Height - 28) < 0.1 && (previousBottom == 0 || Math.Abs(bounds.Top - previousBottom - 6) < 0.1),
                        "Settings rows share a consistent height and gap: " + rowName);
                    previousBottom = bounds.Bottom;
                }
                if (renderDirectory != null) {
                    Directory.CreateDirectory(renderDirectory);
                    SavePreview(settingsRoot, settingsSize, Path.Combine(renderDirectory, "settings-380.png"));
                }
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
                        CheckClockUnitLabels(window, root, new[] { "Timer", "Stopwatch", "Alarm" }[i], clock, size);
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
        static void CheckClockUnitLabels(Window window, FrameworkElement root, string prefix, TextBlock clock, Size size) {
            var units = Named<Grid>(window, prefix + "ClockUnits").Children.OfType<TextBlock>().ToArray();
            Check(units.Select(unit => unit.Text).SequenceEqual(new[] { "H", "m", "s" }), "Each clock displays H, m, and s indicators");
            var clockBounds = clock.TransformToAncestor(root).TransformBounds(new Rect(clock.RenderSize));
            int hoursLength = clock.Text.IndexOf(':');
            double[] centers = { hoursLength / 2.0, hoursLength + 2, hoursLength + 5 };
            for (int i = 0; i < units.Length; i++) {
                var bounds = units[i].TransformToAncestor(root).TransformBounds(new Rect(units[i].RenderSize));
                double expectedCenter = clockBounds.Left + centers[i] * clockBounds.Width / clock.Text.Length;
                Check(units[i].FontSize <= 10 && bounds.Height > 0 && bounds.Left >= 0 && bounds.Right <= size.Width && bounds.Bottom <= size.Height &&
                    Math.Abs(bounds.Left + bounds.Width / 2 - expectedCenter) < 1,
                    "Small unit labels align beneath their time fields and fit the window: " + prefix + " " + units[i].Text);
            }
        }
        static TextBox Field(Window window, bool alarm, string unit) { return Named<TextBox>(window, (alarm ? "Alarm" : "Timer") + unit + "Input"); }
        static StackPanel Editor(Window window, bool alarm) { return Named<StackPanel>(window, alarm ? "AlarmClockEditor" : "TimerClockEditor"); }
        static void TimeFields(Window window, bool alarm, string hours, string minutes, string seconds) {
            Field(window, alarm, "Hours").Text = hours; Field(window, alarm, "Minutes").Text = minutes;
            Field(window, alarm, "Seconds").Text = seconds;
        }
        static void DoubleClick(UIElement area) {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = Mouse.PreviewMouseDownEvent };
            typeof(MouseButtonEventArgs).GetProperty("ClickCount").GetSetMethod(true).Invoke(args, new object[] { 2 });
            area.RaiseEvent(args);
        }
        static void TestMultipleAlarmControls(string markup, string directory, string renderDirectory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine { Mode = "alarm" };
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var hover = new TrayHoverWindow(tray)) {
                SetField(desktop, "tray", tray); SetField(desktop, "trayHover", hover);
                window.TaskbarItemInfo = new TaskbarItemInfo();
                Call(desktop, "Wire"); Call(desktop, "UpdateModeView"); Call(desktop, "Render");
                var panel = Named<StackPanel>(window, "AlarmButtonsPanel");
                var add = Named<Button>(window, "AddAlarmButton");
                Check(panel.Children.Count == 0 && (string)add.Content == "+", "An empty alarm list offers a wide add button");
                Click(Named<Button>(window, "AlarmDelayModeButton"));
                Click(add); TimeFields(window, true, "00", "10", "00"); KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(engine.GetAlarms().Count == 1 && panel.Children.Count == 0, "One alarm leaves only the add button in the list area");
                for (int minutes = 20; minutes <= 40; minutes += 10) {
                    Click(add); TimeFields(window, true, "00", minutes.ToString("00"), "00"); KeyPress(Field(window, true, "Seconds"), Key.Enter);
                }
                Check(engine.GetAlarms().Count == 4 && panel.Children.Count == 2, "Four alarms are arranged in two rows");
                foreach (Grid row in panel.Children) {
                    Check(row.Children.Count == 2, "Each alarm row contains two buttons");
                    foreach (Button button in row.Children)
                        Check(((string)button.Content).StartsWith("in ") && Grid.GetColumn(button) < 2, "Alarm buttons show live countdowns");
                }
                Check(hover.Controls["Clock4"].Text.StartsWith("ALARM 04 ") && window.Title.Contains("ALARM 04 "),
                    "Tray hover and taskbar include alarms beyond the first three clocks");
                var root = (FrameworkElement)window.Content; var size = new Size(380, 510);
                root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                Check(add.ActualWidth > size.Width / 2 && ((Grid)panel.Children[0]).ActualWidth > size.Width / 2,
                    "The add button spans the list width and the alarm rows fit the default window");
                if (renderDirectory != null) SavePreview(root, size, Path.Combine(renderDirectory, "multiple-alarms-380.png"));
                var alarms = engine.GetAlarms(); var firstDeadline = alarms[0].Deadline; var secondDeadline = alarms[1].Deadline;
                var secondButton = (Button)((Grid)panel.Children[0]).Children[1];
                Click(secondButton);
                Check(Editor(window, true).Visibility == Visibility.Visible && Field(window, true, "Minutes").Text == "20",
                    "Selecting an alarm opens its own time fields");
                TimeFields(window, true, "00", "25", "00");
                Click(Named<Button>(window, "AlarmClockModeButton"));
                int clockSeconds = engine.Settings.AlarmClockSeconds;
                int expectedClockSeconds = (int)DateTime.Now.AddMinutes(25).TimeOfDay.TotalSeconds;
                int difference = Math.Abs(clockSeconds - expectedClockSeconds);
                Check(Math.Min(difference, 86400 - difference) <= 2, "Switching modes converts the current draft time");
                Click(Named<Button>(window, "AlarmDelayModeButton"));
                Check(engine.Settings.AlarmDelaySeconds == 1500, "Switching back preserves the edited delay");
                Click(Named<Button>(window, "SetAlarmButton"));
                Check(engine.GetAlarm(alarms[0].Id).Deadline == firstDeadline && engine.GetAlarm(alarms[1].Id).Deadline > secondDeadline &&
                    engine.GetAlarms().Count == 4, "Saving edits only the selected alarm");
                Click(add); KeyPress(Field(window, true, "Hours"), Key.Escape);
                Check(engine.GetAlarms().Count == 4 && Editor(window, true).Visibility == Visibility.Collapsed,
                    "Cancelling a new draft preserves all scheduled alarms");
                var now = DateTime.UtcNow;
                for (int i = 0; i < 12; i++) engine.AddAlarm(now.AddHours(1).AddMinutes(i), "delay", now);
                Call(desktop, "Render");
                Check(hover.Controls["Clock16"].Text.StartsWith("ALARM 16 ") && window.Title.Contains("ALARM 16 "),
                    "Long alarm lists remain complete in the hover panel and window title");
                Check(window.TaskbarItemInfo.Description.Length <= 255 && window.TaskbarItemInfo.Description.EndsWith("..."),
                    "The taskbar description stays within the Windows tooltip buffer");
                foreach (var alarm in engine.GetAlarms().Skip(1).ToArray()) engine.RemoveAlarm(alarm.Id);
                Call(desktop, "Render");
                Check(panel.Children.Count == 0 && hover.Controls["Clock16"].Text == "", "Removing alarms clears stale buttons and hover lines");
            }
        }
        static void TestAlarmClock(string markup, string directory, string renderDirectory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            {
                SetField(desktop, "tray", tray);
                Call(desktop, "Wire"); Call(desktop, "Render");
                var button = Named<Button>(window, "AlarmClockButton"); var label = Named<TextBlock>(window, "AlarmClockText");
                var error = Named<TextBlock>(window, "AlarmClockError");
                Check(label.Text == "00:00:00" && Editor(window, true).Visibility == Visibility.Collapsed, "The idle alarm starts at zero");
                Click(Named<Button>(window, "AlarmDelayModeButton"));
                Check(label.Text == "00:00:00", "The initial delay display is zero");
                Click(Named<Button>(window, "AlarmClockModeButton"));
                Click(button); TimeFields(window, true, "25", "00", "00"); KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(!engine.AlarmArmed && error.Visibility == Visibility.Visible, "Invalid alarm hours remain inline");
                Click(Named<Button>(window, "SetAlarmButton"));
                Check(!engine.AlarmArmed, "Invalid alarm fields cannot arm an old draft");
                KeyPress(Field(window, true, "Hours"), Key.Escape);
                Check(Editor(window, true).Visibility == Visibility.Collapsed && label.Text == "00:00:00", "Escape cancels the alarm edit");
                Click(button); TimeFields(window, true, "21", "30", "00"); Call(desktop, "Render");
                KeyPress(Field(window, true, "Hours"), Key.Enter);
                Check(Editor(window, true).Visibility == Visibility.Visible && !engine.AlarmArmed, "Enter from hours advances without arming");
                Check((int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 1, "Enter selects alarm minutes");
                Call(desktop, "MoveClockField", true, 1, true);
                Check((int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 0, "Backward navigation selects alarm hours");
                KeyPress(Field(window, true, "Minutes"), Key.Enter);
                Check(Editor(window, true).Visibility == Visibility.Visible && !engine.AlarmArmed &&
                    (int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 2,
                    "Enter from alarm minutes advances to seconds without arming");
                KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(engine.AlarmArmed && engine.AlarmDeadline.ToLocalTime().TimeOfDay == new TimeSpan(21, 30, 0), "Enter from seconds arms the entered alarm");
                Check(button.IsEnabled, "An armed alarm can be edited");
                var originalDeadline = engine.AlarmDeadline;
                Click(button);
                Check(Editor(window, true).Visibility == Visibility.Visible && engine.AlarmDeadline == originalDeadline,
                    "Editing an armed alarm leaves its deadline running");
                KeyPress(Field(window, true, "Hours"), Key.Escape);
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
                Check(engine.AlarmArmed && engine.AlarmKind == "delay" && engine.AlarmDuration == 6300, "Double-clicking IN EXACTLY starts its duration draft");
                Click(Named<Button>(window, "CancelAlarmButton"));
                Call(desktop, "SetAlarmInputMode", "clock"); engine.Settings.AlarmClockSeconds = 34215; Call(desktop, "Render");
                Click(button); KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(engine.AlarmDeadline.ToLocalTime().TimeOfDay == new TimeSpan(9, 30, 15), "Unchanged alarm fields preserve legacy seconds");
                Click(Named<Button>(window, "CancelAlarmButton"));
                Click(button); TimeFields(window, true, "00", "00", "00");
                Field(window, true, "Minutes").RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, Field(window, true, "Minutes"), null) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
                Check(!engine.AlarmArmed && engine.Settings.AlarmClockSeconds == 0, "Leaving valid alarm fields saves without arming");
                DoubleClick(button);
                Check(!engine.AlarmArmed, "Double-clicking a zero alarm display leaves it idle");
                engine.Settings.AlarmClockSeconds = 34200; Call(desktop, "Render"); DoubleClick(button);
                Check(engine.AlarmArmed && engine.AlarmKind == "clock", "Double-clicking the alarm display starts the chosen alarm");
                Click(Named<Button>(window, "CancelAlarmButton"));
                Click(Named<Button>(window, "AlarmDelayModeButton"));
                Click(button); TimeFields(window, true, "00", "00", "00");
                KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(!engine.AlarmArmed && engine.Settings.AlarmDelaySeconds == 0 && label.Text == "00:00:00" &&
                    Editor(window, true).Visibility == Visibility.Collapsed, "Inline editing can return a delay to zero");
                using (var file = File.OpenRead(Path.Combine(directory, "state.json"))) {
                    var restored = (TimerEngine)new DataContractJsonSerializer(typeof(TimerEngine)).ReadObject(file); restored.Normalize();
                    Check(restored.Settings.AlarmDelaySeconds == 0, "Zero alarm delays survive saved-state normalization");
                }
                engine.Settings.AlarmDelaySeconds = 1; Call(desktop, "Render");
                Click(button); TimeFields(window, true, "00", "00", "00"); KeyPress(Field(window, true, "Seconds"), Key.Enter);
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
                Check(engine.AlarmArmed && (string)cancelOrReset.Content == "CANCEL ALARM", "An armed alarm offers Cancel Alarm");
                Click(cancelOrReset);
                Check(!engine.AlarmArmed && engine.Settings.AlarmClockSeconds == 77400 && (string)cancelOrReset.Content == "RESET",
                    "Cancel stops the alarm and switches the button to Reset");
                Click(cancelOrReset);
                Check(engine.Settings.AlarmClockSeconds == 0 && engine.Settings.AlarmDelaySeconds == 90 && label.Text == "00:00:00" && !engine.AlarmArmed,
                    "Reset clears the clock-time draft and preserves the separate delay draft");
                var status = Named<TextBlock>(window, "AlarmStatusLabel");
                Check(status.Text == "NO ALARM SET", "An idle alarm has no countdown status");
                engine.SetAlarm(DateTime.UtcNow.AddMinutes(90), "delay", DateTime.UtcNow);
                Call(desktop, "Render");
                Check(status.Text == "ALARM IN 01:30", "An armed delay shows remaining hours and minutes");
                engine.AlarmDeadline = DateTime.UtcNow.AddSeconds(30); Call(desktop, "Render");
                Check(status.Text == "ALARM IN 00:01", "A partial remaining minute rounds up");
                engine.AlarmKind = "clock"; engine.AlarmDeadline = DateTime.UtcNow.AddHours(25); Call(desktop, "Render");
                Check(status.Text == "ALARM IN 25:00", "A time-of-day alarm also shows remaining time");
                engine.CancelAlarm();
                Click(Named<Button>(window, "AlarmDelayModeButton"));
                Click(button); TimeFields(window, true, "00", "00", "30");
                Call(desktop, "FinishAlarmClockEdit", true, true);
                Check(engine.Settings.AlarmDelaySeconds == 30 && label.Text == "00:00:30" && SavedState(directory).Settings.AlarmDelaySeconds == 30,
                    "A seconds-only delay stays visible and persists after editing");
                Click(button); TimeFields(window, true, "01", "02", "03");
                Call(desktop, "FinishAlarmClockEdit", true, true);
                Check(engine.Settings.AlarmDelaySeconds == 3723 && label.Text == "01:02:03", "Relative alarms commit all three fields");
                Click(button); TimeFields(window, true, "01", "02", "00");
                Call(desktop, "FinishAlarmClockEdit", true, true);
                Check(engine.Settings.AlarmDelaySeconds == 3720 && label.Text == "01:02:00", "Editing seconds to zero keeps the seconds field visible");
                engine.Mode = "alarm"; Call(desktop, "UpdateModeView"); Call(desktop, "Render");
                var root = (FrameworkElement)window.Content; var size = new Size(380, 510);
                root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                CheckClockUnitLabels(window, root, "Alarm", label, size);
                if (renderDirectory != null) SavePreview(root, size, Path.Combine(renderDirectory, "alarm-delay-380.png"));
                Click(button); TimeFields(window, true, "00", "00", "61"); KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(!engine.AlarmArmed && error.Visibility == Visibility.Visible && engine.Settings.AlarmDelaySeconds == 3720,
                    "Invalid alarm seconds cannot change or arm the saved draft");
                KeyPress(Field(window, true, "Seconds"), Key.Escape);
                Click(button); TimeFields(window, true, "61", "00", "00"); KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(!engine.AlarmArmed && error.Visibility == Visibility.Visible, "Hours beyond the maximum alarm delay are rejected");
                TimeFields(window, true, "60", "60", "60"); Call(desktop, "FinishAlarmClockEdit", true, true);
                root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                Check(label.Text == "60:60:60" && engine.Settings.AlarmDelaySeconds == TimerEngine.MaxAlarmDelaySeconds,
                    "The maximum alarm delay retains all three fields");
                CheckClockUnitLabels(window, root, "Alarm", label, size);
                if (renderDirectory != null) SavePreview(root, size, Path.Combine(renderDirectory, "alarm-max-380.png"));
                Click(button);
                Check(Field(window, true, "Hours").Text == "60" && Field(window, true, "Minutes").Text == "60" &&
                    Field(window, true, "Seconds").Text == "60", "Reopening the maximum alarm delay retains all three fields");
                root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                foreach (string unit in new[] { "Hours", "Minutes", "Seconds" }) {
                    var input = Field(window, true, unit);
                    var bounds = input.TransformToAncestor(root).TransformBounds(new Rect(input.RenderSize));
                    Check(bounds.Left >= 0 && bounds.Right <= size.Width && bounds.Height > 0, "All alarm fields fit at the maximum delay");
                    Check(((StackPanel)input.Parent).Children.OfType<TextBlock>().Single().FontSize <= 10, "Each editable alarm field has a small unit indicator");
                }
                if (renderDirectory != null) SavePreview(root, size, Path.Combine(renderDirectory, "alarm-max-editor-380.png"));
                TimeFields(window, true, "00", "00", "01"); KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(engine.AlarmArmed && engine.AlarmDuration == 1, "A one-second alarm can be entered and armed");
                engine.CancelAlarm();
                Click(Named<Button>(window, "AlarmClockModeButton"));
                Click(button); TimeFields(window, true, "09", "30", "00");
                Call(desktop, "FinishAlarmClockEdit", true, true);
                Click(button); Field(window, true, "Seconds").Text = "15"; KeyPress(Field(window, true, "Seconds"), Key.Enter);
                Check(engine.AlarmDeadline.ToLocalTime().TimeOfDay == new TimeSpan(9, 30, 15), "The time-of-day alarm uses edited seconds");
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
            {
                SetField(desktop, "tray", tray);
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
        static void TestThemes(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            Call(desktop, "Wire");
            var swatches = Named<StackPanel>(window, "ThemeSwatches").Children.OfType<RadioButton>().ToArray();
            var config = Named<StackPanel>(window, "ConfigPanel");
            var startupRow = Named<StackPanel>(window, "StartupPageRow");
            var footer = Named<StackPanel>(window, "SettingsFooter");
            Check(config.Children[0] == startupRow && startupRow.Children[1] == Named<ComboBox>(window, "StartupModeSelector") &&
                Named<ComboBox>(window, "StartupModeSelector").Margin.Left <= 10, "Startup page is the first setting, beside its label");
            Check(footer.Children[0] == Named<StackPanel>(window, "ThemeSwatches") && Named<Button>(window, "SaveButton") == null,
                "Color squares remain in the footer without a save button");
            Check(Named<StackPanel>(window, "ThemeSwatches").HorizontalAlignment == HorizontalAlignment.Center &&
                swatches.All(item => item.Margin.Left >= 5 && item.Margin.Left == item.Margin.Right), "Color squares are centered with even spacing");
            Check(Named<Slider>(window, "BrightnessSlider").Value == 1,
                "Phosphor intensity starts at full brightness");
            Check(swatches.Length == ThemeCatalog.All.Length && swatches[0].IsChecked == true, "Settings offers every color as a swatch, with green selected by default");
            for (int swatchIndex = 0; swatchIndex < swatches.Length; swatchIndex++) {
                var theme = ThemeCatalog.All[swatchIndex];
                var swatch = swatches[swatchIndex];
                Check(((SolidColorBrush)swatch.Background).Color == (Color)ColorConverter.ConvertFromString(theme.Colors[0]) &&
                    System.Windows.Automation.AutomationProperties.GetName(swatch) == theme.Name, "Swatch has the correct color and accessible name: " + theme.Name);
                swatch.IsChecked = true;
                Check(swatches.Count(item => item.IsChecked == true) == 1 && swatch.IsChecked == true,
                    "Only the selected swatch is marked: " + theme.Name);
                Check((string)desktop.GetType().GetField("selectedTheme", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == theme.Id,
                    "Swatch selection records the chosen theme: " + theme.Name);
                engine.Settings.Theme = theme.Id; Call(desktop, "ApplyTheme"); Call(desktop, "ApplyDisplay");
                for (int i = 0; i < ThemeCatalog.ResourceKeys.Length; i++) {
                    string key = ThemeCatalog.ResourceKeys[i]; var expected = (Color)ColorConverter.ConvertFromString(theme.Colors[i]);
                    var actual = key == "GlowColor" ? (Color)window.Resources[key] : ((SolidColorBrush)window.Resources[key]).Color;
                    Check(actual == expected, "Theme resource matches " + theme.Name + " / " + key);
                }
                var accent = (Color)ColorConverter.ConvertFromString(theme.Colors[0]);
                Check(((SolidColorBrush)window.Foreground).Color == accent &&
                    ((SolidColorBrush)Named<Button>(window, "TimerClockButton").Foreground).Color == accent,
                    "Window and clock styles follow the selected theme: " + theme.Name);
                Check(((SolidColorBrush)Named<Button>(window, "AlarmClockModeButton").BorderBrush).Color == accent,
                    "Alarm selection follows the selected theme: " + theme.Name);
                var glow = (System.Windows.Media.Effects.DropShadowEffect)Named<TextBlock>(window, "AlarmClockText").Effect;
                Check(glow.Color == (Color)window.Resources["GlowColor"], "Alarm glow follows the selected theme: " + theme.Name);
            }
            Call(desktop, "SelectThemeSwatch", ThemeCatalog.DefaultId);
            Check(swatches[0].IsChecked == true, "Reopening settings restores the saved selection");
        }
        static void TestLiveSettings(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            int startupWrites = 0;
            SetField(desktop, "setStartup", new Action<bool>(delegate(bool enabled) { startupWrites++; }));
            var now = DateTime.UtcNow;
            engine.SetTimerClock(300); engine.Toggle(now);
            engine.ToggleStopwatch(now.AddSeconds(-5)); engine.AddLap(now);
            engine.SetAlarm(now.AddMinutes(30), "delay", now);
            var timerDeadline = engine.Deadline; var alarmDeadline = engine.AlarmDeadline;
            using (var tray = new System.Windows.Forms.NotifyIcon())
            {
                SetField(desktop, "tray", tray);
                Call(desktop, "Wire"); Call(desktop, "Render"); Call(desktop, "Save");
                string beforeOpen = File.ReadAllText(Path.Combine(directory, "state.json"));
                Call(desktop, "OpenSettings");
                Check(File.ReadAllText(Path.Combine(directory, "state.json")) == beforeOpen && startupWrites == 0,
                    "Opening settings does not rewrite defaults or Windows startup");
                var overlay = Named<Border>(window, "Overlay");
                var root = (UIElement)window.Content;
                var swatches = Named<StackPanel>(window, "ThemeSwatches").Children.OfType<RadioButton>().ToArray();
                foreach (var theme in ThemeCatalog.All.Skip(1).Concat(ThemeCatalog.All.Take(1))) {
                    swatches.Single(item => (string)item.Tag == theme.Id).IsChecked = true;
                    Check(engine.Settings.Theme == theme.Id && SavedState(directory).Settings.Theme == theme.Id &&
                        ((SolidColorBrush)window.Foreground).Color == (Color)ColorConverter.ConvertFromString(theme.Colors[0]) &&
                        overlay.Visibility == Visibility.Visible,
                        "Selecting a color applies and saves it without leaving settings: " + theme.Name);
                }
                foreach (double intensity in new[] { 0.45, 0.8, 1.0 }) {
                    Named<Slider>(window, "BrightnessSlider").Value = intensity;
                    Check(root.Opacity == intensity && engine.Settings.Brightness == intensity &&
                        SavedState(directory).Settings.Brightness == intensity && overlay.Visibility == Visibility.Visible,
                        "Moving the intensity slider changes and saves the display immediately");
                }
                Named<CheckBox>(window, "SoundCheck").IsChecked = false;
                Check(!engine.Settings.Sound && !SavedState(directory).Settings.Sound, "Sound toggles save immediately");
                Named<CheckBox>(window, "EffectsCheck").IsChecked = false;
                Check(!SavedState(directory).Settings.Effects && Named<TextBlock>(window, "TimerText").Effect == null &&
                    Named<TextBlock>(window, "StopwatchText").Effect == null && Named<TextBlock>(window, "AlarmClockText").Effect == null,
                    "Disabling effects removes glow from every clock immediately");
                Named<CheckBox>(window, "EffectsCheck").IsChecked = true;
                Check(SavedState(directory).Settings.Effects && Named<TextBlock>(window, "AlarmClockText").Effect != null,
                    "Enabling effects restores glow immediately");
                Named<Slider>(window, "DragSensitivitySlider").Value = 9;
                Named<ComboBox>(window, "StartupModeSelector").SelectedValue = "alarm";
                Check(SavedState(directory).Settings.DragSensitivity == 9 && SavedState(directory).Settings.StartupMode == "alarm",
                    "Sensitivity and startup page save as they change");
                Named<CheckBox>(window, "WindowSizeCheck").IsChecked = false;
                Check(window.ResizeMode == ResizeMode.CanResizeWithGrip && SavedState(directory).Settings.WindowSizeUnlocked,
                    "Unlocking window size applies and saves immediately");
                var resetSize = Named<Button>(window, "ResetWindowSizeButton");
                engine.Settings.WindowWidth = 640; engine.Settings.WindowHeight = 620;
                Call(desktop, "RestoreWindowSize");
                Click(resetSize);
                var savedSize = SavedState(directory).Settings;
                Check(window.Width == Settings.DefaultWindowWidth && window.Height == Settings.DefaultWindowHeight &&
                    window.ResizeMode == ResizeMode.CanResizeWithGrip && savedSize.WindowSizeUnlocked &&
                    savedSize.WindowWidth == Settings.DefaultWindowWidth && savedSize.WindowHeight == Settings.DefaultWindowHeight &&
                    overlay.Visibility == Visibility.Visible, "Resetting a custom size applies and saves the defaults without leaving settings or locking resizing");
                engine.Settings.WindowWidth = 640; engine.Settings.WindowHeight = 620;
                Call(desktop, "RestoreWindowSize");
                Named<CheckBox>(window, "WindowSizeCheck").IsChecked = true;
                savedSize = SavedState(directory).Settings;
                Check(window.ResizeMode == ResizeMode.NoResize && !savedSize.WindowSizeUnlocked &&
                    window.Width == 640 && window.Height == 620 && savedSize.WindowWidth == 640 && savedSize.WindowHeight == 620,
                    "Locking window size preserves and saves the current dimensions");
                Click(resetSize);
                savedSize = SavedState(directory).Settings;
                Check(!savedSize.WindowSizeUnlocked && savedSize.WindowWidth == Settings.DefaultWindowWidth &&
                    savedSize.WindowHeight == Settings.DefaultWindowHeight, "Resetting while locked clears the remembered custom size");
                Named<CheckBox>(window, "WindowSizeCheck").IsChecked = false;
                Check(window.Width == Settings.DefaultWindowWidth && window.Height == Settings.DefaultWindowHeight,
                    "Unlocking after a reset restores the default size");
                Named<CheckBox>(window, "WindowSizeCheck").IsChecked = true;
                Check(startupWrites == 0, "Unrelated settings never write Windows startup registration");
                var startupCheck = Named<CheckBox>(window, "StartupCheck");
                bool previousStartup = startupCheck.IsChecked == true;
                startupCheck.IsChecked = !previousStartup;
                startupCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(startupWrites == 1 && SavedState(directory).Settings.StartupConfigured,
                    "Windows startup applies immediately when its checkbox is clicked");
                SetField(desktop, "setStartup", new Action<bool>(delegate(bool enabled) { throw new IOException("Simulated startup failure"); }));
                startupCheck.IsChecked = previousStartup;
                startupCheck.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Check(startupCheck.IsChecked == !previousStartup && Named<TextBlock>(window, "ConfigError").Visibility == Visibility.Visible,
                    "A failed startup change restores the checkbox and shows an error");
                Named<Slider>(window, "BrightnessSlider").Value = 0.6;
                Check(SavedState(directory).Settings.Brightness == 0.6,
                    "A Windows startup failure does not block saving unrelated settings");
                Call(desktop, "CloseOverlay"); Call(desktop, "OpenSettings");
                Check(Named<Slider>(window, "BrightnessSlider").Value == 0.6 &&
                    (string)Named<ComboBox>(window, "StartupModeSelector").SelectedValue == "alarm" && !Named<CheckBox>(window, "SoundCheck").IsChecked.Value,
                    "Closing and reopening settings preserves all applied changes");
                Check(engine.Running && engine.Deadline == timerDeadline && engine.StopwatchRunning && engine.Laps.Count == 1 &&
                    engine.AlarmArmed && engine.AlarmDeadline == alarmDeadline,
                    "Live settings preserve independent clocks and laps");
                var blocked = Path.Combine(directory, "blocked-state");
                File.WriteAllText(blocked, "This file blocks creating a data folder");
                try {
                    SetField(desktop, "directory", blocked);
                    Named<Slider>(window, "BrightnessSlider").Value = 0.75;
                    Check(root.Opacity == 0.75 && Named<TextBlock>(window, "ConfigError").Visibility == Visibility.Visible &&
                        Named<TextBlock>(window, "ConfigError").Text.Contains("Save failed"), "Failed saves keep the live preview and report the failure");
                } finally { SetField(desktop, "directory", directory); File.Delete(blocked); }
                Named<Slider>(window, "BrightnessSlider").Value = 0.85;
                Check(SavedState(directory).Settings.Brightness == 0.85 && !Named<TextBlock>(window, "ConfigError").Text.Contains("Save failed"),
                    "The next successful change saves settings and clears the save error");
                if (tray.Icon != null) tray.Icon.Dispose();
            }
        }
        static void TestTrayMenu(string markup, string directory, string renderDirectory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            using (var menu = (System.Windows.Forms.ContextMenuStrip)Call(desktop, "CreateTrayMenu")) {
                SetField(desktop, "tray", tray); tray.ContextMenuStrip = menu;
                Call(desktop, "Wire"); Call(desktop, "Render"); Call(desktop, "OpenSettings");
                string[] expected = { "Open null:hour", "Lock on top", "---", "Timer", "Stopwatch", "Alarm", "---", "Settings", "Reload null:hour", "---", "Quit" };
                var actual = menu.Items.Cast<System.Windows.Forms.ToolStripItem>().Select(item => item is System.Windows.Forms.ToolStripSeparator ? "---" : item.Text).ToArray();
                Check(actual.SequenceEqual(expected), "The tray menu has exactly the requested commands and separators");
                foreach (var theme in ThemeCatalog.All) {
                    Named<StackPanel>(window, "ThemeSwatches").Children.OfType<RadioButton>().Single(item => (string)item.Tag == theme.Id).IsChecked = true;
                    Check(menu.ForeColor.ToArgb() == System.Drawing.ColorTranslator.FromHtml(theme.Colors[0]).ToArgb(),
                        "The tray menu follows live palette changes: " + theme.Name);
                }
                Named<Slider>(window, "BrightnessSlider").Value = 0.6;
                Check(menu.ForeColor.R < 255, "The tray menu follows the live intensity setting");
                bool before = engine.Settings.StayOnTop;
                menu.Items["Lock"].PerformClick();
                Check(engine.Settings.StayOnTop == !before && window.Topmost == !before &&
                    ((System.Windows.Forms.ToolStripMenuItem)menu.Items["Lock"]).Checked == !before && SavedState(directory).Settings.StayOnTop == !before,
                    "Toggling Lock updates the tray menu and saves its new state");
                Check(menu.Items.OfType<System.Windows.Forms.ToolStripMenuItem>().Where(item => item.Name != "Lock").All(item => !item.Checked),
                    "Only Lock can show a checkmark in the tray menu");
                typeof(System.Windows.Forms.ToolStrip).GetMethod("OnItemClicked", BindingFlags.Instance | BindingFlags.NonPublic)
                    .Invoke(menu, new object[] { new System.Windows.Forms.ToolStripItemClickedEventArgs(menu.Items["Lock"]) });
                var closing = new System.Windows.Forms.ToolStripDropDownClosingEventArgs(System.Windows.Forms.ToolStripDropDownCloseReason.ItemClicked);
                typeof(System.Windows.Forms.ToolStripDropDown).GetMethod("OnClosing", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[] { closing });
                Check(closing.Cancel, "Lock clicks keep the tray menu open");
                var repeated = new System.Windows.Forms.ToolStripDropDownClosingEventArgs(System.Windows.Forms.ToolStripDropDownCloseReason.ItemClicked);
                typeof(System.Windows.Forms.ToolStripDropDown).GetMethod("OnClosing", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[] { repeated });
                Check(repeated.Cancel, "Repeated dismissal requests from a Lock click still keep the menu open");
                SetField(desktop, "changingLock", true);
                var focusChange = new System.Windows.Forms.ToolStripDropDownClosingEventArgs(System.Windows.Forms.ToolStripDropDownCloseReason.AppFocusChange);
                typeof(System.Windows.Forms.ToolStripDropDown).GetMethod("OnClosing", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[] { focusChange });
                Check(focusChange.Cancel, "The menu stays open during the Lock focus change");
                SetField(desktop, "changingLock", false);
                var laterFocusChange = new System.Windows.Forms.ToolStripDropDownClosingEventArgs(System.Windows.Forms.ToolStripDropDownCloseReason.AppFocusChange);
                typeof(System.Windows.Forms.ToolStripDropDown).GetMethod("OnClosing", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[] { laterFocusChange });
                Check(!laterFocusChange.Cancel, "Later focus changes can dismiss the menu");
                var outside = new System.Windows.Forms.ToolStripDropDownClosingEventArgs(System.Windows.Forms.ToolStripDropDownCloseReason.AppClicked);
                typeof(System.Windows.Forms.ToolStripDropDown).GetMethod("OnClosing", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(menu, new object[] { outside });
                Check(!outside.Cancel, "Clicking outside still closes the tray menu normally");
                if (renderDirectory != null) {
                    menu.Size = menu.GetPreferredSize(System.Drawing.Size.Empty);
                    using (var image = new System.Drawing.Bitmap(menu.Width, menu.Height)) {
                        menu.DrawToBitmap(image, new System.Drawing.Rectangle(System.Drawing.Point.Empty, menu.Size));
                        Directory.CreateDirectory(renderDirectory);
                        image.Save(Path.Combine(renderDirectory, "tray-menu.png"), System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                var now = new DateTime(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);
                engine.SetTimerClock(300); engine.Toggle(now); engine.ToggleStopwatch(now.AddSeconds(-5)); engine.AddLap(now);
                engine.SetAlarm(now.AddMinutes(20), "delay", now);
                var timerDeadline = engine.Deadline; var alarmDeadline = engine.AlarmDeadline;
                int launches = 0;
                TimerEngine savedAtLaunch = null; string launchArguments = null;
                SetField(desktop, "launchReplacement", new Action<string>(delegate(string arguments) {
                    launches++;
                    savedAtLaunch = SavedState(directory); launchArguments = arguments;
                }));
                menu.Items["Reload"].PerformClick();
                Check(savedAtLaunch != null && launchArguments == "--startup" && savedAtLaunch.Running && savedAtLaunch.Deadline == timerDeadline && savedAtLaunch.StopwatchRunning &&
                    savedAtLaunch.Laps.Count == 1 && savedAtLaunch.AlarmArmed && savedAtLaunch.AlarmDeadline == alarmDeadline,
                    "Reload saves all active sessions before starting the replacement");
                Check(launches == 1 && !menu.Items["Reload"].Enabled, "Reload launches one replacement and prevents repeated requests");
                Call(desktop, "Reload"); Check(launches == 1, "A second reload is ignored during the handoff");
                SetField(desktop, "reloading", false);
                SetField(desktop, "launchReplacement", new Action<string>(delegate(string arguments) { throw new IOException("Simulated launch failure"); }));
                Call(desktop, "Reload");
                Check(menu.Items["Reload"].Enabled && engine.Running && engine.Deadline == timerDeadline && engine.AlarmArmed,
                    "A failed reload leaves the current instance and sessions running");
                engine.ResetTimer(); Call(desktop, "CloseOverlay"); Call(desktop, "Render");
                Click(Named<Button>(window, "TimerClockButton")); TimeFields(window, false, "00", "07", "30");
                savedAtLaunch = null;
                SetField(desktop, "launchReplacement", new Action<string>(delegate(string arguments) {
                    savedAtLaunch = SavedState(directory);
                }));
                Call(desktop, "Reload");
                Check(savedAtLaunch != null && savedAtLaunch.Duration == 450, "Reload commits a valid inline edit before starting the replacement");
                if (tray.Icon != null) tray.Icon.Dispose();
            }
        }
        static void TestSettingsAndIdleClocks(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon()) {
                SetField(desktop, "tray", tray); Call(desktop, "Wire"); Call(desktop, "Render");
                var cog = Named<Button>(window, "SettingsButton"); var overlay = Named<Border>(window, "Overlay");
                Click(cog); Check(overlay.Visibility == Visibility.Visible, "The cog opens settings");
                Click(cog); Check(overlay.Visibility == Visibility.Collapsed, "The cog closes settings when already open");
                Check(!Named<Button>(window, "TimerResetButton").IsEnabled, "Reset is disabled when the Timer is zero");
                engine.SetTimerClock(90); Call(desktop, "Render");
                Check(Named<Button>(window, "TimerResetButton").IsEnabled, "A nonzero Timer enables Reset");
                engine.SetTimerClock(0); Call(desktop, "Render");
                var root = (FrameworkElement)window.Content; var size = new Size(380, 510);
                root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                var clock = Named<Button>(window, "TimerClockButton");
                double displayLeft = clock.TransformToAncestor(root).Transform(new Point()).X;
                double displayWidth = clock.ActualWidth;
                Click(clock); root.Measure(size); root.Arrange(new Rect(new Point(), size)); root.UpdateLayout();
                var editor = Editor(window, false);
                Check(Math.Abs(editor.ActualWidth - displayWidth) < 1 &&
                    Math.Abs(editor.TransformToAncestor(root).Transform(new Point()).X - displayLeft) < 1,
                    "Opening the Timer editor preserves its width and horizontal position");
                Check(Field(window, false, "Seconds").FontSize == Field(window, false, "Minutes").FontSize &&
                    Field(window, false, "Seconds").TransformToAncestor(root).Transform(new Point()).X > Field(window, false, "Minutes").TransformToAncestor(root).Transform(new Point()).X,
                    "Seconds have the same size and sit to the right of hours and minutes");
                Call(desktop, "FinishTimerClockEdit", false, false);
                Call(desktop, "SetAlarmInputMode", "clock"); engine.Settings.AlarmClockSeconds = 0; Call(desktop, "Render");
                DoubleClick(Named<Button>(window, "AlarmClockButton"));
                Check(!engine.AlarmArmed, "Double-clicking a zero time-of-day alarm does not start a next-day countdown");
                DoubleClick(Named<Button>(window, "AlarmClockModeButton"));
                Check(!engine.AlarmArmed, "Double-clicking At a time also ignores a zero alarm draft");
                engine.Settings.AlarmClockSeconds = 15; Call(desktop, "Render"); DoubleClick(Named<Button>(window, "AlarmClockButton"));
                Check(engine.AlarmArmed, "Visible seconds can quick-start a time-of-day alarm");
                engine.CancelAlarm();
                Call(desktop, "SetAlarmInputMode", "delay"); engine.Settings.AlarmDelaySeconds = 0; Call(desktop, "Render");
                DoubleClick(Named<Button>(window, "AlarmClockButton"));
                Check(!engine.AlarmArmed, "Double-clicking a zero relative alarm remains idle");
                engine.Settings.AlarmDelaySeconds = 60; Call(desktop, "Render");
                DoubleClick(Named<Button>(window, "AlarmClockButton"));
                Check(engine.AlarmArmed, "Double-clicking a nonzero alarm still starts it");
                if (tray.Icon != null) tray.Icon.Dispose();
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
            using (var hover = new TrayHoverWindow(tray))
            {
                SetField(desktop, "tray", tray);
                SetField(desktop, "trayHover", hover);
                Call(desktop, "Wire"); Call(desktop, "UpdateModeView"); Call(desktop, "Render");
                var selector = Named<ComboBox>(window, "ModeSelector"); selector.ApplyTemplate();
                string[] modes = { "TIMER", "STOPWATCH", "ALARM" };
                for (int i = 0; i < 3; i++) Check((string)((ComboBoxItem)selector.Items[i]).Content == modes[i] + "://NULL",
                    "Clocks with no time retain NULL in the mode menu");
                Check(window.Title == "null:hour" && hover.Controls["Title"].Text == "null:hour" && window.TaskbarItemInfo.Description == "null:hour",
                    "Idle taskbar and tray hover show only the app name");
                engine.SetTimerClock(90); engine.StopwatchElapsedBefore = 65; engine.Settings.AlarmClockSeconds = 9 * 3600;
                Call(desktop, "Render");
                Check((string)selector.SelectionBoxItem == "TIMER://01:30", "The selected mode title updates when its clock changes");
                string[] clocks = { "TimerText", "StopwatchText", "AlarmClockText" };
                for (int i = 0; i < 3; i++) {
                    selector.SelectedIndex = i;
                    string clockValue = i == 0 ? TimerEngine.FormatTimerClock((int)Math.Ceiling(engine.Remaining)) : Named<TextBlock>(window, clocks[i]).Text;
                    Check((string)selector.SelectionBoxItem == modes[i] + "://" + clockValue,
                        "Mode titles match their main clocks, including saved values");
                    Check(selector.Items.Cast<ComboBoxItem>().Count(item => item.Visibility == Visibility.Visible) == 2,
                        "The dropdown still offers exactly two other modes");
                }
                for (int mask = 0; mask < 8; mask++) {
                    var now = DateTime.UtcNow;
                    engine.Running = (mask & 1) != 0; engine.Deadline = now.AddSeconds(90);
                    engine.StopwatchRunning = (mask & 2) != 0; engine.StopwatchElapsedStartedUtc = now;
                    engine.PrimaryAlarmId = 1; engine.AlarmSequence = 1;
                    engine.AlarmArmed = (mask & 4) != 0; engine.AlarmDeadline = now.AddMinutes(10); engine.AlarmDuration = 600;
                    Call(desktop, "Render");
                    var activeClocks = new System.Collections.Generic.List<string>();
                    if (engine.Running) activeClocks.Add("TIMER " + TimerEngine.FormatTimerClock((int)Math.Ceiling(engine.Remaining)));
                    if (engine.StopwatchRunning) activeClocks.Add("STOPWATCH " + Named<TextBlock>(window, "StopwatchText").Text);
                    if (engine.AlarmArmed) activeClocks.Add("ALARM " + Named<TextBlock>(window, "AlarmClockText").Text);
                    string expected = activeClocks.Count == 0 ? "null:hour" : string.Join(" / ", activeClocks);
                    Check(window.Title == expected && window.TaskbarItemInfo.Description == expected,
                        "Taskbar includes exactly the running services for combination " + mask);
                    var heading = hover.Controls["Title"];
                    Check(heading.Text == "null:hour", "Tray hover keeps the app name as its title for combination " + mask);
                    var previous = heading;
                    for (int i = 0; i < 3; i++) {
                        var line = hover.Controls["Clock" + (i + 1)];
                        Check(line.Text == (i < activeClocks.Count ? activeClocks[i] : ""),
                            "Tray hover lists only running clocks for combination " + mask);
                        if (i < activeClocks.Count) {
                            Check(line.Left == heading.Left && line.Top >= previous.Bottom,
                                "Tray hover clocks are vertically stacked below the title for combination " + mask);
                            previous = line;
                        }
                    }
                }
                engine.AddAlarm(DateTime.UtcNow.AddMinutes(20), "delay", DateTime.UtcNow);
                Call(desktop, "Render");
                Check(hover.Controls["Clock3"].Text.StartsWith("ALARM 01 ") && hover.Controls["Clock4"].Text.StartsWith("ALARM 02 ") &&
                    hover.Controls["Clock4"].Top >= hover.Controls["Clock3"].Bottom,
                    "Multiple alarms each have a separate line in the tray hover");
                engine.AdditionalAlarms.Clear();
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
            Call(desktop, "RestoreWindowSize"); Call(desktop, "ApplyWindowSizing"); Call(desktop, "Wire");
            Check(window.Width == window.MinWidth && window.Height == Settings.DefaultWindowHeight && window.ResizeMode == ResizeMode.NoResize &&
                chrome.ResizeBorderThickness.Left == 0, "Window starts locked at its minimum width");
            var menu = Named<Border>(window, "TitleBar").ContextMenu;
            var item = (MenuItem)menu.Items[0];
            var sizeCheck = Named<CheckBox>(window, "WindowSizeCheck");
            Check((string)item.Header == "Unlock window size" && (string)sizeCheck.Content == "Lock window size" && sizeCheck.IsChecked == true,
                "The menu offers to unlock and settings show the locked state");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(window.Width == 380 && window.Height == 510 && window.ResizeMode == ResizeMode.CanResizeWithGrip &&
                chrome.ResizeBorderThickness.Left > 0 && SavedState(directory).Settings.WindowSizeUnlocked,
                "Title bar unlocks resizing without changing the size");
            Check((string)item.Header == "Lock window size" && (string)sizeCheck.Content == "Lock window size" && sizeCheck.IsChecked == false,
                "The menu offers to lock and settings show the unlocked state");
            window.Width = 640; window.Height = 620;
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            var saved = SavedState(directory).Settings;
            Check(window.Width == 640 && window.Height == 620 && window.ResizeMode == ResizeMode.NoResize &&
                chrome.ResizeBorderThickness.Left == 0 && !saved.WindowSizeUnlocked && saved.WindowWidth == 640 && saved.WindowHeight == 620,
                "Title bar locks and saves the current dimensions");
            Window restored;
            using (var stream = File.OpenRead(markup)) restored = (Window)XamlReader.Load(stream);
            var restoredDesktop = new Desktop(null, false, directory);
            SetField(restoredDesktop, "window", restored); SetField(restoredDesktop, "engine", SavedState(directory));
            Call(restoredDesktop, "RestoreWindowSize"); Call(restoredDesktop, "ApplyWindowSizing");
            Check(restored.Width == 640 && restored.Height == 620 && restored.ResizeMode == ResizeMode.NoResize,
                "A locked custom size is restored on startup");
            Check((string)((MenuItem)Named<Border>(restored, "TitleBar").ContextMenu.Items[0]).Header == "Unlock window size" &&
                (string)Named<CheckBox>(restored, "WindowSizeCheck").Content == "Lock window size" &&
                Named<CheckBox>(restored, "WindowSizeCheck").IsChecked == true,
                "Restored controls offer the correct action");
            Call(desktop, "OpenSettings");
            Check((string)sizeCheck.Content == "Lock window size" && sizeCheck.IsChecked == true, "Settings shows the locked state");
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Check(window.Width == 640 && window.Height == 620 && window.ResizeMode == ResizeMode.CanResizeWithGrip &&
                (string)sizeCheck.Content == "Lock window size" && sizeCheck.IsChecked == false, "Title bar unlocks without resizing and syncs settings");
            sizeCheck.IsChecked = true;
            saved = SavedState(directory).Settings;
            Check(window.Width == 640 && window.Height == 620 && !saved.WindowSizeUnlocked && saved.WindowWidth == 640 && saved.WindowHeight == 620,
                "Settings can lock the same size without changing it");
            Check((string)item.Header == "Unlock window size" && (string)sizeCheck.Content == "Lock window size" && sizeCheck.IsChecked == true,
                "Locking in settings updates the menu and keeps the checkbox label");
            sizeCheck.IsChecked = false;
            Check((string)item.Header == "Lock window size" && (string)sizeCheck.Content == "Lock window size" && sizeCheck.IsChecked == false &&
                window.ResizeMode == ResizeMode.CanResizeWithGrip, "Unlocking in settings updates the menu and keeps the checkbox label");
        }
        static void TestTimerClock(string markup, string directory) {
            Window window;
            using (var stream = File.OpenRead(markup)) window = (Window)XamlReader.Load(stream);
            var desktop = new Desktop(null, false, directory); var engine = new TimerEngine();
            SetField(desktop, "window", window); SetField(desktop, "engine", engine);
            using (var tray = new System.Windows.Forms.NotifyIcon())
            {
                SetField(desktop, "tray", tray); Call(desktop, "Wire"); Call(desktop, "Render");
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
                Check(Editor(window, false).Visibility == Visibility.Visible && engine.Duration == 0 &&
                    (int)desktop.GetType().GetField("clockEditField", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(desktop) == 2,
                    "Enter from timer minutes advances to seconds before saving");
                KeyPress(Field(window, false, "Seconds"), Key.Enter);
                Check(engine.Duration == 3723 && Named<TextBlock>(window, "TimerText").Text == "01:02:03", "Separate timer fields preserve hours, minutes, and seconds");
                Click(button); TimeFields(window, false, "61", "00", "00"); KeyPress(Field(window, false, "Seconds"), Key.Enter);
                Check(Editor(window, false).Visibility == Visibility.Visible && engine.Duration == 3723, "Invalid timer fields leave its countdown unchanged");
                KeyPress(Field(window, false, "Hours"), Key.Escape);
                Click(button); TimeFields(window, false, "60", "60", "60"); KeyPress(Field(window, false, "Seconds"), Key.Enter);
                Check(engine.Duration == TimerEngine.MaxTimerSeconds && Named<TextBlock>(window, "TimerText").Text == "60:60:60", "The Timer accepts and displays the maximum duration");
                Click(button);
                Check(Field(window, false, "Hours").Text == "60" && Field(window, false, "Minutes").Text == "60" &&
                    Field(window, false, "Seconds").Text == "60", "Reopening the maximum Timer retains all three fields");
                KeyPress(Field(window, false, "Hours"), Key.Escape);
                Click(button); TimeFields(window, false, "00", "01", "30"); MouseDown(Named<Grid>(window, "MainContent"));
                Check(engine.Duration == 90 && Editor(window, false).Visibility == Visibility.Collapsed, "Clicking away commits all timer fields");
                Click(button); TimeFields(window, false, "00", "00", "00"); KeyPress(Field(window, false, "Seconds"), Key.Enter);
                Check(engine.Duration == 0 && Named<TextBlock>(window, "TimerText").Text == "00:00:00" &&
                    !Named<Button>(window, "TimerPlayButton").IsEnabled, "Zero is accepted and cannot start a countdown");
                Click(button); TimeFields(window, false, "00", "01", "30"); KeyPress(Field(window, false, "Seconds"), Key.Enter);
                var now = DateTime.UtcNow; engine.Toggle(now.AddSeconds(-10)); engine.Tick(now); Call(desktop, "Render");
                Click(button); Check(Editor(window, false).Visibility == Visibility.Collapsed, "A running timer rejects inline editing");
                Click(Named<Button>(window, "TimerPlayButton")); double paused = engine.Remaining;
                Click(button); KeyPress(Field(window, false, "Seconds"), Key.Enter);
                Check(engine.Remaining == paused, "Unchanged paused fields preserve progress");
                Click(button); TimeFields(window, false, "00", "00", "45"); KeyPress(Field(window, false, "Seconds"), Key.Enter);
                Check(engine.Remaining == 45 && engine.Duration == 45, "Editing seconds sets an exact timer block");
                Click(Named<Button>(window, "TimerPlayButton")); Click(Named<Button>(window, "TimerResetButton"));
                Check(engine.Remaining == 45 && !engine.Running, "Reset retains the edited time");
                Click(Named<Button>(window, "TimerResetButton"));
                Check(engine.Remaining == 0 && engine.Duration == 0 && Named<TextBlock>(window, "TimerText").Text == "00:00:00" &&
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
            {
                SetField(desktop, "tray", tray);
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
                editor.Text = "3662"; KeyPress(editor, Key.Enter);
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
                TestThemes(args[0], directory);
                TestLiveSettings(args[0], directory);
                TestTrayMenu(args[0], directory, args.Length > 1 ? args[1] : null);
                TestSettingsAndIdleClocks(args[0], directory);
                TestLapDeletion(args[0], directory, args.Length > 1 ? args[1] : null);
                TestModeSummaries(args[0], directory);
                TestTimerClock(args[0], directory);
                TestAlarmClock(args[0], directory, args.Length > 1 ? args[1] : null);
                TestMultipleAlarmControls(args[0], directory, args.Length > 1 ? args[1] : null);
                TestClockMouseRelease(args[0], directory);
                TestOmnidirectionalDragging(args[0], directory);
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
