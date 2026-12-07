using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace DisplayFlow
{
    public sealed class DisplayPreference
    {
        public string Name { get; set; }
        public bool Simulate { get; set; }
        public int? Last { get; set; }
    }

    public sealed class Preset
    {
        public string Name { get; set; }
        public int? Brightness { get; set; }
        public string Theme { get; set; }
        public Dictionary<string, int> Targets { get; set; }
    }

    public sealed class Shortcut
    {
        public int Key { get; set; }
        public uint Modifiers { get; set; }
        public bool Enabled { get; set; }
    }

    public sealed class Preferences
    {
        public const int Version = 1;
        public int Schema { get; set; }
        public bool Startup { get; set; }
        public bool Hidden { get; set; }
        public bool CloseToTray { get; set; }
        public bool Remember { get; set; }
        public bool Restore { get; set; }
        public bool GuideSeen { get; set; }
        public bool Linked { get; set; }
        public string LinkMode { get; set; }
        public string Appearance { get; set; }
        public string Motion { get; set; }
        public bool Osd { get; set; }
        public string OsdPosition { get; set; }
        public int OsdMilliseconds { get; set; }
        public int Step { get; set; }
        public string Wheel { get; set; }
        public string CtrlWheel { get; set; }
        public string ShiftWheel { get; set; }
        public string Middle { get; set; }
        public Dictionary<string, DisplayPreference> Displays { get; set; }
        public List<string> Order { get; set; }
        public List<Preset> Presets { get; set; }
        public Dictionary<string, Shortcut> Shortcuts { get; set; }

        public static readonly string[] Actions = { "theme", "allUp", "allDown", "internalDown", "internalUp", "panel" };
        public static readonly string[] ActionLabels = { "切换 Windows 深浅色", "提高所有显示器亮度", "降低所有显示器亮度", "降低内置屏亮度", "提高内置屏亮度", "打开快捷面板" };
        public static Dictionary<string, Shortcut> DefaultShortcuts()
        {
            var result = new Dictionary<string, Shortcut>();
            var keys = new[] { 0x44, 0x26, 0x28, 0x25, 0x27, 0x42 };
            for (int i = 0; i < Actions.Length; i++)
                result[Actions[i]] = new Shortcut { Enabled = true, Modifiers = 3, Key = keys[i] };
            return result;
        }

        public static Preferences Defaults()
        {
            return new Preferences {
                Schema = Version, Hidden = true, CloseToTray = true, Remember = true,
                LinkMode = "relative", Appearance = "system", Motion = "system", Osd = true,
                OsdPosition = "bottom", OsdMilliseconds = 1200, Step = 5,
                Wheel = "all", CtrlWheel = "internal", ShiftWheel = "external", Middle = "theme",
                Displays = new Dictionary<string, DisplayPreference>(), Order = new List<string>(),
                Presets = new List<Preset> {
                    MakePreset("白天", 80, "light"), MakePreset("夜间", 30, "dark"),
                    MakePreset("办公", 60, "keep"), MakePreset("游戏", 100, "keep")
                }, Shortcuts = DefaultShortcuts()
            };
        }

        public static Preset MakePreset(string name, int? level, string theme)
        {
            return new Preset { Name = name, Brightness = level, Theme = theme, Targets = new Dictionary<string, int>() };
        }

        public DisplayPreference For(string id)
        {
            DisplayPreference item;
            if (!Displays.TryGetValue(id, out item) || item == null)
                Displays[id] = item = new DisplayPreference();
            return item;
        }

        public void Normalize()
        {
            var defaults = Defaults();
            Schema = Version;
            Step = Limit(Step, 1, 100);
            OsdMilliseconds = Limit(OsdMilliseconds, 400, 6000);
            OsdPosition = Choice(OsdPosition, "bottom", "top", "left", "right", "center");
            LinkMode = Choice(LinkMode, "relative", "same");
            Appearance = Choice(Appearance, "system", "light", "dark");
            Motion = Choice(Motion, "system", "off", "on");
            Wheel = Choice(Wheel ?? defaults.Wheel, "off", "all", "internal", "external");
            CtrlWheel = Choice(CtrlWheel ?? defaults.CtrlWheel, "off", "all", "internal", "external");
            ShiftWheel = Choice(ShiftWheel ?? defaults.ShiftWheel, "off", "all", "internal", "external");
            Middle = Choice(Middle ?? defaults.Middle, "off", "theme", "panel", "settings");
            if (Displays == null) Displays = defaults.Displays;
            if (Order == null) Order = defaults.Order;
            Order = Order.Where(id => !String.IsNullOrEmpty(id)).Distinct().ToList();
            if (Presets == null) Presets = defaults.Presets;
            Presets.RemoveAll(p => p == null || String.IsNullOrWhiteSpace(p.Name));
            foreach (var p in Presets)
            {
                if (p.Targets == null) p.Targets = new Dictionary<string, int>();
                if (p.Brightness.HasValue) p.Brightness = Limit(p.Brightness.Value);
                p.Theme = Choice(p.Theme, "keep", "light", "dark");
            }
            if (Shortcuts == null) Shortcuts = defaults.Shortcuts;
            foreach (var action in Actions)
            {
                Shortcut shortcut;
                if (!Shortcuts.TryGetValue(action, out shortcut) || shortcut == null || shortcut.Key < 1 || shortcut.Key > 254)
                    Shortcuts[action] = defaults.Shortcuts[action];
                else shortcut.Modifiers &= 15;
            }
        }

        public static string Choice(string value, params string[] choices)
        {
            return choices.Contains(value) ? value : choices[0];
        }

        public static int Limit(int value, int min = 0, int max = 100)
        {
            return Math.Max(min, Math.Min(max, value));
        }
    }

    internal static class Storage
    {
        public static string DirectoryPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DisplayFlow");
        private static readonly object Gate = new object();
        private static readonly DataContractJsonSerializer Serializer = new DataContractJsonSerializer(typeof(Preferences),
            new DataContractJsonSerializerSettings { UseSimpleDictionaryFormat = true });
        public static string ConfigPath { get { return Path.Combine(DirectoryPath, "settings.json"); } }

        public static Preferences Load()
        {
            foreach (var file in new[] { ConfigPath, ConfigPath + ".bak" })
            {
                if (!File.Exists(file)) continue;
                try
                {
                    using (var stream = File.OpenRead(file))
                    {
                        var result = (Preferences)Serializer.ReadObject(stream);
                        if (result.Schema != Preferences.Version) throw new InvalidDataException("Unsupported settings schema");
                        result.Normalize();
                        return result;
                    }
                }
                catch (Exception error) { Log("读取设置", error); }
            }
            return Preferences.Defaults();
        }

        public static bool Save(Preferences preferences)
        {
            try
            {
                Directory.CreateDirectory(DirectoryPath);
                var temporary = ConfigPath + ".tmp";
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    Serializer.WriteObject(stream, preferences);
                    stream.Flush(true);
                }
                if (File.Exists(ConfigPath)) File.Replace(temporary, ConfigPath, ConfigPath + ".bak", true);
                else File.Move(temporary, ConfigPath);
                return true;
            }
            catch (Exception error) { Log("保存设置", error); return false; }
        }

        public static void Log(string message, Exception error = null)
        {
            lock (Gate)
            {
                try
                {
                    Directory.CreateDirectory(DirectoryPath);
                    var file = Path.Combine(DirectoryPath, "DisplayFlow.log");
                    if (File.Exists(file) && new FileInfo(file).Length > 384 * 1024)
                    {
                        File.Delete(file + ".1");
                        File.Move(file, file + ".1");
                    }
                    File.AppendAllText(file, DateTimeOffset.Now.ToString("o") + "  " + message +
                        (error == null ? "" : "  " + error) + Environment.NewLine);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
