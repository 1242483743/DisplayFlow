using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DisplayFlow
{
    internal static class Dialogs
    {
        public static bool Show(Window owner, string title, string description, FrameworkElement editor, string accept, Func<bool> save, bool cancel = true)
        {
            var window = new Window {
                Owner = owner != null && owner.IsVisible ? owner : null, Title = title,
                Width = 448, SizeToContent = SizeToContent.Height, MaxHeight = Math.Max(325, SystemParameters.WorkArea.Height - 40),
                ShowInTaskbar = false, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                WindowStartupLocation = owner != null && owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                AllowsTransparency = true, Background = System.Windows.Media.Brushes.Transparent, UseLayoutRounding = true
            };
            TypeScale.Apply(window);
            var surface = new DockPanel { LastChildFill = true };
            var header = Ui.Pair(Ui.Text(title, TextRole.DialogTitle), Ui.Button("关闭", () => window.DialogResult = false, "close", "icon"));
            header.Margin = new Thickness(0, 0, 0, 9);
            header.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) { if (!(e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase)) try { window.DragMove(); } catch (InvalidOperationException) { } };
            DockPanel.SetDock(header, Dock.Top);
            surface.Children.Add(header);

            var useful = Ui.Button(accept, () => { if (save()) window.DialogResult = true; }, null, "primary");
            StackPanel footer;
            if (cancel)
            {
                var button = Ui.Button("取消", () => window.DialogResult = false);
                button.IsCancel = true;
                footer = Ui.Actions(10, button, useful);
            }
            else footer = Ui.Actions(10, useful);
            footer.HorizontalAlignment = HorizontalAlignment.Right;
            footer.Margin = new Thickness(0, 21, 0, 0);
            DockPanel.SetDock(footer, Dock.Bottom);
            surface.Children.Add(footer);

            var body = new StackPanel { Margin = new Thickness(0, 1, 1, 0) };
            if (!String.IsNullOrEmpty(description))
            {
                var caption = Ui.Wrapped(description);
                caption.Margin = new Thickness(0, 0, 0, editor == null ? 0 : 14);
                body.Children.Add(caption);
            }
            if (editor != null) body.Children.Add(editor);
            surface.Children.Add(Ui.Scroll(body));
            window.Content = Ui.Frame(surface, "Surface", 12, new Thickness(21, 16, 21, 20));
            window.Loaded += delegate { if (editor is TextBox) { editor.Focus(); ((TextBox)editor).SelectAll(); } };
            window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Handled) return;
                if (e.Key == Key.Escape) { window.DialogResult = false; e.Handled = true; }
                if (e.Key == Key.Enter && editor is TextBox && Keyboard.Modifiers == ModifierKeys.None)
                {
                    if (save()) window.DialogResult = true;
                    e.Handled = true;
                }
            };
            return window.ShowDialog() == true;
        }
    }
}
