using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Markup;

namespace DisplayFlow
{
    internal static class Ui
    {
        public static bool Dark { get; private set; }
        public static bool Motion { get; set; }
        private static readonly string[] PaletteKeys = { "Base", "Surface", "Ink", "Muted", "Quiet", "Line", "Hover", "Selected", "Track", "ToggleDot", "ScrollThumb", "Danger" };
        private static readonly string[] Light = { "#FAFAFA", "#FFFFFF", "#171717", "#737373", "#737373", "#E8E8E8", "#F4F4F4", "#ECECEC", "#DDDDDD", "#FFFFFF", "#C7C7C7", "#A82F36" };
        private static readonly string[] Night = { "#171717", "#212121", "#F5F5F5", "#A0A0A0", "#A0A0A0", "#353535", "#292929", "#323232", "#454545", "#CECECE", "#555555", "#FFABAD" };
        private static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string> {
            { "sun", "M16.2,12 A4.2,4.2 0 1 1 7.8,12 A4.2,4.2 0 1 1 16.2,12 M12,2.5 V5 M12,19 V21.5 M2.5,12 H5 M19,12 H21.5 M5.3,5.3 L7,7 M17,17 L18.7,18.7 M18.7,5.3 L17,7 M7,17 L5.3,18.7" },
            { "moon", "M19.5,15.2 A8.5,8.5 0 0 1 8.8,4.5 A8.7,8.7 0 1 0 19.5,15.2 Z" },
            { "display", "M4.5,4.5 H19.5 Q21,4.5 21,6 V15 Q21,16.5 19.5,16.5 H4.5 Q3,16.5 3,15 V6 Q3,4.5 4.5,4.5 Z M12,16.5 V20 M8,20 H16" },
            { "laptop", "M6,5 H18 Q19,5 19,6 V15 H5 V6 Q5,5 6,5 Z M5,15 L2.5,18 V19 H21.5 V18 L19,15 M10,17 H14" },
            { "appearance", "M12,3 A9,9 0 1 1 12,21 A9,9 0 1 1 12,3 M12,3 V21 M12,5 L18.3,11.3 M12,9 L19,16 M12,13 L17,18 M12,17 L15,20" },
            { "keyboard", "M4,6 H20 Q21,6 21,7 V17 Q21,18 20,18 H4 Q3,18 3,17 V7 Q3,6 4,6 Z M6.5,10 H7 M10,10 H10.5 M13.5,10 H14 M17,10 H17.5 M6.5,14 H7 M10,14 H14 M17,14 H17.5" },
            { "sliders", "M5,3 V8 M5,12 V21 M12,3 V12 M12,16 V21 M19,3 V6 M19,10 V21 M2.5,8 H7.5 V12 H2.5 Z M9.5,12 H14.5 V16 H9.5 Z M16.5,6 H21.5 V10 H16.5 Z" },
            { "settings", "M10,3.5 H14 L14.7,6.1 16.4,7.1 19,6.4 21,9.9 19.2,12 19.2,13.8 21,15.9 19,19.4 16.4,18.7 14.7,19.7 14,22 H10 L9.3,19.7 7.6,18.7 5,19.4 3,15.9 4.8,13.8 4.8,12 3,9.9 5,6.4 7.6,7.1 9.3,6.1 Z M15,12.8 A3,3 0 1 1 9,12.8 A3,3 0 1 1 15,12.8" },
            { "info", "M21,12 A9,9 0 1 1 3,12 A9,9 0 1 1 21,12 M12,11 V16.5 M12,7.6 V8" },
            { "up", "M6,14 L12,8 18,14" }, { "down", "M6,10 L12,16 18,10" }, { "right", "M9,6 L15,12 9,18" },
            { "close", "M6,6 L18,18 M18,6 L6,18" }, { "min", "M5,12 H19" }, { "max", "M6,6 H18 V18 H6 Z" },
            { "plus", "M12,5 V19 M5,12 H19" }, { "check", "M5,12 L9.5,16.5 19,7" },
            { "refresh", "M20,4 V9 H15 M20,9 A8,8 0 1 0 19.3,16" },
            { "link", "M10,8 L12.5,5.5 A4.2,4.2 0 0 1 18.5,11.5 L16,14 M8,10 L5.5,12.5 A4.2,4.2 0 0 0 11.5,18.5 L14,16 M8.5,15.5 L15.5,8.5" },
            { "folder", "M3,6 H10 L12,8 H21 V18 Q21,19 20,19 H4 Q3,19 3,18 Z" },
            { "exit", "M12,3 V12 M7,5.8 A8,8 0 1 0 17,5.8" },
            { "mouse", "M12,3 A6,6 0 0 1 18,9 V15 A6,6 0 0 1 6,15 V9 A6,6 0 0 1 12,3 Z M12,7 V10" },
            { "edit", "M5,15 L15.5,4.5 19.5,8.5 9,19 H5 Z M13.5,6.5 L17.5,10.5" }
        };

