using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Windows.Threading;

namespace DisplayFlow
{
    internal sealed class ShellBridge : IDisposable
    {
        public const string WindowName = "DisplayFlow · Shell bridge 1";
        private const int TrayMessage = 0x8044;
        private const int ActivateMessage = 0x8045;
        private const int IconId = 1;
        private const uint IconFlags = 1 | 2 | 4 | 0x80;
        private readonly HwndSource source;
        private readonly int taskbarCreated = Native.RegisterWindowMessage("TaskbarCreated");
        private readonly Dispatcher dispatcher;
        private readonly Func<Preferences> preferences;
        private readonly Func<string, bool> canAdjust;
        private readonly Native.HookCallback hookCallback;
        private readonly Dictionary<string, bool> shortcutStatus = new Dictionary<string, bool>();
        private readonly DispatcherTimer trayRetry;
        private IntPtr hook, icon, notifications;
        private bool installed, light, middleDown;
        private Native.Point middlePoint;
        private uint iconDpi;
        private string tooltip = "DisplayFlow";
        private readonly Queue<string> recentTips = new Queue<string>();
        private long clickTime;
        private long menuTime;
        private int lastHoverRead;
        private int wheelRemaining;
        private long wheelTime;
        private string wheelScope;
        private bool hoverKnown;
        private Native.Point hoverPoint;
        private IntPtr hoverRoot;
        private Rect accessibleIcon = Rect.Empty;
        private IntPtr accessibleRoot;
        private bool hoverLookup;
        private int lastHoverLookup;
        private int trayAttempts;
        private int hookedMoves, hookedWheels, shellMoves, hoverSearches;
        private Native.Point lastWheelPoint;

        internal string MouseDiagnostics()
        {
            Native.Point point;
            Native.GetCursorPos(out point);
            var root = Native.GetAncestor(Native.WindowFromPoint(point), 2);
            var name = new StringBuilder(128);
            Native.GetClassName(root, name, name.Capacity);
            return String.Format("installed={0}; hook={1}; move={2}; wheel={3}; shellMove={4}; lookup={5}; root={6}; nativeHover={7}; accessibility={8}; point={9},{10}; hoverPoint={11},{12}",
                installed, hook != IntPtr.Zero, hookedMoves, hookedWheels, shellMoves, hoverSearches, name, hoverKnown, accessibleIcon,
                lastWheelPoint.X, lastWheelPoint.Y, hoverPoint.X, hoverPoint.Y);
        }

