using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace DisplayFlow
{
    internal static class RuntimeChecks
    {
        [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
        [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);
        [DllImport("user32.dll")] private static extern void keybd_event(byte key, byte scan, uint flags, UIntPtr extra);
        [StructLayout(LayoutKind.Sequential)] private struct InputTime { public int Size, Tick; }
        [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref InputTime info);

        public static async Task Run(Controller app, SettingsWindow settings, List<string> notes)
        {
            Native.Point previous;
            Native.GetCursorPos(out previous);
            bool apps = app.Theme.AppsLight, system = app.Theme.SystemLight;
            var displays = app.Brightness.Displays.Where(d => d.CanAdjust && d.Target.Hardware != null && d.Actual.HasValue).ToArray();
            var startingLevels = displays.ToDictionary(d => d.Id, d => d.Actual.Value);
            var previousLink = app.Preferences.Linked;
            var previousMode = app.Preferences.LinkMode;
            var activated = new List<string>();
            var wheels = new List<string>();
            int middles = 0;
            int panelClicks = 0, menuClicks = 0;
            Action<string> shortcut = action => activated.Add(action);
            Action<string, int> wheel = (scope, amount) => wheels.Add(scope + ":" + amount);
            Action<string> middle = action => middles++;
            Action panelClick = () => panelClicks++;
            Action menuClick = () => menuClicks++;
            app.Shell.ShortcutPressed += shortcut;
            app.Shell.Wheel += wheel;
            app.Shell.MiddlePressed += middle;
            app.Shell.Panel += panelClick;
            app.Shell.Menu += menuClick;
            Exception failure = null;
            try
            {
                settings.Hide();
                Combo(0x42, 0x11, 0x12);
                await Task.Delay(360);
                notes.Add("GlobalPanelWhileHidden=" + (activated.Contains("panel") && Visible<PanelWindow>()));
                CloseFlyouts();
                using (var duplicate = System.Diagnostics.Process.Start(System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName, "--startup"))
                {
                    await Task.Delay(290);
                    notes.Add("SingleInstanceRevealedPanel=" + (duplicate.HasExited && Visible<PanelWindow>()));
                }
                CloseFlyouts();
                var existingShortcut = app.Preferences.Shortcuts["allUp"];
                notes.Add("HotkeyInternalConflictDetected=" + !app.Shell.ChangeShortcut("panel", existingShortcut));

                Combo(0x44, 0x11, 0x12);
                await Task.Delay(380);
                app.Theme.Read();
                notes.Add("GlobalThemeToggle=" + (activated.Contains("theme") && app.Theme.SystemLight != system && app.Theme.AppsLight != system));
                app.SetTheme(!apps, system);
                await Task.Delay(180);
                notes.Add("WindowsCustomTheme=" + (app.Theme.AppsLight == !apps && app.Theme.SystemLight == system));
                app.SetTheme(apps, system);
                await Task.Delay(240);
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", true))
                    key.SetValue("AppsUseLightTheme", apps ? 0 : 1, Microsoft.Win32.RegistryValueKind.DWord);
                await Task.Delay(230);
                notes.Add("ExternalThemeChangeObserved=" + (app.Theme.AppsLight != apps));
                app.SetTheme(apps, system);

                if (displays.Length > 0) await BrightnessEvents(app, settings, notes, displays[0], activated);
                notes.Add("ControllableDisplaysForLink=" + displays.Length);
                if (displays.Length > 1) await LinkedModes(app, displays, notes);
                await WaitForInputPause();
                await TrayEvents(app, notes, wheels, () => middles, () => menuClicks, () => panelClicks);
                if (displays.Length > 0)
                {
                    app.Brightness.Set(displays[0], Different(displays[0].Actual.Value, 5), true);
                    await WaitWrite(displays[0]);
                    var osd = Application.Current.Windows.OfType<OsdWindow>().FirstOrDefault();
                    if (osd != null && osd.IsVisible) Verification.Snapshot(osd, System.IO.Path.Combine(Storage.DirectoryPath, "light-osd.png"));
                    notes.Add("OSDShown=" + (osd != null && osd.IsVisible));
                    await Task.Delay(app.Preferences.OsdMilliseconds + 240);
                    notes.Add("OSDDismissed=" + (osd != null && !osd.IsVisible));
                }
            }
            catch (Exception error) { failure = error; }
            finally
            {
                CloseFlyouts();
                app.SetTheme(apps, system);
                app.Preferences.Linked = previousLink;
                app.Preferences.LinkMode = previousMode;
                SetCursorPos(previous.X, previous.Y);
                app.Shell.ShortcutPressed -= shortcut;
                app.Shell.Wheel -= wheel;
                app.Shell.MiddlePressed -= middle;
                app.Shell.Panel -= panelClick;
                app.Shell.Menu -= menuClick;
                app.ShowSettings();
            }
            for (int i = 0; i < 30 && app.Brightness.Discovering; i++) await Task.Delay(100);
            app.Brightness.Refresh();
            for (int i = 0; i < 50 && app.Brightness.Discovering; i++) await Task.Delay(100);
            var present = app.Brightness.Displays.Where(d => startingLevels.ContainsKey(d.Id) && d.CanAdjust).ToArray();
            foreach (var state in present) app.Brightness.Set(state, startingLevels[state.Id], true);
            await Task.WhenAll(present.Select(WaitWrite));
            notes.Add("BrightnessRestored=" + (present.Length == displays.Length && present.All(d => d.Actual == startingLevels[d.Id])));
            foreach (var state in present) notes.Add("RestoredDisplay=" + state.Target.Name + " target=" + startingLevels[state.Id] + " readback=" + state.Actual);
            notes.Add("ThemeRestored=" + (app.Theme.AppsLight == apps && app.Theme.SystemLight == system));
            if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
        }

        private static async Task LinkedModes(Controller app, DisplayState[] displays, List<string> notes)
        {
            var preset = Preferences.MakePreset("验证", null, "keep");
            for (int i = 0; i < displays.Length; i++) preset.Targets[displays[i].Id] = (i % 2 == 0) ? 33 : 47;
            app.ApplyPreset(preset);
            await Task.WhenAll(displays.Select(WaitWrite));
            notes.Add("PerDisplayPreset=" + displays.All(d => d.Actual == preset.Targets[d.Id]));
            var before = displays.ToDictionary(d => d.Id, d => d.Actual);
            app.Preferences.Linked = true;
            app.Preferences.LinkMode = "relative";
            app.Brightness.Set(displays[0], (before[displays[0].Id] ?? 33) + 5, false);
            await Task.WhenAll(displays.Select(WaitWrite));
            notes.Add("RelativeLinkPreservedDifference=" + displays.All(d => before[d.Id].HasValue && d.Actual == before[d.Id] + 5));
            var osd = Application.Current.Windows.OfType<OsdWindow>().FirstOrDefault(w => w.IsVisible);
            if (osd != null) Verification.Snapshot(osd, System.IO.Path.Combine(Storage.DirectoryPath, "light-osd-multiple.png"));
            app.Preferences.LinkMode = "same";
            app.Brightness.Set(displays[0], 43, false);
            await Task.WhenAll(displays.Select(WaitWrite));
            notes.Add("AbsoluteLinkEqualized=" + displays.All(d => d.Actual == 43));
            app.Preferences.Linked = false;
            app.Preferences.LinkMode = "relative";
        }

        private static async Task BrightnessEvents(Controller app, SettingsWindow settings, List<string> notes, DisplayState first, List<string> activated)
        {
            app.ShowSettings(0);
            await Task.Delay(150);
            var slider = Visual<Slider>(settings, app.Brightness.Name(first) + "亮度");
            int old = first.Actual.Value;
            if (slider != null) slider.Value = Different(old, 9);
            await WaitWrite(first);
            notes.Add("IndividualSlider=" + (slider != null && first.Actual != old && !first.Trouble) + " " + old + "->" + first.Actual);
            var number = Visual<TextBox>(settings, app.Brightness.Name(first) + "亮度百分比");
            old = first.Actual.Value;
            if (number != null)
            {
                number.Focus();
                number.Text = Different(old, 6).ToString();
                Combo(0x0d);
            }
            await WaitWrite(first);
            notes.Add("IndividualNumericInput=" + (number != null && first.Actual != old && !first.Trouble) + " " + old + "->" + first.Actual);
            settings.Hide();
            old = first.Actual.Value;
            Combo(0x26, 0x11, 0x12);
            await WaitWrite(first);
            notes.Add("GlobalBrightness=" + activated.Contains("allUp") + " " + old + "->" + first.Actual);
        }

        private static async Task TrayEvents(Controller app, List<string> notes, List<string> events, Func<int> middles, Func<int> menus, Func<int> panels)
        {
            var pinned = await LocateIcon();
            Native.Rect rect;
            if (pinned == null && app.Shell.IconRect(out rect))
            {
                CursorAt(rect);
                await Task.Delay(125);
                int before = events.Count;
                Scroll();
                await Task.Delay(160);
                notes.Add("TrayChevronWheelIgnored=" + (before == events.Count));
                Click(0x0002, 0x0004);
                await Task.Delay(420);
                pinned = await LocateIcon();
            }
            notes.Add("ActualTrayIconLocated=" + (pinned != null));
            if (pinned == null) { Combo(0x1b); return; }
            await Hover(pinned.Value);
            notes.Add("TrayTarget=" + pinned.Value);
            var pointDescription = await Task.Run(() => DescribeHit(pinned.Value));
            notes.Add("TrayPointHit=" + pointDescription);
            int expected = events.Count;
            Scroll();
            await Task.Delay(245);
            bool ordinary = events.Count > expected && events[expected] == "all:1";
            notes.Add("TrayMouseDiagnostics=" + app.Shell.MouseDiagnostics());
            if (!ordinary) ordinary = await RepeatWheel(app, events, "all", 0);
            notes.Add("TrayDefaultWheel=" + ordinary);
            if (app.Brightness.HasScope("internal"))
            {
                notes.Add("TrayCtrlWheel=" + await RepeatWheel(app, events, "internal", 0x11));
            }
            if (app.Brightness.HasScope("external")) notes.Add("TrayShiftWheel=" + await RepeatWheel(app, events, "external", 0x10));
            int lastMiddle = middles();
            await ClickIcon(app, 0x0020, 0x0040);
            await Task.Delay(240);
            notes.Add("TrayMiddleClick=" + (middles() > lastMiddle));
            int lastMenu = menus();
            if (!await ClickIcon(app, 0x0008, 0x0010)) return;
            await Task.Delay(110);
            notes.Add("TrayMenuShown=" + Visible<MenuWindow>() + "; callback=" + (menus() > lastMenu));
            CloseFlyouts();
            var background = app.ShowSettings();
            await Task.Delay(130);
            int lastPanel = panels();
            if (!await ClickIcon(app, 0x0002, 0x0004)) return;
            await Task.Delay(115);
            bool opened = Visible<PanelWindow>();
            notes.Add("TrayPanelShown=" + opened + "; callback=" + (panels() > lastPanel));
            var outside = background.PointToScreen(new Point(212, 24));
            SetCursorPos((int)outside.X, (int)outside.Y);
            Click(0x0002, 0x0004);
            await Task.Delay(240);
            notes.Add("PanelDismissedOutside=" + (opened && !Visible<PanelWindow>()));

            var disabledTarget = await OpenIconOverflow(app);
            if (!disabledTarget.HasValue) return;
            await Hover(disabledTarget.Value);
            expected = events.Count;
            var oldWheel = app.Preferences.Wheel;
            app.Preferences.Wheel = "off";
            try { Scroll(); await Task.Delay(180); }
            finally { app.Preferences.Wheel = oldWheel; }
            notes.Add("DisabledTrayWheelIgnored=" + (events.Count == expected));
            Combo(0x1b);
        }

        private static async Task<bool> RepeatWheel(Controller app, List<string> events, string scope, byte modifier)
        {
            for (int i = 0; i < 3; i++)
            {
                var icon = await OpenIconOverflow(app);
                if (!icon.HasValue) return false;
                await Hover(icon.Value);
                Native.Point cursor;
                Native.GetCursorPos(out cursor);
                if (Math.Abs(cursor.X - icon.Value.X) > 10 || Math.Abs(cursor.Y - icon.Value.Y) > 10) continue;
                int before = events.Count;
                if (modifier != 0) Hold(modifier, true);
                try
                {
                    if (modifier != 0) await Task.Delay(55);
                    Scroll();
                    await Task.Delay(200);
                }
                finally { if (modifier != 0) Hold(modifier, false); }
                if (events.Skip(before).Contains(scope + ":1")) return true;
            }
            return false;
        }

        private static Task<Point?> LocateIcon()
        {
            return Task.Run(() => FindIcon(Native.FindWindow("TopLevelWindowForOverflowXamlIsland", null)) ??
                FindIcon(Native.FindWindow("NotifyIconOverflowWindow", null)) ?? FindIcon(Native.FindWindow("Shell_TrayWnd", null)));
        }

        private static async Task<bool> ClickIcon(Controller app, uint down, uint up)
        {
            var icon = await OpenIconOverflow(app);
            if (icon == null) return false;
            await Hover(icon.Value);
            Native.Point cursor;
            Native.GetCursorPos(out cursor);
            if (Math.Abs(cursor.X - icon.Value.X) > 10 || Math.Abs(cursor.Y - icon.Value.Y) > 10) return false;
            Click(down, up);
            return true;
        }

        private static async Task<Point?> OpenIconOverflow(Controller app)
        {
            var icon = await LocateIcon();
            if (icon == null)
            {
                Native.Rect rect;
                if (!app.Shell.IconRect(out rect)) return null;
                CursorAt(rect);
                Click(0x0002, 0x0004);
                await Task.Delay(370);
                icon = await LocateIcon();
            }
            return icon;
        }

        private static async Task WaitForInputPause()
        {
            for (int i = 0; i < 32; i++)
            {
                var input = new InputTime { Size = Marshal.SizeOf(typeof(InputTime)) };
                if (!GetLastInputInfo(ref input) || unchecked(Environment.TickCount - input.Tick) >= 1200) return;
                await Task.Delay(250);
            }
        }

        private static async Task Hover(Point point)
        {
            SetCursorPos((int)point.X - 4, (int)point.Y);
            await Task.Delay(65);
            mouse_event(0x0001, 2, 0, 0, UIntPtr.Zero);
            await Task.Delay(125);
        }

        private static Point? FindIcon(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return null;
            try
            {
                var root = AutomationElement.FromHandle(hwnd);
                foreach (AutomationElement element in root.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.IsOffscreenProperty, false)))
                {
                    var area = element.Current.BoundingRectangle;
                    string name = element.Current.Name;
                    if (String.IsNullOrEmpty(name) || !name.StartsWith("DisplayFlow", StringComparison.Ordinal) || area.IsEmpty || area.Width >= 250 || area.Height >= 140) continue;
                    Point click;
                    if (element.TryGetClickablePoint(out click) && area.Contains(click)) return click;
                    return new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
                }
            }
            catch (ElementNotAvailableException) { }
            catch (COMException) { }
            return null;
        }

        private static string DescribeHit(Point point)
        {
            try
            {
                var element = AutomationElement.FromPoint(point);
                var path = new List<string>();
                for (int i = 0; element != null && i < 3; i++, element = TreeWalker.RawViewWalker.GetParent(element))
                {
                    var data = element.Current;
                    path.Add(data.ControlType.ProgrammaticName + "/" + data.Name.Replace("\r", "").Replace("\n", " ") + "/" + data.BoundingRectangle);
                }
                return String.Join(" -> ", path);
            }
            catch (Exception error) { return error.GetType().Name; }
        }

        private static bool Visible<T>() where T : Window { return Application.Current.Windows.OfType<T>().Any(w => w.IsVisible); }
        private static void CloseFlyouts() { foreach (var window in Application.Current.Windows.OfType<TrayWindow>().ToArray()) window.Dismiss(true); }
        private static int Different(int value, int step) { return value <= 100 - step ? value + step : value - step; }

        private static async Task WaitWrite(DisplayState display)
        {
            await Task.Delay(120);
            for (int i = 0; i < 28 && (display.Running || display.Requested.HasValue); i++) await Task.Delay(90);
        }

        private static T Visual<T>(DependencyObject root, string name) where T : DependencyObject
        {
            if (root is T && AutomationProperties.GetName(root) == name) return (T)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var item = Visual<T>(VisualTreeHelper.GetChild(root, i), name);
                if (item != null) return item;
            }
            return null;
        }

        private static void CursorAt(Native.Rect rect) { SetCursorPos((rect.Left + rect.Right) / 2, (rect.Top + rect.Bottom) / 2); }
        private static void Hold(byte key, bool down) { keybd_event(key, 0, down ? 0u : 2u, UIntPtr.Zero); }
        private static void Click(uint down, uint up) { mouse_event(down, 0, 0, 0, UIntPtr.Zero); mouse_event(up, 0, 0, 0, UIntPtr.Zero); }
        private static void Scroll() { mouse_event(0x0800, 0, 0, 120, UIntPtr.Zero); }
        private static void Combo(byte key, params byte[] modifiers)
        {
            foreach (byte modifier in modifiers) Hold(modifier, true);
            Hold(key, true); Hold(key, false);
            for (int i = modifiers.Length - 1; i >= 0; i--) Hold(modifiers[i], false);
        }
    }
}
