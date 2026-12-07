using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace DisplayFlow
{
    internal sealed partial class SettingsWindow : Window
    {
        private static readonly string[] PageLabels = { "显示器", "外观", "快捷键", "亮度预设", "通用设置", "关于" };
        private static readonly string[] PageGlyphs = { "display", "appearance", "keyboard", "sliders", "settings", "info" };
        private static readonly string[] PageDescriptions = {
            "查看已连接的屏幕，分别调节亮度。", "管理 DisplayFlow 和 Windows 的颜色模式。",
            "用全局快捷键调节亮度或打开面板。", "将常用亮度和 Windows 主题组合保存。",
            "自定义托盘、提示和启动行为。", "版本、使用引导和诊断信息。"
        };
        private readonly Controller app;
        private readonly StackPanel navigation;
        private readonly Grid content;
        private readonly Dictionary<DisplayState, DisplayRow> rows = new Dictionary<DisplayState, DisplayRow>();
        private StackPanel body;
        private ScrollViewer scroll;
        private TextBlock feedback;
        private ComboBox themeMode, appsMode, systemMode;
        private bool syncingTheme;
        private int page;

        public SettingsWindow(Controller app)
        {
            this.app = app;
            Title = "DisplayFlow";
            Width = 888;
            Height = 606;
            MinWidth = 620;
            MinHeight = 390;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.CanResize;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            TypeScale.Apply(this);
            SetResourceReference(BackgroundProperty, "Surface");
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, ResizeBorderThickness = new Thickness(6), GlassFrameThickness = new Thickness(0) });
            SourceInitialized += delegate { RenderChrome(); };

            var layout = new Grid();
            layout.SetResourceReference(Panel.BackgroundProperty, "Surface");
            layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(47) });
            layout.RowDefinitions.Add(new RowDefinition());
            layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(194) });
            layout.ColumnDefinitions.Add(new ColumnDefinition());
            var sidebar = new Border { BorderThickness = new Thickness(0, 0, 1, 0) };
            sidebar.SetResourceReference(Border.BorderBrushProperty, "Line");
            sidebar.SetResourceReference(Border.BackgroundProperty, "Base");
            Grid.SetRowSpan(sidebar, 2);
            layout.Children.Add(sidebar);

            var wordmark = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            wordmark.Children.Add(Ui.Brand(23));
            var product = Ui.Text("DisplayFlow", TextRole.Section);
            product.Margin = new Thickness(9, 0, 0, 0);
            wordmark.Children.Add(product);
            layout.Children.Add(wordmark);

            var titleStrip = new DockPanel { LastChildFill = true, Background = Brushes.Transparent };
            var windowControls = Ui.Actions(5, Ui.Button("最小化", () => WindowState = WindowState.Minimized, "min", "icon"),
                Ui.Button("最大化或还原", ToggleMaximize, "max", "icon"), Ui.Button("关闭窗口", Close, "close", "icon"));
            windowControls.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(windowControls, Dock.Right);
            titleStrip.Children.Add(windowControls);
            var drag = new Border { Background = Brushes.Transparent };
            drag.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ClickCount == 2) ToggleMaximize();
                else if (WindowState == WindowState.Normal)
                    try { DragMove(); } catch (InvalidOperationException) { }
            };
            titleStrip.Children.Add(drag);
            Grid.SetColumn(titleStrip, 1);
            layout.Children.Add(titleStrip);

            navigation = new StackPanel { Margin = new Thickness(11, 15, 11, 0) };
            Grid.SetRow(navigation, 1);
            layout.Children.Add(navigation);

            content = new Grid();
            content.RowDefinitions.Add(new RowDefinition());
            content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Grid.SetColumn(content, 1);
            Grid.SetRow(content, 1);
            layout.Children.Add(content);
            Content = layout;
            Closing += OnClosing;
            Activated += delegate { if (page == 0) app.Brightness.ReadVisible(); };
            SizeChanged += delegate { if (body != null) body.Margin = BodyMargin(); };
            Navigate(0);
        }

        private void ToggleMaximize()
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private Thickness BodyMargin()
        {
            double inset = ActualWidth > 720 ? 38 : 21;
            return new Thickness(inset, 8, inset, 32);
        }

        public void RenderChrome()
        {
            var handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            int round = 2, dark = Ui.Dark ? 1 : 0;
            Native.DwmSetWindowAttribute(handle, 33, ref round, 4);
            if (Native.DwmSetWindowAttribute(handle, 20, ref dark, 4) != 0) Native.DwmSetWindowAttribute(handle, 19, ref dark, 4);
        }

        private void OnClosing(object sender, CancelEventArgs args)
        {
            if (app.Exiting) return;
            args.Cancel = true;
            if (app.Preferences.CloseToTray) Hide();
            else app.Exit();
        }

        public void Navigate(int index, bool keepScroll = false)
        {
            double offset = keepScroll && scroll != null ? scroll.VerticalOffset : 0;
            page = index;
            navigation.Children.Clear();
            for (int i = 0; i < PageLabels.Length; i++)
            {
                int next = i;
                var button = Ui.Button(PageLabels[i], () => Navigate(next), PageGlyphs[i], i == index ? "selected" : "nav");
                button.Height = 36;
                button.Margin = new Thickness(0, 0, 0, i == 3 ? 14 : 5);
                navigation.Children.Add(button);
            }

            content.Children.Clear();
            rows.Clear();
            body = new StackPanel { Margin = BodyMargin(), MaxWidth = 602, HorizontalAlignment = HorizontalAlignment.Stretch };
            scroll = Ui.Scroll(body);
            content.Children.Add(scroll);
            feedback = Ui.Wrapped("", TextRole.Caption);
            feedback.Visibility = Visibility.Collapsed;
            feedback.Margin = new Thickness(38, 0, 30, 13);
            Grid.SetRow(feedback, 1);
            content.Children.Add(feedback);

            var heading = Ui.Text(PageLabels[index], TextRole.PageTitle);
            body.Children.Add(heading);
            var description = Ui.Wrapped(PageDescriptions[index]);
            description.Margin = new Thickness(0, 8, 0, 24);
            body.Children.Add(description);
            switch (index)
            {
                case 0: BuildDisplays(); break;
                case 1: BuildAppearance(); break;
                case 2: BuildShortcuts(); break;
                case 3: BuildPresets(); break;
                case 4: BuildGeneral(); break;
                default: BuildAbout(); break;
            }
            if (offset > 0) { scroll.UpdateLayout(); scroll.ScrollToVerticalOffset(offset); }
        }

        public void DisplayChanged()
        {
            if (page == 0) Navigate(0, true);
        }

        public void UpdateValue(DisplayState display)
        {
            DisplayRow row;
            if (rows.TryGetValue(display, out row)) row.Update();
        }

        public void ShowFeedback(string message)
        {
            feedback.Text = message;
            feedback.Visibility = Visibility.Visible;
        }

        private void Section(string title, FrameworkElement action = null, bool first = false)
        {
            var label = Ui.Text(title, TextRole.Section);
            FrameworkElement header = action == null ? (FrameworkElement)label : Ui.Pair(label, action);
            header.Margin = new Thickness(0, first ? 0 : 21, 0, 11);
            body.Children.Add(header);
            body.Children.Add(Ui.Line());
        }

        private FrameworkElement Row(string title, string detail, FrameworkElement action, bool separator = true)
        {
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(Ui.Text(title, TextRole.Label));
            if (!String.IsNullOrEmpty(detail))
            {
                var subtitle = Ui.Wrapped(detail, TextRole.Caption);
                subtitle.Margin = new Thickness(0, 3, 0, 0);
                texts.Children.Add(subtitle);
            }
            var line = Ui.Pair(texts, action, 18);
            line.Margin = new Thickness(0, 11, 0, 11);
            line.MinHeight = 36;
            body.Children.Add(line);
            if (separator) body.Children.Add(Ui.Line());
            return line;
        }

        private void BuildDisplays()
        {
            var refresh = Ui.Button("重新检测", app.Brightness.Refresh, "refresh");
            refresh.IsEnabled = !app.Brightness.Discovering;
            var count = app.Brightness.Displays.Count;
            Section(app.Brightness.Discovering ? "正在检测显示器" : "已连接的显示器  ·  " + count, refresh, true);
            if (count == 0)
            {
                var text = Ui.Wrapped(app.Brightness.Discovering ? "正在读取 Windows 显示配置。" : "未检测到显示器。请检查连接后重新检测。");
                text.Margin = new Thickness(0, 15, 0, 19);
                body.Children.Add(text);
            }
            var sorted = app.Brightness.Ordered().ToArray();
            for (int i = 0; i < sorted.Length; i++)
            {
                var display = sorted[i];
                var row = new DisplayRow(display, app.Brightness, false);
                rows.Add(display, row);
                body.Children.Add(row.Element);
                var up = Ui.Button("向上移动", () => app.Brightness.Reorder(display, -1), "up", "icon");
                var down = Ui.Button("向下移动", () => app.Brightness.Reorder(display, 1), "down", "icon");
                up.IsEnabled = i > 0; down.IsEnabled = i < sorted.Length - 1;
                var actions = Ui.Actions(7, Ui.Button("重命名", () => Rename(display), "edit", "icon"), up, down);
                var method = display.Target.Hardware == null ? (display.Status ?? (display.Target.SharedDesktop ? "镜像显示器共用桌面区域" : "未检测到硬件亮度接口")) :
                    "硬件调光  ·  " + display.Target.Hardware.Kind;
                var foot = Ui.Pair(Ui.Wrapped(method, TextRole.Caption), actions);
                foot.Margin = new Thickness(0, 0, 0, 9);
                body.Children.Add(foot);
                if (display.CanSimulate)
                {
                    var toggle = Ui.Toggle("软件模拟调光", display.Simulated, value => {
                        app.Preferences.For(display.Id).Simulate = value;
                        app.PreferencesChanged(true);
                    });
                    var pair = Ui.Pair(Ui.Text("软件模拟调光", TextRole.Caption, "Muted"), toggle);
                    pair.Margin = new Thickness(0, 0, 0, 10);
                    pair.ToolTip = Ui.Tip("以透明浮层降低视觉亮度，硬件背光保持原值。");
                    body.Children.Add(pair);
                }
                body.Children.Add(Ui.Line());
            }
            Section("统一调节");
            Row("快捷面板联动", "启用后，拖动任意亮度滑块会同时调节可控显示器。",
                Ui.Toggle("快捷面板联动", app.Preferences.Linked, value => { app.Preferences.Linked = value; app.PreferencesChanged(); }));
            Row("联动方式", "同步增减保留各屏的档位差。不同屏幕使用相同档位时，实际观感仍可能不同。",
                Ui.Choice("联动方式", new[] { "relative", "same" }, new[] { "同步增减", "设为相同档位" }, app.Preferences.LinkMode,
                    value => { app.Preferences.LinkMode = value; app.PreferencesChanged(); }));
        }

        private void Rename(DisplayState display)
        {
            var input = Ui.Input("显示器名称", app.Preferences.For(display.Id).Name);
            input.MaxLength = 48;
            Dialogs.Show(this, "重命名显示器", "留空可恢复设备原名。", input, "保存", delegate {
                app.Preferences.For(display.Id).Name = input.Text.Trim();
                app.PreferencesChanged(true);
                return true;
            });
        }

        private static readonly string[] ColorKeys = { "light", "dark" };
        private static readonly string[] ColorLabels = { "浅色", "深色" };

        private void BuildAppearance()
        {
            Section("Windows 主题", null, true);
            themeMode = Ui.Choice("Windows 模式", new[] { "light", "dark", "custom" }, new[] { "浅色", "深色", "自定义" }, app.Theme.Mode, value => {
                if (syncingTheme) return;
                bool light = value == "light";
                if (value == "custom") app.SetTheme(!app.Theme.SystemLight, app.Theme.SystemLight);
                else app.SetTheme(light, light);
            });
            appsMode = Ui.Choice("应用程序颜色", ColorKeys, ColorLabels, app.Theme.AppsLight ? "light" : "dark",
                value => { if (!syncingTheme) app.SetTheme(value == "light", app.Theme.SystemLight); });
            systemMode = Ui.Choice("系统界面颜色", ColorKeys, ColorLabels, app.Theme.SystemLight ? "light" : "dark",
                value => { if (!syncingTheme) app.SetTheme(app.Theme.AppsLight, value == "light"); });
            Row("Windows 模式", "与 Windows 个性化颜色设置同步。", themeMode);
            Row("系统界面颜色", "开始菜单和任务栏。", systemMode);
            Row("应用程序颜色", "资源管理器和支持系统主题的应用。", appsMode);
            Section("DisplayFlow");
            Row("应用外观", "应用自身使用的颜色模式。",
                Ui.Choice("应用外观", new[] { "system", "light", "dark" }, new[] { "跟随系统", "浅色", "深色" }, app.Preferences.Appearance,
                    value => { app.Preferences.Appearance = value; app.PreferencesChanged(); }));
            Row("动态效果", "控制面板、开关和浮层的过渡动画。",
                Ui.Choice("动态效果", new[] { "system", "on", "off" }, new[] { "跟随系统", "开启", "关闭" }, app.Preferences.Motion,
                    value => { app.Preferences.Motion = value; app.PreferencesChanged(); }));
        }

        public void SyncThemeSelectors()
        {
            RenderChrome();
            if (page != 1 || themeMode == null) return;
            syncingTheme = true;
            themeMode.SelectedIndex = app.Theme.Mode == "custom" ? 2 : (app.Theme.Mode == "light" ? 0 : 1);
            appsMode.SelectedIndex = app.Theme.AppsLight ? 0 : 1;
            systemMode.SelectedIndex = app.Theme.SystemLight ? 0 : 1;
            syncingTheme = false;
        }
    }
}
