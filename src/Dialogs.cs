using System;
using System.Drawing;
using System.Windows.Forms;

namespace Vystrihovanky
{
    // Společný základ malých dialogů: pevná velikost, tlačítka OK a Zrušit vpravo dole.
    class SmallDialog : Form
    {
        protected int pad = UI.S(14);
        protected int y;

        protected SmallDialog(string title)
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            y = UI.S(12);
        }

        protected Label Lbl(string text, int x, int top)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Location = new Point(x, top);
            Controls.Add(l);
            return l;
        }

        protected void Finish(int width)
        {
            y += UI.S(8);
            Button ok = new Button(), cancel = new Button();
            ok.Text = "OK"; cancel.Text = "Zrušit";
            ok.DialogResult = DialogResult.OK; cancel.DialogResult = DialogResult.Cancel;
            int bw = UI.S(86), bh = UI.S(27);
            cancel.SetBounds(width - pad - bw, y, bw, bh);
            ok.SetBounds(cancel.Left - UI.S(8) - bw, y, bw, bh);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            ClientSize = new Size(width, y + bh + pad);
        }
    }

    // Velikost plátna: nové rozměry, kam umístit původní obrázek a čím vyplnit přidanou plochu.
    class CanvasSizeForm : SmallDialog
    {
        readonly NumericUpDown widthBox, heightBox;
        readonly CheckBox keepRatio, transparent;
        readonly RadioButton[] anchors = new RadioButton[9];
        readonly Size original;
        bool syncing;

        public CanvasSizeForm(Size current) : base("Velikost plátna")
        {
            original = current;
            int width = UI.S(360);
            Lbl("Současná velikost: " + current.Width + " × " + current.Height + " px", pad, y);
            y += UI.S(30);

            Lbl("Šířka (px):", pad, y + UI.S(3));
            widthBox = Num(current.Width, pad + UI.S(90));
            y += UI.S(30);
            Lbl("Výška (px):", pad, y + UI.S(3));
            heightBox = Num(current.Height, pad + UI.S(90));
            y += UI.S(30);
            keepRatio = new CheckBox();
            keepRatio.Text = "Zachovat poměr stran";
            keepRatio.AutoSize = true;
            keepRatio.Location = new Point(pad, y);
            Controls.Add(keepRatio);
            y += UI.S(32);

            widthBox.ValueChanged += delegate { Sync(true); };
            heightBox.ValueChanged += delegate { Sync(false); };

            Lbl("Umístění původního obrázku:", pad, y);
            y += UI.S(24);
            string[] arrows = { "↖", "↑", "↗", "←", "●", "→", "↙", "↓", "↘" };
            int cell = UI.S(30);
            for (int i = 0; i < 9; i++)
            {
                RadioButton r = new RadioButton();
                r.Appearance = Appearance.Button;
                r.TextAlign = ContentAlignment.MiddleCenter;
                r.FlatStyle = FlatStyle.Flat;
                r.FlatAppearance.BorderColor = Color.FromArgb(170, 170, 170);
                r.FlatAppearance.CheckedBackColor = Color.FromArgb(0, 120, 215);
                r.FlatAppearance.MouseOverBackColor = Color.FromArgb(229, 241, 251);
                r.CheckedChanged += delegate { r.ForeColor = r.Checked ? Color.White : SystemColors.ControlText; };
                r.Text = arrows[i];
                r.SetBounds(pad + (i % 3) * (cell + UI.S(2)), y + (i / 3) * (cell + UI.S(2)), cell, cell);
                Controls.Add(r);
                anchors[i] = r;
            }
            anchors[0].Checked = true;
            Label note = Lbl("Přidaná plocha bude na opačné\nstraně, než je obrázek ukotven.", pad + cell * 3 + UI.S(18), y + UI.S(4));
            note.ForeColor = SystemColors.GrayText;
            y += cell * 3 + UI.S(14);

            transparent = new CheckBox();
            transparent.Text = "Průhledné pozadí přidané plochy (jinak bílé)";
            transparent.AutoSize = true;
            transparent.Location = new Point(pad, y);
            Controls.Add(transparent);
            y += UI.S(26);
            Finish(width);
        }

        NumericUpDown Num(int value, int x)
        {
            NumericUpDown n = new NumericUpDown();
            n.Minimum = 1; n.Maximum = 30000; n.Value = value;
            n.SetBounds(x, y, UI.S(90), UI.S(23));
            Controls.Add(n);
            return n;
        }

        void Sync(bool fromWidth)
        {
            if (syncing || !keepRatio.Checked) return;
            syncing = true;
            if (fromWidth) heightBox.Value = Math.Max(1, Math.Min(30000, (int)Math.Round((double)widthBox.Value * original.Height / original.Width)));
            else widthBox.Value = Math.Max(1, Math.Min(30000, (int)Math.Round((double)heightBox.Value * original.Width / original.Height)));
            syncing = false;
        }

        public Size NewSize { get { return new Size((int)widthBox.Value, (int)heightBox.Value); } }
        public Color Background { get { return transparent.Checked ? Color.Transparent : Color.White; } }

        // Posun původního obrázku na novém plátně podle zvoleného ukotvení.
        public Point Offset
        {
            get
            {
                int a = 0;
                for (int i = 0; i < 9; i++) if (anchors[i].Checked) a = i;
                Size n = NewSize;
                int dx = n.Width - original.Width, dy = n.Height - original.Height;
                return new Point((a % 3) * dx / 2, (a / 3) * dy / 2);
            }
        }
    }

    // Dotaz při vkládání obrázku, který je větší než plátno.
    class InsertImageForm : SmallDialog
    {
        readonly RadioButton[] options = new RadioButton[5];
        static readonly InsertMode[] Modes = { InsertMode.MatchPicture, InsertMode.Beside, InsertMode.Below, InsertMode.ShrinkToFit, InsertMode.Keep };
        static InsertMode lastMode = InsertMode.MatchPicture;

        public InsertImageForm(Size canvas, Size picture) : base("Vložit obrázek")
        {
            int width = UI.S(570);
            Lbl("Vkládaný obrázek (" + picture.Width + " × " + picture.Height + " px) je větší než plátno (" +
                canvas.Width + " × " + canvas.Height + " px).\nJak upravit plátno?", pad, y);
            y += UI.S(46);
            string[] texts = {
                "Rozšířit plátno na velikost vkládaného obrázku  (" + Dim(Math.Max(canvas.Width, picture.Width), Math.Max(canvas.Height, picture.Height)) + ")",
                "Rozšířit plátno, aby se vešly oba obrázky – vložený vpravo  (" + Dim(canvas.Width + picture.Width, Math.Max(canvas.Height, picture.Height)) + ")",
                "Rozšířit plátno, aby se vešly oba obrázky – vložený dole  (" + Dim(Math.Max(canvas.Width, picture.Width), canvas.Height + picture.Height) + ")",
                "Neměnit plátno, vložený obrázek zmenšit, aby se vešel",
                "Neměnit plátno ani velikost vloženého obrázku" };
            for (int i = 0; i < options.Length; i++)
            {
                RadioButton r = new RadioButton();
                r.Text = texts[i];
                r.AutoSize = true;
                r.Location = new Point(pad, y);
                r.Checked = Modes[i] == lastMode;
                Controls.Add(r);
                options[i] = r;
                y += UI.S(26);
            }
            Label note = Lbl("Vložený obrázek zůstane samostatnou vrstvou – lze ho dál přesouvat, měnit mu velikost i smazat.", pad, y + UI.S(4));
            note.ForeColor = SystemColors.GrayText;
            y += UI.S(26);
            Finish(width);
        }

        static string Dim(int w, int h) { return w + " × " + h + " px"; }

        public InsertMode Mode
        {
            get
            {
                for (int i = 0; i < options.Length; i++) if (options[i].Checked) return Modes[i];
                return InsertMode.Keep;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            if (DialogResult == DialogResult.OK) lastMode = Mode;
        }
    }
}
