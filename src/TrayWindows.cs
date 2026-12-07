using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace DisplayFlow
{
    internal class TrayWindow : Window
    {
        private readonly ShellBridge shell;
        private bool closing;
        private bool closed;
        private Native.Rect anchor;
        private IntPtr monitor;
        private readonly int desiredWidth;

        public TrayWindow(ShellBridge shell, int width, string title)
        {
            this.shell = shell;
            desiredWidth = width;
            Title = title;
            Width = width;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            ShowInTaskbar = false;
            Topmost = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SizeToContent = SizeToContent.Height;
            UseLayoutRounding = true;
            TypeScale.Apply(this);
            Deactivated += delegate {
                Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => {
                    if (IsVisible && !IsActive) Dismiss();
                }));
            };
            Closed += delegate { closed = true; };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) { if (e.Key == Key.Escape) { Dismiss(); e.Handled = true; } };
        }

        public void Present(bool nearIcon = true)
        {
            Native.Point cursor;
            Native.GetCursorPos(out cursor);
            monitor = Native.MonitorFromPoint(cursor, 2);
            bool haveIcon = nearIcon && shell.IconRect(out anchor);
            var work = Native.Monitor(monitor).Work;
            if (!haveIcon)
                anchor = nearIcon ? new Native.Rect { Left = cursor.X - 1, Right = cursor.X + 1, Top = cursor.Y - 1, Bottom = cursor.Y + 1 }
                    : new Native.Rect { Left = work.Right - 21, Right = work.Right - 19, Top = work.Bottom - 1, Bottom = work.Bottom + 1 };
            if (haveIcon)
                monitor = Native.MonitorFromPoint(new Native.Point { X = (anchor.Left + anchor.Right) / 2, Y = (anchor.Top + anchor.Bottom) / 2 }, 2);
            Opacity = 0;
            PreparePosition();
            Show();
            PreparePosition();
            Native.SetForegroundWindow(Native.Handle(this));
            Activate();
            Ui.Fade(this, true, 195);
        }

        protected void PreparePosition()
        {
            if (monitor == IntPtr.Zero || Content == null) return;
            var info = Native.Monitor(monitor);
            var work = info.Work;
            double scale = Native.Dpi(monitor) / 96.0;
            Width = Math.Min(desiredWidth, Math.Max(180, work.Width / scale - 20));
            MaxHeight = Math.Max(120, work.Height / scale - 20);
            var root = (FrameworkElement)Content;
            root.Measure(new Size(Width, MaxHeight));
            int width = (int)Math.Ceiling(Width * scale), height = (int)Math.Ceiling(Math.Min(MaxHeight, root.DesiredSize.Height) * scale);
            int gap = (int)Math.Ceiling(9 * scale);
            int middleX = (anchor.Left + anchor.Right) / 2, middleY = (anchor.Top + anchor.Bottom) / 2;
            int x = middleX - width / 2, y = anchor.Top - height - gap;
            if (middleY <= work.Top || (work.Top > info.Bounds.Top && middleY < work.Top + gap)) y = Math.Max(work.Top, anchor.Bottom) + gap;
            else if (middleX <= work.Left || (work.Left > info.Bounds.Left && middleX < work.Left + gap))
            { x = Math.Max(work.Left, anchor.Right) + gap; y = middleY - height + gap; }
            else if (middleX >= work.Right || (work.Right < info.Bounds.Right && middleX > work.Right - gap))
            { x = Math.Min(work.Right, anchor.Left) - width - gap; y = middleY - height + gap; }
            else if (y < work.Top && anchor.Bottom + height + gap < work.Bottom) y = anchor.Bottom + gap;
            x = Math.Max(work.Left + gap, Math.Min(x, work.Right - width - gap));
            y = Math.Max(work.Top + gap, Math.Min(y, work.Bottom - height - gap));
            Native.Place(this, x, y, width, height);
        }

        public void Dismiss(bool immediate = false)
        {
            if (closed || (closing && !immediate)) return;
            closing = true;
            IsHitTestVisible = false;
            if (immediate) { BeginAnimation(OpacityProperty, null); Close(); }
            else Ui.Fade(this, false, 180, Close);
        }
    }

    internal sealed class PanelWindow : TrayWindow
    {
        private readonly Controller app;
        private readonly Dictionary<DisplayState, DisplayRow> rows = new Dictionary<DisplayState, DisplayRow>();

        public PanelWindow(Controller app) : base(app.Shell, 352, "DisplayFlow 快捷面板")
        {
            this.app = app;
            Rebuild();
        }

        public void Rebuild()
        {
            rows.Clear();
            var panel = new StackPanel();
            var settings = Ui.Button("打开设置", delegate { Dismiss(true); app.ShowSettings(); }, "settings", "icon");
            var bar = Ui.Pair(Ui.Text("DisplayFlow", TextRole.Product), settings);
            bar.Margin = new Thickness(0, 0, 0, 8);
            panel.Children.Add(bar);
            panel.Children.Add(Ui.Line());

            var stack = new StackPanel();
            foreach (var display in app.Brightness.Ordered())
            {
                var row = new DisplayRow(display, app.Brightness, true);
                rows[display] = row;
                if (stack.Children.Count > 0) stack.Children.Add(Ui.Line());
                stack.Children.Add(row.Element);
            }
            if (stack.Children.Count == 0)
            {
                string empty = app.Brightness.Discovering ? "正在检测显示器…" : "未检测到显示器";
                var message = Ui.Text(empty, color: "Muted");
                message.Margin = new Thickness(0, 14, 0, 16);
                stack.Children.Add(message);
            }
            var displayScroll = Ui.Scroll(stack);
            displayScroll.MaxHeight = 303;
            panel.Children.Add(displayScroll);
            panel.Children.Add(Ui.Line());

            var linked = Ui.Toggle("统一调节", app.Preferences.Linked, value => { app.Preferences.Linked = value; app.PreferencesChanged(false, false); });
            var linkRow = Ui.Pair(Ui.Text("统一调节"), linked);
            linkRow.Margin = new Thickness(0, 10, 0, 8);
            panel.Children.Add(linkRow);
            var themeRow = Ui.Pair(Ui.Text("Windows 主题"), ThemeControls());
            themeRow.Margin = new Thickness(0, 0, 0, 12);
            panel.Children.Add(themeRow);

            if (app.Preferences.Presets.Count > 0)
            {
                panel.Children.Add(Ui.Line());
                var strip = new WrapPanel { Margin = new Thickness(0, 12, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                foreach (var preset in app.Preferences.Presets.Take(12))
                {
                    var name = Ui.Text(preset.Name, TextRole.Caption);
                    name.MaxWidth = 109;
                    var action = Ui.Button(preset.Name, () => app.ApplyPreset(preset));
                    action.Content = name;
                    action.ToolTip = Ui.Tip(preset.Name);
                    action.Height = 29;
                    action.MinWidth = 55;
                    action.Padding = new Thickness(8, 0, 8, 0);
                    action.Margin = new Thickness(4, 0, 4, 6);
                    strip.Children.Add(action);
                }
                if (app.Preferences.Presets.Count > 12)
                {
                    var more = Ui.Button("所有预设", delegate { Dismiss(true); app.ShowSettings(3); }, null, "ghost");
                    more.Height = 29;
                    strip.Children.Add(more);
                }
                panel.Children.Add(strip);
            }
            Content = Ui.Frame(Ui.Scroll(panel), "Surface", 12, new Thickness(17, 12, 17, 12));
            if (IsVisible) PreparePosition();
        }

        private FrameworkElement ThemeControls()
        {
            var light = Ui.Button("Windows 浅色模式", () => app.SetTheme(true, true), "sun", app.Theme.Mode == "light" ? "activeIcon" : "icon");
            var dark = Ui.Button("Windows 深色模式", () => app.SetTheme(false, false), "moon", app.Theme.Mode == "dark" ? "activeIcon" : "icon");
            light.Width = dark.Width = 34;
            light.Height = dark.Height = 30;
            light.ToolTip = Ui.Tip("Windows 浅色模式");
            dark.ToolTip = Ui.Tip("Windows 深色模式");
            return app.Theme.Mode == "custom" ? Ui.Actions(8, Ui.Text("自定义", TextRole.Status, "Muted"), light, dark) : Ui.Actions(8, light, dark);
        }

        public void UpdateValue(DisplayState display)
        {
            DisplayRow row;
            if (rows.TryGetValue(display, out row)) row.Update();
        }
    }

    internal sealed class MenuWindow : TrayWindow
    {
        public MenuWindow(Controller app) : base(app.Shell, 218, "DisplayFlow 托盘菜单")
        {
            var content = new StackPanel();
            content.Children.Add(Ui.Button("快捷面板", delegate { Dismiss(true); app.OpenPanel(); }, "sliders", "nav"));
            content.Children.Add(Ui.Button("切换 Windows 深浅色", delegate { Dismiss(true); app.ToggleTheme(); }, "appearance", "nav"));
            content.Children.Add(Ui.Button("设置", delegate { Dismiss(true); app.ShowSettings(); }, "settings", "nav"));
            content.Children.Add(Ui.Line(new Thickness(4, 4, 4, 4)));
            content.Children.Add(Ui.Button("退出 DisplayFlow", app.Exit, "exit", "nav"));
            Content = Ui.Frame(content, "Surface", 10, new Thickness(6));
        }
    }

    internal sealed class OsdWindow : Window
    {
        private readonly Controller app;
        private readonly DispatcherTimer timer;
        private readonly TextBlock label;
        private readonly TabularReading reading;
        private readonly ProgressBar progress;
        private List<DisplayState> targets;
        private IntPtr monitor;
        private string position;
        private bool hiding;

        public OsdWindow(Controller app)
        {
            this.app = app;
            Title = "DisplayFlow 亮度";
            ShowActivated = false;
            ShowInTaskbar = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;
            Focusable = false;
            IsHitTestVisible = false;
            TypeScale.Apply(this);
            var body = new StackPanel();
            var header = new DockPanel();
            var icon = Ui.Icon("sun", 20, "Muted");
            icon.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(icon, Dock.Left);
            header.Children.Add(icon);
            label = Ui.Text("显示器亮度", TextRole.Caption, "Muted");
            header.Children.Add(label);
            reading = new TabularReading("—", TextRole.Reading) { HorizontalAlignment = HorizontalAlignment.Right };
            var numberField = new Grid { Width = 57 };
            numberField.Children.Add(reading);
            body.Children.Add(Ui.Pair(header, numberField, 12));
            progress = new ProgressBar { Minimum = 0, Maximum = 100, Style = Ui.Style("FlowProgress"), Margin = new Thickness(0, 6, 0, 2) };
            Ui.Name(progress, "亮度");
            body.Children.Add(progress);
            Content = Ui.Frame(body, "Surface", 11, new Thickness(13, 9, 13, 9), 232);
            Native.Passive(this, true);
            timer = new DispatcherTimer();
            timer.Tick += delegate { timer.Stop(); HideOsd(); };
        }

        public void ShowLevels(List<DisplayState> changed)
        {
            if (!app.Preferences.Osd || changed.Count == 0) return;
            Native.Point cursor;
            Native.GetCursorPos(out cursor);
            var selected = Native.MonitorFromPoint(cursor, 2);
            bool reposition = selected != monitor || position != app.Preferences.OsdPosition;
            monitor = selected;
            position = app.Preferences.OsdPosition;
            targets = changed;
            RenderLevels();
            if (!IsVisible)
            {
                Opacity = 0;
                Place();
                Show();
                Place();
            }
            else if (reposition) Place();
            if (!timer.IsEnabled || hiding) { hiding = false; Ui.Fade(this, true, 180); }
            timer.Stop();
            timer.Interval = TimeSpan.FromMilliseconds(app.Preferences.OsdMilliseconds);
            timer.Start();
        }

        public void UpdateValue(DisplayState state)
        {
            if (!IsVisible || hiding || targets == null || !targets.Contains(state)) return;
            RenderLevels();
        }

        private void RenderLevels()
        {
            label.Text = targets.Count > 1 ? "平均亮度档位" : app.Brightness.Name(targets[0]);
            var levels = targets.Select(d => d.TimedOut || d.Trouble ? d.Actual : d.Level).Where(level => level.HasValue).ToArray();
            int? shown = levels.Length == 0 ? (int?)null : (int)Math.Round(levels.Average(level => level.Value), MidpointRounding.AwayFromZero);
            reading.SetValue(shown.HasValue ? shown.Value + "%" : "—");
            progress.Value = shown ?? 0;
        }

        private void Place()
        {
            var frame = (FrameworkElement)Content;
            frame.Measure(new Size(Double.PositiveInfinity, Double.PositiveInfinity));
            var work = Native.Monitor(monitor).Work;
            double scale = Native.Dpi(monitor) / 96.0;
            int width = (int)Math.Ceiling(frame.DesiredSize.Width * scale), height = (int)Math.Ceiling(frame.DesiredSize.Height * scale);
            int x = work.Left + (work.Width - width) / 2, y = work.Top + (work.Height - height) / 2;
            int pad = (int)Math.Round(28 * scale);
            switch (position)
            {
                case "top": y = work.Top + pad; break;
                case "bottom": y = work.Bottom - height - pad; break;
                case "left": x = work.Left + pad; break;
                case "right": x = work.Right - width - pad; break;
            }
            Native.Place(this, x, y, width, height);
        }

        public void HideOsd(bool immediate = false)
        {
            timer.Stop();
            if (!IsVisible) return;
            hiding = true;
            if (immediate) Hide();
            else Ui.Fade(this, false, 190, () => { if (hiding) Hide(); });
        }
    }
}
