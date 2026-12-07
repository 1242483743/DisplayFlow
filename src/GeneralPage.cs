using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace DisplayFlow
{
    internal sealed partial class SettingsWindow
    {
        private void BuildGeneral()
        {
            var config = app.Preferences;
            Section("托盘操作", null, true);
            var step = Ui.Number("亮度步进百分点", config.Step, 58, 3, null);
            Action commit = delegate {
                int value;
                if (Int32.TryParse(step.Text, out value) && value >= 1 && value <= 100 && config.Step != value)
                {
                    config.Step = value;
                    app.PreferencesChanged();
                }
                step.Text = config.Step.ToString();
            };
            step.GotKeyboardFocus += delegate { step.SelectAll(); };
            step.LostKeyboardFocus += delegate { commit(); };
            step.PreviewKeyDown += delegate(object sender, System.Windows.Input.KeyEventArgs e) {
                if (e.Key == System.Windows.Input.Key.Enter) { commit(); step.SelectAll(); e.Handled = true; }
            };
            var stepRow = Ui.Actions(9, step, Ui.Text("百分点", TextRole.Caption, "Muted"));
            Row("亮度步进", "用于托盘滚轮和全局快捷键，可输入 1–100。", stepRow);
            WheelRow("滚轮", config.Wheel, value => config.Wheel = value);
            WheelRow("Ctrl + 滚轮", config.CtrlWheel, value => config.CtrlWheel = value);
            WheelRow("Shift + 滚轮", config.ShiftWheel, value => config.ShiftWheel = value);
            Row("鼠标中键", null, Ui.Choice("鼠标中键", new[] { "off", "theme", "panel", "settings" },
                new[] { "禁用", "切换 Windows 深浅色", "打开快捷面板", "打开设置" }, config.Middle,
                value => { config.Middle = value; app.PreferencesChanged(); }));

            Section("亮度浮层");
            Row("调节时显示", "亮度变化时短暂显示在当前屏幕上。", Ui.Toggle("亮度浮层", config.Osd,
                value => { config.Osd = value; app.PreferencesChanged(); }));
            Row("位置", null, Ui.Choice("亮度浮层位置", new[] { "bottom", "top", "left", "right", "center" },
                new[] { "底部居中", "顶部居中", "左侧居中", "右侧居中", "屏幕中央" }, config.OsdPosition,
                value => { config.OsdPosition = value; app.PreferencesChanged(); }));
            Row("显示时长", null, Ui.Choice("亮度浮层时长", new[] { "500", "900", "1200", "1600", "2200", "3500", "5000" },
                new[] { "0.5 秒", "0.9 秒", "1.2 秒", "1.6 秒", "2.2 秒", "3.5 秒", "5 秒" }, config.OsdMilliseconds.ToString(),
                value => { config.OsdMilliseconds = Int32.Parse(value); app.PreferencesChanged(); }));

            Section("启动与亮度记忆");
            Row("登录时启动", null, Ui.Toggle("登录时启动", config.Startup, value => {
                if (WindowsTheme.Startup(value)) { config.Startup = value; app.PreferencesChanged(); }
                else { Navigate(4, true); ShowFeedback("无法修改 Windows 登录启动项。"); }
            }));
            Row("启动时隐藏窗口", null, Ui.Toggle("启动时隐藏窗口", config.Hidden, value => { config.Hidden = value; app.PreferencesChanged(); }));
            Row("关闭设置时保留托盘", "可以随时从托盘菜单退出。", Ui.Toggle("关闭设置时保留托盘", config.CloseToTray,
                value => { config.CloseToTray = value; app.PreferencesChanged(); }));
            var restore = Ui.Toggle("启动时恢复上次亮度", config.Restore, value => { config.Restore = value; app.PreferencesChanged(); });
            restore.IsEnabled = config.Remember;
            Row("记住亮度", "保存成功写入并读回的亮度。", Ui.Toggle("记住亮度", config.Remember, value => {
                config.Remember = value;
                restore.IsEnabled = value;
                if (!value) foreach (var item in config.Displays.Values) if (item != null) item.Last = null;
                app.PreferencesChanged();
            }));
            Row("启动时恢复上次亮度", "自动应用到启动期间识别到的显示器。", restore);
        }

        private void WheelRow(string title, string current, Action<string> set)
        {
            Row(title, null, Ui.Choice(title, new[] { "off", "all", "internal", "external" }, new[] { "禁用", "所有可控显示器", "仅内置显示屏", "仅外接显示器" }, current,
                value => { set(value); app.PreferencesChanged(); }));
        }

        private void BuildAbout()
        {
            var mark = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 11) };
            mark.Children.Add(Ui.Brand(39));
            var product = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            product.Children.Add(Ui.Text("DisplayFlow", TextRole.Product));
            product.Children.Add(Ui.Text("版本 " + Program.Version, TextRole.Caption, "Muted"));
            mark.Children.Add(product);
            body.Children.Add(mark);
            Section("帮助与诊断");
            Row("使用引导", "查看托盘、快捷键和亮度联动的用法。", Ui.Button("查看引导", app.ShowGuide, "right"));
            Row("本地文件", "在本机保存设置和异常日志。", Ui.Button("打开文件夹", delegate {
                try
                {
                    System.IO.Directory.CreateDirectory(Storage.DirectoryPath);
                    Process.Start("explorer.exe", "\"" + Storage.DirectoryPath + "\"");
                }
                catch (Exception error) { Storage.Log("打开设置目录", error); ShowFeedback("无法打开设置目录。"); }
            }, "folder"));
            Row("恢复默认设置", "清除自定义命名、排序、亮度记忆和预设。", Ui.Button("恢复默认", delegate {
                if (Dialogs.Show(this, "恢复默认设置", "恢复后，自定义预设和快捷键将被清除。", null, "恢复默认", app.Reset)) Navigate(5);
            }));
            var info = Ui.Wrapped("支持 Windows 10 和 11。所有操作均在本地完成。", TextRole.Caption);
            info.Margin = new Thickness(0, 18, 0, 0);
            body.Children.Add(info);
        }
    }
}
