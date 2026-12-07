using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace DisplayFlow
{
    internal sealed class WindowsTheme : IDisposable
    {
        private const string Personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
        private const string AppsValue = "AppsUseLightTheme";
        private const string SystemValue = "SystemUsesLightTheme";
        private readonly ManualResetEvent stop = new ManualResetEvent(false);
        private readonly Dispatcher dispatcher;
        private bool closed;
        private int broadcasting;
        public bool AppsLight { get; private set; }
        public bool SystemLight { get; private set; }
        public string Mode { get { return AppsLight != SystemLight ? "custom" : (AppsLight ? "light" : "dark"); } }
        public event Action Changed = delegate { };

        [DllImport("advapi32.dll")]
        private static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key, bool subtree, uint filter, SafeWaitHandle signal, bool asynchronous);

        public WindowsTheme(Dispatcher dispatcher)
        {
            this.dispatcher = dispatcher;
            Read();
            var watcher = new Thread(Watch) { IsBackground = true, Name = "DisplayFlow Theme" };
            watcher.Start();
        }

        public void Read(bool notify = false)
        {
            if (closed) return;
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(Personalize))
                {
                    bool apps = key == null || Convert.ToInt32(key.GetValue(AppsValue, 1)) != 0;
                    bool system = key == null || Convert.ToInt32(key.GetValue(SystemValue, 1)) != 0;
                    bool changed = apps != AppsLight || system != SystemLight;
                    AppsLight = apps;
                    SystemLight = system;
                    if (changed || notify) Changed();
                }
            }
            catch (Exception error) { Storage.Log("读取 Windows 主题", error); }
        }

        private void Watch()
        {
            try
            {
                using (var signal = new AutoResetEvent(false))
                using (var key = Registry.CurrentUser.OpenSubKey(Personalize) ?? Registry.CurrentUser.CreateSubKey(Personalize))
                {
                    while (!stop.WaitOne(0) && RegNotifyChangeKeyValue(key.Handle, false, 4, signal.SafeWaitHandle, true) == 0)
                    {
                        if (WaitHandle.WaitAny(new WaitHandle[] { stop, signal }) == 0) break;
                        dispatcher.BeginInvoke(new Action(() => Read()));
                    }
                }
            }
            catch (Exception error) { Storage.Log("监听 Windows 主题", error); }
            finally { stop.Dispose(); }
        }

        public bool Change(bool apps, bool system)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(Personalize))
                {
                    if (apps != AppsLight) key.SetValue(AppsValue, apps ? 1 : 0, RegistryValueKind.DWord);
                    if (system != SystemLight) key.SetValue(SystemValue, system ? 1 : 0, RegistryValueKind.DWord);
                }
                Read();
                if (Interlocked.Exchange(ref broadcasting, 1) == 0)
                {
                    var notice = Task.Run(() => {
                        try
                        {
                            UIntPtr ignored;
                            Native.SendMessageTimeout(new IntPtr(0xFFFF), 0x001A, IntPtr.Zero, "ImmersiveColorSet", 2, 140, out ignored);
                        }
                        finally { Interlocked.Exchange(ref broadcasting, 0); }
                    });
                    GC.KeepAlive(notice);
                }
                return true;
            }
            catch (Exception error) { Storage.Log("切换 Windows 主题", error); Read(); return false; }
        }

        public bool Toggle() { return Change(!SystemLight, !SystemLight); }

        public static bool Startup(bool enabled)
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                {
                    if (enabled) key.SetValue("DisplayFlow", "\"" + Process.GetCurrentProcess().MainModule.FileName + "\" --startup");
                    else key.DeleteValue("DisplayFlow", false);
                }
                return true;
            }
            catch (Exception error) { Storage.Log("设置开机自启动", error); return false; }
        }

        public static bool StartupEnabled()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                    return key != null && key.GetValue("DisplayFlow") != null;
            }
            catch (Exception error) { Storage.Log("读取开机自启动", error); return false; }
        }

        public void Dispose()
        {
            closed = true;
            try { stop.Set(); } catch (ObjectDisposedException) { }
        }
    }
}