        public event Action Panel = delegate { };
        public event Action SettingsRequested = delegate { };
        public event Action Menu = delegate { };
        public event Action<string> ShortcutPressed = delegate { };
        public event Action<string> MiddlePressed = delegate { };
        public event Action<string, int> Wheel = delegate { };
        public event Action Hovered = delegate { };
        public event Action DisplayChanged = delegate { };
        public event Action ThemeChanged = delegate { };
        public event Action EndSession = delegate { };

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct NotifyData
        {
            public int Size;
            public IntPtr Window;
            public uint Id, Flags, Callback;
            public IntPtr Icon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Tip;
            public uint State, StateMask;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Info;
            public uint Version;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)] public string Title;
            public uint InfoFlags;
            public Guid Guid;
            public IntPtr BalloonIcon;
        }

        [StructLayout(LayoutKind.Sequential)] private struct NotifyIdentifier
        {
            public int Size;
            public IntPtr Window;
            public uint Id;
            public Guid Guid;
        }

        [StructLayout(LayoutKind.Sequential)] private struct DeviceFilter
        {
            public int Size, Type, Reserved;
            public Guid Class;
            public short Name;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool Shell_NotifyIcon(uint message, ref NotifyData data);
        [DllImport("shell32.dll")] private static extern int Shell_NotifyIconGetRect(ref NotifyIdentifier id, out Native.Rect rect);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr RegisterDeviceNotification(IntPtr window, ref DeviceFilter filter, uint flags);
        [DllImport("user32.dll")] private static extern bool UnregisterDeviceNotification(IntPtr handle);

        public ShellBridge(Dispatcher dispatcher, Func<Preferences> preferences, Func<string, bool> canAdjust)
        {
            this.dispatcher = dispatcher;
            this.preferences = preferences;
            this.canAdjust = canAdjust;
            var parameters = new HwndSourceParameters(WindowName) { Width = 0, Height = 0, WindowStyle = unchecked((int)0x80000000) };
            source = new HwndSource(parameters);
            source.AddHook(Messages);
            hookCallback = MouseHook;
            var filter = new DeviceFilter { Size = Marshal.SizeOf(typeof(DeviceFilter)), Type = 5,
                Class = new Guid("E6F07B5F-EE97-4A90-B076-33F57BF4EAA7") };
            notifications = RegisterDeviceNotification(source.Handle, ref filter, 0);
            trayRetry = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            trayRetry.Tick += delegate { if (installed) trayRetry.Stop(); else InstallTray(); };
        }

        public IntPtr Handle { get { return source.Handle; } }

        public static void RevealExisting(bool settings)
        {
            Native.AllowSetForegroundWindow(-1);
            var window = Native.FindWindow(null, WindowName);
            if (window != IntPtr.Zero) Native.PostMessage(window, ActivateMessage, settings ? new IntPtr(1) : IntPtr.Zero, IntPtr.Zero);
        }

        private IntPtr Messages(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == TrayMessage)
            {
                var action = (int)(lParam.ToInt64() & 0xffff);
                if (action == 0x0200 || action == 0x0406)
                {
                    shellMoves++;
                    Native.Point cursor;
                    Native.GetCursorPos(out cursor);
                    long coordinates = wParam.ToInt64();
                    var delivered = new Native.Point { X = unchecked((short)coordinates), Y = unchecked((short)(coordinates >> 16)) };
                    hoverKnown = Near(cursor, delivered);
                    if (hoverKnown) hoverPoint = cursor;
                    if (hoverKnown) hoverRoot = PointerRoot(hoverPoint);
                    hoverKnown = hoverKnown && hoverRoot != IntPtr.Zero;
                    if (hoverKnown)
                    {
                        NotifyHover();
                        if (!hoverLookup && !accessibleIcon.Contains(cursor.X, cursor.Y))
                        {
                            var root = hoverRoot;
                            hoverLookup = true;
                            Later(() => InspectHover(root, cursor, true));
                        }
                    }
                }
                else if (action == 0x0202 || action == 0x0400 || action == 0x0401)
                {
                    long now = DateTime.UtcNow.Ticks;
                    if (now - clickTime > TimeSpan.FromMilliseconds(155).Ticks) { clickTime = now; Later(Panel); }
                }
                else if (action == 0x007B || action == 0x0205)
                {
                    long now = DateTime.UtcNow.Ticks;
                    if (now - menuTime > TimeSpan.FromMilliseconds(155).Ticks) { menuTime = now; Later(Menu); }
                }
                else if (action == 0x0208 && preferences().Middle != "off")
                    Later(() => MiddlePressed(preferences().Middle));
                handled = true;
            }
            else if (message == ActivateMessage) { Later(wParam == IntPtr.Zero ? Panel : SettingsRequested); handled = true; }
            else if (message == 0x0312)
            {
                int index = wParam.ToInt32() - 1;
                if (index >= 0 && index < Preferences.Actions.Length)
                {
                    string action = Preferences.Actions[index];
                    Later(() => ShortcutPressed(action));
                    handled = true;
                }
            }
            else if (message == taskbarCreated)
            {
                installed = false;
                hoverKnown = false;
                accessibleIcon = Rect.Empty;
                trayAttempts = 0;
                Later(delegate { InstallTray(); ThemeChanged(); });
            }
            else if (message == 0x02E0) Later(() => UpdateIcon(light));
            else if (message == 0x001A || message == 0x031A || message == 0x0320) Later(ThemeChanged);
            else if (message == 0x007E || (message == 0x0219 && (wParam.ToInt32() == 7 || wParam.ToInt32() == 0x8000 || wParam.ToInt32() == 0x8004)) ||
                (message == 0x0218 && (wParam.ToInt32() == 7 || wParam.ToInt32() == 18))) Later(DisplayChanged);
            else if (message == 0x0016 && wParam != IntPtr.Zero) EndSession();
            return IntPtr.Zero;
        }

        private void Later(Action action) { dispatcher.BeginInvoke(DispatcherPriority.Input, action); }

        private void NotifyHover()
        {
            int now = Environment.TickCount;
            int elapsed = unchecked(now - lastHoverRead);
            if (elapsed >= 0 && elapsed < 2000) return;
            lastHoverRead = now;
            Later(Hovered);
        }

        private NotifyData Data()
        {
            return new NotifyData { Size = Marshal.SizeOf(typeof(NotifyData)), Window = source.Handle, Id = IconId,
                Flags = IconFlags, Callback = TrayMessage, Icon = icon, Tip = tooltip, Version = 4 };
        }

        public bool IconRect(out Native.Rect rect)
        {
            var id = new NotifyIdentifier { Size = Marshal.SizeOf(typeof(NotifyIdentifier)), Window = source.Handle, Id = IconId };
            rect = new Native.Rect();
            return installed && Shell_NotifyIconGetRect(ref id, out rect) == 0 && rect.Width > 0 && rect.Height > 0;
        }

        public void SetTooltip(string text)
        {
            string tip = text.Length > 127 ? text.Substring(0, 126) + "…" : text;
            if (tip == tooltip) return;
            recentTips.Enqueue(tooltip);
            if (recentTips.Count > 12) recentTips.Dequeue();
            tooltip = tip;
            if (installed) { var data = Data(); data.Flags = 4 | 0x80; Shell_NotifyIcon(1, ref data); }
        }

        public void InstallTray()
        {
            if (installed) return;
            UpdateIcon(light);
            var data = Data();
            installed = Shell_NotifyIcon(0, ref data);
            if (installed) { Shell_NotifyIcon(4, ref data); trayRetry.Stop(); }
            else if (++trayAttempts < 6) trayRetry.Start();
            else { trayRetry.Stop(); Storage.Log("无法注册系统托盘图标"); }
        }

        public void UpdateIcon(bool systemLight)
        {
            light = systemLight;
            IntPtr tray = Native.FindWindow("Shell_TrayWnd", null);
            uint dpi = tray == IntPtr.Zero ? 96 : Math.Max(96u, Native.GetDpiForWindow(tray));
            if (icon != IntPtr.Zero && iconDpi == dpi && lastIconLight == light) return;
            IntPtr newIcon = Ui.TrayIcon(light, Math.Max(16, Native.GetSystemMetricsForDpi(49, dpi)));
            if (newIcon == IntPtr.Zero) return;
            IntPtr previous = icon;
            icon = newIcon;
            iconDpi = dpi;
            lastIconLight = light;
            if (installed)
            {
                var data = Data();
                data.Flags = 2;
                Shell_NotifyIcon(1, ref data);
            }
            if (previous != IntPtr.Zero) Native.DestroyIcon(previous);
        }

        private bool lastIconLight;

        public void ConfigureMouse()
        {
            var config = preferences();
            bool enabled = config.Wheel != "off" || config.CtrlWheel != "off" || config.ShiftWheel != "off" || config.Middle != "off";
            if (enabled && hook == IntPtr.Zero)
            {
                hook = Native.SetWindowsHookEx(14, hookCallback, Native.GetModuleHandle(null), 0);
                if (hook == IntPtr.Zero) Storage.Log("注册托盘鼠标监听", Native.Error());
            }
            else if (!enabled && hook != IntPtr.Zero)
            {
                Native.UnhookWindowsHookEx(hook);
                hook = IntPtr.Zero;
            }
        }

        private IntPtr MouseHook(int code, IntPtr wParam, IntPtr data)
        {
            if (code < 0) return Native.CallNextHookEx(hook, code, wParam, data);
            int message = wParam.ToInt32();
            if (message == 0x0200)
            {
                hookedMoves++;
                var point = new Native.Point { X = Marshal.ReadInt32(data), Y = Marshal.ReadInt32(data, 4) };
                if (hoverKnown && !Near(point, hoverPoint)) hoverKnown = false;
                QueueHoverLookup(point);
            }
            if (message != 0x020A && message != 0x0207 && message != 0x0208)
                return Native.CallNextHookEx(hook, code, wParam, data);
            try
            {
                var input = (Native.MouseInput)Marshal.PtrToStructure(data, typeof(Native.MouseInput));
                if (message == 0x0208 && middleDown)
                {
                    middleDown = false;
                    string action = preferences().Middle;
                    if (action != "off" && (OverIcon(input.Point) ||
                        (input.Point.X == middlePoint.X && input.Point.Y == middlePoint.Y))) Later(() => MiddlePressed(action));
                    return new IntPtr(1);
                }
                if (message == 0x0208) return Native.CallNextHookEx(hook, code, wParam, data);
                if (message == 0x0207 && preferences().Middle != "off" && OverIcon(input.Point))
                {
                    middleDown = true;
                    middlePoint = input.Point;
                    return new IntPtr(1);
                }
                if (message == 0x020A)
                {
                    hookedWheels++;
                    lastWheelPoint = input.Point;
                    var config = preferences();
                    bool control = Native.GetAsyncKeyState(0x11) < 0, shift = Native.GetAsyncKeyState(0x10) < 0;
                    string scope = control && shift ? "off" : control ? config.CtrlWheel : shift ? config.ShiftWheel : config.Wheel;
                    if (scope != "off" && canAdjust(scope) && OverIcon(input.Point))
                    {
                        long now = DateTime.UtcNow.Ticks;
                        if (scope != wheelScope || now - wheelTime > TimeSpan.FromMilliseconds(500).Ticks) wheelRemaining = 0;
                        wheelScope = scope;
                        wheelTime = now;
                        wheelRemaining += unchecked((short)(input.Data >> 16));
                        int detents = wheelRemaining / 120;
                        wheelRemaining %= 120;
                        if (detents != 0) Later(() => Wheel(scope, detents));
                        return new IntPtr(1);
                    }
                }
            }
            catch (Exception error) { Later(() => Storage.Log("托盘鼠标事件", error)); }
            return Native.CallNextHookEx(hook, code, wParam, data);
        }

        private bool OverIcon(Native.Point point)
        {
            // Explorer sometimes returns the overflow chevron from Shell_NotifyIconGetRect.
            // Only an icon-specific shell callback or accessibility hit can qualify this point.
            if (!installed) return false;
            if (hoverKnown && Near(point, hoverPoint) && PointerRoot(point) == hoverRoot) return true;
            return accessibleIcon.Contains(point.X, point.Y) && PointerRoot(point) == accessibleRoot;
        }

        private static bool Near(Native.Point point, Native.Point reference)
        {
            return Math.Abs(point.X - reference.X) <= 2 && Math.Abs(point.Y - reference.Y) <= 2;
        }

        private void QueueHoverLookup(Native.Point point)
        {
            if (!installed || hoverKnown || hoverLookup) return;
            if (accessibleIcon.Contains(point.X, point.Y)) return;
            accessibleIcon = Rect.Empty;
            int now = Environment.TickCount;
            if (unchecked(now - lastHoverLookup) >= 0 && unchecked(now - lastHoverLookup) < 45) return;
            lastHoverLookup = now;
            var root = PointerRoot(point);
            if (root == IntPtr.Zero) return;
            hoverSearches++;
            hoverLookup = true;
            Later(() => InspectHover(root, point, false));
        }

        private async void InspectHover(IntPtr root, Native.Point point, bool confirmedByShell)
        {
            try
            {
                var tips = new HashSet<string>(recentTips.Concat(new[] { tooltip, "DisplayFlow" }).Select(CleanTip));
                var hit = await Task.Run(() => AccessibleIconAt(root, point, tips, confirmedByShell));
                Native.Point current;
                Native.GetCursorPos(out current);
                if (!hit.IsEmpty && hit.Contains(current.X, current.Y) && PointerRoot(current) == root)
                {
                    accessibleIcon = hit;
                    accessibleRoot = root;
                    NotifyHover();
                }
            }
            catch (Exception error) { Storage.Log("识别托盘悬停位置", error); }
            finally { hoverLookup = false; }
        }

        private static string CleanTip(string value)
        {
            return String.Join(" ", value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        private static Rect AccessibleIconAt(IntPtr window, Native.Point point, HashSet<string> tips, bool confirmedByShell)
        {
            try
            {
                var element = AutomationElement.FromPoint(new Point(point.X, point.Y));
                for (int depth = 0; element != null && depth < 7; depth++, element = TreeWalker.RawViewWalker.GetParent(element))
                {
                    var area = QualifiedIcon(element, point, tips, confirmedByShell);
                    if (!area.IsEmpty) return area;
                }
                var tray = AutomationElement.FromHandle(window);
                var visible = new PropertyCondition(AutomationElement.IsOffscreenProperty, false);
                foreach (AutomationElement child in tray.FindAll(TreeScope.Descendants, visible))
                {
                    var area = QualifiedIcon(child, point, tips, confirmedByShell);
                    if (!area.IsEmpty) return area;
                }
            }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }
            return Rect.Empty;
        }

        private static Rect QualifiedIcon(AutomationElement element, Native.Point point, HashSet<string> tips, bool confirmedByShell)
        {
            var data = element.Current;
            var area = data.BoundingRectangle;
            string name = data.Name;
            if (String.IsNullOrEmpty(name) || !area.Contains(point.X, point.Y) || area.Width > 240 || area.Height > 140) return Rect.Empty;
            string label = CleanTip(name);
            return tips.Contains(label) || (confirmedByShell && label.StartsWith("DisplayFlow ", StringComparison.Ordinal))
                ? area : Rect.Empty;
        }

        private static IntPtr PointerRoot(Native.Point point)
        {
            var window = Native.GetAncestor(Native.WindowFromPoint(point), 2);
            if (window == IntPtr.Zero) return IntPtr.Zero;
            var name = new StringBuilder(72);
            Native.GetClassName(window, name, name.Capacity);
            string shell = name.ToString();
            if (shell != "Shell_TrayWnd" && shell != "Shell_SecondaryTrayWnd" && shell != "NotifyIconOverflowWindow" && shell != "TopLevelWindowForOverflowXamlIsland")
                return IntPtr.Zero;
            return window;
        }

        public static bool IsSame(Shortcut a, Shortcut b) { return a.Key == b.Key && a.Modifiers == b.Modifiers; }

        public void RegisterShortcuts()
        {
            SuspendShortcuts();
            shortcutStatus.Clear();
            foreach (var action in Preferences.Actions)
            {
                var shortcut = preferences().Shortcuts[action];
                shortcutStatus[action] = !shortcut.Enabled || RegisterShortcut(action, shortcut);
            }
        }

        public void SuspendShortcuts()
        {
            for (int i = 0; i < Preferences.Actions.Length; i++) Native.UnregisterHotKey(source.Handle, i + 1);
        }

        public bool Conflict(string action) { return shortcutStatus.ContainsKey(action) && !shortcutStatus[action]; }

        private bool RegisterShortcut(string action, Shortcut shortcut)
        {
            return Native.RegisterHotKey(source.Handle, Array.IndexOf(Preferences.Actions, action) + 1, shortcut.Modifiers | 0x4000, (uint)shortcut.Key);
        }

        public bool ChangeShortcut(string action, Shortcut replacement, bool suspended = false)
        {
            var entries = preferences().Shortcuts;
            if (replacement.Enabled && Preferences.Actions.Any(a => a != action && entries[a].Enabled && IsSame(entries[a], replacement))) return false;
            var old = entries[action];
            Native.UnregisterHotKey(source.Handle, Array.IndexOf(Preferences.Actions, action) + 1);
            if (replacement.Enabled && !RegisterShortcut(action, replacement))
            {
                if (!suspended) shortcutStatus[action] = !old.Enabled || RegisterShortcut(action, old);
                return false;
            }
            entries[action] = replacement;
            shortcutStatus[action] = true;
            return true;
        }

        public void Dispose()
        {
            trayRetry.Stop();
            if (hook != IntPtr.Zero) Native.UnhookWindowsHookEx(hook);
            if (notifications != IntPtr.Zero) UnregisterDeviceNotification(notifications);
            foreach (var action in Preferences.Actions) Native.UnregisterHotKey(source.Handle, Array.IndexOf(Preferences.Actions, action) + 1);
            if (installed) { var data = Data(); Shell_NotifyIcon(2, ref data); }
            if (icon != IntPtr.Zero) Native.DestroyIcon(icon);
            source.RemoveHook(Messages);
            source.Dispose();
        }
    }
}
