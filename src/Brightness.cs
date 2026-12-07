using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace DisplayFlow
{
    internal sealed class DisplayState
    {
        public readonly MonitorTarget Target;
        public int? Actual, Requested;
        public bool Running, Closing, Simulated, Trouble;
        public bool TimedOut;
        public string Status;
        public Window Overlay;

        public DisplayState(MonitorTarget target)
        {
            Target = target;
            Actual = target.Level;
            Status = target.Note;
        }

        public string Id { get { return Target.Id; } }
        public int? Level { get { return Requested ?? Actual; } }
        public bool CanAdjust { get { return !TimedOut && (Target.Hardware != null || Simulated); } }
        public bool CanSimulate { get { return Target.Hardware == null && !Target.SharedDesktop; } }
    }

    internal sealed class Brightness : IDisposable
    {
        private readonly Func<Preferences> preferences;
        private readonly DispatcherTimer refreshTimer;
        private readonly DispatcherTimer batchTimer;
        private DateTime lastRead = DateTime.MinValue;
        private bool closed, pendingRefresh;
        public bool Discovering { get; private set; }
        public List<DisplayState> Displays { get; private set; }
        public event Action LayoutChanged = delegate { };
        public event Action<DisplayState> ValueChanged = delegate { };
        public event Action<List<DisplayState>> Adjusted = delegate { };
        public event Action SaveRequested = delegate { };
        private readonly HashSet<string> restored = new HashSet<string>();
        private readonly DateTime started = DateTime.UtcNow;

        public Brightness(Func<Preferences> getPreferences)
        {
            preferences = getPreferences;
            Displays = new List<DisplayState>();
            refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(620) };
            refreshTimer.Tick += delegate { refreshTimer.Stop(); Refresh(); };
            batchTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(45) };
            batchTimer.Tick += delegate { batchTimer.Stop(); Flush(); };
        }

        public string Name(DisplayState display)
        {
            var name = preferences().For(display.Id).Name;
            return String.IsNullOrWhiteSpace(name) ? display.Target.Name : name;
        }

        public IEnumerable<DisplayState> Ordered()
        {
            var order = preferences().Order;
            return Displays.OrderBy(t => { int index = order.IndexOf(t.Id); return index < 0 ? Int32.MaxValue : index; })
                .ThenBy(t => t.Target.Internal ? 0 : 1).ThenBy(t => t.Target.Bounds.Left).ThenBy(t => t.Target.Bounds.Top);
        }

        public static string ValueLabel(DisplayState display, bool actual = false)
        {
            int? level = actual ? display.Actual : display.Level;
            return level.HasValue ? level + "%" : "—";
        }

        public void RequestRefresh()
        {
            refreshTimer.Stop();
            refreshTimer.Start();
        }

        public async void Refresh()
        {
            if (closed) return;
            if (Discovering) { pendingRefresh = true; return; }
            Discovering = true;
            LayoutChanged();
            try
            {
                var result = await MonitorHardware.Discover(Displays.Where(d => d.Running).Select(d => d.Id).ToArray());
                if (closed)
                {
                    foreach (var target in result.Where(t => t.Hardware != null)) target.Hardware.Dispose();
                    return;
                }

                var old = Displays;
                var next = new List<DisplayState>();
                foreach (var target in result)
                {
                    var existing = old.FirstOrDefault(d => d.Id == target.Id);
                    if (existing != null && (existing.Running || target.ProbeSkipped) && existing.Target.Hardware != null)
                    {
                        if (target.Hardware != null) target.Hardware.Dispose();
                        existing.Target.Bounds = target.Bounds;
                        existing.Target.Handle = target.Handle;
                        next.Add(existing);
                        continue;
                    }
                    var state = new DisplayState(target);
                    SyncSimulation(state);
                    if (existing != null)
                    {
                        if (state.Simulated && existing.Simulated)
                        {
                            state.Actual = existing.Actual;
                            state.Overlay = existing.Overlay;
                            existing.Overlay = null;
                        }
                        if (existing.Requested.HasValue && state.CanAdjust) state.Requested = existing.Requested;
                    }
                    next.Add(state);
                }
                foreach (var state in old.Where(d => !next.Contains(d))) Release(state);
                Displays = next;
                foreach (var state in next)
                {
                    var pref = preferences().For(state.Id);
                    if (state.CanAdjust && restored.Add(state.Id) && preferences().Remember && preferences().Restore &&
                        DateTime.UtcNow - started < TimeSpan.FromSeconds(30) && pref.Last.HasValue && !state.Requested.HasValue)
                        state.Requested = Preferences.Limit(pref.Last.Value);
                    if (state.Simulated) UpdateOverlay(state);
                }
                Flush();
            }
            catch (Exception error) { Storage.Log("刷新显示器", error); }
            finally
            {
                Discovering = false;
                if (!closed) LayoutChanged();
                if (pendingRefresh && !closed) { pendingRefresh = false; RequestRefresh(); }
            }
        }

        public void ReadVisible()
        {
            if (Discovering || DateTime.UtcNow - lastRead < TimeSpan.FromSeconds(2)) return;
            lastRead = DateTime.UtcNow;
            foreach (var display in Displays.Where(d => d.Target.Hardware != null && !d.Running && !d.Requested.HasValue))
                Run(display, null);
        }

        public void Reorder(DisplayState display, int offset)
        {
            var current = Ordered().Select(d => d.Id).ToList();
            int oldIndex = current.IndexOf(display.Id);
            int newIndex = oldIndex + offset;
            if (oldIndex < 0 || newIndex < 0 || newIndex >= current.Count) return;
            current.RemoveAt(oldIndex);
            current.Insert(newIndex, display.Id);
            current.AddRange(preferences().Order.Where(id => !current.Contains(id)).ToArray());
            preferences().Order = current;
            SaveRequested();
            LayoutChanged();
        }

        public void SettingsChanged()
        {
            foreach (var display in Displays) SyncSimulation(display);
            LayoutChanged();
        }

        private void SyncSimulation(DisplayState display)
        {
            bool wasSimulated = display.Simulated;
            display.Simulated = display.CanSimulate && preferences().For(display.Id).Simulate;
            if (display.Simulated && !wasSimulated) display.Actual = 100;
            if (!display.Simulated && wasSimulated) { display.Actual = null; display.Requested = null; }
            UpdateOverlay(display);
        }

        public bool HasScope(string scope)
        {
            return scope != "off" && Displays.Any(d => d.CanAdjust && InScope(d, scope));
        }

        private static bool InScope(DisplayState display, string scope)
        {
            return scope == "all" || (scope == "internal" && display.Target.Internal) || (scope == "external" && !display.Target.Internal);
        }

        public void Adjust(string scope, int amount)
        {
            var targets = Ordered().Where(d => d.CanAdjust && InScope(d, scope)).ToList();
            if (targets.Count == 0) return;
            bool same = preferences().Linked && preferences().LinkMode == "same" && scope == "all";
            int reference = targets[0].Level ?? 50;
            Offer(targets.ToDictionary(d => d, d => (same ? reference : (d.Level ?? 50)) + amount));
        }

        public void Set(DisplayState display, int value, bool forceIndividual)
        {
            if (!display.CanAdjust) return;
            var settings = preferences();
            if (forceIndividual || !settings.Linked)
            {
                Offer(new Dictionary<DisplayState, int> { { display, value } });
                return;
            }
            int difference = value - (display.Level ?? value);
            Offer(Ordered().Where(d => d.CanAdjust).ToDictionary(d => d,
                d => d == display || settings.LinkMode == "same" ? value : (d.Level ?? value) + difference));
        }

        public void ApplyPreset(Preset preset)
        {
            var targets = new Dictionary<DisplayState, int>();
            foreach (var display in Ordered().Where(d => d.CanAdjust))
            {
                int individual;
                if (preset.Targets.TryGetValue(display.Id, out individual)) targets[display] = individual;
                else if (preset.Brightness.HasValue) targets[display] = preset.Brightness.Value;
            }
            Offer(targets);
        }

        private void Offer(Dictionary<DisplayState, int> values)
        {
            if (values.Count == 0) return;
            foreach (var item in values)
            {
                int value = Preferences.Limit(item.Value);
                if (item.Key.Level != value)
                {
                    item.Key.Requested = value;
                    ValueChanged(item.Key);
                }
            }
            Adjusted(values.Keys.ToList());
            if (!batchTimer.IsEnabled) batchTimer.Start();
        }

        private void Flush()
        {
            if (closed) return;
            foreach (var display in Displays.Where(d => d.Requested.HasValue && !d.Running).ToArray())
            {
                int level = display.Requested.Value;
                if (display.Simulated)
                {
                    display.Actual = level;
                    display.Requested = null;
                    UpdateOverlay(display);
                    Remember(display);
                    ValueChanged(display);
                }
                else if (display.Target.Hardware != null) Run(display, level);
            }
        }

        private async void Run(DisplayState display, int? requested)
        {
            display.Running = true;
            var hardware = display.Target.Hardware;
            try
            {
                var operation = Task.Run(() => requested.HasValue ? hardware.Write(requested.Value) : hardware.Read());
                if (await Task.WhenAny(operation, Task.Delay(2200)) != operation)
                {
                    display.TimedOut = true;
                    display.Requested = null;
                    display.Status = "显示器响应超时";
                    Storage.Log(display.Status + " · " + display.Target.Name);
                    if (!closed && !display.Closing) ValueChanged(display);
                }
                int result = await operation;
                if (!display.Closing && !closed)
                {
                    display.Actual = result;
                    display.Status = null;
                    display.Trouble = false;
                    if (requested.HasValue) Remember(display);
                }
            }
            catch (Exception error)
            {
                display.Status = "显示器通信失败";
                display.Trouble = true;
                Storage.Log(display.Status + " · " + display.Target.Name, error);
            }
            finally
            {
                display.Running = false;
                display.TimedOut = false;
                if (display.Requested == requested) display.Requested = null;
                if (display.Closing || closed) hardware.Dispose();
                else
                {
                    ValueChanged(display);
                    if (display.Requested.HasValue && !batchTimer.IsEnabled) batchTimer.Start();
                }
            }
        }

        private void Remember(DisplayState state)
        {
            if (!preferences().Remember || !state.Actual.HasValue) return;
            var pref = preferences().For(state.Id);
            if (pref.Last == state.Actual) return;
            pref.Last = state.Actual;
            SaveRequested();
        }

        private static void UpdateOverlay(DisplayState state)
        {
            int value = state.Actual ?? 100;
            if (!state.Simulated || value >= 100)
            {
                if (state.Overlay != null) { state.Overlay.Close(); state.Overlay = null; }
                return;
            }
            var rect = state.Target.Bounds;
            if (state.Overlay == null)
            {
                state.Overlay = new Window {
                    WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, AllowsTransparency = true,
                    Background = Brushes.Black, ShowActivated = false, ShowInTaskbar = false, Topmost = true,
                    Focusable = false, IsHitTestVisible = false, Opacity = 0,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                Native.Passive(state.Overlay, true);
                Native.Place(state.Overlay, rect.Left, rect.Top, rect.Width, rect.Height);
                state.Overlay.Show();
            }
            Native.Place(state.Overlay, rect.Left, rect.Top, rect.Width, rect.Height);
            state.Overlay.Opacity = (100 - value) * 0.0088;
        }

        private static void Release(DisplayState display)
        {
            display.Closing = true;
            if (display.Overlay != null) display.Overlay.Close();
            if (!display.Running && display.Target.Hardware != null) display.Target.Hardware.Dispose();
        }

        public void Dispose()
        {
            closed = true;
            refreshTimer.Stop();
            batchTimer.Stop();
            foreach (var display in Displays) Release(display);
        }
    }
}
