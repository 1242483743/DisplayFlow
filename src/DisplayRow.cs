using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace DisplayFlow
{
    internal sealed class DisplayRow
    {
        private readonly DisplayState display;
        private readonly Brightness brightness;
        private readonly Slider slider;
        private readonly TextBox number;
        private readonly TabularReading reading;
        private readonly TextBlock status;
        private readonly bool compact;
        private bool updating, editing;
        private int? lastActual;
        private string lastStatus;
        public FrameworkElement Element { get; private set; }

        public DisplayRow(DisplayState display, Brightness brightness, bool compact)
        {
            this.display = display;
            this.brightness = brightness;
            this.compact = compact;
            string name = brightness.Name(display);
            var body = new StackPanel { Margin = compact ? new Thickness(0, 12, 0, 12) : new Thickness(0, 15, 0, 11) };
            var title = Ui.Text(name, compact ? TextRole.Label : TextRole.Section);
            title.ToolTip = Ui.Tip(name);
            var identity = new StackPanel();
            identity.Children.Add(title);
            if (!compact)
            {
                var sub = Ui.Text(display.Target.Model + "  ·  " + (display.Target.Internal ? "内置显示屏" : "外接显示器"), TextRole.Caption, "Muted");
                sub.Margin = new Thickness(0, 4, 0, 0);
                identity.Children.Add(sub);
            }
            status = Ui.Text("", TextRole.Status, "Muted");
            status.Margin = new Thickness(0, 0, 1, 0);
            body.Children.Add(Ui.Pair(identity, status, 9));

            slider = Ui.Slider(name + "亮度", display.Level ?? 0);
            slider.VerticalAlignment = VerticalAlignment.Center;
            number = Ui.Number(name + "亮度百分比", display.Level, compact ? 54 : 58, 4, null);
            number.Height = compact ? 29 : 31;
            number.Padding = new Thickness(6, 0, 6, 0);
            number.BorderThickness = new Thickness(compact ? 0 : 1);
            if (compact) number.Background = System.Windows.Media.Brushes.Transparent;
            reading = new TabularReading(Brightness.ValueLabel(display)) { HorizontalAlignment = HorizontalAlignment.Center };
            var numericField = new Grid { Width = number.Width };
            numericField.Children.Add(number);
            numericField.Children.Add(reading);
            number.GotKeyboardFocus += delegate { editing = true; Update(); number.SelectAll(); };
            number.LostKeyboardFocus += delegate { if (editing) Commit(); editing = false; Update(); };
            number.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter) { Commit(); number.SelectAll(); e.Handled = true; }
                else if (e.Key == Key.Escape) { number.Text = Brightness.ValueLabel(display); number.SelectAll(); e.Handled = true; }
            };
            slider.ValueChanged += delegate {
                if (!updating && display.CanAdjust) brightness.Set(display, (int)Math.Round(slider.Value), !compact);
            };
            if (!compact) slider.SmallChange = 1;
            var controls = Ui.Pair(slider, numericField, compact ? 12 : 20);
            controls.Margin = new Thickness(0, compact ? 6 : 8, 0, 0);
            body.Children.Add(controls);
            Element = body;
            Update();
        }

        private void Commit()
        {
            int amount;
            if (display.CanAdjust && Int32.TryParse(number.Text.Trim().TrimEnd('%'), out amount))
                brightness.Set(display, Preferences.Limit(amount), !compact);
            number.Text = Brightness.ValueLabel(display);
        }

        public void Update()
        {
            updating = true;
            slider.IsEnabled = display.CanAdjust;
            number.IsEnabled = display.CanAdjust;
            slider.Value = display.Level ?? 0;
            string label = Brightness.ValueLabel(display);
            reading.SetValue(label);
            reading.Visibility = editing ? Visibility.Hidden : Visibility.Visible;
            if (!editing) number.Text = label;
            if (editing) number.SetResourceReference(Control.ForegroundProperty, "Ink");
            else number.SetResourceReference(Control.ForegroundProperty, "TransparentText");
            status.Text = display.TimedOut ? "响应超时" : (display.Trouble ? "通信失败" : (display.Simulated ? "模拟调光" :
                (display.Target.Hardware == null ? "不支持硬件调光" : display.Requested.HasValue ? "调节中" : "")));
            if (lastStatus != display.Status)
            {
                lastStatus = display.Status;
                status.ToolTip = String.IsNullOrEmpty(lastStatus) ? null : Ui.Tip(lastStatus);
            }
            if (lastActual != display.Actual && display.Target.Hardware != null)
            {
                lastActual = display.Actual;
                number.ToolTip = lastActual.HasValue ? Ui.Tip("硬件亮度档位 " + Brightness.ValueLabel(display, true)) : null;
            }
            updating = false;
        }
    }
}
