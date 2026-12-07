using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DisplayFlow
{
    internal sealed partial class SettingsWindow
    {
        private void BuildShortcuts()
        {
            Section("全局快捷键", Ui.Button("恢复默认", delegate {
                app.Preferences.Shortcuts = Preferences.DefaultShortcuts();
                app.Shell.RegisterShortcuts();
                app.PreferencesChanged();
                Navigate(2, true);
            }), true);
            for (int i = 0; i < Preferences.Actions.Length; i++)
            {
                string action = Preferences.Actions[i], label = Preferences.ActionLabels[i];
                var item = app.Preferences.Shortcuts[action];
                var edit = Ui.Button(KeyLabel(item), () => EditShortcut(action, label));
                edit.MinWidth = 125;
                var toggle = Ui.Toggle(label + "快捷键", item.Enabled, enabled => {
                    if (app.Shell.ChangeShortcut(action, new Shortcut { Key = item.Key, Modifiers = item.Modifiers, Enabled = enabled }))
                    {
                        app.PreferencesChanged();
                        Navigate(2, true);
                    }
                    else { Navigate(2, true); ShowFeedback("这个组合已被占用。请编辑快捷键并选择其他组合。"); }
                });
                var actions = Ui.Actions(12, edit, toggle);
                Row(label, app.Shell.Conflict(action) ? "注册失败 · 组合已被系统或其他应用占用" : null, actions);
            }
        }

        private void EditShortcut(string action, string label)
        {
            var original = app.Preferences.Shortcuts[action];
            var candidate = new Shortcut { Key = original.Key, Modifiers = original.Modifiers, Enabled = original.Enabled };
            var container = new StackPanel();
            var input = Ui.Input("按下快捷键组合", KeyLabel(candidate));
            input.IsReadOnly = true;
            var warning = Ui.Wrapped("", TextRole.Caption, "Danger");
            warning.Margin = new Thickness(0, 7, 0, 0);
            container.Children.Add(input);
            container.Children.Add(warning);
            input.Loaded += delegate { input.Focus(); };
            input.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                var mods = Keyboard.Modifiers;
                if ((key == Key.Escape || key == Key.Tab) && mods == ModifierKeys.None) return;
                e.Handled = true;
                if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                    key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin) return;
                if (mods == ModifierKeys.None && (key < Key.F2 || key > Key.F24))
                {
                    warning.Text = "请加入 Ctrl、Alt、Shift 或 Win 键。";
                    return;
                }
                candidate.Key = KeyInterop.VirtualKeyFromKey(key);
                candidate.Modifiers = (uint)mods;
                input.Text = KeyLabel(candidate);
                warning.Text = "";
            };
            app.Shell.SuspendShortcuts();
            try
            {
                if (Dialogs.Show(this, "编辑快捷键", label + "。点击输入框后按下新的组合键。", container, "保存", delegate {
                    if (!app.Shell.ChangeShortcut(action, candidate, true))
                    {
                        warning.Text = "这个组合已被占用。请选择其他组合。";
                        return false;
                    }
                    app.PreferencesChanged();
                    return true;
                })) Navigate(2, true);
            }
            finally { app.Shell.RegisterShortcuts(); }
        }

        internal static string KeyLabel(Shortcut shortcut)
        {
            var parts = new List<string>();
            if ((shortcut.Modifiers & 2) != 0) parts.Add("Ctrl");
            if ((shortcut.Modifiers & 1) != 0) parts.Add("Alt");
            if ((shortcut.Modifiers & 4) != 0) parts.Add("Shift");
            if ((shortcut.Modifiers & 8) != 0) parts.Add("Win");
            string name;
            switch (shortcut.Key)
            {
                case 0x25: name = "←"; break;
                case 0x26: name = "↑"; break;
                case 0x27: name = "→"; break;
                case 0x28: name = "↓"; break;
                default: name = KeyInterop.KeyFromVirtualKey(shortcut.Key).ToString(); break;
            }
            if (name.Length == 2 && name[0] == 'D' && Char.IsDigit(name[1])) name = name.Substring(1);
            parts.Add(name);
            return String.Join(" + ", parts);
        }

        private void BuildPresets()
        {
            Section("我的预设", Ui.Button("新建预设", () => EditPreset(null), "plus", "primary"), true);
            if (app.Preferences.Presets.Count == 0)
            {
                var empty = Ui.Wrapped("暂无预设。新建后可在托盘面板中直接应用。");
                empty.Margin = new Thickness(0, 14, 0, 0);
                body.Children.Add(empty);
            }
            foreach (var preset in app.Preferences.Presets.ToArray())
            {
                string summary = preset.Brightness.HasValue ? "默认 " + preset.Brightness.Value + "%" : "保留其他显示器亮度";
                if (preset.Targets.Count > 0) summary += "  ·  " + preset.Targets.Count + " 台单独设置";
                if (preset.Theme != "keep") summary += preset.Theme == "light" ? "  ·  浅色模式" : "  ·  深色模式";
                var apply = Ui.Button("应用", () => app.ApplyPreset(preset));
                var actions = Ui.Actions(9, apply, Ui.Button("编辑", () => EditPreset(preset)));
                Row(preset.Name, summary, actions);
            }
        }

        private void EditPreset(Preset preset)
        {
            bool isNew = preset == null;
            if (isNew) preset = Preferences.MakePreset("", null, "keep");
            var form = new StackPanel();
            var name = Ui.Input("预设名称", preset.Name);
            name.MaxLength = 30;
            AddField(form, "名称", name);
            var defaultLevel = Ui.Number("默认亮度百分比", preset.Brightness, 76, 4, null);
            var defaultRow = Ui.Pair(Ui.Wrapped("其他显示器的亮度 · 留空保留原值", TextRole.Caption), defaultLevel);
            defaultRow.Margin = new Thickness(0, 13, 0, 6);
            form.Children.Add(defaultRow);
            var levels = new Dictionary<string, TextBox>();
            var connected = app.Brightness.Ordered().ToArray();
            var known = connected.Select(d => d.Id).Concat(preset.Targets.Keys).Distinct();
            foreach (string id in known)
            {
                int number;
                var value = Ui.Number("指定显示器亮度百分比", preset.Targets.TryGetValue(id, out number) ? (int?)number : null, 76, 4, null);
                levels.Add(id, value);
                var display = connected.FirstOrDefault(d => d.Id == id);
                string title = display == null ? (app.Preferences.For(id).Name ?? "已断开的显示器") : app.Brightness.Name(display);
                var field = Ui.Pair(Ui.Text(title, TextRole.Caption), value);
                field.Margin = new Thickness(0, 6, 0, 6);
                form.Children.Add(field);
            }
            string mode = preset.Theme;
            var theme = Ui.Choice("预设 Windows 主题", new[] { "keep", "light", "dark" }, new[] { "保持当前主题", "浅色", "深色" }, mode, value => mode = value);
            var themeRow = Ui.Pair(Ui.Text("Windows 主题"), theme);
            themeRow.Margin = new Thickness(0, 9, 0, 5);
            form.Children.Add(themeRow);
            var warning = Ui.Wrapped("", TextRole.Caption, "Danger");
            form.Children.Add(warning);
            bool remove = false;
            if (!isNew)
            {
                var toggle = Ui.Toggle("删除此预设", false, value => remove = value);
                var delete = Ui.Pair(Ui.Text("删除此预设", TextRole.Caption, "Danger"), toggle);
                delete.Margin = new Thickness(0, 6, 0, 0);
                form.Children.Add(delete);
            }
            if (Dialogs.Show(this, isNew ? "新建预设" : "编辑预设", "单屏亮度优先于默认亮度。", form, "保存", delegate {
                if (remove)
                {
                    app.Preferences.Presets.Remove(preset);
                    app.PreferencesChanged();
                    return true;
                }
                string label = name.Text.Trim();
                if (label.Length == 0) { warning.Text = "请输入预设名称。"; return false; }
                if (app.Preferences.Presets.Any(p => p != preset && String.Equals(p.Name, label, StringComparison.CurrentCultureIgnoreCase)))
                { warning.Text = "已有同名预设。"; return false; }
                int? fallback;
                if (!ReadPercent(defaultLevel.Text, out fallback)) { warning.Text = "亮度需为 0 到 100 之间的整数。"; return false; }
                var targets = new Dictionary<string, int>();
                foreach (var pair in levels)
                {
                    int? value;
                    if (!ReadPercent(pair.Value.Text, out value)) { warning.Text = "请检查每台显示器的亮度输入。"; return false; }
                    if (value.HasValue) targets[pair.Key] = value.Value;
                }
                if (!fallback.HasValue && targets.Count == 0 && mode == "keep") { warning.Text = "请至少设置一项亮度或主题。"; return false; }
                preset.Name = label;
                preset.Brightness = fallback;
                preset.Targets = targets;
                preset.Theme = mode;
                if (isNew) app.Preferences.Presets.Add(preset);
                app.PreferencesChanged();
                return true;
            })) Navigate(3, true);
        }

        private static bool ReadPercent(string input, out int? value)
        {
            value = null;
            input = input.Trim().TrimEnd('%');
            if (input.Length == 0) return true;
            int amount;
            if (!Int32.TryParse(input, out amount) || amount < 0 || amount > 100) return false;
            value = amount;
            return true;
        }

        private static void AddField(StackPanel form, string label, FrameworkElement field)
        {
            var title = Ui.Text(label, TextRole.Caption, "Muted");
            title.Margin = new Thickness(0, 0, 0, 6);
            form.Children.Add(title);
            form.Children.Add(field);
        }
    }
}
