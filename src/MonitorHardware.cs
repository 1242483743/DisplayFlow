using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace DisplayFlow
{
    internal interface IBacklight : IDisposable
    {
        int Read();
        int Write(int percent);
        string Kind { get; }
    }

    internal sealed class MonitorTarget
    {
        public string Id, Name, Model, Source;
        public bool Internal, SharedDesktop;
        public bool Unclassified, ProbeSkipped;
        public IntPtr Handle;
        public Native.Rect Bounds;
        public IBacklight Hardware;
        public int? Level;
        public string Note;
    }

    internal static class MonitorHardware
    {
        private static readonly object ProbeGate = new object();
        private static readonly HashSet<string> ActiveProbes = new HashSet<string>();
        private sealed class Desktop
        {
            public IntPtr Handle;
            public Native.MonitorInfo Info;
        }

        public static async Task<List<MonitorTarget>> Discover(string[] busyDisplays)
        {
            var targets = await Task.Run((Func<List<MonitorTarget>>)Enumerate).ConfigureAwait(false);
            foreach (var target in targets) target.ProbeSkipped = busyDisplays.Contains(target.Id);
            var assignments = targets.GroupBy(item => item.Handle).Where(group => group.Any(item => !item.Internal && !item.Unclassified && !item.ProbeSkipped));
            var probes = assignments.Select(group => ProbeGroup(group.ToArray(), false)).ToList();
            if (targets.Any(item => (item.Internal || item.Unclassified) && !item.ProbeSkipped)) probes.Add(ProbeInternal(targets));
            var unknown = targets.Where(t => t.Unclassified && !t.Internal && !t.ProbeSkipped).ToList();
            if (unknown.Count > 0) probes.Add(ProbeUnclassified(probes.Last(), targets, unknown));
            await Task.WhenAll(probes).ConfigureAwait(false);
            return targets;
        }

        private static async Task ProbeUnclassified(Task wmi, List<MonitorTarget> targets, List<MonitorTarget> unknown)
        {
            await wmi.ConfigureAwait(false);
            var scopes = new HashSet<IntPtr>(unknown.Select(t => t.Handle));
            await Task.WhenAll(targets.GroupBy(t => t.Handle).Where(group => scopes.Contains(group.Key))
                .Select(group => ProbeGroup(group.ToArray(), true))).ConfigureAwait(false);
        }

        private static List<MonitorTarget> Enumerate()
        {
            var desktops = new List<Desktop>();
            Native.EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr handle, IntPtr dc, ref Native.Rect rect, IntPtr arg) {
                var info = Native.Monitor(handle);
                if (!String.IsNullOrEmpty(info.Device)) desktops.Add(new Desktop { Handle = handle, Info = info });
                return true;
            }, IntPtr.Zero);

            var targets = new List<MonitorTarget>();
            var paths = DisplayPaths();
            foreach (var path in paths)
            {
                var source = new Native.SourceName { Header = new Native.Header {
                    Type = 1, Size = Marshal.SizeOf(typeof(Native.SourceName)), Adapter = path.Source.Adapter, Id = path.Source.Id } };
                if (Native.SourceInfo(ref source) != 0) continue;
                var desktop = desktops.FirstOrDefault(d => String.Equals(d.Info.Device, source.Name, StringComparison.OrdinalIgnoreCase));
                if (desktop == null) continue;
                var target = new Native.TargetName { Header = new Native.Header {
                    Type = 2, Size = Marshal.SizeOf(typeof(Native.TargetName)), Adapter = path.Target.Adapter, Id = path.Target.Id } };
                if (Native.TargetInfo(ref target) != 0) continue;
                bool inside = IsInternal(path.Target.Technology);
                string fallbackId = source.Name + ":" + path.Target.Adapter.Low.ToString("X") + ":" + path.Target.Id.ToString("X");
                var item = Build(desktop, target.Path, target.Name, inside, fallbackId);
                if (!targets.Any(t => t.Id == item.Id)) targets.Add(item);
            }

            foreach (var desktop in desktops.Where(d => !targets.Any(t => t.Handle == d.Handle)))
            {
                for (uint i = 0; ; i++)
                {
                    var device = new Native.DisplayDevice { Size = Marshal.SizeOf(typeof(Native.DisplayDevice)) };
                    if (!Native.EnumDisplayDevices(desktop.Info.Device, i, ref device, 1)) break;
                    if ((device.Flags & 1) == 0) continue;
                    var fallback = Build(desktop, device.Id, device.Description, false, desktop.Info.Device + ":" + i);
                    fallback.Unclassified = true;
                    targets.Add(fallback);
                }
                if (!targets.Any(t => t.Handle == desktop.Handle))
                {
                    var fallback = Build(desktop, null, null, false, desktop.Info.Device);
                    fallback.Unclassified = true;
                    targets.Add(fallback);
                }
            }

            foreach (var group in targets.GroupBy(t => t.Bounds.Left + ":" + t.Bounds.Top + ":" + t.Bounds.Width + ":" + t.Bounds.Height))
            {
                bool shared = group.Count() > 1;
                foreach (var target in group) target.SharedDesktop = shared;
            }
            return targets;
        }

        private static Native.DisplayPath[] DisplayPaths()
        {
            for (int attempt = 0; attempt < 4; attempt++)
            {
                const uint active = 2;
                uint pathCount, modeCount;
                if (Native.GetDisplayConfigBufferSizes(active, out pathCount, out modeCount) != 0) break;
                var paths = new Native.DisplayPath[pathCount];
                var modes = new Native.DisplayMode[modeCount];
                int result = Native.QueryDisplayConfig(active, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero);
                if (result == 0) return paths.Take((int)pathCount).ToArray();
                if (result != 122) break;
            }
            return new Native.DisplayPath[0];
        }

        private static bool IsInternal(int technology)
        {
            return technology == 6 || technology == 11 || technology == 13 || technology == unchecked((int)0x80000000);
        }

        private static MonitorTarget Build(Desktop desktop, string path, string name, bool inside, string fallback)
        {
            string id = NormalizePath(path);
            var parts = id.Split('\\');
            var model = parts.Length >= 2 && parts[0] == "DISPLAY" ? parts[1] : null;
            return new MonitorTarget {
                Id = id.Length == 0 ? "SOURCE:" + fallback : id,
                Name = String.IsNullOrWhiteSpace(name) ? (inside ? "内置显示屏" : "显示器 " + Regex.Replace(desktop.Info.Device, @"^.*DISPLAY", "")) : name.Trim(),
                Model = String.IsNullOrEmpty(model) ? "型号未报告" : model,
                Source = desktop.Info.Device, Internal = inside, Handle = desktop.Handle, Bounds = desktop.Info.Bounds
            };
        }

        public static string NormalizePath(string value)
        {
            if (String.IsNullOrWhiteSpace(value)) return "";
            string path = value.Trim().ToUpperInvariant();
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path.Substring(4);
            var guid = path.IndexOf("#{", StringComparison.Ordinal);
            if (guid >= 0) path = path.Substring(0, guid);
            return Regex.Replace(path.Replace('#', '\\'), @"_\d+$", "");
        }

        private sealed class Probe
        {
            public MonitorTarget Target;
            public IBacklight Hardware;
            public int Level;
        }

        private static async Task ApplyProbe(Task<List<Probe>> task, MonitorTarget[] targets, string timeout)
        {
            if (await Task.WhenAny(task, Task.Delay(2400)).ConfigureAwait(false) != task)
            {
                foreach (var target in targets) target.Note = timeout;
                Storage.Log(timeout);
                var cleanup = task.ContinueWith(completed => {
                    if (completed.Status == TaskStatus.RanToCompletion)
                        foreach (var result in completed.Result) result.Hardware.Dispose();
                    else if (completed.IsFaulted) Storage.Log("后台探测", completed.Exception);
                }, TaskScheduler.Default);
                GC.KeepAlive(cleanup);
                return;
            }

            try
            {
                foreach (var result in await task.ConfigureAwait(false))
                {
                    result.Target.Hardware = result.Hardware;
                    result.Target.Level = result.Level;
                    if (result.Hardware is WmiBacklight) result.Target.Internal = true;
                }
            }
            catch (Exception error) { Storage.Log("检测显示器控制接口", error); }
        }

        private static Task<T> StartProbe<T>(string key, Func<T> action)
        {
            lock (ProbeGate) if (!ActiveProbes.Add(key)) return null;
            return Task.Run(() => {
                try { return action(); }
                finally { lock (ProbeGate) ActiveProbes.Remove(key); }
            });
        }

        private static async Task ProbeGroup(MonitorTarget[] targets, bool unclassified)
        {
            var external = targets.Where(t => !t.Internal && t.Unclassified == unclassified && !t.ProbeSkipped).ToArray();
            if (external.Length == 0) return;
            var acquisition = StartProbe("physical:" + targets[0].Source, () => GetPhysical(targets[0].Handle));
            if (acquisition == null || await Task.WhenAny(acquisition, Task.Delay(2000)).ConfigureAwait(false) != acquisition)
            {
                foreach (var target in external) target.Note = "等待显示驱动响应";
                if (acquisition != null) GC.KeepAlive(acquisition.ContinueWith(completed => {
                    if (completed.Status == TaskStatus.RanToCompletion)
                        foreach (var physical in completed.Result) Native.DestroyPhysicalMonitor(physical.Handle);
                    else if (completed.IsFaulted) Storage.Log("物理显示器句柄", completed.Exception);
                }, TaskScheduler.Default));
                return;
            }
            var handles = await acquisition.ConfigureAwait(false);
            var work = new List<Task>();
            var used = new HashSet<IntPtr>();
            foreach (var target in external)
            {
                var candidates = targets.Length == 1 && handles.Length == 1 ? handles : handles.Where(p => Matches(target, p)).ToArray();
                if (candidates.Length != 1 || (targets.Length > 1 && targets.Count(t => Matches(t, candidates[0])) != 1))
                {
                    if (handles.Length > 0) target.Note = "无法安全匹配物理显示器";
                    continue;
                }
                var handle = candidates[0].Handle;
                if (!used.Add(handle)) continue;
                var probe = StartProbe("DDC:" + target.Id, () => ProbeDdc(target, handle));
                if (probe == null)
                {
                    used.Remove(handle);
                    target.Note = "等待 DDC/CI 响应";
                }
                else work.Add(ApplyProbe(probe, new[] { target }, "DDC/CI 探测超时"));
            }
            foreach (var physical in handles.Where(p => !used.Contains(p.Handle))) Native.DestroyPhysicalMonitor(physical.Handle);
            await Task.WhenAll(work).ConfigureAwait(false);
        }

        private static Native.Physical[] GetPhysical(IntPtr display)
        {
            uint count;
            if (!Native.GetNumberOfPhysicalMonitorsFromHMONITOR(display, out count) || count == 0 || count > 128)
                return new Native.Physical[0];
            var handles = new Native.Physical[count];
            if (Native.GetPhysicalMonitorsFromHMONITOR(display, count, handles)) return handles;
            foreach (var item in handles.Where(p => p.Handle != IntPtr.Zero)) Native.DestroyPhysicalMonitor(item.Handle);
            return new Native.Physical[0];
        }

        private static bool Matches(MonitorTarget target, Native.Physical physical)
        {
            string key = NameKey(physical.Description);
            return key.Length > 2 && (key == NameKey(target.Name) || key == NameKey(target.Model));
        }

        private static string NameKey(string text)
        {
            return Regex.Replace((text ?? "").ToUpperInvariant(), @"[^\p{L}\p{N}]", "");
        }

        private static List<Probe> ProbeDdc(MonitorTarget target, IntPtr handle)
        {
            var adapter = new DdcBacklight(handle);
            try { return new List<Probe> { new Probe { Target = target, Hardware = adapter, Level = adapter.Read() } }; }
            catch
            {
                adapter.Dispose();
                throw;
            }
        }

        private static Task ProbeInternal(List<MonitorTarget> targets)
        {
            var internals = targets.Where(t => (t.Internal || t.Unclassified) && !t.ProbeSkipped).ToArray();
            var scan = StartProbe("WMI scan", () => ScanWmi(internals));
            return scan == null ? Task.FromResult(false) : ApplyProbe(scan, internals, "WMI 探测超时");
        }

        private static List<Probe> ScanWmi(MonitorTarget[] targets)
        {
            var results = new List<Probe>();
            var options = new EnumerationOptions { ReturnImmediately = true, Timeout = TimeSpan.FromSeconds(2) };
            var scope = new ManagementScope(@"\\.\root\wmi");
            var methods = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            using (var methodSearch = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM WmiMonitorBrightnessMethods"), options))
            using (var objects = methodSearch.Get())
                foreach (ManagementObject item in objects)
                    using (item)
                        if (Convert.ToBoolean(item["Active"])) methods[(string)item["InstanceName"]] = item.Path.Path;

            using (var search = new ManagementObjectSearcher(scope, new ObjectQuery("SELECT * FROM WmiMonitorBrightness"), options))
            using (var objects = search.Get())
                foreach (ManagementObject item in objects)
                    using (item)
                    {
                        string instance = (string)item["InstanceName"];
                        string method;
                        if (!Convert.ToBoolean(item["Active"]) || !methods.TryGetValue(instance, out method)) continue;
                        string id = NormalizePath(instance);
                        var target = targets.SingleOrDefault(t => t.Id == id);
                        if (target == null && targets.Length == 1 && methods.Count == 1 && targets[0].Id.StartsWith("SOURCE:", StringComparison.Ordinal))
                            target = targets[0];
                        if (target == null) continue;
                        results.Add(new Probe { Target = target,
                            Hardware = new WmiBacklight(item.Path.Path, method, (byte[])item["Level"]),
                            Level = Convert.ToInt32(item["CurrentBrightness"]) });
                    }
            return results;
        }
    }

    internal sealed class DdcBacklight : IBacklight
    {
        private IntPtr handle;
        private bool vcp, initialized;
        private uint minimum, maximum;

        public DdcBacklight(IntPtr handle) { this.handle = handle; }
        public string Kind { get { return "DDC/CI"; } }

        public int Read()
        {
            if (!initialized)
            {
                int percent;
                if (TryRead(true, out percent)) { vcp = true; initialized = true; return percent; }
                System.Threading.Thread.Sleep(70);
                if (TryRead(true, out percent)) { vcp = true; initialized = true; return percent; }
                System.Threading.Thread.Sleep(70);
                if (TryRead(false, out percent)) { initialized = true; return percent; }
                throw Native.Error();
            }

            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0) System.Threading.Thread.Sleep(85);
                int percent;
                if (TryRead(vcp, out percent)) return percent;
            }
            throw Native.Error();
        }

        private bool TryRead(bool lowLevel, out int percent)
        {
            uint low = 0, high, current;
            int type;
            bool success = lowLevel
                ? Native.GetVCPFeatureAndVCPFeatureReply(handle, 0x10, out type, out current, out high) && type == 1
                : Native.GetMonitorBrightness(handle, out low, out current, out high);
            percent = 0;
            if (!success || high <= low || current < low || current > high) return false;
            minimum = low;
            maximum = high;
            percent = ToPercent(current);
            return true;
        }

        public int Write(int percent)
        {
            uint amount = minimum + (uint)Math.Round((maximum - minimum) * (percent / 100.0), MidpointRounding.AwayFromZero);
            for (int attempt = 0; attempt < 3; attempt++)
            {
                if (attempt > 0) System.Threading.Thread.Sleep(85);
                bool ok = vcp ? Native.SetVCPFeature(handle, 0x10, amount) : Native.SetMonitorBrightness(handle, amount);
                if (!ok) continue;
                System.Threading.Thread.Sleep(100);
                return Read();
            }
            throw Native.Error();
        }

        private int ToPercent(uint raw)
        {
            return Preferences.Limit((int)Math.Round(((double)raw - minimum) * 100 / (maximum - minimum), MidpointRounding.AwayFromZero));
        }

        public void Dispose()
        {
            if (handle != IntPtr.Zero) Native.DestroyPhysicalMonitor(handle);
            handle = IntPtr.Zero;
        }
    }

    internal sealed class WmiBacklight : IBacklight
    {
        private readonly string display, method;
        private readonly byte[] levels;

        public WmiBacklight(string display, string method, byte[] levels)
        {
            this.display = display;
            this.method = method;
            this.levels = levels;
        }

        public string Kind { get { return "WMI"; } }

        public int Read()
        {
            using (var item = new ManagementObject(display)) return Convert.ToInt32(item["CurrentBrightness"]);
        }

        public int Write(int percent)
        {
            byte value = levels != null && levels.Length > 0
                ? levels.OrderBy(level => Math.Abs(level - percent)).First() : (byte)percent;
            using (var item = new ManagementObject(method))
            using (var args = item.GetMethodParameters("WmiSetBrightness"))
            {
                args["Timeout"] = (uint)0;
                args["Brightness"] = value;
                using (var output = item.InvokeMethod("WmiSetBrightness", args, new InvokeMethodOptions { Timeout = TimeSpan.FromSeconds(2) }))
                    if (output != null && Convert.ToUInt32(output["ReturnValue"]) != 0)
                        throw new InvalidOperationException("WmiSetBrightness " + output["ReturnValue"]);
            }
            int result = Read();
            for (int attempt = 0; result != value && attempt < 2; attempt++)
            {
                System.Threading.Thread.Sleep(55);
                result = Read();
            }
            return result;
        }

        public void Dispose() { }
    }
}
