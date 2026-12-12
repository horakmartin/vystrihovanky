using System;
using System.Drawing;
using System.Windows.Forms;

namespace Vystrihovanky
{
    class SettingsForm : Form
    {
        readonly Settings settings;
        readonly CheckBox openEditor, copyClipboard, autoSave, includeCursor, monitorOnly, hotkeysEnabled, closeToTray, autostart;
        readonly TextBox folderBox;
        readonly NumericUpDown delayBox;
        readonly TextBox[] hotkeyBoxes = new TextBox[6];
        int y;

        static readonly string[] HotkeyLabels = { "Celá obrazovka:", "Aktivní okno:", "Výběr okna:", "Oblast:", "Volný tvar:", "Kapátko barvy:" };

        public SettingsForm(Settings s)
        {
            settings = s;
            AutoScaleMode = AutoScaleMode.None;
            Text = "Nastavení";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            int width = UI.S(470);
            int pad = UI.S(16);
            y = UI.S(12);

            Header("Po zachycení");
            openEditor = Check("Otevřít snímek v editoru", s.OpenEditor);
            copyClipboard = Check("Zkopírovat snímek do schránky", s.CopyToClipboard);
            autoSave = Check("Automaticky uložit jako PNG do složky:", s.AutoSave);
            folderBox = new TextBox();
            folderBox.Text = s.EffectiveSaveFolder;
            folderBox.SetBounds(pad + UI.S(18), y, width - pad * 2 - UI.S(18) - UI.S(40), UI.S(23));
            Button browse = new Button();
            browse.Text = "…";
            browse.SetBounds(width - pad - UI.S(34), y - 1, UI.S(34), folderBox.Height + 2);
            browse.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.SelectedPath = folderBox.Text;
                    if (dlg.ShowDialog(this) == DialogResult.OK) folderBox.Text = dlg.SelectedPath;
                }
            };
            Controls.Add(folderBox);
            Controls.Add(browse);
            y += UI.S(34);

            Header("Zachytávání");
            includeCursor = Check("Zahrnout do snímku kurzor myši", s.IncludeCursor);
            monitorOnly = Check("Celá obrazovka = jen monitor, na kterém je kurzor", s.CursorMonitorOnly);
            Label dl = Lbl("Zpoždění před zachycením (s):", pad, y + UI.S(3));
            delayBox = new NumericUpDown();
            delayBox.Minimum = 0; delayBox.Maximum = 30; delayBox.Value = s.DelaySeconds;
            delayBox.SetBounds(dl.Right + UI.S(8), y, UI.S(56), UI.S(23));
            Controls.Add(delayBox);
            y += UI.S(34);

            Header("Globální klávesové zkratky");
            hotkeysEnabled = Check("Používat klávesové zkratky", s.HotkeysEnabled);
            string[] values = { s.HkFull, s.HkActive, s.HkWindow, s.HkRegion, s.HkFreehand, s.HkPicker };
            for (int i = 0; i < 6; i++)
            {
                Lbl(HotkeyLabels[i], pad + UI.S(18), y + UI.S(3));
                TextBox tb = new TextBox();
                tb.Text = values[i];
                tb.SetBounds(pad + UI.S(150), y, UI.S(200), UI.S(23));
                Controls.Add(tb);
                hotkeyBoxes[i] = tb;
                y += UI.S(27);
            }
            Label note = Lbl("Zápis např. PrintScreen, Ctrl+Shift+F12, Win+Shift+A. Prázdné pole = bez zkratky.", pad + UI.S(18), y + UI.S(2));
            note.ForeColor = SystemColors.GrayText;
            y += UI.S(30);

            Header("Program");
            closeToTray = Check("Zavřením okna program jen skrýt do oznamovací oblasti", s.CloseToTray);
            autostart = Check("Spouštět po přihlášení do Windows", Settings.GetAutostart());
            y += UI.S(10);

            Button ok = new Button();
            ok.Text = "OK";
            ok.SetBounds(width - pad - UI.S(180), y, UI.S(84), UI.S(28));
            ok.Click += delegate { if (Apply()) { DialogResult = DialogResult.OK; Close(); } };
            Button cancel = new Button();
            cancel.Text = "Storno";
            cancel.DialogResult = DialogResult.Cancel;
            cancel.SetBounds(width - pad - UI.S(88), y, UI.S(88), UI.S(28));
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            y += UI.S(28) + pad;
            ClientSize = new Size(width, y);
        }

        void Header(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.Font = new Font(Font, FontStyle.Bold);
            l.AutoSize = true;
            l.Location = new Point(UI.S(16), y);
            Controls.Add(l);
            y += UI.S(24);
        }

        CheckBox Check(string text, bool value)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.Checked = value;
            c.AutoSize = true;
            c.Location = new Point(UI.S(16), y);
            Controls.Add(c);
            y += UI.S(25);
            return c;
        }

        Label Lbl(string text, int x, int top)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, top);
            Controls.Add(l);
            return l;
        }

        bool Apply()
        {
            string[] hk = new string[6];
            for (int i = 0; i < 6; i++)
            {
                hk[i] = hotkeyBoxes[i].Text.Trim();
                uint mods, vk;
                if (hk[i].Length > 0 && !Settings.TryParseHotkey(hk[i], out mods, out vk))
                {
                    MessageBox.Show(this, "Zkratce „" + hk[i] + "“ nerozumím.\n\nPoužijte např. PrintScreen, Alt+PrintScreen, Ctrl+Shift+F12.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    hotkeyBoxes[i].Focus();
                    return false;
                }
                for (int j = 0; j < i; j++)
                {
                    if (hk[i].Length > 0 && string.Equals(hk[i], hk[j], StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show(this, "Zkratka „" + hk[i] + "“ je použita dvakrát.", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        hotkeyBoxes[i].Focus();
                        return false;
                    }
                }
            }
            settings.OpenEditor = openEditor.Checked;
            settings.CopyToClipboard = copyClipboard.Checked;
            settings.AutoSave = autoSave.Checked;
            settings.AutoSaveFolder = folderBox.Text.Trim();
            settings.IncludeCursor = includeCursor.Checked;
            settings.CursorMonitorOnly = monitorOnly.Checked;
            settings.DelaySeconds = (int)delayBox.Value;
            settings.HotkeysEnabled = hotkeysEnabled.Checked;
            settings.HkFull = hk[0]; settings.HkActive = hk[1]; settings.HkWindow = hk[2];
            settings.HkRegion = hk[3]; settings.HkFreehand = hk[4]; settings.HkPicker = hk[5];
            settings.CloseToTray = closeToTray.Checked;
            if (autostart.Checked != Settings.GetAutostart()) Settings.SetAutostart(autostart.Checked);
            return true;
        }
    }
}
