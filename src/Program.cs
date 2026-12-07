using System;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

[assembly: AssemblyTitle("DisplayFlow")]
[assembly: AssemblyDescription("Windows 显示器亮度与主题控制")]
[assembly: AssemblyProduct("DisplayFlow")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace DisplayFlow
{
    internal static class Program
    {
        public const string Version = "1.1.0";

        [STAThread]
        public static int Main(string[] args)
        {
            int diagnostic = Array.IndexOf(args, "--capture");
            bool capture = diagnostic >= 0 && diagnostic + 1 < args.Length;
            bool openSettings = args.Contains("--settings");
            if (capture)
                Storage.DirectoryPath = System.IO.Path.GetFullPath(args[diagnostic + 1]);
            bool first;
            using (var instance = new Mutex(true, @"Local\DisplayFlow.7435DBE9", out first))
            {
                if (!first)
                {
                    ShellBridge.RevealExisting(openSettings);
                    return 0;
                }
                try
                {
                    AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
                    AppContext.SetSwitch("Switch.UseLegacyAccessibilityFeatures", false);
                    var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) {
                        Storage.Log("未处理的异常", e.ExceptionObject as Exception);
                    };
                    application.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e) {
                        Storage.Log("界面异常", e.Exception);
                        application.Shutdown(1);
                    };
                    Ui.Initialize();
                    var app = new Controller(application.Dispatcher);
                    application.Exit += delegate { app.Dispose(); };
                    application.SessionEnding += delegate { app.Save(); };
                    application.Startup += delegate { app.Start(args.Contains("--startup"), openSettings, capture, args.Contains("--exercise")); };
                    return application.Run();
                }
                catch (Exception error) { Storage.Log("DisplayFlow 启动失败", error); return 1; }
            }
        }
    }

    internal sealed class Controller : IDisposable
    {
        private readonly Dispatcher dispatcher;
        private readonly DispatcherTimer saveTimer;
        private SettingsWindow settings;
        private PanelWindow panel;
        private MenuWindow menu;
        private OsdWindow osd;
        private bool defaultsDirty, disposed, capturing;
        private string currentSystemTheme;
        public Preferences Preferences { get; private set; }
        public Brightness Brightness { get; private set; }
        public WindowsTheme Theme { get; private set; }
        public ShellBridge Shell { get; private set; }
        public bool Exiting { get; private set; }

        public Controller(Dispatcher dispatcher)
        {
            this.dispatcher = dispatcher;
            Preferences = Storage.Load();
            Preferences.Startup = WindowsTheme.StartupEnabled();
            saveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(380) };
            saveTimer.Tick += delegate { saveTimer.Stop(); Save(); };
            Theme = new WindowsTheme(dispatcher);
            Brightness = new Brightness(() => Preferences);
            Shell = new ShellBridge(dispatcher, () => Preferences, Brightness.HasScope);
            Shell.Panel += () => OpenPanel();
            Shell.SettingsRequested += () => ShowSettings();
            Shell.Menu += OpenMenu;
            Shell.MiddlePressed += RunMiddle;
            Shell.Wheel += (scope, detents) => Brightness.Adjust(scope, detents * Preferences.Step);
            Shell.Hovered += Brightness.ReadVisible;
            Shell.ShortcutPressed += RunShortcut;
            Shell.DisplayChanged += Brightness.RequestRefresh;
            Shell.ThemeChanged += () => Theme.Read(true);
            Shell.EndSession += Save;
            Theme.Changed += SyncTheme;
            Brightness.LayoutChanged += MonitorLayout;
            Brightness.ValueChanged += DisplayValue;
            Brightness.SaveRequested += QueueSave;
            Brightness.Adjusted += displays => { if (Preferences.Osd) { if (osd == null) osd = new OsdWindow(this); osd.ShowLevels(displays); } };
        }

        public void Start(bool startup, bool openSettings, bool capture, bool exercise)
        {
            capturing = capture;
            SyncTheme();
            Shell.InstallTray();
            Shell.ConfigureMouse();
            Shell.RegisterShortcuts();
            Brightness.Refresh();
            if (capture)
            {
                dispatcher.BeginInvoke(new Action(async () => {
                    try { await Verification.Capture(this, exercise); }
                    catch (Exception error) { Storage.Log("界面验证失败", error); Application.Current.Shutdown(1); }
                }), DispatcherPriority.ApplicationIdle);
            }
            else if (openSettings || !Preferences.Hidden || (!startup && !Preferences.GuideSeen))
            {
                ShowSettings();
                if (!Preferences.GuideSeen) dispatcher.BeginInvoke(new Action(ShowGuide), DispatcherPriority.ApplicationIdle);
            }
        }

        private void SyncTheme()
        {
            bool dark = Preferences.Appearance == "system" ? !Theme.AppsLight : Preferences.Appearance == "dark";
            bool changed = dark != Ui.Dark;
            if (changed) Ui.SetPalette(dark);
            Ui.Motion = Preferences.Motion == "on" || (Preferences.Motion == "system" && SystemParameters.ClientAreaAnimation);
            Shell.UpdateIcon(Theme.SystemLight);
            if (settings != null) settings.SyncThemeSelectors();
            string windowsTheme = Theme.AppsLight + ":" + Theme.SystemLight;
            if (currentSystemTheme != windowsTheme)
            {
                currentSystemTheme = windowsTheme;
                if (panel != null && panel.IsVisible) panel.Rebuild();
            }
        }

        public void PreferencesChanged(bool displayLayout = false, bool updatePanel = true)
        {
            QueueSave();
            Shell.ConfigureMouse();
            if (displayLayout) Brightness.SettingsChanged();
            if (!Preferences.Osd && osd != null) osd.HideOsd(true);
            if (updatePanel)
            {
                SyncTheme();
                if (!displayLayout && panel != null && panel.IsVisible) panel.Rebuild();
            }
        }

        private void MonitorLayout()
        {
            if (settings != null) settings.DisplayChanged();
            if (panel != null && panel.IsVisible) panel.Rebuild();
            Tooltip();
        }

        private void DisplayValue(DisplayState display)
        {
            if (settings != null && settings.IsVisible) settings.UpdateValue(display);
            if (panel != null && panel.IsVisible) panel.UpdateValue(display);
            if (osd != null) osd.UpdateValue(display);
            Tooltip();
        }

        private void Tooltip()
        {
            var displays = Brightness.Ordered().Select(d => Brightness.Name(d) + "  " + Brightness.ValueLabel(d, true)).ToArray();
            string tip = displays.Length == 0 ? "DisplayFlow\n" + (Brightness.Discovering ? "正在检测显示器" : "未检测到显示器") :
                "DisplayFlow\n" + String.Join("\n", displays);
            Shell.SetTooltip(tip);
        }

        public SettingsWindow ShowSettings(int page = -1)
        {
            if (settings == null) settings = new SettingsWindow(this);
            if (page >= 0) settings.Navigate(page);
            if (!settings.IsVisible) settings.Show();
            if (settings.WindowState == WindowState.Minimized) settings.WindowState = WindowState.Normal;
            settings.Activate();
            return settings;
        }

        public PanelWindow OpenPanel(bool nearIcon = true)
        {
            if (menu != null) menu.Dismiss(true);
            if (panel != null)
            {
                panel.Dismiss();
                return panel;
            }
            var open = new PanelWindow(this);
            panel = open;
            open.Closed += delegate { if (panel == open) panel = null; };
            open.Present(nearIcon);
            Brightness.ReadVisible();
            return open;
        }

        public MenuWindow OpenMenuWindow()
        {
            if (panel != null) panel.Dismiss(true);
            if (menu != null) menu.Dismiss(true);
            var open = new MenuWindow(this);
            menu = open;
            open.Closed += delegate { if (menu == open) menu = null; };
            open.Present();
            return open;
        }

        private void OpenMenu() { OpenMenuWindow(); }

        private void RunShortcut(string action)
        {
            switch (action)
            {
                case "theme": ToggleTheme(); break;
                case "panel": OpenPanel(false); break;
                case "allUp": Brightness.Adjust("all", Preferences.Step); break;
                case "allDown": Brightness.Adjust("all", -Preferences.Step); break;
                case "internalUp": Brightness.Adjust("internal", Preferences.Step); break;
                case "internalDown": Brightness.Adjust("internal", -Preferences.Step); break;
            }
        }

        private void RunMiddle(string action)
        {
            if (action == "theme") ToggleTheme();
            else if (action == "panel") OpenPanel();
            else if (action == "settings") ShowSettings();
        }

        public void ToggleTheme() { SetTheme(!Theme.SystemLight, !Theme.SystemLight); }

        public void SetTheme(bool apps, bool system)
        {
            if (!Theme.Change(apps, system) && settings != null && settings.IsVisible)
                settings.ShowFeedback("Windows 主题更新失败。请查看本地日志。");
        }

        public void ApplyPreset(Preset preset)
        {
            if (preset.Theme != "keep") SetTheme(preset.Theme == "light", preset.Theme == "light");
            Brightness.ApplyPreset(preset);
        }

        public bool Reset()
        {
            if (Preferences.Startup && !WindowsTheme.Startup(false)) return false;
            Preferences = Preferences.Defaults();
            Preferences.GuideSeen = true;
            Shell.RegisterShortcuts();
            PreferencesChanged(true);
            return true;
        }

        public void ShowGuide()
        {
            var list = new StackPanel();
            AddGuide(list, "mouse", "在托盘直接滚动", "指向 DisplayFlow 图标后滚动。按住 Ctrl 只调内置屏，按住 Shift 只调外接屏。中键可切换 Windows 深浅色。");
            AddGuide(list, "sliders", "打开快捷面板", "单击图标打开面板。拖动滑块或点击百分比输入，统一调节可联动多台显示器。右键可进入设置。");
            AddGuide(list, "keyboard", "用键盘随时呼出", "Ctrl + Alt + B 打开面板，Ctrl + Alt + ↑ / ↓ 调节亮度。可在设置中更改组合键和编辑预设。");
            Dialogs.Show(settings, "开始使用 DisplayFlow", "", list, "完成", () => true, false);
            Preferences.GuideSeen = true;
            QueueSave();
        }

        private static void AddGuide(StackPanel list, string icon, string heading, string description)
        {
            var text = new StackPanel();
            text.Children.Add(Ui.Text(heading, TextRole.Label));
            var note = Ui.Wrapped(description, TextRole.Caption);
            note.Margin = new Thickness(0, 4, 0, 0);
            text.Children.Add(note);
            var row = new DockPanel { Margin = new Thickness(0, 7, 0, 9) };
            var mark = Ui.Icon(icon, 19, "Muted");
            mark.Margin = new Thickness(1, 1, 11, 0);
            mark.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(mark);
            row.Children.Add(text);
            list.Children.Add(row);
        }

        public void Exit()
        {
            if (Exiting) return;
            Exiting = true;
            dispatcher.BeginInvoke(new Action(() => Application.Current.Shutdown()));
        }

        private void QueueSave()
        {
            defaultsDirty = true;
            saveTimer.Stop();
            saveTimer.Start();
        }

        public void Save()
        {
            if (defaultsDirty || (!capturing && !System.IO.File.Exists(Storage.ConfigPath)))
                defaultsDirty = !Storage.Save(Preferences);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Exiting = true;
            saveTimer.Stop();
            Save();
            Theme.Dispose();
            Shell.Dispose();
            Brightness.Dispose();
        }
    }
}
