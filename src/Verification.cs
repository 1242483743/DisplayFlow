using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DisplayFlow
{
    internal static class Verification
    {
        public static async Task Capture(Controller app, bool exercise)
        {
            string folder = Storage.DirectoryPath;
            Directory.CreateDirectory(folder);
            for (int attempt = 0; attempt < 50 && app.Brightness.Discovering; attempt++) await Task.Delay(100);
            var notes = new List<string> { "Windows=" + Environment.OSVersion.VersionString };
            using (var idle = Process.GetCurrentProcess())
            {
                var start = idle.TotalProcessorTime;
                await Task.Delay(1000);
                idle.Refresh();
                notes.Add("TrayProcessCPUmsOver1000ms=" + (idle.TotalProcessorTime - start).TotalMilliseconds);
                notes.Add("TrayProcessWorkingSetBytes=" + idle.WorkingSet64);
                notes.Add("TrayProcessPrivateBytes=" + idle.PrivateMemorySize64);
            }
            var settings = app.ShowSettings();
            ReportTypography(notes);
            Native.Rect tray;
            var monitor = Native.MonitorFromWindow(Native.Handle(settings), 2);
            notes.Add("DPI=" + Native.Dpi(monitor));
            notes.Add("TrayRect=" + app.Shell.IconRect(out tray) + " [" + tray.Left + "," + tray.Top + "," + tray.Right + "," + tray.Bottom + "]");
            notes.Add("WindowsTheme=" + app.Theme.Mode + "; AppsLight=" + app.Theme.AppsLight + "; SystemLight=" + app.Theme.SystemLight);
            notes.Add("DetectionComplete=" + !app.Brightness.Discovering);
            foreach (var display in app.Brightness.Ordered())
                notes.Add("Display=" + display.Target.Name + " | " + display.Target.Model + " | " + (display.Target.Internal ? "internal" : "external") + " | " +
                    (display.Target.Hardware == null ? "unsupported" : display.Target.Hardware.Kind) + " | " + Brightness.ValueLabel(display, true));
            foreach (string action in Preferences.Actions) notes.Add("Hotkey:" + action + "=" + !app.Shell.Conflict(action));
            if (exercise) await RuntimeChecks.Run(app, settings, notes);
            var names = new[] { "displays", "appearance", "shortcuts", "presets", "general", "about" };
            app.Preferences.Motion = "off";
            foreach (var theme in new[] { "light", "dark" })
            {
                app.Preferences.Appearance = theme;
                app.PreferencesChanged(false, true);
                for (int index = 0; index < names.Length; index++)
                {
                    settings.Navigate(index);
                    await Task.Delay(75);
                    Snapshot(settings, Path.Combine(folder, theme + "-" + names[index] + ".png"));
                    if (index == 4)
                    {
                        var settingsScroll = FindScroll(settings);
                        if (settingsScroll != null)
                        {
                            settingsScroll.ScrollToVerticalOffset(settingsScroll.ScrollableHeight / 2);
                            await Task.Delay(70);
                            Snapshot(settings, Path.Combine(folder, theme + "-general-osd.png"));
                            settingsScroll.ScrollToBottom();
                            await Task.Delay(70);
                            Snapshot(settings, Path.Combine(folder, theme + "-general-startup.png"));
                        }
                    }
                }
                var panel = app.OpenPanel();
                await Task.Delay(100);
                Snapshot(panel, Path.Combine(folder, theme + "-panel.png"));
                panel.Dismiss(true);
                var menu = app.OpenMenuWindow();
                await Task.Delay(100);
                Snapshot(menu, Path.Combine(folder, theme + "-menu.png"));
                menu.Dismiss(true);
            }

            app.Preferences.Appearance = "light";
            app.PreferencesChanged();
            var software = app.Brightness.Displays.FirstOrDefault(d => d.CanSimulate);
            if (software != null)
            {
                app.Preferences.For(software.Id).Simulate = true;
                app.Brightness.SettingsChanged();
                app.Brightness.Set(software, 65, true);
                await Task.Delay(180);
                var osd = Application.Current.Windows.OfType<OsdWindow>().FirstOrDefault();
                if (osd != null && osd.IsVisible) Snapshot(osd, Path.Combine(folder, "light-osd.png"));
                app.Brightness.Adjust("external", app.Preferences.Step);
                await Task.Delay(180);
                notes.Add("SimulationAdjustedTo=" + software.Actual);
                app.Preferences.For(software.Id).Simulate = false;
                app.Brightness.SettingsChanged();
            }

            var guide = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(190) };
            guide.Tick += delegate {
                guide.Stop();
                var window = Application.Current.Windows.OfType<Window>().FirstOrDefault(w => w.Title == "开始使用 DisplayFlow");
                if (window == null) return;
                Snapshot(window, Path.Combine(folder, "light-guide.png"));
                window.DialogResult = true;
            };
            guide.Start();
            app.ShowGuide();
            app.Save();
            notes.Add("SavedSettings=" + File.Exists(Storage.ConfigPath));
            notes.Add("ReloadedSettings=" + Storage.Load().GuideSeen);
            using (var process = Process.GetCurrentProcess())
            {
                process.Refresh();
                notes.Add("WorkingSetBytes=" + process.WorkingSet64);
                notes.Add("PrivateBytes=" + process.PrivateMemorySize64);
            }
            File.WriteAllLines(Path.Combine(folder, "runtime.txt"), notes);
            app.Exit();
        }

        private static void ReportTypography(List<string> notes)
        {
            var chinese = Glyphs(Ui.Text("显示器亮度"));
            var latin = Ui.Text("DisplayFlow 0123456789%");
            TypeScale.Tabular(latin);
            var latinRuns = Glyphs(latin);
            notes.Add("TypographyChinese=" + String.Join(",", Names(chinese)));
            notes.Add("TypographyLatinAndDigits=" + String.Join(",", Names(latinRuns)));
            var digits = new TabularReading("0123456789", TextRole.Reading);
            digits.Measure(new Size(480, 100));
            digits.Arrange(new Rect(0, 0, 480, 100));
            var widths = digits.Children.OfType<FrameworkElement>().Select(glyph => glyph.ActualWidth).ToArray();
            notes.Add("TypographyTabularDigits=" + (widths.Length == 10 && widths[0] > 0 && widths.All(w => Math.Abs(w - widths[0]) < .01)));
            notes.Add("TypographyDigitCellWidth=" + widths[0].ToString("0.000", System.Globalization.CultureInfo.InvariantCulture));
        }

        private static IEnumerable<string> Names(IEnumerable<GlyphRun> runs)
        {
            return runs.SelectMany(run => run.GlyphTypeface.FamilyNames.Values).Distinct();
        }

        private static List<GlyphRun> Glyphs(FrameworkElement element)
        {
            element.Measure(new Size(480, 100));
            element.Arrange(new Rect(0, 0, 480, 100));
            var bitmap = new RenderTargetBitmap(480, 100, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(element);
            var result = new List<GlyphRun>();
            Collect(VisualTreeHelper.GetDrawing(element), result);
            return result;
        }

        private static void Collect(Drawing drawing, List<GlyphRun> runs)
        {
            var glyph = drawing as GlyphRunDrawing;
            if (glyph != null) runs.Add(glyph.GlyphRun);
            var group = drawing as DrawingGroup;
            if (group != null) foreach (var child in group.Children) Collect(child, runs);
        }

        private static System.Windows.Controls.ScrollViewer FindScroll(DependencyObject root)
        {
            var self = root as System.Windows.Controls.ScrollViewer;
            if (self != null && self.ScrollableHeight > 0) return self;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var scroll = FindScroll(VisualTreeHelper.GetChild(root, i));
                if (scroll != null) return scroll;
            }
            return null;
        }

        internal static void Snapshot(Window window, string file)
        {
            window.UpdateLayout();
            var visual = (FrameworkElement)window.Content;
            double scale = Native.GetDpiForWindow(Native.Handle(window)) / 96.0;
            if (scale <= 0) scale = 1;
            int width = Math.Max(1, (int)Math.Ceiling(visual.ActualWidth * scale));
            int height = Math.Max(1, (int)Math.Ceiling(visual.ActualHeight * scale));
            var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using (var stream = File.Create(file)) encoder.Save(stream);
        }
    }
}