        public static void Initialize()
        {
            System.AppContext.SetSwitch("Switch.System.Windows.DoNotScaleForDpiChanges", false);
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("DisplayFlow.Controls.xaml"))
                Application.Current.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(stream));
            SetPalette(false);
        }

        public static void SetPalette(bool dark)
        {
            Dark = dark;
            string[] values = dark ? Night : Light;
            for (int i = 0; i < PaletteKeys.Length; i++)
                Application.Current.Resources[PaletteKeys[i]] = ReadBrush(values[i]);
            Application.Current.Resources["TransparentText"] = Brushes.Transparent;
        }

        private static SolidColorBrush ReadBrush(string hex)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            brush.Freeze();
            return brush;
        }

        public static SolidColorBrush Brush(string key) { return (SolidColorBrush)Application.Current.Resources[key]; }
        public static Style Style(string key) { return (Style)Application.Current.FindResource(key); }

        public static void Name(DependencyObject element, string name) { AutomationProperties.SetName(element, name); }

        public static TextBlock Text(string value, TextRole role = TextRole.Body, string color = "Ink")
        {
            var item = new TextBlock { Text = value, Style = Style("FlowText"),
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            TypeScale.Apply(item, role);
            item.SetResourceReference(TextBlock.ForegroundProperty, color);
            return item;
        }

        public static FrameworkElement Icon(string key, double size = 18, string color = "Ink")
        {
            var path = new System.Windows.Shapes.Path { Data = Geometry.Parse(Glyphs[key]), StrokeThickness = 1.7,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
            path.SetResourceReference(Shape.StrokeProperty, color);
            var drawing = new Canvas { Width = 24, Height = 24, IsHitTestVisible = false };
            drawing.Children.Add(path);
            return new Viewbox { Child = drawing, Width = size, Height = size, Stretch = Stretch.Uniform,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
        }

        public static FrameworkElement Brand(int size)
        {
            var frame = new Border { Width = size, Height = size, CornerRadius = new CornerRadius(size / 4.5), Child = Icon("sun", size * .72, "Surface") };
            frame.SetResourceReference(Border.BackgroundProperty, "Ink");
            return frame;
        }

        public static Button Button(string label, Action action, string icon = null, string mode = "normal")
        {
            bool iconOnly = mode == "icon" || mode == "activeIcon";
            bool ghost = mode == "ghost" || iconOnly || mode == "nav" || mode == "selected" || mode == "danger";
            bool primary = mode == "primary";
            var button = new Button { Style = Style("FlowButton") };
            TypeScale.Apply(button, primary ? TextRole.Label : TextRole.Body);
            string foreground = primary ? "Surface" : (mode == "danger" ? "Danger" : "Ink");
            button.SetResourceReference(Control.ForegroundProperty, foreground);
            Name(button, label);
            if (iconOnly)
            {
                button.Width = 32;
                button.Height = 32;
                button.Padding = new Thickness(0);
                button.Content = Icon(icon, 17, foreground);
                button.ToolTip = Tip(label);
            }
            else if (icon != null)
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(Icon(icon, 16, mode == "selected" ? "Ink" : (primary ? "Surface" : "Muted")));
                var text = Text(label, mode == "selected" || primary ? TextRole.Label : TextRole.Body, foreground);
                text.Margin = new Thickness(9, 0, 0, 0);
                row.Children.Add(text);
                button.Content = row;
            }
            else button.Content = label;
            if (ghost) button.BorderThickness = new Thickness(0);
            if (primary) button.SetResourceReference(Control.BorderBrushProperty, "Ink");
            if (mode == "nav" || mode == "selected") button.HorizontalContentAlignment = HorizontalAlignment.Left;
            string baseKey = mode == "selected" || mode == "activeIcon" ? "Selected" : (primary ? "Ink" : (ghost ? null : "Surface"));
            if (baseKey == null) button.Background = Brushes.Transparent;
            else button.SetResourceReference(Control.BackgroundProperty, baseKey);
            button.MouseEnter += delegate { AnimateButton(button, baseKey, primary ? "Muted" : "Hover", false); };
            button.MouseLeave += delegate { AnimateButton(button, baseKey, baseKey, true); };
            if (action != null) button.Click += delegate { action(); };
            return button;
        }

        private static void AnimateButton(Button button, string baseKey, string endKey, bool restore)
        {
            Color end = endKey == null ? Color.FromArgb(0, Brush("Hover").Color.R, Brush("Hover").Color.G, Brush("Hover").Color.B) : Brush(endKey).Color;
            var current = button.Background as SolidColorBrush;
            Color start = current == null || current.Color.A == 0 ? Color.FromArgb(0, end.R, end.G, end.B) : current.Color;
            var brush = new SolidColorBrush(end);
            if (Motion)
            {
                var tween = new ColorAnimation(start, end, TimeSpan.FromMilliseconds(120));
                tween.Completed += delegate { if (restore && ReferenceEquals(button.Background, brush)) RestoreBrush(button, baseKey); };
                brush.BeginAnimation(SolidColorBrush.ColorProperty, tween);
                button.Background = brush;
            }
            else if (restore) RestoreBrush(button, baseKey);
            else button.Background = brush;
        }

        private static void RestoreBrush(Button button, string key)
        {
            if (key == null) button.Background = Brushes.Transparent;
            else button.SetResourceReference(Control.BackgroundProperty, key);
        }

        public static ToolTip Tip(string label, System.Windows.Controls.Primitives.PlacementMode placement = System.Windows.Controls.Primitives.PlacementMode.Top)
        {
            var frame = Frame(Text(label, TextRole.Caption), "Surface", 6, new Thickness(8, 5, 8, 5));
            var tip = new ToolTip { Content = frame, Placement = placement, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false };
            return tip;
        }

        public static CheckBox Toggle(string label, bool state, Action<bool> action)
        {
            var control = new CheckBox { Style = Style("FlowToggle"), IsChecked = state, VerticalAlignment = VerticalAlignment.Center };
            Name(control, label);
            control.Loaded += delegate { MoveToggle(control, false); };
            control.Checked += delegate { MoveToggle(control, true); };
            control.Unchecked += delegate { MoveToggle(control, true); };
            control.Click += delegate { action(control.IsChecked == true); };
            return control;
        }

        private static void MoveToggle(CheckBox control, bool animate)
        {
            var dot = control.Template.FindName("Dot", control) as Ellipse;
            if (dot == null) return;
            var transform = dot.RenderTransform as TranslateTransform;
            if (transform == null || transform.IsFrozen) dot.RenderTransform = transform = new TranslateTransform();
            double destination = control.IsChecked == true ? 16 : 0;
            var animation = animate && Motion ? new DoubleAnimation(transform.X, destination, TimeSpan.FromMilliseconds(160)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } } : null;
            transform.BeginAnimation(TranslateTransform.XProperty, animation);
            transform.X = destination;
        }

        public static Slider Slider(string label, double value)
        {
            var slider = new Slider { Style = Style("FlowSlider"), Minimum = 0, Maximum = 100,
                Value = value, SmallChange = 1, LargeChange = 5, IsMoveToPointEnabled = true };
            Name(slider, label);
            return slider;
        }

        public static TextBox Input(string label, string value, double width = Double.NaN)
        {
            var box = new TextBox { Style = Style("FlowInput"), Text = value ?? "", Width = width };
            TypeScale.Apply(box);
            Name(box, label);
            box.ContextMenu = EditMenu(box);
            return box;
        }

        private static ContextMenu EditMenu(TextBox box)
        {
            var entries = new StackPanel();
            var menu = new ContextMenu { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0), HasDropShadow = false };
            var template = new ControlTemplate(typeof(ContextMenu));
            var presenter = new FrameworkElementFactory(typeof(ItemsPresenter));
            template.VisualTree = presenter;
            menu.Template = template;
            foreach (var item in box.IsReadOnly ? new[] { "复制", "全选" } : new[] { "剪切", "复制", "粘贴", "全选" })
            {
                string label = item;
                entries.Children.Add(Button(label, delegate {
                    try
                    {
                        if (label == "剪切") box.Cut();
                        else if (label == "复制") box.Copy();
                        else if (label == "粘贴") box.Paste();
                        else box.SelectAll();
                    }
                    catch (System.Runtime.InteropServices.ExternalException error) { Storage.Log("剪贴板", error); }
                    menu.IsOpen = false;
                    box.Focus();
                }, null, "nav"));
            }
            menu.Items.Add(Frame(entries, "Surface", 8, new Thickness(4), 104));
            return menu;
        }

        public static ComboBox Choice(string label, string[] keys, string[] labels, string value, Action<string> changed, double width = 166)
        {
            var combo = new ComboBox { Style = Style("FlowCombo"), Width = width, ItemsSource = labels,
                SelectedIndex = Math.Max(0, Array.IndexOf(keys, value)), VerticalAlignment = VerticalAlignment.Center };
            TypeScale.Apply(combo);
            Name(combo, label);
            combo.SelectionChanged += delegate { if (combo.SelectedIndex >= 0) changed(keys[combo.SelectedIndex]); };
            return combo;
        }

        public static TextBox Number(string label, int? value, double width, int maxLength, Action<string> commit)
        {
            var box = Input(label, value.HasValue ? value.ToString() : "", width);
            TypeScale.Tabular(box);
            box.TextAlignment = TextAlignment.Center;
            box.MaxLength = maxLength;
            box.PreviewTextInput += delegate(object sender, TextCompositionEventArgs e) {
                foreach (char c in e.Text) if ((c < '0' || c > '9') && c != '%') e.Handled = true;
            };
            if (commit != null)
            {
                box.GotKeyboardFocus += delegate { box.SelectAll(); };
                box.LostKeyboardFocus += delegate { commit(box.Text); };
                box.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.Key == Key.Enter) { commit(box.Text); box.SelectAll(); e.Handled = true; }
                };
            }
            return box;
        }

        public static Border Line(Thickness? margin = null)
        {
            var line = new Border { Height = 1, Margin = margin ?? new Thickness(0), SnapsToDevicePixels = true };
            line.SetResourceReference(Border.BackgroundProperty, "Line");
            return line;
        }

        public static Border Frame(UIElement child, string color, double round, Thickness padding, double width = Double.NaN, bool bordered = true)
        {
            var frame = new Border { Child = child, Padding = padding, Width = width, CornerRadius = new CornerRadius(round),
                BorderThickness = bordered ? new Thickness(1) : new Thickness(0), SnapsToDevicePixels = true };
            frame.SetResourceReference(Border.BackgroundProperty, color);
            frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            return frame;
        }

        public static Grid Pair(FrameworkElement left, FrameworkElement right, double gap = 16)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(gap) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            left.VerticalAlignment = right.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(left);
            Grid.SetColumn(right, 2);
            grid.Children.Add(right);
            return grid;
        }

        public static StackPanel Actions(double gap, params FrameworkElement[] items)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var item in items)
            {
                item.VerticalAlignment = VerticalAlignment.Center;
                if (row.Children.Count > 0) item.Margin = new Thickness(gap, 0, 0, 0);
                row.Children.Add(item);
            }
            return row;
        }

        public static TextBlock Wrapped(string value, TextRole role = TextRole.Body, string color = "Muted")
        {
            var text = Text(value, role, color);
            text.TextWrapping = TextWrapping.Wrap;
            text.TextTrimming = TextTrimming.None;
            return text;
        }

        public static ScrollViewer Scroll(UIElement content)
        {
            return new ScrollViewer { Content = content, Style = Style("FlowScroll"), Focusable = false };
        }

        public static void Fade(Window window, bool show, int duration, Action completed = null)
        {
            if (!Motion)
            {
                window.BeginAnimation(Window.OpacityProperty, null);
                window.Opacity = show ? 1 : 0;
                if (completed != null) completed();
                return;
            }
            var tween = new DoubleAnimation(window.Opacity, show ? 1 : 0, TimeSpan.FromMilliseconds(duration)) {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            if (completed != null) tween.Completed += delegate { completed(); };
            window.BeginAnimation(Window.OpacityProperty, tween, HandoffBehavior.SnapshotAndReplace);
        }

        public static IntPtr TrayIcon(bool light, int size)
        {
            var icon = new DrawingVisual();
            var geometry = Geometry.Parse(Glyphs["sun"]);
            using (var context = icon.RenderOpen())
            {
                context.PushTransform(new ScaleTransform(size / 24.0, size / 24.0));
                var pen = new Pen(light ? Brushes.Black : Brushes.White, 1.85) {
                    StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                context.DrawGeometry(null, pen, geometry);
                context.Pop();
            }
            var bitmap = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(icon);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = new MemoryStream())
            {
                png.Save(stream);
                var data = stream.ToArray();
                return Native.CreateIconFromResourceEx(data, (uint)data.Length, true, 0x00030000, size, size, 0);
            }
        }

    }
}
