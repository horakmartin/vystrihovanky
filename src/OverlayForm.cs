using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Vystrihovanky
{
    // Vrstva přes všechny monitory se "zmrazeným" snímkem obrazovky, na které uživatel vybírá.
    class OverlayForm : Form
    {
        readonly Bitmap shot;
        readonly Bitmap dim;
        readonly CaptureMode mode;
        readonly List<WindowInfo> windows;
        readonly Point origin;
        readonly List<Point> path = new List<Point>();
        readonly Font infoFont;
        readonly string hintText;
        readonly Size hintSize;
        bool dragging;
        Point start, cur;
        Rectangle hover;
        Rectangle pathBounds;
        Rectangle[] lastDecor = new Rectangle[0];

        public Rectangle ResultRect { get; private set; }
        public Point[] ResultPath { get; private set; }
        public Color ResultColor { get; private set; }

        static readonly Color Frame = Color.FromArgb(0, 150, 255);
        const int LoupeCells = 19;

        public OverlayForm(Bitmap shot, Rectangle bounds, CaptureMode mode, List<WindowInfo> windows)
        {
            this.shot = shot;
            this.mode = mode;
            this.windows = windows;
            origin = bounds.Location;

            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Bounds = bounds;
            Cursor = Cursors.Cross;
            KeyPreview = true;
            Text = App.Title;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            infoFont = new Font("Segoe UI", 9f);

            switch (mode)
            {
                case CaptureMode.Window: hintText = "Klepnutím vyberte okno  ·  Esc zruší"; break;
                case CaptureMode.Freehand: hintText = "Tažením obkreslete tvar  ·  Esc zruší"; break;
                case CaptureMode.ColorPicker: hintText = "Klepnutím naberte barvu  ·  Esc zruší"; break;
                default: hintText = "Tažením vyberte oblast  ·  Esc zruší"; break;
            }
            hintSize = TextRenderer.MeasureText(hintText, infoFont);

            Point c = Cursor.Position;
            cur = new Point(c.X - origin.X, c.Y - origin.Y);

            if (mode != CaptureMode.ColorPicker)
            {
                dim = new Bitmap(shot.Width, shot.Height, PixelFormat.Format32bppPArgb);
                using (Graphics g = Graphics.FromImage(dim))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(115, 0, 0, 0)))
                {
                    Rectangle all = new Rectangle(0, 0, shot.Width, shot.Height);
                    g.DrawImage(shot, all, all, GraphicsUnit.Pixel);
                    g.FillRectangle(b, all);
                }
            }
            if (mode == CaptureMode.Window) hover = FindWindow(cur);
            lastDecor = Decorations();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (dim != null) dim.Dispose();
                infoFont.Dispose();
            }
            base.Dispose(disposing);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            Native.SetForegroundWindow(Handle);
        }

        Rectangle ImageRect { get { return new Rectangle(0, 0, shot.Width, shot.Height); } }

        // Obdélník právě vybrané (zvýrazněné) části.
        Rectangle Selection
        {
            get
            {
                if (mode == CaptureMode.Window) return hover;
                if (!dragging || mode != CaptureMode.Region) return Rectangle.Empty;
                Rectangle r = Rectangle.FromLTRB(Math.Min(start.X, cur.X), Math.Min(start.Y, cur.Y), Math.Max(start.X, cur.X) + 1, Math.Max(start.Y, cur.Y) + 1);
                r.Intersect(ImageRect);
                return r;
            }
        }

        // Monitor pod kurzorem v souřadnicích této vrstvy.
        Rectangle CursorMonitor
        {
            get
            {
                Rectangle mon = Screen.FromPoint(new Point(cur.X + origin.X, cur.Y + origin.Y)).Bounds;
                mon.Offset(-origin.X, -origin.Y);
                mon.Intersect(ImageRect);
                return mon.IsEmpty ? ImageRect : mon;
            }
        }

        Rectangle FindWindow(Point client)
        {
            if (windows == null) return Rectangle.Empty;
            Point sp = new Point(client.X + origin.X, client.Y + origin.Y);
            foreach (WindowInfo w in windows)
            {
                if (!w.Bounds.Contains(sp)) continue;
                Rectangle r = w.Bounds;
                r.Offset(-origin.X, -origin.Y);
                r.Intersect(ImageRect);
                return r;
            }
            return Rectangle.Empty;
        }

        // ---------- rozložení doplňků (rámeček, popisek, lupa, nápověda) ----------

        bool HasLoupe { get { return mode == CaptureMode.Region || mode == CaptureMode.ColorPicker; } }

        int LoupeCell { get { return Math.Max(6, (int)Math.Round(9 * UI.Scale)); } }

        Rectangle LoupeBox()
        {
            if (!HasLoupe) return Rectangle.Empty;
            int size = LoupeCells * LoupeCell;
            int height = size + infoFont.Height * 3 + UI.S(10);
            Rectangle mon = CursorMonitor;
            int off = UI.S(22);
            int x = cur.X + off, y = cur.Y + off;
            if (x + size > mon.Right) x = cur.X - off - size;
            if (y + height > mon.Bottom) y = cur.Y - off - height;
            return new Rectangle(x, y, size, height);
        }

        Rectangle LabelBox(Rectangle sel, string text)
        {
            Size sz = TextRenderer.MeasureText(text, infoFont);
            int y = sel.Y - sz.Height - 8;
            if (y < CursorMonitor.Y) y = sel.Y + 4;
            return new Rectangle(sel.X, y, sz.Width + 8, sz.Height + 4);
        }

        Rectangle HintBox()
        {
            if (dragging) return Rectangle.Empty;
            Rectangle mon = CursorMonitor;
            Rectangle box = new Rectangle(mon.X + (mon.Width - hintSize.Width - 20) / 2, mon.Y + UI.S(24), hintSize.Width + 20, hintSize.Height + 10);
            Rectangle near = box;
            near.Inflate(UI.S(40), UI.S(40));
            if (near.Contains(cur)) box.Y = mon.Bottom - box.Height - UI.S(70);
            return box;
        }

        static string SizeText(Rectangle sel) { return sel.Width + " × " + sel.Height; }

        Rectangle[] Decorations()
        {
            Rectangle sel = Selection;
            Rectangle selArea = Rectangle.Empty;
            if (!sel.IsEmpty)
            {
                selArea = Rectangle.Union(Rectangle.Inflate(sel, 3, 3), LabelBox(sel, SizeText(sel)));
                selArea.Inflate(2, 2);
            }
            Rectangle pb = Rectangle.Empty;
            if (mode == CaptureMode.Freehand && dragging) pb = Rectangle.Inflate(pathBounds, 4, 4);
            return new Rectangle[] { selArea, LoupeBox(), HintBox(), pb };
        }

        // Překreslí jen místa, kde se něco změnilo – na velkých plochách (více monitorů, 4K) je to znát.
        void RefreshDecorations()
        {
            Rectangle[] now = Decorations();
            for (int i = 0; i < now.Length; i++)
            {
                Rectangle old = i < lastDecor.Length ? lastDecor[i] : Rectangle.Empty;
                // Lupa se překresluje vždy: i na stejném místě ukazuje jiný obsah.
                if (old == now[i] && i != 1) continue;
                if (!old.IsEmpty) Invalidate(old);
                if (!now[i].IsEmpty) Invalidate(now[i]);
            }
            lastDecor = now;
        }

        // ---------- myš a klávesnice ----------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { Cancel(); return; }
            if (e.Button != MouseButtons.Left) return;
            cur = e.Location;
            switch (mode)
            {
                case CaptureMode.Window:
                    hover = FindWindow(cur);
                    if (!hover.IsEmpty) { ResultRect = hover; Finish(); }
                    break;
                case CaptureMode.ColorPicker:
                    ResultColor = PixelAt(cur);
                    Finish();
                    break;
                default:
                    dragging = true;
                    start = cur;
                    path.Clear();
                    path.Add(cur);
                    pathBounds = new Rectangle(cur, new Size(1, 1));
                    RefreshDecorations();
                    break;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (e.Location == cur) return;
            cur = e.Location;
            if (mode == CaptureMode.Window) hover = FindWindow(cur);
            if (dragging && mode == CaptureMode.Freehand)
            {
                path.Add(cur);
                pathBounds = Rectangle.Union(pathBounds, new Rectangle(cur, new Size(1, 1)));
            }
            RefreshDecorations();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left || !dragging) return;
            cur = e.Location;
            if (mode == CaptureMode.Freehand)
            {
                dragging = false;
                if (path.Count >= 3 && pathBounds.Width >= 4 && pathBounds.Height >= 4) { ResultPath = path.ToArray(); Finish(); return; }
            }
            else
            {
                Rectangle r = Selection;
                dragging = false;
                if (r.Width >= 4 && r.Height >= 4) { ResultRect = r; Finish(); return; }
            }
            RefreshDecorations();
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape) { Cancel(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        void Finish() { DialogResult = DialogResult.OK; Close(); }
        void Cancel() { DialogResult = DialogResult.Cancel; Close(); }

        Color PixelAt(Point p)
        {
            int x = Math.Max(0, Math.Min(shot.Width - 1, p.X));
            int y = Math.Max(0, Math.Min(shot.Height - 1, p.Y));
            return shot.GetPixel(x, y);
        }

        // ---------- kreslení ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle all = ImageRect;
            Rectangle clip = Rectangle.Intersect(e.ClipRectangle, all);
            if (clip.IsEmpty) return;
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.CompositingMode = CompositingMode.SourceCopy;
            g.DrawImage(dim ?? shot, clip, clip, GraphicsUnit.Pixel);

            Rectangle sel = Selection;
            Rectangle selClip = Rectangle.Intersect(sel, clip);
            if (!selClip.IsEmpty) g.DrawImage(shot, selClip, selClip, GraphicsUnit.Pixel);

            if (mode == CaptureMode.Freehand && dragging && path.Count >= 3)
            {
                using (GraphicsPath gp = new GraphicsPath())
                {
                    gp.AddPolygon(path.ToArray());
                    g.SetClip(gp);
                    g.DrawImage(shot, clip, clip, GraphicsUnit.Pixel);
                    g.ResetClip();
                }
            }
            g.CompositingMode = CompositingMode.SourceOver;

            using (Pen frame = new Pen(Frame, 2f))
            {
                if (!sel.IsEmpty)
                {
                    g.DrawRectangle(frame, sel.X, sel.Y, sel.Width - 1, sel.Height - 1);
                    string text = SizeText(sel);
                    Rectangle box = LabelBox(sel, text);
                    using (SolidBrush b = new SolidBrush(Color.FromArgb(220, 20, 20, 20))) g.FillRectangle(b, box);
                    TextRenderer.DrawText(g, text, infoFont, new Point(box.X + 4, box.Y + 2), Color.White);
                }
                if (mode == CaptureMode.Freehand && dragging && path.Count >= 2)
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.DrawLines(frame, path.ToArray());
                    g.SmoothingMode = SmoothingMode.None;
                }
            }

            Rectangle hint = HintBox();
            if (!hint.IsEmpty)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(215, 20, 20, 20))) g.FillRectangle(b, hint);
                TextRenderer.DrawText(g, hintText, infoFont, new Point(hint.X + 10, hint.Y + 5), Color.White);
            }
            if (HasLoupe) DrawLoupe(g, LoupeBox());
        }

        void DrawLoupe(Graphics g, Rectangle box)
        {
            int n = LoupeCells, cell = LoupeCell;
            int size = n * cell;
            g.FillRectangle(Brushes.Black, box);
            Rectangle src = new Rectangle(cur.X - n / 2, cur.Y - n / 2, n, n);
            Rectangle vis = Rectangle.Intersect(src, ImageRect);
            if (!vis.IsEmpty)
            {
                Rectangle dest = new Rectangle(box.X + (vis.X - src.X) * cell, box.Y + (vis.Y - src.Y) * cell, vis.Width * cell, vis.Height * cell);
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(shot, dest, vis, GraphicsUnit.Pixel);
                g.PixelOffsetMode = PixelOffsetMode.Default;
            }
            int cx = box.X + (n / 2) * cell, cy = box.Y + (n / 2) * cell;
            g.DrawRectangle(Pens.Black, cx - 1, cy - 1, cell + 1, cell + 1);
            g.DrawRectangle(Pens.White, cx, cy, cell - 1, cell - 1);
            using (Pen border = new Pen(Frame, 1f)) g.DrawRectangle(border, box.X, box.Y, box.Width - 1, box.Height - 1);

            Color c = PixelAt(cur);
            string hex = "#" + c.R.ToString("X2") + c.G.ToString("X2") + c.B.ToString("X2");
            int top = box.Y + size + UI.S(5);
            int sws = infoFont.Height * 3 - UI.S(2);
            using (SolidBrush sw = new SolidBrush(c))
            {
                g.FillRectangle(sw, box.X + UI.S(6), top, sws, sws);
                g.DrawRectangle(Pens.White, box.X + UI.S(6), top, sws - 1, sws - 1);
            }
            int tx = box.X + UI.S(12) + sws;
            TextRenderer.DrawText(g, hex, infoFont, new Point(tx, top), Color.White);
            TextRenderer.DrawText(g, "RGB " + c.R + ", " + c.G + ", " + c.B, infoFont, new Point(tx, top + infoFont.Height), Color.White);
            TextRenderer.DrawText(g, "X " + (cur.X + origin.X) + "  Y " + (cur.Y + origin.Y), infoFont, new Point(tx, top + infoFont.Height * 2), Color.Silver);
        }
    }
}
