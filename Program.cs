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
                    new Desktop(instance.Shutdown, startup).Run();
                }
            } catch (Exception ex) { System.Windows.MessageBox.Show("null:hour couldn't start.\n\n" + ex.Message, AppIdentity.Brand); }
        }
    }

    sealed class TrayMenuRenderer : Forms.ToolStripRenderer {
        readonly Func<string, Drawing.Color> color;
        public TrayMenuRenderer(Func<string, Drawing.Color> color) { this.color = color; }
        protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) {
            using (var brush = new Drawing.SolidBrush(Drawing.Color.Black)) e.Graphics.FillRectangle(brush, e.AffectedBounds);
        }
        protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e) {
            using (var pen = new Drawing.Pen(color("Line"))) e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }
        protected override void OnRenderImageMargin(Forms.ToolStripRenderEventArgs e) { }
        protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e) {
            var bounds = new Drawing.Rectangle(Drawing.Point.Empty, e.Item.Size);
            bool selected = e.Item.Enabled && (e.Item.Selected || e.Item.Pressed);
            using (var brush = new Drawing.SolidBrush(selected ? color("HoverBackground") : Drawing.Color.Black)) e.Graphics.FillRectangle(brush, bounds);
            if (selected) using (var pen = new Drawing.Pen(color("Green"))) e.Graphics.DrawRectangle(pen, 0, 0, bounds.Width - 1, bounds.Height - 1);
        }
        protected override void OnRenderItemText(Forms.ToolStripItemTextRenderEventArgs e) {
            var foreground = color(!e.Item.Enabled ? "Muted" : e.Item.Selected || e.Item.Pressed ? "Highlight" : "Green");
            Forms.TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, foreground, e.TextFormat);
        }
        protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e) {
            if (e.Item.Name != "Lock") return;
            Forms.TextRenderer.DrawText(e.Graphics, "✓", e.Item.Font, e.ImageRectangle, color("Green"), Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter);
        }
        protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e) {
            using (var pen = new Drawing.Pen(color("Outline"))) e.Graphics.DrawLine(pen, 8, e.Item.Height / 2, Math.Max(8, e.Item.Width - 9), e.Item.Height / 2);
        }
    }

    sealed class TrayHoverWindow : Forms.Form {
        readonly Forms.NotifyIcon icon;
        readonly Forms.Timer hoverTimer;
        readonly Drawing.Font bodyFont, titleFont;
        readonly Forms.Label title;
        readonly System.Collections.Generic.List<Forms.Label> clocks = new System.Collections.Generic.List<Forms.Label>();
        readonly Forms.Label status;
        Drawing.Point lastPointer, anchor;
        DateTime hoverStarted, awaySince;
        Drawing.Color borderColor = Drawing.Color.Gray;
        bool cleanedUp;

        public TrayHoverWindow(Forms.NotifyIcon icon) {
            this.icon = icon;
            FormBorderStyle = Forms.FormBorderStyle.None;
            StartPosition = Forms.FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            BackColor = Drawing.Color.Black;
            AutoScaleMode = Forms.AutoScaleMode.None;
            AutoScroll = true;
            bodyFont = new Drawing.Font("Consolas", 9);
            titleFont = new Drawing.Font(bodyFont, Drawing.FontStyle.Bold);
            title = AddLabel("Title", titleFont);
            title.Text = AppIdentity.Brand;
            for (int i = 1; i <= 3; i++) clocks.Add(AddLabel("Clock" + i, bodyFont));
            status = AddLabel("Status", bodyFont);
            hoverTimer = new Forms.Timer { Interval = 100 };
            hoverTimer.Tick += CheckHover;
            icon.MouseMove += OnIconMove;
            icon.MouseDown += OnIconDown;
            if (icon.ContextMenuStrip != null) icon.ContextMenuStrip.Opening += OnMenuOpening;
            SetContent(new string[0], null, Drawing.Color.White, Drawing.Color.White, Drawing.Color.Gray);
        }

        Forms.Label AddLabel(string name, Drawing.Font font) {
            var label = new Forms.Label { Name = name, AutoSize = true, Font = font, UseMnemonic = false };
            Controls.Add(label);
            return label;
        }
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override Forms.CreateParams CreateParams {
            get {
                var parameters = base.CreateParams;
                parameters.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
                return parameters;
            }
        }
        protected override void OnPaint(Forms.PaintEventArgs e) {
            base.OnPaint(e);
            using (var pen = new Drawing.Pen(borderColor))
                e.Graphics.DrawRectangle(pen, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
        }
        public void SetContent(System.Collections.Generic.IList<string> lines, string message,
                Drawing.Color headingColor, Drawing.Color textColor, Drawing.Color outline) {
            bool changed = title.ForeColor != headingColor || borderColor != outline;
            title.ForeColor = headingColor;
            borderColor = outline;
            while (clocks.Count < lines.Count) {
                clocks.Add(AddLabel("Clock" + (clocks.Count + 1), bodyFont));
                changed = true;
            }
            for (int i = 0; i < clocks.Count; i++) {
                string text = i < lines.Count ? lines[i] : "";
                if (clocks[i].Text != text || clocks[i].ForeColor != textColor) changed = true;
                clocks[i].Text = text; clocks[i].ForeColor = textColor;
                clocks[i].Visible = text.Length > 0;
            }
            string statusText = message ?? "";
            if (status.Text != statusText || status.ForeColor != textColor) changed = true;
            status.Text = statusText; status.ForeColor = textColor; status.Visible = statusText.Length > 0;
            if (!changed) return;
            int y = 8, width = 0, offset = AutoScrollPosition.Y;
            title.Location = new Drawing.Point(10, y + offset);
            width = title.PreferredWidth; y += title.PreferredHeight + 4;
            for (int i = 0; i < lines.Count; i++) {
                clocks[i].Location = new Drawing.Point(10, y + offset);
                width = Math.Max(width, clocks[i].PreferredWidth); y += clocks[i].PreferredHeight + 2;
            }
            if (statusText.Length > 0) {
                status.Location = new Drawing.Point(10, y + offset);
                width = Math.Max(width, status.PreferredWidth); y += status.PreferredHeight + 2;
            }
            var screen = Forms.Screen.FromPoint(Visible ? anchor : Forms.Control.MousePosition).WorkingArea;
            int height = y + 6, maxHeight = Math.Max(80, screen.Height - 24);
            AutoScrollMinSize = new Drawing.Size(0, height > maxHeight ? height : 0);
            ClientSize = new Drawing.Size(width + 20 + (height > maxHeight ? Forms.SystemInformation.VerticalScrollBarWidth : 0), Math.Min(height, maxHeight));
            if (Visible) PositionAtAnchor();
            Invalidate();
        }
        void OnIconMove(object sender, Forms.MouseEventArgs e) {
            if (icon.ContextMenuStrip != null && icon.ContextMenuStrip.Visible) return;
            lastPointer = Forms.Control.MousePosition; awaySince = DateTime.MinValue;
            if (!hoverTimer.Enabled) { hoverStarted = DateTime.UtcNow; hoverTimer.Start(); }
        }
        void OnIconDown(object sender, Forms.MouseEventArgs e) { Dismiss(); }
        void OnMenuOpening(object sender, System.ComponentModel.CancelEventArgs e) { Dismiss(); }
        void CheckHover(object sender, EventArgs e) {
            // NotifyIcon has no MouseLeave event. Keep the summary open while the pointer is over it.
            var pointer = Forms.Control.MousePosition;
            if (icon.ContextMenuStrip != null && icon.ContextMenuStrip.Visible) { Dismiss(); return; }
            if (pointer != lastPointer && !(Visible && Bounds.Contains(pointer))) {
                if (awaySince == DateTime.MinValue) awaySince = DateTime.UtcNow;
                else if ((DateTime.UtcNow - awaySince).TotalMilliseconds >= 300) Dismiss();
                return;
            }
            awaySince = DateTime.MinValue;
            if (!Visible && (DateTime.UtcNow - hoverStarted).TotalMilliseconds >= 500) {
                anchor = lastPointer; PositionAtAnchor(); Show();
            }
        }
        void PositionAtAnchor() {
            var bounds = Forms.Screen.FromPoint(anchor).Bounds;
            int x = anchor.X + 12;
            if (x + Width > bounds.Right) x = anchor.X - Width - 12;
            int y = anchor.Y - Height - 12;
            if (y < bounds.Top) y = anchor.Y + 12;
            Location = new Drawing.Point(Math.Max(bounds.Left, Math.Min(x, bounds.Right - Width)),
                Math.Max(bounds.Top, Math.Min(y, bounds.Bottom - Height)));
        }
        public void Dismiss() { hoverTimer.Stop(); if (Visible) Hide(); }
        protected override void Dispose(bool disposing) {
            bool disposeFonts = false;
            if (disposing && !cleanedUp) {
                cleanedUp = true;
                disposeFonts = true;
                icon.MouseMove -= OnIconMove; icon.MouseDown -= OnIconDown;
                if (icon.ContextMenuStrip != null) icon.ContextMenuStrip.Opening -= OnMenuOpening;
                hoverTimer.Stop(); hoverTimer.Dispose();
            }
            base.Dispose(disposing);
            if (disposeFonts) { titleFont.Dispose(); bodyFont.Dispose(); }
        }
    }

    public class Desktop {
        readonly string directory;
        readonly EventWaitHandle shutdown;
        readonly bool startup;
        readonly Action<bool> setStartup;
        readonly Action<string> launchReplacement;
        readonly string executable = typeof(Program).Assembly.Location;
        readonly Random random = new Random();
        TimerEngine engine;
        Window window;
        Forms.NotifyIcon tray;
        TrayHoverWindow trayHover;
        string trayStatus;
        DateTime trayStatusUntil;
        DispatcherTimer timer;
        IntPtr handle;
        bool quitting, loading, firstHide = true, applyingWindowSizing, windowSizeChanged;
        bool settingsOpen, startupEnabled;
        bool changingLock, reloading;
        string startupError;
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
        bool editingScheduledAlarm, addingAlarm;
        bool alarmClockDraftPrepared, alarmDelayDraftPrepared;
        long selectedAlarmId, previousAlarmId;
        int originalAlarmSeconds;
        string originalAlarmMode, alarmButtonsKey;
        int clockEditField;
        bool changingClockFields;
        sealed class ClockDrag {
            public Button Button;
            public bool Moved;
            public int Steps;
            public Point Start;
            public Action<int> Apply;
        }
        ClockDrag clockDrag;
        Button lastDraggedButton;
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
        string selectedTheme = ThemeCatalog.DefaultId;
        struct NativePoint { public int X, Y; }
        [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativePoint point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Auto)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rectangle);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);

        [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr icon);
        public Desktop(EventWaitHandle shutdown, bool startup)
            : this(shutdown, startup, AppIdentity.StateDirectory) { }
        internal Desktop(EventWaitHandle shutdown, bool startup, string directory) {
            this.shutdown = shutdown; this.startup = startup; this.directory = directory;
            setStartup = delegate(bool enabled) { DesktopIntegration.SetStartup(executable, enabled); };
            launchReplacement = delegate(string arguments) {
                using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(executable, arguments) {
                    UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(executable)
                })) {
                    if (process == null) throw new InvalidOperationException("The replacement process did not start.");
                }
            };
        }
        T Find<T>(string name) where T : class { return window.FindName(name) as T; }
        void Click(string name, Action action) { Find<Button>(name).Click += delegate { action(); }; }

        public void Run() {
            engine = ReadState();
            selectedAlarmId = engine.PrimaryAlarmId;
            engine.Mode = engine.PreferredMode(DateTime.UtcNow);
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            using (var stream = typeof(Program).Assembly.GetManifestResourceStream("MainWindow.xaml")) window = (Window)XamlReader.Load(stream);
            ApplyTheme();
            WindowChrome.SetWindowChrome(window, new WindowChrome {
                CaptionHeight = 0, ResizeBorderThickness = new Thickness(0),
                GlassFrameThickness = new Thickness(0), CornerRadius = new CornerRadius(0),
                NonClientFrameEdges = NonClientFrameEdges.None, UseAeroCaptionButtons = false
            });
            RestoreWindowSize();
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
                if (trayHover != null) trayHover.Dispose();
                tray.Visible = false;
                if (tray.Icon != null) tray.Icon.Dispose();
                var trayMenu = tray.ContextMenuStrip;
                tray.Dispose();
                if (trayMenu != null) trayMenu.Dispose();
                application.Shutdown();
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
            CreateThemeSwatches();
            window.PreviewMouseDown += delegate(object sender, MouseButtonEventArgs e) {
                var target = e.OriginalSource as DependencyObject;
                if (e.ChangedButton == MouseButton.Left && e.ClickCount == 1) lastDraggedButton = null;
                if (!Within(target, Find<Button>("TimerResetButton"))) timerResetOnce = false;
                FinishOutsideTimerEdit(target);
            };
            Find<System.Windows.Controls.Border>("TitleBar").MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                var target = e.OriginalSource as DependencyObject;
                if (e.ClickCount == 1 && !Within(target, Find<ComboBox>("ModeSelector")) && !Within(target, Find<StackPanel>("WindowButtons"))) window.DragMove();
            };
            var titleMenu = Find<System.Windows.Controls.Border>("TitleBar").ContextMenu;
            var sizeLockItem = (MenuItem)titleMenu.Items[0];
            sizeLockItem.Click += delegate { ToggleWindowSizeLock(); };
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
            Click("SettingsButton", delegate { if (settingsOpen) CloseOverlay(); else OpenSettings(); });
            Click("BackButton", CloseOverlay);
            WireLiveSettings();
            Click("AlarmClockModeButton", delegate { SelectAlarmInputMode("clock"); });
            Click("AlarmDelayModeButton", delegate { SelectAlarmInputMode("delay"); });
            WireDoubleClick(Find<Button>("AlarmClockModeButton"), delegate { StartAlarmOption("clock"); });
            WireDoubleClick(Find<Button>("AlarmDelayModeButton"), delegate { StartAlarmOption("delay"); });
            Click("AlarmClockButton", BeginAlarmClockEdit);
            WireClockDrag("AlarmClockButton", "AlarmClockText", true);
            WireClockFields(true);
            WireDoubleClick((UIElement)Find<Button>("AlarmClockButton").Parent, QuickSetAlarm);
            Click("SetAlarmButton", SetAlarm);
            Click("CancelAlarmButton", CancelOrResetAlarm);
            Click("AddAlarmButton", BeginNewAlarm);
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
                    if (editingScheduledAlarm || addingAlarm) {
                        if (addingAlarm) CancelOrResetAlarm();
                        else { FinishAlarmClockEdit(false, false); editingScheduledAlarm = false; Render(); }
                        Find<Button>("AlarmClockButton").Focus();
                    } else if (editingAlarmClock) {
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
                // WPF can count a recent drag press as the first press of a double-click.
                if (lastDraggedButton != null && Within(lastDraggedButton, area)) {
                    lastDraggedButton = null;
                    return;
                }
                e.Handled = true; FinishClockDrag(); action();
            };
        }
        bool SelectAlarmInputMode(string mode) {
            if (!FinishAlarmClockEdit(true, true)) return false;
            PrepareSelectedAlarmEdit();
            var selected = SelectedAlarm();
            if (editingScheduledAlarm && selected != null && mode != alarmInputMode) {
                DateTime now = DateTime.Now;
                DateTime deadline = alarmInputMode == "delay" && engine.Settings.AlarmDelaySeconds == 0 ? selected.Deadline :
                    AlarmDraftDeadline(alarmInputMode, alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds, now);
                if (mode == "clock" && !alarmClockDraftPrepared) {
                    engine.Settings.AlarmClockSeconds = (int)deadline.ToLocalTime().TimeOfDay.TotalSeconds;
                    alarmClockDraftPrepared = true;
                } else if (mode == "delay" && !alarmDelayDraftPrepared) {
                    engine.Settings.AlarmDelaySeconds = (int)Math.Min(TimerEngine.MaxAlarmDelaySeconds, Math.Max(0, Math.Ceiling((deadline - now.ToUniversalTime()).TotalSeconds)));
                    alarmDelayDraftPrepared = true;
                }
            }
            SetAlarmInputMode(mode); Save(); Render(); return true;
        }
        void StartAlarmOption(string mode) { if (SelectAlarmInputMode(mode)) QuickSetAlarm(); }
        void QuickSetAlarm() {
            if ((SelectedAlarm() != null && !editingScheduledAlarm) || !FinishAlarmClockEdit(true, true)) return;
            int seconds = alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
            if (seconds > 0) SetAlarm();
        }
        TextBox[] ClockFields(bool alarm) {
            string prefix = alarm ? "Alarm" : "Timer";
            return new[] { "Hours", "Minutes", "Seconds" }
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
                if (index < 2) FocusClockField(alarm, index + 1);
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
                clockEditField = Math.Min(2, clockEditField);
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
                if (!clockDrag.Moved) {
                    // ButtonBase must release its own capture to raise Click on a plain press.
                    clockDrag = null;
                    return;
                }
                FinishClockDrag();
                e.Handled = true;
            };
            button.LostMouseCapture += delegate { if (clockDrag != null && clockDrag.Button == button) FinishClockDrag(); };
        }
        void StartClockDrag(Button button, bool alarm, int field, Point point) {
            if (!alarm && engine.Running) return;
            FinishClockDrag();
            FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishAlarmClockEdit(true, false);
            if (alarm) PrepareSelectedAlarmEdit();
            bool timeOfDay = alarmInputMode == "clock";
            int initial = alarm ? (timeOfDay ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds) : (int)Math.Ceiling(engine.Remaining);
            int unit = field == 0 ? 3600 : field == 1 ? 60 : 1;
            clockDrag = new ClockDrag { Button = button, Start = point, Apply = delegate(int steps) {
                if (alarm) engine.AdjustAlarmDraft(initial, field, steps, timeOfDay);
                else {
                    int adjusted = (int)Math.Max(0, Math.Min(TimerEngine.MaxTimerSeconds, initial + (long)steps * unit));
                    if (adjusted != engine.Remaining) engine.SetTimerClock(adjusted);
                }
            } };
        }
        void StartPresetDrag(Button button, int slot, Point point) {
            FinishClockDrag(); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false);
            int initial = engine.Preset(slot);
            clockDrag = new ClockDrag { Button = button, Start = point, Apply = delegate(int steps) {
                engine.EditPreset(slot, (int)Math.Max(1, Math.Min(TimerEngine.MaxTimerMinutes, initial + (long)steps)));
            } };
        }
        void UpdateClockDrag(Point point) {
            var drag = clockDrag;
            if (drag == null) return;
            Vector displacement = point - drag.Start;
            if (!drag.Moved) {
                if (displacement.LengthSquared < 16) return;
                drag.Moved = true;
                drag.Button.Cursor = Cursors.SizeAll;
            }
            // Both axes contribute to one signed displacement. Right and up add;
            // left and down subtract. The original press anchors the calculation
            // so changing direction or returning to it never loses partial steps.
            double distance = displacement.X - displacement.Y;
            int steps = (int)(distance * engine.Settings.DragSensitivity / 30);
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
            if (drag.Moved) {
                lastDraggedButton = drag.Button;
                Save();
            }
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
            string[] values = TimerEngine.FormatDurationClock(seconds).Split(':');
            for (int i = 0; i < fields.Length; i++) fields[i].Text = values[i];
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
                error.Text = "Hours, minutes and seconds must each be 0–60.";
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
            bool valid = int.TryParse(input.Text.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out minutes) && minutes >= 1 && minutes <= TimerEngine.MaxTimerMinutes;
            if (save && !valid && stayOnInvalid) {
                presetInvalid = true;
                var error = Find<TextBlock>("PresetEditError");
                error.Text = "Choose a whole number from 1 to " + TimerEngine.MaxTimerMinutes + " minutes.";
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
            UpdateAlarmModeColors();
        }
        void UpdateAlarmModeColors() {
            Find<Button>("AlarmClockModeButton").BorderBrush = Brush(alarmInputMode == "clock" ? "#9BFFAF" : "#294332");
            Find<Button>("AlarmDelayModeButton").BorderBrush = Brush(alarmInputMode == "delay" ? "#9BFFAF" : "#294332");
        }
        string AlarmDraftText() {
            return alarmInputMode == "clock" ? TimerEngine.FormatAlarmTime(engine.Settings.AlarmClockSeconds) :
                TimerEngine.FormatAlarmDelay(engine.Settings.AlarmDelaySeconds);
        }
        AlarmEntry SelectedAlarm() {
            if (addingAlarm) return null;
            return engine.GetAlarm(selectedAlarmId > 0 ? selectedAlarmId : engine.PrimaryAlarmId);
        }
        void PrepareSelectedAlarmEdit() {
            var alarm = SelectedAlarm();
            if (alarm == null || editingScheduledAlarm) return;
            selectedAlarmId = alarm.Id;
            if (alarm.Kind == "clock") engine.Settings.AlarmClockSeconds = (int)alarm.Deadline.ToLocalTime().TimeOfDay.TotalSeconds;
            else engine.Settings.AlarmDelaySeconds = (int)Math.Min(TimerEngine.MaxAlarmDelaySeconds, Math.Ceiling(alarm.Remaining(DateTime.UtcNow)));
            alarmClockDraftPrepared = alarm.Kind == "clock";
            alarmDelayDraftPrepared = alarm.Kind == "delay";
            SetAlarmInputMode(alarm.Kind);
            originalAlarmMode = alarmInputMode;
            originalAlarmSeconds = alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
            editingScheduledAlarm = true;
        }
        void SelectAlarm(long id, bool openEditor) {
            var alarm = engine.GetAlarm(id);
            if (alarm == null) return;
            if (selectedAlarmId == id && editingScheduledAlarm) {
                if (openEditor) BeginAlarmClockEdit();
                return;
            }
            FinishAlarmClockEdit(false, false);
            selectedAlarmId = id; previousAlarmId = 0; addingAlarm = false; editingScheduledAlarm = false;
            SetAlarmInputMode(alarm.Kind);
            if (openEditor) BeginAlarmClockEdit();
            Render();
        }
        void BeginNewAlarm() {
            if (addingAlarm) { BeginAlarmClockEdit(); return; }
            var selected = SelectedAlarm();
            previousAlarmId = selected == null ? 0 : selected.Id;
            FinishAlarmClockEdit(false, false);
            selectedAlarmId = 0; editingScheduledAlarm = false; addingAlarm = true;
            engine.Settings.AlarmClockSeconds = 0; engine.Settings.AlarmDelaySeconds = 0;
            BeginAlarmClockEdit(); Render();
        }
        void BeginAlarmClockEdit() {
            if (editingAlarmClock) return;
            PrepareSelectedAlarmEdit();
            editingAlarmClock = true;
            int initialAlarmClock = alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
            FillClockFields(true, initialAlarmClock);
            Find<Button>("AlarmClockButton").Visibility = Visibility.Collapsed;
            Find<StackPanel>("AlarmClockEditor").Visibility = Visibility.Visible;
            FocusClockField(true, Math.Min(2, clockEditField));
        }
        bool FinishAlarmClockEdit(bool save, bool stayOnInvalid) {
            if (!editingAlarmClock) return true;
            var fields = ClockFields(true);
            int seconds;
            bool valid = TimerEngine.TryParseTimeFields(fields[0].Text, fields[1].Text, fields[2].Text, out seconds, alarmInputMode == "clock");
            if (save && !valid && stayOnInvalid) {
                foreach (var field in fields) field.BorderBrush = Brush("#FFB17C");
                var error = Find<TextBlock>("AlarmClockError");
                error.Text = alarmInputMode == "clock" ? "Hours must be 0–23; minutes and seconds 0–59." :
                    "Hours, minutes and seconds must each be 0–60.";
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
            if (addingAlarm) {
                addingAlarm = false; editingScheduledAlarm = false;
                selectedAlarmId = engine.GetAlarm(previousAlarmId) != null ? previousAlarmId : engine.PrimaryAlarmId;
                previousAlarmId = 0;
                var previous = SelectedAlarm();
                if (previous != null) SetAlarmInputMode(previous.Kind);
            } else {
                var selected = SelectedAlarm();
                if (selected != null) {
                    engine.RemoveAlarm(selected.Id); selectedAlarmId = engine.PrimaryAlarmId; editingScheduledAlarm = false;
                    var next = SelectedAlarm();
                    if (next != null) SetAlarmInputMode(next.Kind);
                } else if (alarmInputMode == "clock") engine.Settings.AlarmClockSeconds = 0;
                else engine.Settings.AlarmDelaySeconds = 0;
            }
            Save(); Render();
        }
        void SetAlarm() {
            if (!FinishAlarmClockEdit(true, true)) return;
            var selected = SelectedAlarm();
            if (selected != null && !editingScheduledAlarm) return;
            if (alarmInputMode == "delay" && engine.Settings.AlarmDelaySeconds == 0) { Render(); return; }
            int inputSeconds = alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
            if (selected != null && editingScheduledAlarm && originalAlarmMode == alarmInputMode && originalAlarmSeconds == inputSeconds) {
                editingScheduledAlarm = false; Save(); Render(); return;
            }
            DateTime now = DateTime.Now;
            DateTime whenUtc = AlarmDraftDeadline(alarmInputMode, inputSeconds, now);
            if (selected != null) engine.UpdateAlarm(selected.Id, whenUtc, alarmInputMode, now.ToUniversalTime());
            else selectedAlarmId = engine.AddAlarm(whenUtc, alarmInputMode, now.ToUniversalTime());
            editingScheduledAlarm = false; addingAlarm = false; previousAlarmId = 0;
            Save(); Render();
        }
        static DateTime AlarmDraftDeadline(string mode, int seconds, DateTime localNow) {
            if (mode != "clock") return localNow.ToUniversalTime().AddSeconds(seconds);
            DateTime when = localNow.Date.AddSeconds(seconds);
            if (when <= localNow) when = when.AddDays(1);
            return when.ToUniversalTime();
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
        static string FormatAlarmStatus(double seconds) {
            long minutes = (long)Math.Ceiling(Math.Max(0, seconds) / 60);
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, "ALARM IN {0:00}:{1:00}", minutes / 60, minutes % 60);
        }
        static string AlarmCountdown(AlarmEntry alarm, DateTime now) {
            return TimerEngine.FormatDurationClock((int)Math.Ceiling(alarm.Remaining(now)));
        }
        static string AlarmTrayLine(AlarmEntry alarm, int index, int count, DateTime now) {
            return "ALARM " + (count > 1 ? (index + 1).ToString("00") + " " : "") + AlarmCountdown(alarm, now);
        }
        static string TaskbarDescription(string summary) {
            // The Windows taskbar thumbnail tooltip has a 260-character buffer.
            return summary.Length <= 255 ? summary : summary.Substring(0, 252) + "...";
        }
        void RenderAlarmButtons(DateTime now) {
            var alarms = engine.GetAlarms();
            var visible = alarms.Count > 1 ? alarms : new System.Collections.Generic.List<AlarmEntry>();
            string key = string.Join(",", visible.Select(a => a.Id.ToString()));
            var panel = Find<StackPanel>("AlarmButtonsPanel");
            if (key != alarmButtonsKey) {
                alarmButtonsKey = key; panel.Children.Clear();
                Grid row = null;
                for (int i = 0; i < visible.Count; i++) {
                    if (i % 2 == 0) {
                        row = new Grid();
                        row.ColumnDefinitions.Add(new ColumnDefinition()); row.ColumnDefinitions.Add(new ColumnDefinition());
                        panel.Children.Add(row);
                    }
                    long id = visible[i].Id;
                    var button = new Button { Style = (Style)window.FindResource("PageActionStyle"), Tag = id, Height = 32,
                        Margin = new Thickness(3, 2, 3, 0), ToolTip = "Select to edit this alarm" };
                    System.Windows.Automation.AutomationProperties.SetName(button, "Edit alarm " + (i + 1));
                    button.Click += delegate { SelectAlarm(id, true); };
                    Grid.SetColumn(button, i % 2); row.Children.Add(button);
                }
            }
            int index = 0;
            foreach (Grid row in panel.Children) foreach (Button button in row.Children) {
                var alarm = visible[index++];
                button.Content = "in " + AlarmCountdown(alarm, now);
                button.BorderBrush = (SolidColorBrush)window.Resources[!addingAlarm && alarm.Id == selectedAlarmId ? "Green" : "Outline"];
            }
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
        Forms.ContextMenuStrip CreateTrayMenu() {
            var font = new Drawing.Font("Consolas", 9, Drawing.FontStyle.Regular, Drawing.GraphicsUnit.Point);
            var menu = new Forms.ContextMenuStrip {
                Font = font, BackColor = Drawing.Color.Black, ForeColor = MenuColor("Green"),
                ShowImageMargin = false, ShowCheckMargin = true, DropShadowEnabled = false,
                Padding = new Forms.Padding(3), Renderer = new TrayMenuRenderer(MenuColor)
            };
            menu.Disposed += delegate { font.Dispose(); };
            bool keepOpen = false;
            menu.ItemClicked += delegate(object sender, Forms.ToolStripItemClickedEventArgs e) {
                keepOpen = e.ClickedItem.Name == "Lock";
            };
            menu.Closing += delegate(object sender, Forms.ToolStripDropDownClosingEventArgs e) {
                if ((e.CloseReason == Forms.ToolStripDropDownCloseReason.ItemClicked && keepOpen) ||
                    (e.CloseReason == Forms.ToolStripDropDownCloseReason.AppFocusChange && changingLock)) e.Cancel = true;
                if (!e.Cancel) keepOpen = false;
            };
            menu.Items.Add(new Forms.ToolStripMenuItem("Open null:hour", null, delegate { Show(); }) { Name = "Open" });
            menu.Items.Add(new Forms.ToolStripMenuItem("Lock on top", null, delegate { ToggleMenuLock(menu); }) { Name = "Lock" });
            menu.Items.Add(new Forms.ToolStripSeparator());
            foreach (string mode in new[] { "timer", "stopwatch", "alarm" }) {
                string selected = mode;
                menu.Items.Add(new Forms.ToolStripMenuItem(char.ToUpper(mode[0]) + mode.Substring(1), null, delegate { ShowTrayMode(selected); }) { Name = mode });
            }
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(new Forms.ToolStripMenuItem("Settings", null, delegate { Show(); OpenSettings(); }) { Name = "Settings" });
            menu.Items.Add(new Forms.ToolStripMenuItem("Reload null:hour", null, delegate { Reload(); }) { Name = "Reload" });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(new Forms.ToolStripMenuItem("Quit", null, delegate { Quit(); }) { Name = "Quit" });
            foreach (Forms.ToolStripItem item in menu.Items) if (!(item is Forms.ToolStripSeparator)) item.Padding = new Forms.Padding(8, 5, 8, 5);
            menu.Opening += delegate { Render(); RefreshTrayMenu(); };
            return menu;
        }
        void RaiseTrayMenu(Forms.ContextMenuStrip menu) {
            if (menu.IsDisposed || !menu.Visible || !menu.IsHandleCreated) return;
            // Keep the popup above the newly topmost WPF window without taking focus.
            SetWindowPos(menu.Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0200);
        }
        void ToggleMenuLock(Forms.ContextMenuStrip menu) {
            bool keepVisible = menu.Visible && menu.IsHandleCreated;
            changingLock = true;
            if (keepVisible) menu.AutoClose = false;
            try {
                window.Topmost = !window.Topmost; engine.Settings.StayOnTop = window.Topmost; UpdatePin(); Save();
                RefreshTrayMenu();
                if (keepVisible) RaiseTrayMenu(menu);
            } finally {
                if (keepVisible && !menu.IsDisposed && menu.IsHandleCreated) {
                    // WPF can finish changing its native window order after the click returns.
                    menu.BeginInvoke(new Action(delegate {
                        try { if (!menu.IsDisposed) RaiseTrayMenu(menu); }
                        finally {
                            if (!menu.IsDisposed) menu.AutoClose = true;
                            changingLock = false;
                        }
                    }));
                } else changingLock = false;
            }
        }
        void Reload() {
            if (reloading) return;
            try {
                FinishClockDrag();
                FinishAlarmClockEdit(true, false); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishLapEdit(true, false);
                Save();
                if (persistenceError != null) throw new IOException(persistenceError);
                reloading = true;
                launchReplacement(window.IsVisible && window.WindowState != WindowState.Minimized ? "" : "--startup");
            } catch {
                reloading = false;
                SetStatus("Could not reload null:hour");
                if (tray != null) tray.ShowBalloonTip(5000, AppIdentity.Brand, "Could not reload null:hour. The current instance is still running.", Forms.ToolTipIcon.Warning);
            }
            RefreshTrayMenu();
        }
        void ShowTrayMode(string mode) {
            Show();
            engine.Mode = mode; UpdateModeView(); Render(); RenderLaps(); Save();
        }
        Drawing.Color MenuColor(string key) {
            var color = TrayColor(key); double intensity = engine.Settings.Brightness;
            return Drawing.Color.FromArgb((int)Math.Round(color.R * intensity), (int)Math.Round(color.G * intensity), (int)Math.Round(color.B * intensity));
        }
        void RefreshTrayMenu() {
            var menu = tray == null ? null : tray.ContextMenuStrip;
            if (menu == null) return;
            menu.ForeColor = MenuColor("Green");
            ((Forms.ToolStripMenuItem)menu.Items["Lock"]).Checked = window.Topmost;
            if (menu.Items["Reload"] != null) menu.Items["Reload"].Enabled = !reloading;
            foreach (Forms.ToolStripItem item in menu.Items) item.ForeColor = MenuColor(item.Enabled ? "Green" : "Muted");
            menu.Invalidate(true);
        }
        void CreateTray() {
            // The shell can collapse multiline notification-area tooltips to their first line.
            tray = new Forms.NotifyIcon { Text = "" };
            tray.ContextMenuStrip = CreateTrayMenu();
            trayHover = new TrayHoverWindow(tray);
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) { if (e.Button == Forms.MouseButtons.Left) Show(); };
            tray.BalloonTipClicked += delegate { Show(); };
            UpdateIcon(25);
            tray.Visible = true;
        }
        void UpdateIcon(int minutes, bool refreshWindowIcon = false) {
            if (minutes == iconMinute) return;
            iconMinute = minutes;
            using (var bitmap = new Drawing.Bitmap(32, 32)) {
                using (var graphics = Drawing.Graphics.FromImage(bitmap)) {
                    graphics.Clear(Drawing.Color.Black);
                    using (var pen = new Drawing.Pen(TrayColor("Title"), 2)) graphics.DrawRectangle(pen, 1, 1, 29, 29);
                    using (var font = new Drawing.Font("Consolas", minutes > 99 ? 13 : 17, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel))
                    using (var brush = new Drawing.SolidBrush(TrayColor("Green")))
                    using (var format = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center }) graphics.DrawString(minutes.ToString(), font, brush, new Drawing.RectangleF(0, 0, 32, 32), format);
                }
                var native = bitmap.GetHicon();
                try {
                    var previous = tray.Icon;
                    using (var borrowed = Drawing.Icon.FromHandle(native)) tray.Icon = (Drawing.Icon)borrowed.Clone();
                    if (previous != null) previous.Dispose();
                    if (window.Icon == null || refreshWindowIcon) {
                        var icon = Imaging.CreateBitmapSourceFromHIcon(native, Int32Rect.Empty, System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                        icon.Freeze(); window.Icon = icon;
                    }
                } finally { DestroyIcon(native); }
            }
        }
        void Tick(bool processCommands) {
            if (processCommands && shutdown != null && shutdown.WaitOne(0)) { Quit(); return; }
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
            var due = engine.TakeDueAlarms(DateTime.UtcNow);
            if (due.Count == 0) return;
            if (!addingAlarm && due.Any(a => a.Id == selectedAlarmId)) {
                FinishAlarmClockEdit(false, false); editingScheduledAlarm = false; selectedAlarmId = engine.PrimaryAlarmId;
                var next = SelectedAlarm();
                if (next != null) SetAlarmInputMode(next.Kind);
            }
            Save();
            string kind = due.Count > 1 ? "Alarms complete" : due[0].Kind == "clock" ? "Alarm time reached" : "Alarm countdown finished";
            tray.ShowBalloonTip(10000, "null:hour / " + kind, due.Count > 1 ? due.Count + " alarms are ringing." : "Your alarm is ringing.", Forms.ToolTipIcon.Info);
            if (engine.Settings.Sound) { System.Media.SystemSounds.Exclamation.Play(); System.Media.SystemSounds.Asterisk.Play(); }
        }
        void Render() {
            DateTime now = DateTime.UtcNow;
            if (!addingAlarm && (selectedAlarmId <= 0 || engine.GetAlarm(selectedAlarmId) == null)) {
                selectedAlarmId = engine.PrimaryAlarmId; editingScheduledAlarm = false;
            }
            var selectedAlarm = SelectedAlarm();
            int seconds = (int)Math.Ceiling(engine.Remaining);
            string timerClock = TimerEngine.FormatTimerClock(seconds);
            double stopwatchElapsed = engine.StopwatchElapsed(now);
            string stopwatchClock = FormatElapsed(stopwatchElapsed);
            string alarmClock = selectedAlarm != null ? AlarmCountdown(selectedAlarm, now) : "--:--";
            string timerDisplay = TimerEngine.FormatDurationClock(seconds);
            Find<TextBlock>("TimerText").Text = timerDisplay; Find<TextBlock>("GlitchText").Text = timerDisplay;
            var clockButton = Find<Button>("TimerClockButton");
            clockButton.IsEnabled = !engine.Running;
            clockButton.ToolTip = engine.Running ? "Pause to edit the Timer clock" : "Drag hours, minutes or seconds up/right to increase, down/left to decrease. Click to type.";
            Find<TextBlock>("StopwatchText").Text = stopwatchClock; Find<TextBlock>("StopwatchGlitchText").Text = stopwatchClock;
            var alarmText = Find<TextBlock>("AlarmClockText");
            string alarmDisplay = selectedAlarm != null && !editingScheduledAlarm ? alarmClock : AlarmDraftText();
            alarmText.Text = alarmDisplay;
            Find<Grid>("AlarmClockUnits").ColumnDefinitions[0].Width = new GridLength(alarmDisplay.IndexOf(':'), GridUnitType.Star);
            Find<Grid>("StopwatchClockUnits").ColumnDefinitions[0].Width = new GridLength(stopwatchClock.IndexOf(':'), GridUnitType.Star);
            var selector = Find<ComboBox>("ModeSelector");
            ((ComboBoxItem)selector.Items[0]).Content = "TIMER://" + (seconds > 0 ? timerClock : "NULL");
            ((ComboBoxItem)selector.Items[1]).Content = "STOPWATCH://" + (stopwatchElapsed >= 1 ? stopwatchClock : "NULL");
            double alarmSeconds = selectedAlarm != null && !editingScheduledAlarm ? selectedAlarm.Remaining(now) :
                alarmInputMode == "clock" ? engine.Settings.AlarmClockSeconds : engine.Settings.AlarmDelaySeconds;
            ((ComboBoxItem)selector.Items[2]).Content = "ALARM://" + (alarmSeconds > 0 ? alarmDisplay : "NULL");
            var alarmButton = Find<Button>("AlarmClockButton");
            alarmButton.ToolTip = "Click to edit, or drag hours, minutes or seconds.";
            var setAlarm = Find<Button>("SetAlarmButton");
            setAlarm.Content = editingScheduledAlarm ? "SAVE ALARM" : "SET ALARM";
            setAlarm.IsEnabled = (selectedAlarm == null || editingScheduledAlarm) &&
                (alarmInputMode == "clock" || engine.Settings.AlarmDelaySeconds > 0 || editingAlarmClock);
            var cancelOrReset = Find<Button>("CancelAlarmButton");
            cancelOrReset.IsEnabled = true;
            cancelOrReset.Content = selectedAlarm != null ? "CANCEL ALARM" : addingAlarm ? "CANCEL" : "RESET";
            cancelOrReset.ToolTip = selectedAlarm != null ? "Cancel this alarm" : addingAlarm ? "Discard the new alarm" : "Reset the alarm clock to zero";
            Find<TextBlock>("AlarmStatusLabel").Text = selectedAlarm != null ? FormatAlarmStatus(selectedAlarm.Remaining(now)) : addingAlarm ? "NEW ALARM" : "NO ALARM SET";
            RenderAlarmButtons(now);
            bool ready = !engine.Running && Math.Abs(engine.Remaining - engine.Duration) < 0.5;
            Find<Button>("TimerPlayButton").Content = engine.Running ? "Ⅱ  PAUSE" : ready ? "▶  START" : "▶  RESUME";
            Find<Button>("TimerPlayButton").IsEnabled = engine.Duration > 0 || editingTimerClock;
            Find<Button>("TimerResetButton").IsEnabled = seconds > 0;
            Find<Button>("StopwatchPlayButton").Content = engine.StopwatchRunning ? "■  STOP" : stopwatchElapsed > 0.5 ? "▶  RESUME" : "▶  START";
            double progress = engine.Duration > 0 ? Math.Max(0, Math.Min(1, 1 - engine.Remaining / engine.Duration)) : 0;
            int blocks = (int)(progress * 24);
            Find<TextBlock>("TimerProgress").Text = "[" + new string('█', blocks) + new string('░', 24 - blocks) + "]";
            double alarmProgress = selectedAlarm != null && selectedAlarm.Duration > 0 ? Math.Max(0, Math.Min(1, 1 - selectedAlarm.Remaining(now) / selectedAlarm.Duration)) : 0;
            int alarmBlocks = (int)(alarmProgress * 24);
            Find<TextBlock>("AlarmProgress").Text = "[" + new string('█', alarmBlocks) + new string('░', 24 - alarmBlocks) + "]";
            Find<Button>("LapButton").IsEnabled = engine.StopwatchRunning;
            UpdatePresetControls();
            var preview = new System.Collections.Generic.List<string>();
            if (engine.Running) preview.Add("TIMER " + timerClock);
            if (engine.StopwatchRunning) preview.Add("STOPWATCH " + stopwatchClock);
            var runningAlarms = engine.GetAlarms();
            for (int i = 0; i < runningAlarms.Count; i++) preview.Add(AlarmTrayLine(runningAlarms[i], i, runningAlarms.Count, now));
            string previewSummary = preview.Count == 0 ? "null:hour" : string.Join(" / ", preview);
            window.Title = previewSummary;
            if (trayHover != null) {
                if (DateTime.UtcNow >= trayStatusUntil) trayStatus = null;
                trayHover.SetContent(preview, trayStatus, MenuColor("Title"), MenuColor("Green"), MenuColor("Line"));
            }
            bool activeRunning = engine.Mode == "stopwatch" ? engine.StopwatchRunning : engine.Mode == "timer" && engine.Running;
            UpdateIcon((int)Math.Ceiling((engine.Mode == "stopwatch" ? stopwatchElapsed : engine.Mode == "alarm" ? (selectedAlarm == null ? 0 : selectedAlarm.Remaining(now)) : engine.Remaining) / 60));
            if (window.TaskbarItemInfo != null) {
                bool alarmProgressVisible = engine.Mode == "alarm" && selectedAlarm != null;
                double taskbarProgress = engine.Mode == "timer" ? progress : alarmProgressVisible ? alarmProgress : 0;
                window.TaskbarItemInfo.ProgressState = engine.Mode == "stopwatch" || (engine.Mode == "alarm" && !alarmProgressVisible) ? TaskbarItemProgressState.None : activeRunning || alarmProgressVisible ? TaskbarItemProgressState.Normal : ready ? TaskbarItemProgressState.None : TaskbarItemProgressState.Paused;
                window.TaskbarItemInfo.ProgressValue = taskbarProgress;
                window.TaskbarItemInfo.Description = TaskbarDescription(previewSummary);
            }
            if (tray.ContextMenuStrip != null && tray.ContextMenuStrip.Visible) RefreshTrayMenu();
        }
        SolidColorBrush Brush(string color) {
            int index = Array.IndexOf(ThemeCatalog.All[0].Colors, color.ToUpperInvariant());
            if (index >= 0) {
                var themed = window.Resources[ThemeCatalog.ResourceKeys[index]] as SolidColorBrush;
                if (themed != null) return themed;
            }
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)); brush.Freeze(); return brush;
        }
        Drawing.Color TrayColor(string key) {
            var color = ((SolidColorBrush)window.Resources[key]).Color;
            return Drawing.Color.FromArgb(color.R, color.G, color.B);
        }
        void ApplyTheme() {
            var theme = ThemeCatalog.Find(engine.Settings.Theme);
            for (int i = 0; i < ThemeCatalog.ResourceKeys.Length; i++) {
                string key = ThemeCatalog.ResourceKeys[i];
                var color = (Color)ColorConverter.ConvertFromString(theme.Colors[i]);
                window.Resources[key] = key == "GlowColor" ? (object)color : new SolidColorBrush(color);
            }
            UpdateAlarmModeColors();
            if (tray != null) {
                int minutes = iconMinute < 0 ? 25 : iconMinute;
                iconMinute = -1; UpdateIcon(minutes, true);
            }
            if (thumbPlay != null) thumbPlay.ImageSource = Glyph("▶");
            RefreshTrayMenu();
        }
        void CreateThemeSwatches() {
            var panel = Find<StackPanel>("ThemeSwatches");
            var style = (Style)window.FindResource("ThemeSwatchStyle");
            foreach (var theme in ThemeCatalog.All) {
                var swatch = new RadioButton {
                    Style = style, GroupName = "PhosphorColor", Tag = theme.Id, ToolTip = theme.Name,
                    Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(theme.Colors[0]))
                };
                System.Windows.Automation.AutomationProperties.SetName(swatch, theme.Name);
                swatch.Checked += delegate {
                    selectedTheme = theme.Id;
                    ApplyLiveSettings();
                };
                panel.Children.Add(swatch);
            }
            SelectThemeSwatch(ThemeCatalog.DefaultId);
        }
        void SelectThemeSwatch(string id) {
            var theme = ThemeCatalog.Find(id);
            foreach (RadioButton swatch in Find<StackPanel>("ThemeSwatches").Children) {
                if ((string)swatch.Tag == theme.Id) { swatch.IsChecked = true; break; }
            }
            selectedTheme = theme.Id;
        }
        void SetStatus(string message) {
            trayStatus = persistenceError ?? message;
            trayStatusUntil = DateTime.UtcNow.AddSeconds(4);
        }
        void ApplyDisplay() {
            ((UIElement)window.Content).Opacity = engine.Settings.Brightness;
            RefreshTrayMenu();
            var glow = engine.Settings.Effects ? new System.Windows.Media.Effects.DropShadowEffect { Color = (Color)window.Resources["GlowColor"], BlurRadius = 22, ShadowDepth = 0, Opacity = 0.23 } : null;
            Find<TextBlock>("TimerText").Effect = glow;
            Find<TextBlock>("StopwatchText").Effect = glow;
            Find<TextBlock>("AlarmClockText").Effect = glow;
            if (!engine.Settings.Effects) {
                Find<TextBlock>("GlitchText").Opacity = 0;
                Find<TextBlock>("StopwatchGlitchText").Opacity = 0;
            }
        }
        void WireLiveSettings() {
            foreach (string name in new[] { "SoundCheck", "EffectsCheck" }) {
                var check = Find<CheckBox>(name);
                check.Checked += delegate { ApplyLiveSettings(); };
                check.Unchecked += delegate { ApplyLiveSettings(); };
            }
            foreach (string name in new[] { "BrightnessSlider", "DragSensitivitySlider" }) {
                Find<Slider>(name).ValueChanged += delegate { ApplyLiveSettings(); };
            }
            Find<ComboBox>("StartupModeSelector").SelectionChanged += delegate { ApplyLiveSettings(); };
            Find<CheckBox>("StartupCheck").Click += delegate { ApplyStartupSetting(); };
            var sizeCheck = Find<CheckBox>("WindowSizeCheck");
            sizeCheck.Checked += delegate { ApplyWindowSizeSetting(); };
            sizeCheck.Unchecked += delegate { ApplyWindowSizeSetting(); };
            Click("ResetWindowSizeButton", ResetWindowSize);
        }
        void OpenSettings() {
            FinishAlarmClockEdit(true, false); FinishTimerClockEdit(true, false); FinishPresetEdit(true, false); FinishLapEdit(true, false);
            loading = true;
            Find<TextBlock>("OverlayTitle").Text = "SYSTEM CONFIG";
            Find<StackPanel>("ConfigPanel").Visibility = Visibility.Visible;
            Find<CheckBox>("SoundCheck").IsChecked = engine.Settings.Sound; Find<CheckBox>("EffectsCheck").IsChecked = engine.Settings.Effects;
            Find<ComboBox>("StartupModeSelector").SelectedValue = engine.Settings.StartupMode;
            SelectThemeSwatch(engine.Settings.Theme);
            Find<Slider>("BrightnessSlider").Value = engine.Settings.Brightness;
            Find<Slider>("DragSensitivitySlider").Value = engine.Settings.DragSensitivity;
            startupError = null;
            var startupCheck = Find<CheckBox>("StartupCheck");
            startupCheck.IsEnabled = true;
            try { startupEnabled = DesktopIntegration.StartupEnabled(executable); startupCheck.IsChecked = startupEnabled; }
            catch { startupCheck.IsEnabled = false; startupError = "Could not read the Windows startup setting."; }
            UpdateConfigError();
            Find<System.Windows.Controls.Border>("Overlay").Visibility = Visibility.Visible;
            Find<Grid>("MainContent").Visibility = Visibility.Hidden;
            loading = false;
            settingsOpen = true;
        }
        void ApplyStartupSetting() {
            if (loading || !settingsOpen) return;
            var check = Find<CheckBox>("StartupCheck");
            try {
                setStartup(check.IsChecked == true);
                startupEnabled = check.IsChecked == true;
                engine.Settings.StartupConfigured = true;
                startupError = null;
                Save();
            } catch {
                check.IsChecked = startupEnabled;
                startupError = "Could not update Windows startup. Try toggling it again.";
                UpdateConfigError();
            }
        }
        void ApplyLiveSettings() {
            if (loading || !settingsOpen) return;
            engine.Settings.Sound = Find<CheckBox>("SoundCheck").IsChecked == true; engine.Settings.Effects = Find<CheckBox>("EffectsCheck").IsChecked == true;
            engine.Settings.Brightness = Find<Slider>("BrightnessSlider").Value;
            if (engine.Settings.Theme != selectedTheme) {
                engine.Settings.Theme = selectedTheme; ApplyTheme(); RenderLaps();
            }
            engine.Settings.DragSensitivity = Find<Slider>("DragSensitivitySlider").Value;
            var startupPage = Find<ComboBox>("StartupModeSelector").SelectedItem as ComboBoxItem;
            engine.Settings.StartupMode = startupPage == null ? "timer" : startupPage.Tag as string ?? "timer";
            ApplyDisplay(); Save(); Render();
        }
        void ToggleWindowSizeLock() {
            SetWindowSizeUnlocked(!engine.Settings.WindowSizeUnlocked);
            Save();
        }
        void ApplyWindowSizeSetting() {
            if (loading) return;
            SetWindowSizeUnlocked(Find<CheckBox>("WindowSizeCheck").IsChecked != true);
            Save();
        }
        void SetWindowSizeUnlocked(bool unlocked) {
            if (engine.Settings.WindowSizeUnlocked == unlocked) return;
            CaptureWindowSize();
            engine.Settings.WindowSizeUnlocked = unlocked;
            ApplyWindowSizing();
        }
        void CaptureWindowSize() {
            if (window.WindowState != WindowState.Normal) return;
            double width = window.IsLoaded ? window.ActualWidth : window.Width;
            double height = window.IsLoaded ? window.ActualHeight : window.Height;
            if (width >= Settings.DefaultWindowWidth && width <= 32767 && height >= Settings.MinimumWindowHeight && height <= 32767) {
                engine.Settings.WindowWidth = width; engine.Settings.WindowHeight = height;
            }
        }
        void ResetWindowSize() {
            engine.Settings.WindowWidth = Settings.DefaultWindowWidth;
            engine.Settings.WindowHeight = Settings.DefaultWindowHeight;
            RestoreWindowSize();
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(DockWindow));
            Save();
        }
        void RestoreWindowSize() {
            applyingWindowSizing = true;
            try {
                window.Width = engine.Settings.WindowWidth;
                window.Height = engine.Settings.WindowHeight;
            } finally { applyingWindowSizing = false; }
        }
        void ApplyWindowSizing() {
            bool unlocked = engine.Settings.WindowSizeUnlocked;
            applyingWindowSizing = true;
            try {
                window.ResizeMode = unlocked ? ResizeMode.CanResizeWithGrip : ResizeMode.NoResize;
                var chrome = WindowChrome.GetWindowChrome(window);
                if (chrome != null) chrome.ResizeBorderThickness = new Thickness(unlocked ? 8 : 0);
                string action = unlocked ? "Lock window size" : "Unlock window size";
                ((MenuItem)Find<System.Windows.Controls.Border>("TitleBar").ContextMenu.Items[0]).Header = action;
                var check = Find<CheckBox>("WindowSizeCheck");
                if (check.IsChecked != !unlocked) {
                    bool wasLoading = loading;
                    loading = true;
                    try { check.IsChecked = !unlocked; } finally { loading = wasLoading; }
                }
            } finally { applyingWindowSizing = false; }
        }
        void CloseOverlay() { settingsOpen = false; Find<System.Windows.Controls.Border>("Overlay").Visibility = Visibility.Collapsed; Find<Grid>("MainContent").Visibility = Visibility.Visible; }
        void UpdateConfigError() {
            var error = Find<TextBlock>("ConfigError");
            error.Text = (startupError ?? "") + (startupError != null && persistenceError != null ? "\n" : "") + (persistenceError ?? "");
            error.Visibility = error.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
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
            UpdateConfigError();
        }
    }
}
