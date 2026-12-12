using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Threading;
using System.Windows.Forms;

namespace Vystrihovanky
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (args.Length >= 2 && args[0] == "--makeicon") { Icons.WriteIco(args[1]); return; }
#if SELFTEST
            if (args.Length >= 2 && args[0] == "--selftest") { SelfTest.Run(args[1]); return; }
#endif
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs e)
            {
                MessageBox.Show("Došlo k neočekávané chybě:\n\n" + e.Exception.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
            };

            bool created;
            using (Mutex mutex = new Mutex(true, "Vystrihovanky_SingleInstance", out created))
            {
                if (!created)
                {
                    // Program už běží – jen požádáme běžící instanci, ať ukáže okno.
                    Native.AllowSetForegroundWindow(-1);
                    Native.PostMessage((IntPtr)0xFFFF, App.ShowMessage, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                App.Run(Array.IndexOf(args, "--tray") >= 0);
            }
        }
    }

    // Skryté okno, které přijímá globální klávesové zkratky.
    //
    // Nejprve zkusí běžné RegisterHotKey. Klávesy, které si drží systém (typicky PrintScreen,
    // když je zapnuté „Otevřít snímání obrazovky klávesou Print Screen“), takto zaregistrovat nejdou,
    // proto je zachytává jako záloha globální klávesová zádrž (low-level keyboard hook). Zádrž
    // porovnává jen nastavené zkratky pro zachycení – žádné stisky neukládá ani nikam neposílá.
    class HotkeyWindow : NativeWindow
    {
        struct HookEntry { public uint Mods; public uint Vk; public CaptureMode Mode; public string Text; }

        const int WM_HOOKHOTKEY = 0x8000 + 1;   // WM_APP+1: stisk zachycený klávesovou zádrží

        readonly Dictionary<int, CaptureMode> map = new Dictionary<int, CaptureMode>();
        readonly List<HookEntry> hookEntries = new List<HookEntry>();
        IntPtr hook = IntPtr.Zero;
        Native.HookProc hookProc;   // drží delegáta, aby ho neuklidil GC

        public HotkeyWindow()
        {
            CreateHandle(new CreateParams());
        }

        public void UnregisterAll()
        {
            foreach (int id in map.Keys) Native.UnregisterHotKey(Handle, id);
            map.Clear();
            hookEntries.Clear();
            if (hook != IntPtr.Zero) { Native.UnhookWindowsHookEx(hook); hook = IntPtr.Zero; }
            hookProc = null;
        }

        // Vrátí seznam zkratek, které se nepodařilo zaregistrovat.
        public List<string> Register(Settings s)
        {
            UnregisterAll();
            List<string> failed = new List<string>();
            if (!s.HotkeysEnabled) return failed;
            Add(1, s.HkFull, CaptureMode.FullScreen);
            Add(2, s.HkActive, CaptureMode.ActiveWindow);
            Add(3, s.HkWindow, CaptureMode.Window);
            Add(4, s.HkRegion, CaptureMode.Region);
            Add(5, s.HkFreehand, CaptureMode.Freehand);
            Add(6, s.HkPicker, CaptureMode.ColorPicker);
            EnsureHook(failed);
            return failed;
        }

        void Add(int id, string text, CaptureMode mode)
        {
            if (string.IsNullOrEmpty(text)) return;
            uint mods, vk;
            if (!Settings.TryParseHotkey(text, out mods, out vk)) { pendingFailed.Add(text); return; }
            if (Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, vk))
                map[id] = mode;
            else
            {
                HookEntry e;
                e.Mods = mods; e.Vk = vk; e.Mode = mode; e.Text = text;
                hookEntries.Add(e);   // zkusíme chytat klávesovou zádrží
            }
        }

        readonly List<string> pendingFailed = new List<string>();

        // Nainstaluje klávesovou zádrž, pokud ji některá zkratka potřebuje. Co se nepodaří ani tak,
        // ohlásí jako skutečně nezaregistrované.
        void EnsureHook(List<string> failed)
        {
            failed.AddRange(pendingFailed);
            pendingFailed.Clear();
            if (hookEntries.Count == 0) return;
            if (hook == IntPtr.Zero)
            {
                hookProc = HookCallback;
                hook = Native.SetWindowsHookEx(Native.WH_KEYBOARD_LL, hookProc, Native.GetModuleHandle(null), 0);
            }
            if (hook == IntPtr.Zero)
            {
                foreach (HookEntry e in hookEntries) failed.Add(e.Text);
                hookEntries.Clear();
                hookProc = null;
            }
        }

        static bool Down(int vk) { return (Native.GetAsyncKeyState(vk) & 0x8000) != 0; }

        static uint CurrentMods()
        {
            uint m = 0;
            if (Down(Native.VK_CONTROL)) m |= Native.MOD_CONTROL;
            if (Down(Native.VK_MENU)) m |= Native.MOD_ALT;
            if (Down(Native.VK_SHIFT)) m |= Native.MOD_SHIFT;
            if (Down(Native.VK_LWIN) || Down(Native.VK_RWIN)) m |= Native.MOD_WIN;
            return m;
        }

        IntPtr HookCallback(int code, IntPtr wParam, IntPtr lParam)
        {
            if (code >= 0 && (wParam.ToInt32() == Native.WM_KEYDOWN || wParam.ToInt32() == Native.WM_SYSKEYDOWN))
            {
                Native.KBDLLHOOKSTRUCT k = (Native.KBDLLHOOKSTRUCT)System.Runtime.InteropServices.Marshal.PtrToStructure(lParam, typeof(Native.KBDLLHOOKSTRUCT));
                uint mods = CurrentMods();
                for (int i = 0; i < hookEntries.Count; i++)
                    if (hookEntries[i].Vk == k.vkCode && hookEntries[i].Mods == mods)
                    {
                        // Zpracovat mimo zádrž (nesmí se v ní zdržovat) a stisk spolknout,
                        // aby PrintScreen nespustil navíc i systémové snímání.
                        Native.PostMessage(Handle, WM_HOOKHOTKEY, (IntPtr)i, IntPtr.Zero);
                        return (IntPtr)1;
                    }
            }
            return Native.CallNextHookEx(hook, code, wParam, lParam);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Native.WM_HOTKEY)
            {
                CaptureMode mode;
                if (map.TryGetValue(m.WParam.ToInt32(), out mode)) App.RequestCapture(mode);
                return;
            }
            if (m.Msg == WM_HOOKHOTKEY)
            {
                int i = m.WParam.ToInt32();
                if (i >= 0 && i < hookEntries.Count) App.RequestCapture(hookEntries[i].Mode);
                return;
            }
            if (m.Msg == App.ShowMessage)
            {
                App.ShowEditor();
                return;
            }
            base.WndProc(ref m);
        }
    }

    static class App
    {
        public const string Title = "Vystřihovánky";
        public static readonly int ShowMessage = Native.RegisterWindowMessage("Vystrihovanky_Show");
        public static Settings Settings;
        public static EditorForm Editor;
        public static bool Exiting;

        static NotifyIcon tray;
        static HotkeyWindow hotkeys;
        static bool busy;

        public static void Run(bool startHidden)
        {
            Settings = Settings.Load();
            Editor = new EditorForm();
            IntPtr handle = Editor.Handle;

            tray = new NotifyIcon();
            tray.Icon = Icons.AppIcon(SystemInformation.SmallIconSize.Width);
            tray.Text = Title;
            tray.Visible = true;
            tray.MouseClick += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) ShowEditor(); };

            hotkeys = new HotkeyWindow();
            ApplySettings();
            if (!startHidden) ShowEditor();
            Application.Run();
        }

        // Promítne nastavení do zkratek a nabídek.
        public static void ApplySettings()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.ImageScalingSize = new Size(UI.S(16), UI.S(16));
            AddCaptureItems(menu.Items);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Otevřít editor", Icons.Get("editor", UI.S(16)), delegate { ShowEditor(); }));
            menu.Items.Add(new ToolStripMenuItem("Nastavení…", Icons.Get("settings", UI.S(16)), delegate { ShowSettings(); }));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("Ukončit", null, delegate { Exit(); }));
            ContextMenuStrip old = tray.ContextMenuStrip;
            tray.ContextMenuStrip = menu;
            if (old != null) old.Dispose();

            Editor.RebuildCaptureUi();

            List<string> failed = hotkeys.Register(Settings);
            if (failed.Count > 0)
                Balloon("Klávesové zkratky", "Tyto zkratky se nepodařilo zaregistrovat (používá je jiný program): " + string.Join(", ", failed.ToArray()), ToolTipIcon.Warning);
        }

        public static void AddCaptureItems(ToolStripItemCollection items)
        {
            items.Add(CaptureItem("Oblast", "region", CaptureMode.Region, Settings.HkRegion));
            items.Add(CaptureItem("Celá obrazovka", "full", CaptureMode.FullScreen, Settings.HkFull));
            items.Add(CaptureItem("Aktivní okno", "window", CaptureMode.ActiveWindow, Settings.HkActive));
            items.Add(CaptureItem("Výběr okna", "pickwin", CaptureMode.Window, Settings.HkWindow));
            items.Add(CaptureItem("Volný tvar", "freehand", CaptureMode.Freehand, Settings.HkFreehand));
            items.Add(CaptureItem("Opakovat poslední oblast", "repeat", CaptureMode.LastRegion, null));
            items.Add(new ToolStripSeparator());
            items.Add(CaptureItem("Kapátko barvy", "picker", CaptureMode.ColorPicker, Settings.HkPicker));
        }

        static ToolStripMenuItem CaptureItem(string text, string icon, CaptureMode mode, string hotkey)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text, Icons.Get(icon, UI.S(16)));
            if (Settings.HotkeysEnabled && !string.IsNullOrEmpty(hotkey)) it.ShortcutKeyDisplayString = hotkey;
            it.Click += delegate { RequestCapture(mode); };
            return it;
        }

        public static void Balloon(string title, string text, ToolTipIcon icon)
        {
            if (tray != null) tray.ShowBalloonTip(4000, title, text, icon);
        }

        public static void TrayHint()
        {
            if (Settings.TrayHintShown) return;
            Settings.TrayHintShown = true;
            Settings.Save();
            Balloon(Title, "Program běží dál v oznamovací oblasti a reaguje na klávesové zkratky. Ukončíte jej přes pravé tlačítko na ikoně.", ToolTipIcon.Info);
        }

        public static void ShowEditor()
        {
            if (!Editor.Visible) Editor.Show();
            if (Editor.WindowState == FormWindowState.Minimized) Native.ShowWindow(Editor.Handle, Native.SW_RESTORE);
            Editor.Activate();
            Native.SetForegroundWindow(Editor.Handle);
            Editor.ApplyPendingFit();
        }

        public static void ShowSettings()
        {
            if (busy || !Native.IsWindowEnabled(Editor.Handle)) return;
            ShowEditor();
            using (SettingsForm dlg = new SettingsForm(Settings))
            {
                // Během úprav zkratky uvolníme, aby šly bez potíží změnit.
                hotkeys.UnregisterAll();
                if (dlg.ShowDialog(Editor) == DialogResult.OK) Settings.Save();
                ApplySettings();
            }
        }

        public static void Exit()
        {
            if (Exiting || busy) return;
            if (!Native.IsWindowEnabled(Editor.Handle)) { ShowEditor(); return; }
            if (!Editor.ConfirmDiscardAll()) return;
            Exiting = true;
            Editor.StoreWindowState();
            Settings.Save();
            hotkeys.UnregisterAll();
            hotkeys.DestroyHandle();
            tray.Visible = false;
            tray.Dispose();
            Application.ExitThread();
        }

        public static bool CopyImage(Bitmap bmp)
        {
            try
            {
                // Schránka neumí průhlednost spolehlivě, proto na bílém podkladu.
                using (Bitmap flat = new Bitmap(bmp.Width, bmp.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(flat))
                    {
                        g.Clear(Color.White);
                        g.DrawImage(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height), new Rectangle(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel);
                    }
                    DataObject data = new DataObject();
                    data.SetData(DataFormats.Bitmap, true, flat);
                    Clipboard.SetDataObject(data, true, 5, 100);
                }
                return true;
            }
            catch (Exception ex)
            {
                Balloon("Schránka", "Obrázek se nepodařilo zkopírovat do schránky: " + ex.Message, ToolTipIcon.Warning);
                return false;
            }
        }

        static void Pause(int ms)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(ms);
            while (DateTime.UtcNow < end)
            {
                Application.DoEvents();
                Thread.Sleep(15);
            }
        }

        public static void RequestCapture(CaptureMode mode)
        {
            // Odloženě, aby se nejdřív stihla zavřít nabídka, ze které byl příkaz vyvolán.
            Editor.BeginInvoke(new MethodInvoker(delegate { StartCapture(mode); }));
        }

        static void StartCapture(CaptureMode mode)
        {
            // Otevřený dialog (nastavení, uložení…) nebo právě probíhající snímání: nic nedělat.
            if (busy || Exiting || !Native.IsWindowEnabled(Editor.Handle)) return;
            busy = true;
            bool wasShown = Editor.Visible;
            bool wasVisible = wasShown && Editor.WindowState != FormWindowState.Minimized;
            bool showEditor = false;
            try
            {
                IntPtr foreground = Native.GetForegroundWindow();
                if (wasShown) Editor.Hide();
                Pause(wasVisible ? 300 : 150);
                if (mode != CaptureMode.ColorPicker && Settings.DelaySeconds > 0) Pause(Settings.DelaySeconds * 1000);

                Bitmap result = Capture(mode, foreground);
                if (result != null) showEditor = Deliver(result);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Zachycení se nezdařilo.\n\n" + ex.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                busy = false;
            }
            if (showEditor || wasVisible) ShowEditor();
            else if (wasShown) Editor.Show();
        }

        static Bitmap Capture(CaptureMode mode, IntPtr foreground)
        {
            Rectangle vb = ScreenCapture.VirtualBounds;
            switch (mode)
            {
                case CaptureMode.FullScreen:
                    Rectangle area = Settings.CursorMonitorOnly ? Screen.FromPoint(Cursor.Position).Bounds : vb;
                    return ScreenCapture.CaptureRect(area, Settings.IncludeCursor);

                case CaptureMode.ActiveWindow:
                    Rectangle wr = Rectangle.Empty;
                    if (foreground != IntPtr.Zero && !ScreenCapture.IsOwnWindow(foreground) && Native.IsWindowVisible(foreground))
                        wr = ScreenCapture.GetWindowBounds(foreground);
                    if (wr.Width < 4 || wr.Height < 4)
                    {
                        WindowInfo top = ScreenCapture.TopWindow();
                        wr = top != null ? top.Bounds : vb;
                    }
                    return ScreenCapture.CaptureRect(wr, Settings.IncludeCursor);

                case CaptureMode.LastRegion:
                    Rectangle last = Rectangle.Intersect(Settings.LastRegion, vb);
                    if (last.Width < 4 || last.Height < 4) return Capture(CaptureMode.Region, foreground);
                    return ScreenCapture.CaptureRect(last, Settings.IncludeCursor);
            }

            // Režimy s výběrem na "zmrazené" obrazovce.
            List<WindowInfo> windows = mode == CaptureMode.Window ? ScreenCapture.EnumerateWindows() : null;
            using (Bitmap shot = ScreenCapture.CaptureRect(vb, false))
            using (OverlayForm overlay = new OverlayForm(shot, vb, mode, windows))
            {
                DialogResult dr = overlay.ShowDialog();
                Pause(60);
                if (dr != DialogResult.OK) return null;
                if (mode == CaptureMode.ColorPicker)
                {
                    Color c = overlay.ResultColor;
                    string hex = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
                    try { Clipboard.SetDataObject(hex, true, 5, 100); }
                    catch { }
                    Balloon("Barva " + hex, "RGB " + c.R + ", " + c.G + ", " + c.B + " – kód barvy je zkopírován ve schránce.", ToolTipIcon.Info);
                    return null;
                }
                if (mode == CaptureMode.Freehand) return ScreenCapture.CropPath(shot, overlay.ResultPath);
                if (mode == CaptureMode.Region)
                {
                    Rectangle r = overlay.ResultRect;
                    r.Offset(vb.Location);
                    Settings.LastRegion = r;
                }
                return ScreenCapture.Crop(shot, overlay.ResultRect);
            }
        }

        // Naloží s hotovým snímkem podle nastavení; vrací true, má-li se ukázat editor.
        static bool Deliver(Bitmap result)
        {
            if (Settings.CopyToClipboard) CopyImage(result);
            string saved = null;
            if (Settings.AutoSave)
            {
                try
                {
                    string folder = Settings.EffectiveSaveFolder;
                    Directory.CreateDirectory(folder);
                    string path = Path.Combine(folder, ScreenCapture.DefaultFileName() + ".png");
                    for (int i = 2; File.Exists(path); i++) path = Path.Combine(folder, ScreenCapture.DefaultFileName() + "_" + i + ".png");
                    ScreenCapture.SaveImage(result, path);
                    saved = path;
                }
                catch (Exception ex)
                {
                    Balloon("Automatické ukládání", "Snímek se nepodařilo uložit: " + ex.Message, ToolTipIcon.Warning);
                }
            }
            if (Settings.OpenEditor)
            {
                Editor.AddDocument(result, null, saved);
                return true;
            }
            string info = saved != null ? "Uloženo: " + saved : (Settings.CopyToClipboard ? "Snímek je ve schránce." : "Snímek nebyl uložen – zapněte v nastavení editor, schránku nebo ukládání.");
            Balloon("Zachyceno", info, ToolTipIcon.Info);
            result.Dispose();
            return false;
        }
    }
}
