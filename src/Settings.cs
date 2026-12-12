using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Vystrihovanky
{
    class Settings
    {
        public bool OpenEditor = true;
        public bool CopyToClipboard = true;
        public bool AutoSave = false;
        public string AutoSaveFolder = "";
        public bool IncludeCursor = false;
        public bool CursorMonitorOnly = false;
        public int DelaySeconds = 0;
        public bool HotkeysEnabled = true;
        public string HkFull = "PrintScreen";
        public string HkActive = "Alt+PrintScreen";
        public string HkWindow = "Ctrl+PrintScreen";
        public string HkRegion = "Shift+PrintScreen";
        public string HkFreehand = "Ctrl+Shift+PrintScreen";
        public string HkPicker = "";
        public bool CloseToTray = true;
        public bool TrayHintShown = false;
        public Color PenColor = Color.Red;
        public int PenWidth = 3;
        public int FontSize = 20;
        public Rectangle LastRegion = Rectangle.Empty;
        public Rectangle WindowBounds = Rectangle.Empty;
        public bool Maximized = false;

        const string FileName = "Vystrihovanky.ini";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "Vystrihovanky";
        const string LegacyFileName = "Vystrizky.ini";       // dřívější název programu

        // Domovská složka aplikace. Při spuštění přes spouštěč (PowerShell) ji předá proměnná
        // prostředí, protože Application.StartupPath by jinak ukazoval na hostitelský PowerShell.
        public static string HomeDir
        {
            get
            {
                string env = Environment.GetEnvironmentVariable("VYSTRIHOVANKY_HOME");
                if (!string.IsNullOrEmpty(env) && Directory.Exists(env)) return env;
                return Application.StartupPath;
            }
        }

        static string PortablePath { get { return Path.Combine(HomeDir, FileName); } }
        static string FallbackPath
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vystrihovanky"), FileName); }
        }

        public string EffectiveSaveFolder
        {
            get
            {
                if (!string.IsNullOrEmpty(AutoSaveFolder)) return AutoSaveFolder;
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Vystřihovánky");
            }
        }

        public static Settings Load()
        {
            Settings s = new Settings();
            string path = File.Exists(PortablePath) ? PortablePath : FallbackPath;
            if (!File.Exists(path))
            {
                // Převzetí nastavení z dřívějšího názvu programu (Vystrizky.ini).
                string oldPortable = Path.Combine(HomeDir, LegacyFileName);
                string oldFallback = Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Vystrizky"), LegacyFileName);
                if (File.Exists(oldPortable)) path = oldPortable;
                else if (File.Exists(oldFallback)) path = oldFallback;
                else return s;
            }
            Dictionary<string, string> d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (string line in File.ReadAllLines(path, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0) d[line.Substring(0, i).Trim()] = line.Substring(i + 1).Trim();
                }
            }
            catch { return s; }

            s.OpenEditor = B(d, "OpenEditor", s.OpenEditor);
            s.CopyToClipboard = B(d, "CopyToClipboard", s.CopyToClipboard);
            s.AutoSave = B(d, "AutoSave", s.AutoSave);
            s.AutoSaveFolder = Str(d, "AutoSaveFolder", s.AutoSaveFolder);
            s.IncludeCursor = B(d, "IncludeCursor", s.IncludeCursor);
            s.CursorMonitorOnly = B(d, "CursorMonitorOnly", s.CursorMonitorOnly);
            s.DelaySeconds = Math.Max(0, Math.Min(30, I(d, "DelaySeconds", s.DelaySeconds)));
            s.HotkeysEnabled = B(d, "HotkeysEnabled", s.HotkeysEnabled);
            s.HkFull = Str(d, "HotkeyFullScreen", s.HkFull);
            s.HkActive = Str(d, "HotkeyActiveWindow", s.HkActive);
            s.HkWindow = Str(d, "HotkeyWindow", s.HkWindow);
            s.HkRegion = Str(d, "HotkeyRegion", s.HkRegion);
            s.HkFreehand = Str(d, "HotkeyFreehand", s.HkFreehand);
            s.HkPicker = Str(d, "HotkeyColorPicker", s.HkPicker);
            s.CloseToTray = B(d, "CloseToTray", s.CloseToTray);
            s.TrayHintShown = B(d, "TrayHintShown", s.TrayHintShown);
            s.PenColor = Color.FromArgb(unchecked((int)0xFF000000) | I(d, "PenColor", s.PenColor.ToArgb() & 0xFFFFFF));
            s.PenWidth = Math.Max(1, I(d, "PenWidth", s.PenWidth));
            s.FontSize = Math.Max(6, I(d, "FontSize", s.FontSize));
            s.LastRegion = R(d, "LastRegion");
            s.WindowBounds = R(d, "WindowBounds");
            s.Maximized = B(d, "Maximized", s.Maximized);
            return s;
        }

        public void Save()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("OpenEditor=" + (OpenEditor ? "1" : "0"));
            sb.AppendLine("CopyToClipboard=" + (CopyToClipboard ? "1" : "0"));
            sb.AppendLine("AutoSave=" + (AutoSave ? "1" : "0"));
            sb.AppendLine("AutoSaveFolder=" + AutoSaveFolder);
            sb.AppendLine("IncludeCursor=" + (IncludeCursor ? "1" : "0"));
            sb.AppendLine("CursorMonitorOnly=" + (CursorMonitorOnly ? "1" : "0"));
            sb.AppendLine("DelaySeconds=" + DelaySeconds);
            sb.AppendLine("HotkeysEnabled=" + (HotkeysEnabled ? "1" : "0"));
            sb.AppendLine("HotkeyFullScreen=" + HkFull);
            sb.AppendLine("HotkeyActiveWindow=" + HkActive);
            sb.AppendLine("HotkeyWindow=" + HkWindow);
            sb.AppendLine("HotkeyRegion=" + HkRegion);
            sb.AppendLine("HotkeyFreehand=" + HkFreehand);
            sb.AppendLine("HotkeyColorPicker=" + HkPicker);
            sb.AppendLine("CloseToTray=" + (CloseToTray ? "1" : "0"));
            sb.AppendLine("TrayHintShown=" + (TrayHintShown ? "1" : "0"));
            sb.AppendLine("PenColor=" + (PenColor.ToArgb() & 0xFFFFFF));
            sb.AppendLine("PenWidth=" + PenWidth);
            sb.AppendLine("FontSize=" + FontSize);
            sb.AppendLine("LastRegion=" + RectText(LastRegion));
            sb.AppendLine("WindowBounds=" + RectText(WindowBounds));
            sb.AppendLine("Maximized=" + (Maximized ? "1" : "0"));
            // Přenosný režim: nastavení vedle programu; když tam nelze zapisovat, do profilu uživatele.
            try { File.WriteAllText(PortablePath, sb.ToString(), Encoding.UTF8); return; }
            catch { }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FallbackPath));
                File.WriteAllText(FallbackPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        static string Str(Dictionary<string, string> d, string key, string def)
        {
            string v;
            return d.TryGetValue(key, out v) ? v : def;
        }

        static bool B(Dictionary<string, string> d, string key, bool def)
        {
            string v;
            return d.TryGetValue(key, out v) ? v == "1" : def;
        }

        static int I(Dictionary<string, string> d, string key, int def)
        {
            string v; int n;
            if (d.TryGetValue(key, out v) && int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n)) return n;
            return def;
        }

        static Rectangle R(Dictionary<string, string> d, string key)
        {
            string v;
            if (!d.TryGetValue(key, out v)) return Rectangle.Empty;
            string[] p = v.Split(',');
            int x, y, w, h;
            if (p.Length == 4 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y) && int.TryParse(p[2], out w) && int.TryParse(p[3], out h))
                return new Rectangle(x, y, w, h);
            return Rectangle.Empty;
        }

        static string RectText(Rectangle r)
        {
            return r.X + "," + r.Y + "," + r.Width + "," + r.Height;
        }

        public static bool GetAutostart()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                    return k != null && k.GetValue(RunName) != null;
            }
            catch { return false; }
        }

        public static void SetAutostart(bool on)
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true))
                {
                    if (k == null) return;
                    if (on)
                    {
                        // Když aplikace běží přes spouštěč, musí se i automatické spuštění vázat na něj.
                        string launcher = Environment.GetEnvironmentVariable("VYSTRIHOVANKY_LAUNCHER");
                        string cmd = !string.IsNullOrEmpty(launcher)
                            ? "powershell -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"" + launcher + "\" --tray"
                            : "\"" + Application.ExecutablePath + "\" --tray";
                        k.SetValue(RunName, cmd);
                    }
                    else k.DeleteValue(RunName, false);
                }
            }
            catch { }
        }

        // "Ctrl+Shift+PrintScreen" -> modifikátory a virtuální klávesa.
        public static bool TryParseHotkey(string text, out uint mods, out uint vk)
        {
            mods = 0; vk = 0;
            if (string.IsNullOrEmpty(text)) return false;
            foreach (string raw in text.Split('+'))
            {
                string p = raw.Trim();
                if (p.Length == 0) return false;
                string u = p.ToLowerInvariant();
                if (u == "ctrl" || u == "control") mods |= Native.MOD_CONTROL;
                else if (u == "alt") mods |= Native.MOD_ALT;
                else if (u == "shift") mods |= Native.MOD_SHIFT;
                else if (u == "win") mods |= Native.MOD_WIN;
                else
                {
                    if (vk != 0) return false;
                    if (u == "prtsc" || u == "prtscn" || u == "printscreen") { vk = (uint)Keys.PrintScreen; continue; }
                    if (p.Length == 1 && char.IsDigit(p[0])) { vk = (uint)p[0]; continue; }
                    Keys k;
                    try { k = (Keys)Enum.Parse(typeof(Keys), p, true); }
                    catch { return false; }
                    if ((k & Keys.Modifiers) != 0 || k == Keys.None) return false;
                    vk = (uint)k;
                }
            }
            return vk != 0;
        }
    }
}
