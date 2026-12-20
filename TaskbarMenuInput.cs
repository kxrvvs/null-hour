using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Automation;
using Accessibility;

namespace NullHour {
    // Accessibility discovery runs separately from the mouse hook so Explorer can
    // never block the input callback. Only a verified null:hour button is captured.
    internal sealed class TaskbarMenuInput : IDisposable {
        internal sealed class ButtonTarget {
            public IntPtr Taskbar, TaskList;
            public Rectangle Bounds;
            public string Name;
        }
        sealed class Snapshot {
            public ButtonTarget[] Buttons;
            public Rectangle[] Taskbars;
            public DateTime Captured;
        }
        sealed class ClickRequest { public Point Point; public IntPtr Taskbar; }
        readonly Action<Point> openMenu;
        readonly Action<string> reportError;
        readonly AutoResetEvent refresh = new AutoResetEvent(false);
        readonly Thread inputThread, discoveryThread;
        readonly MouseProc mouseProc;
        readonly EventProc eventProc;
        volatile bool disposed;
        volatile Snapshot snapshot;
        ClickRequest captured, pending;
        IntPtr mouseHook, eventHook;
        uint inputThreadId;
        int revision;
        const uint ReplayMarker = 0x4E484D4E;

        public TaskbarMenuInput(Action<Point> openMenu, Action<string> reportError) {
            this.openMenu = openMenu; this.reportError = reportError;
            mouseProc = MouseCallback; eventProc = LayoutChanged;
            inputThread = new Thread(InputLoop) { IsBackground = true, Name = "null:hour taskbar input" };
            discoveryThread = new Thread(DiscoveryLoop) { IsBackground = true, Name = "null:hour taskbar discovery" };
            inputThread.SetApartmentState(ApartmentState.STA);
            discoveryThread.SetApartmentState(ApartmentState.MTA);
        }
        public void Start() { discoveryThread.Start(); inputThread.Start(); }
        void InputLoop() {
            inputThreadId = GetCurrentThreadId();
            NativeMessage message;
            PeekMessage(out message, IntPtr.Zero, 0, 0, 0);
            if (disposed) return;
            try {
                mouseHook = SetWindowsHookEx(14, mouseProc, GetModuleHandle(null), 0);
                if (mouseHook == IntPtr.Zero) { reportError("Could not enable the custom taskbar menu."); return; }
                eventHook = SetWinEventHook(0x8000, 0x800B, IntPtr.Zero, eventProc, 0, 0, 2);
                while (!disposed && GetMessage(out message, IntPtr.Zero, 0, 0) > 0) {
                    TranslateMessage(ref message); DispatchMessage(ref message);
                }
            } finally {
                if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
                if (eventHook != IntPtr.Zero) UnhookWinEvent(eventHook);
            }
        }
        void LayoutChanged(IntPtr hook, uint kind, IntPtr hwnd, int objectId, int childId, uint threadId, uint time) {
            if (kind != 0x8000 && kind != 0x8001 && kind != 0x8004 && kind != 0x800B) return;
            var current = snapshot;
            if (current == null) return;
            foreach (var target in current.Buttons) {
                if (hwnd == target.TaskList || hwnd == target.Taskbar) {
                    snapshot = null; Interlocked.Increment(ref revision); refresh.Set(); return;
                }
            }
        }
        IntPtr MouseCallback(int code, IntPtr wparam, IntPtr lparam) {
            if (code < 0 || disposed) return CallNextHookEx(IntPtr.Zero, code, wparam, lparam);
            try {
                int message = wparam.ToInt32();
                if (message != 0x0204 && message != 0x0205) return CallNextHookEx(IntPtr.Zero, code, wparam, lparam);
                var mouse = (MouseInfo)Marshal.PtrToStructure(lparam, typeof(MouseInfo));
                if (mouse.Extra.ToUInt64() == ReplayMarker) return CallNextHookEx(IntPtr.Zero, code, wparam, lparam);
                if (message == 0x0205 && captured != null) {
                    var click = captured; captured = null;
                    if ((GetAsyncKeyState(0x10) & 0x8000) == 0) {
                        Interlocked.Exchange(ref pending, click); refresh.Set();
                    } else Replay(click);
                    return new IntPtr(1);
                }
                if (message == 0x0204) {
                    captured = null;
                    var current = snapshot;
                    if (current != null) {
                        var point = new Point(mouse.Point.X, mouse.Point.Y);
                        IntPtr root = GetAncestor(WindowFromPoint(mouse.Point), 2);
                        var target = TargetAt(current.Buttons, point, root, (DateTime.UtcNow - current.Captured).TotalMilliseconds,
                            (GetAsyncKeyState(0x10) & 0x8000) != 0);
                        if (target != null) {
                            captured = new ClickRequest { Point = point, Taskbar = target.Taskbar };
                            return new IntPtr(1);
                        }
                    }
                }
            } catch { captured = null; }
            return CallNextHookEx(IntPtr.Zero, code, wparam, lparam);
        }
        internal static ButtonTarget TargetAt(ButtonTarget[] targets, Point point, IntPtr root, double ageMilliseconds, bool shift) {
            if (shift || ageMilliseconds < 0 || ageMilliseconds > 1500) return null;
            foreach (var target in targets) if (target.Taskbar == root && target.Bounds.Contains(point)) return target;
            return null;
        }
        internal static bool MatchesLabel(string name) {
            if (string.IsNullOrEmpty(name)) return false;
            foreach (string label in new[] { "NullHour", AppIdentity.Brand }) {
                if (name.Equals(label, StringComparison.OrdinalIgnoreCase)) return true;
                if (name.StartsWith(label + " -", StringComparison.OrdinalIgnoreCase)) {
                    string suffix = name.Substring(label.Length + 2).TrimStart();
                    if (suffix.Length > 0 && char.IsDigit(suffix[0])) return true;
                }
            }
            return false;
        }
        void DiscoveryLoop() {
            while (!disposed) {
                int generation = revision;
                var click = Interlocked.Exchange(ref pending, null);
                Snapshot current;
                try { current = Discover(); }
                catch {
                    snapshot = null;
                    if (click != null) Replay(click);
                    refresh.WaitOne(750); continue;
                }
                if (disposed) return;
                if (generation == revision) snapshot = current;
                if (click != null) {
                    NativePoint cursor;
                    if (GetCursorPos(out cursor) && Math.Abs(cursor.X - click.Point.X) <= 3 && Math.Abs(cursor.Y - click.Point.Y) <= 3) {
                        var target = TargetAt(current.Buttons, click.Point, click.Taskbar, 0, false);
                        if (target != null) {
                            try { openMenu(click.Point); } catch { Replay(click); }
                        } else Replay(click);
                    }
                }
                NativePoint position; bool overTaskbar = false;
                if (GetCursorPos(out position)) foreach (var bounds in current.Taskbars) {
                    if (bounds.Contains(position.X, position.Y)) { overTaskbar = true; break; }
                }
                refresh.WaitOne(overTaskbar ? 100 : 750);
            }
        }
        internal static ButtonTarget[] FindButtons() { return Discover().Buttons; }
        static Snapshot Discover() {
            var buttons = new List<ButtonTarget>(); var taskbars = new List<Rectangle>();
            EnumWindows(delegate(IntPtr hwnd, IntPtr extra) {
                string kind = ClassName(hwnd);
                if (kind != "Shell_TrayWnd" && kind != "Shell_SecondaryTrayWnd") return true;
                NativeRect rect; if (GetWindowRect(hwnd, out rect)) taskbars.Add(rect.Rectangle);
                bool classic = false;
                EnumChildWindows(hwnd, delegate(IntPtr child, IntPtr ignored) {
                    if (ClassName(child) == "MSTaskListWClass") {
                        classic = true; FindAccessibleButtons(hwnd, child, buttons);
                    }
                    return true;
                }, IntPtr.Zero);
                if (!classic) FindAutomationButtons(hwnd, buttons);
                return true;
            }, IntPtr.Zero);
            return new Snapshot { Buttons = buttons.ToArray(), Taskbars = taskbars.ToArray(), Captured = DateTime.UtcNow };
        }
        static void FindAccessibleButtons(IntPtr taskbar, IntPtr taskList, List<ButtonTarget> buttons) {
            object result = null;
            try {
                Guid iid = typeof(IAccessible).GUID;
                if (AccessibleObjectFromWindow(taskList, 0xFFFFFFFC, ref iid, out result) < 0) return;
                var accessible = result as IAccessible; if (accessible == null) return;
                int count = Math.Min(512, accessible.accChildCount);
                for (int child = 1; child <= count; child++) {
                    string name = accessible.get_accName(child);
                    if (!MatchesLabel(name)) continue;
                    int x, y, width, height; accessible.accLocation(out x, out y, out width, out height, child);
                    if (width > 0 && height > 0) buttons.Add(new ButtonTarget {
                        Taskbar = taskbar, TaskList = taskList, Bounds = new Rectangle(x, y, width, height), Name = name
                    });
                }
            } catch (COMException) { } catch (InvalidCastException) { }
            finally { if (result != null && Marshal.IsComObject(result)) Marshal.ReleaseComObject(result); }
        }
        static void FindAutomationButtons(IntPtr taskbar, List<ButtonTarget> buttons) {
            try {
                var root = AutomationElement.FromHandle(taskbar);
                var matches = root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button));
                foreach (AutomationElement item in matches) {
                    var info = item.Current;
                    if (!MatchesLabel(info.Name) || info.IsOffscreen) continue;
                    var rect = info.BoundingRectangle;
                    if (rect.Width > 0 && rect.Height > 0) buttons.Add(new ButtonTarget {
                        Taskbar = taskbar, Bounds = new Rectangle((int)rect.X, (int)rect.Y, (int)rect.Width, (int)rect.Height), Name = info.Name
                    });
                }
            } catch (ElementNotAvailableException) { } catch (InvalidOperationException) { } catch (COMException) { }
        }
        static void Replay(ClickRequest click) {
            NativePoint cursor;
            if (!GetCursorPos(out cursor) || Math.Abs(cursor.X - click.Point.X) > 3 || Math.Abs(cursor.Y - click.Point.Y) > 3 ||
                GetAncestor(WindowFromPoint(cursor), 2) != click.Taskbar) return;
            var input = new[] {
                new NativeInput { Mouse = new MouseInput { Flags = 0x0008, Extra = new UIntPtr(ReplayMarker) } },
                new NativeInput { Mouse = new MouseInput { Flags = 0x0010, Extra = new UIntPtr(ReplayMarker) } }
            };
            SendInput(2, input, Marshal.SizeOf(typeof(NativeInput)));
        }
        static string ClassName(IntPtr hwnd) { var text = new StringBuilder(256); GetClassName(hwnd, text, text.Capacity); return text.ToString(); }
        public void Dispose() {
            disposed = true; snapshot = null; refresh.Set();
            if (inputThreadId != 0) PostThreadMessage(inputThreadId, 0x0012, IntPtr.Zero, IntPtr.Zero);
            if (inputThread.IsAlive) inputThread.Join(500);
            if (discoveryThread.IsAlive) discoveryThread.Join(100);
        }
        delegate IntPtr MouseProc(int code, IntPtr wparam, IntPtr lparam);
        delegate void EventProc(IntPtr hook, uint kind, IntPtr hwnd, int objectId, int childId, uint threadId, uint time);
        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr extra);
        [StructLayout(LayoutKind.Sequential)] struct NativePoint { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect {
            public int Left, Top, Right, Bottom;
            public Rectangle Rectangle { get { return Rectangle.FromLTRB(Left, Top, Right, Bottom); } }
        }
        [StructLayout(LayoutKind.Sequential)] struct MouseInfo { public NativePoint Point; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int X, Y; public uint Data, Flags, Time; public UIntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct NativeInput { public uint Type; public MouseInput Mouse; }
        [StructLayout(LayoutKind.Sequential)] struct NativeMessage { public IntPtr Hwnd; public uint Message; public UIntPtr Wparam; public IntPtr Lparam; public uint Time; public NativePoint Point; public uint Private; }
        [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int type, MouseProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, EventProc callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool PeekMessage(out NativeMessage message, IntPtr hwnd, uint first, uint last, uint remove);
        [DllImport("user32.dll")] static extern int GetMessage(out NativeMessage message, IntPtr hwnd, uint first, uint last);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref NativeMessage message);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref NativeMessage message);
        [DllImport("user32.dll")] static extern bool PostThreadMessage(uint thread, uint message, IntPtr wparam, IntPtr lparam);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(NativePoint point);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc callback, IntPtr extra);
        [DllImport("user32.dll")] static extern bool EnumChildWindows(IntPtr hwnd, EnumWindowsProc callback, IntPtr extra);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("oleacc.dll")] static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid, [MarshalAs(UnmanagedType.Interface)] out object result);
        [DllImport("user32.dll")] static extern uint SendInput(uint count, NativeInput[] input, int size);
    }
}
