using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace Vystrihovanky
{
    enum Tool { Select, Crop, Pen, Marker, Line, Arrow, Rect, Ellipse, Text, Number, Blur }

    // Jak naložit s plátnem, když je vkládaný obrázek větší.
    enum InsertMode { Keep, MatchPicture, Beside, Below, ShrinkToFit }

    // Plocha editoru: podkladový obrázek + kreslicí objekty, zpět/znovu, lupa.
    class Canvas : Control
    {
        class State
        {
            public Bitmap Image;
            public List<Shape> Shapes;
        }

        Bitmap image;
        List<Shape> shapes = new List<Shape>();
        readonly Stack<State> undo = new Stack<State>();
        readonly Stack<State> redo = new Stack<State>();
        float zoom = 1f;
        Tool tool = Tool.Select;
        Shape current, selected;
        bool mouseDown, moveUndoPushed;
        int resizeHandle = -1;          // úchyt vrstvy obrázku, za který se táhne (0–7), jinak -1
        RectangleF resizeStart;
        Bitmap backdrop;                // podklad + vrstvy obrázků pro rozmazání
        string backdropKey;
        PointF downPt, lastPt;
        RectangleF crop;
        bool hasCrop;
        TextBox textBox;
        PointF textAt;

        public Color DrawColor = Color.Red;
        public float PenWidth = 3f;
        public float TextSize = 20f;
        public bool Fill;
        public bool Modified;
        public bool NeedsFit;
        public string FilePath;
        public string Title;

        public event EventHandler Changed;

        public Canvas(Bitmap image)
        {
            this.image = image;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
            TabStop = true;
            UpdateSize();
        }

        public Bitmap Image { get { return image; } }
        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }
        public int ShapeCount { get { return shapes.Count; } }
        public bool HasSelection { get { return selected != null; } }
        public bool HasCrop { get { return hasCrop; } }
        public bool IsEditingText { get { return textBox != null; } }

        public Tool Tool
        {
            get { return tool; }
            set
            {
                EndText(true);
                tool = value;
                current = null; selected = null; hasCrop = false; mouseDown = false;
                Cursor = tool == Tool.Select ? Cursors.Default : (tool == Tool.Text ? Cursors.IBeam : Cursors.Cross);
                Invalidate();
            }
        }

        public float Zoom
        {
            get { return zoom; }
            set
            {
                float max = Math.Min(8f, 30000f / Math.Max(image.Width, image.Height));
                float z = Math.Max(0.05f, Math.Min(max, value));
                if (Math.Abs(z - zoom) < 0.0001f) return;
                EndText(true);
                zoom = z;
                UpdateSize();
                Invalidate();
                OnChanged();
            }
        }

        void UpdateSize()
        {
            Size = new Size(Math.Max(1, (int)Math.Ceiling(image.Width * zoom)), Math.Max(1, (int)Math.Ceiling(image.Height * zoom)));
        }

        void OnChanged()
        {
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        PointF ToImage(Point p) { return new PointF(p.X / zoom, p.Y / zoom); }

        // ---------- zpět / znovu ----------

        State Snapshot()
        {
            State s = new State();
            s.Image = image;
            s.Shapes = new List<Shape>(shapes.Count);
            foreach (Shape sh in shapes) s.Shapes.Add(sh.Clone());
            return s;
        }

        void Restore(State s)
        {
            image = s.Image;
            shapes = s.Shapes;
            current = null; selected = null; hasCrop = false;
            UpdateSize();
            Invalidate();
        }

        void PushUndo()
        {
            undo.Push(Snapshot());
            redo.Clear();
            Modified = true;
        }

        public void Undo()
        {
            EndText(true);
            if (undo.Count == 0) return;
            redo.Push(Snapshot());
            Restore(undo.Pop());
            Modified = true;
            OnChanged();
        }

        public void Redo()
        {
            EndText(true);
            if (redo.Count == 0) return;
            undo.Push(Snapshot());
            Restore(redo.Pop());
            Modified = true;
            OnChanged();
        }

        // ---------- úpravy ----------

        public void AddShape(Shape s)
        {
            PushUndo();
            shapes.Add(s);
            Invalidate();
            OnChanged();
        }

        public void DeleteSelected()
        {
            if (selected == null) return;
            PushUndo();
            shapes.Remove(selected);
            selected = null;
            Invalidate();
            OnChanged();
        }

        public void ApplyStyleToSelected(Color color, float width)
        {
            if (selected == null || selected is ImageShape) return;
            if (selected.Color == color && selected.Width == width) return;
            PushUndo();
            selected.Color = color;
            selected.Width = width;
            Invalidate();
            OnChanged();
        }

        public void Cancel()
        {
            current = null; selected = null; hasCrop = false; mouseDown = false;
            Invalidate();
            OnChanged();
        }

        public void ApplyCrop()
        {
            if (!hasCrop) return;
            Rectangle r = Rectangle.Intersect(Rectangle.Round(crop), new Rectangle(0, 0, image.Width, image.Height));
            hasCrop = false;
            if (r.Width < 1 || r.Height < 1) { Invalidate(); return; }
            PushUndo();
            image = image.Clone(r, PixelFormat.Format32bppArgb);
            foreach (Shape s in shapes) s.Move(-r.X, -r.Y);
            UpdateSize();
            Invalidate();
            OnChanged();
        }

        // Otočí podklad i objekty; objekty zůstávají samostatné (nic se neslučuje).
        public void Rotate(bool clockwise)
        {
            EndText(true);
            PushUndo();
            int w = image.Width, h = image.Height;
            Bitmap turned = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(turned))
                g.DrawImage(image, new Rectangle(0, 0, w, h), new Rectangle(0, 0, w, h), GraphicsUnit.Pixel);
            turned.RotateFlip(clockwise ? RotateFlipType.Rotate90FlipNone : RotateFlipType.Rotate270FlipNone);
            image = turned;
            foreach (Shape s in shapes) s.Rotate90(clockwise, w, h);
            hasCrop = false;
            UpdateSize();
            Invalidate();
            OnChanged();
        }

        // ---------- plátno a vložené obrázky ----------

        // Změní velikost plátna; původní obrázek i objekty se posunou o (offX, offY).
        public void ResizeCanvas(int width, int height, int offX, int offY, Color background)
        {
            EndText(true);
            if (width < 1 || height < 1) return;
            if (width == image.Width && height == image.Height && offX == 0 && offY == 0) return;
            PushUndo();
            SetCanvas(width, height, offX, offY, background);
            Invalidate();
            OnChanged();
        }

        void SetCanvas(int width, int height, int offX, int offY, Color background)
        {
            Bitmap b = new Bitmap(width, height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.Clear(background);
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImage(image, new Rectangle(offX, offY, image.Width, image.Height), new Rectangle(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
            }
            image = b;
            if (offX != 0 || offY != 0)
                foreach (Shape s in shapes) s.Move(offX, offY);
            hasCrop = false;
            UpdateSize();
        }

        // Vloží obrázek jako samostatnou vrstvu (jeden krok zpět). Plátno případně zvětší podle mode.
        public ImageShape InsertImage(Bitmap picture, InsertMode mode)
        {
            EndText(true);
            PushUndo();
            int W = image.Width, H = image.Height, w = picture.Width, h = picture.Height;
            RectangleF r;
            switch (mode)
            {
                case InsertMode.MatchPicture:
                    SetCanvas(Math.Max(W, w), Math.Max(H, h), 0, 0, Color.White);
                    r = new RectangleF(0, 0, w, h);
                    break;
                case InsertMode.Beside:
                    SetCanvas(W + w, Math.Max(H, h), 0, 0, Color.White);
                    r = new RectangleF(W, 0, w, h);
                    break;
                case InsertMode.Below:
                    SetCanvas(Math.Max(W, w), H + h, 0, 0, Color.White);
                    r = new RectangleF(0, H, w, h);
                    break;
                default:
                    float sw = w, sh = h;
                    if (mode == InsertMode.ShrinkToFit && (w > W || h > H))
                    {
                        float k = Math.Min((float)W / w, (float)H / h);
                        sw = Math.Max(1f, (float)Math.Round(w * k));
                        sh = Math.Max(1f, (float)Math.Round(h * k));
                    }
                    // Doprostřed viditelné části okna, ale celý na plátně, pokud se vejde.
                    RectangleF vis = VisibleArea();
                    float x = (float)Math.Round(vis.X + (vis.Width - sw) / 2), y = (float)Math.Round(vis.Y + (vis.Height - sh) / 2);
                    x = Math.Max(0f, Math.Min(x, W - sw));
                    y = Math.Max(0f, Math.Min(y, H - sh));
                    r = new RectangleF(x, y, sw, sh);
                    break;
            }
            ImageShape layer = new ImageShape();
            layer.Picture = picture;
            layer.Rect = r;
            shapes.Add(layer);
            current = null; hasCrop = false;
            selected = tool == Tool.Select ? layer : null;
            Invalidate();
            OnChanged();
            return layer;
        }

        // Část obrázku, kterou je právě vidět v okně (v souřadnicích obrázku).
        RectangleF VisibleArea()
        {
            RectangleF all = new RectangleF(0, 0, image.Width, image.Height);
            if (Parent == null) return all;
            Rectangle vis = Rectangle.Intersect(new Rectangle(-Left, -Top, Parent.ClientSize.Width, Parent.ClientSize.Height), new Rectangle(0, 0, Width, Height));
            if (vis.Width < 1 || vis.Height < 1) return all;
            RectangleF v = RectangleF.Intersect(all, new RectangleF(vis.X / zoom, vis.Y / zoom, vis.Width / zoom, vis.Height / zoom));
            return v.Width >= 1 && v.Height >= 1 ? v : all;
        }

        // Rozmazání má pracovat i s vloženými obrázky, ne jen s podkladem.
        Bitmap BlurSource()
        {
            bool anyBlur = false, anyPicture = false;
            System.Text.StringBuilder key = new System.Text.StringBuilder();
            key.Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(image));
            foreach (Shape s in shapes)
            {
                if (s is BlurShape) anyBlur = true;
                ImageShape im = s as ImageShape;
                if (im == null) continue;
                anyPicture = true;
                key.Append('|').Append(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(im.Picture)).Append(':').Append(im.Rect.ToString());
            }
            if (!anyBlur || !anyPicture) return image;
            string k = key.ToString();
            if (backdrop != null && k == backdropKey) return backdrop;
            Bitmap b = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                g.DrawImage(image, new Rectangle(0, 0, image.Width, image.Height), new Rectangle(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
                foreach (Shape s in shapes) if (s is ImageShape) s.Draw(g, image);
            }
            if (backdrop != null) backdrop.Dispose();
            backdrop = b; backdropKey = k;
            return b;
        }

        // Úchyty vybrané vrstvy obrázku: rohy a středy stran, po směru hodin od levého horního rohu.
        static PointF[] Handles(RectangleF r)
        {
            float cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
            return new PointF[] {
                new PointF(r.Left, r.Top), new PointF(cx, r.Top), new PointF(r.Right, r.Top), new PointF(r.Right, cy),
                new PointF(r.Right, r.Bottom), new PointF(cx, r.Bottom), new PointF(r.Left, r.Bottom), new PointF(r.Left, cy) };
        }

        int HandleAt(PointF p)
        {
            ImageShape im = selected as ImageShape;
            if (im == null) return -1;
            float tol = UI.S(6) / zoom;
            PointF[] hs = Handles(im.Rect);
            for (int i = 0; i < hs.Length; i++)
                if (Math.Abs(p.X - hs[i].X) <= tol && Math.Abs(p.Y - hs[i].Y) <= tol) return i;
            return -1;
        }

        static Cursor HandleCursor(int h)
        {
            switch (h)
            {
                case 0: case 4: return Cursors.SizeNWSE;
                case 2: case 6: return Cursors.SizeNESW;
                case 1: case 5: return Cursors.SizeNS;
                default: return Cursors.SizeWE;
            }
        }

        // Rohy zachovávají poměr stran (se Shiftem volně), středy stran mění jen jeden rozměr.
        void ResizeLayer(ImageShape im, PointF p, bool free)
        {
            RectangleF r0 = resizeStart;
            float l = r0.Left, t = r0.Top, rt = r0.Right, b = r0.Bottom;
            float dx = p.X - downPt.X, dy = p.Y - downPt.Y;
            int h = resizeHandle;
            bool left = h == 0 || h == 6 || h == 7, right = h == 2 || h == 3 || h == 4;
            bool top = h == 0 || h == 1 || h == 2, bottom = h == 4 || h == 5 || h == 6;
            if (left) l += dx;
            if (right) rt += dx;
            if (top) t += dy;
            if (bottom) b += dy;
            const float min = 2f;
            if (rt - l < min) { if (left) l = rt - min; else rt = l + min; }
            if (b - t < min) { if (top) t = b - min; else b = t + min; }
            if (h % 2 == 0 && !free && r0.Height > 0)
            {
                float aspect = r0.Width / r0.Height, w = rt - l, hh = b - t;
                if (w / hh > aspect) w = hh * aspect; else hh = w / aspect;
                if (left) l = rt - w; else rt = l + w;
                if (top) t = b - hh; else b = t + hh;
            }
            im.Rect = RectangleF.FromLTRB((float)Math.Round(l), (float)Math.Round(t), (float)Math.Round(rt), (float)Math.Round(b));
        }

        // Výsledný obrázek včetně objektů. opaque = průhledná místa vyplnit bíle.
        public Bitmap Render(bool opaque)
        {
            EndText(true);
            Bitmap b = new Bitmap(image.Width, image.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b))
            {
                if (opaque) g.Clear(Color.White);
                Rectangle all = new Rectangle(0, 0, image.Width, image.Height);
                g.DrawImage(image, all, all, GraphicsUnit.Pixel);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Bitmap src = BlurSource();
                foreach (Shape s in shapes) s.Draw(g, src);
            }
            return b;
        }

        // Pro schránku: je-li vybraná oblast nástrojem Oříznout, jen ta.
        public Bitmap RenderForCopy()
        {
            Bitmap all = Render(true);
            if (!hasCrop) return all;
            Rectangle r = Rectangle.Intersect(Rectangle.Round(crop), new Rectangle(0, 0, all.Width, all.Height));
            if (r.Width < 1 || r.Height < 1) return all;
            Bitmap part = all.Clone(r, all.PixelFormat);
            all.Dispose();
            return part;
        }

        int NextNumber()
        {
            int n = 0;
            foreach (Shape s in shapes)
            {
                NumberShape ns = s as NumberShape;
                if (ns != null && ns.Number > n) n = ns.Number;
            }
            return n + 1;
        }

        Shape HitTest(PointF p)
        {
            float tol = 4f / zoom;
            for (int i = shapes.Count - 1; i >= 0; i--)
                if (shapes[i].HitTest(p, tol)) return shapes[i];
            return null;
        }

        static PointF Constrain(Tool t, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            if (t == Tool.Line || t == Tool.Arrow)
            {
                double step = Math.PI / 4;
                double ang = Math.Round(Math.Atan2(dy, dx) / step) * step;
                double len = Math.Sqrt(dx * dx + dy * dy);
                return new PointF(a.X + (float)(Math.Cos(ang) * len), a.Y + (float)(Math.Sin(ang) * len));
            }
            float m = Math.Max(Math.Abs(dx), Math.Abs(dy));
            return new PointF(a.X + (dx < 0 ? -m : m), a.Y + (dy < 0 ? -m : m));
        }

        // ---------- myš ----------

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            EndText(true);
            if (e.Button != MouseButtons.Left) return;
            PointF p = ToImage(e.Location);
            mouseDown = true;
            downPt = lastPt = p;
            switch (tool)
            {
                case Tool.Select:
                    moveUndoPushed = false;
                    resizeHandle = HandleAt(p);
                    if (resizeHandle >= 0) resizeStart = ((ImageShape)selected).Rect;
                    else selected = HitTest(p);
                    OnChanged();
                    break;
                case Tool.Crop:
                    if (hasCrop && crop.Contains(p)) mouseDown = false;
                    else hasCrop = false;
                    break;
                case Tool.Pen:
                case Tool.Marker:
                    StrokeShape st = new StrokeShape();
                    st.Color = DrawColor; st.Width = PenWidth; st.Marker = tool == Tool.Marker;
                    st.Points.Add(p);
                    current = st;
                    break;
                case Tool.Line:
                case Tool.Arrow:
                    LineShape ln = new LineShape();
                    ln.Color = DrawColor; ln.Width = PenWidth; ln.Arrow = tool == Tool.Arrow;
                    ln.P1 = ln.P2 = p;
                    current = ln;
                    break;
                case Tool.Rect:
                case Tool.Ellipse:
                    BoxShape bx = new BoxShape();
                    bx.Color = DrawColor; bx.Width = PenWidth; bx.Ellipse = tool == Tool.Ellipse; bx.Filled = Fill;
                    bx.P1 = bx.P2 = p;
                    current = bx;
                    break;
                case Tool.Blur:
                    BlurShape bl = new BlurShape();
                    bl.P1 = bl.P2 = p;
                    current = bl;
                    break;
                case Tool.Text:
                    mouseDown = false;
                    BeginText(p);
                    break;
                case Tool.Number:
                    mouseDown = false;
                    NumberShape ns = new NumberShape();
                    ns.Color = DrawColor; ns.Width = PenWidth; ns.Center = p; ns.Number = NextNumber();
                    AddShape(ns);
                    break;
            }
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            PointF p = ToImage(e.Location);
            if (!mouseDown)
            {
                if (tool == Tool.Select)
                {
                    int h = HandleAt(p);
                    Cursor = h >= 0 ? HandleCursor(h) : (HitTest(p) != null ? Cursors.SizeAll : Cursors.Default);
                }
                return;
            }
            bool shift = (ModifierKeys & Keys.Shift) != 0;
            if (tool == Tool.Select)
            {
                if (resizeHandle >= 0 && selected is ImageShape)
                {
                    if (!moveUndoPushed && (p.X != downPt.X || p.Y != downPt.Y)) { PushUndo(); moveUndoPushed = true; OnChanged(); }
                    if (moveUndoPushed) ResizeLayer((ImageShape)selected, p, shift);
                }
                else if (selected != null)
                {
                    float dx = p.X - lastPt.X, dy = p.Y - lastPt.Y;
                    if (dx != 0 || dy != 0)
                    {
                        if (!moveUndoPushed) { PushUndo(); moveUndoPushed = true; OnChanged(); }
                        selected.Move(dx, dy);
                    }
                }
            }
            else if (tool == Tool.Crop)
            {
                crop = RectangleF.Intersect(Shape.Norm(downPt, shift ? Constrain(tool, downPt, p) : p), new RectangleF(0, 0, image.Width, image.Height));
                hasCrop = crop.Width >= 1 && crop.Height >= 1;
            }
            else if (current is StrokeShape)
            {
                ((StrokeShape)current).Points.Add(p);
            }
            else if (current is TwoPointShape)
            {
                ((TwoPointShape)current).P2 = shift ? Constrain(tool, downPt, p) : p;
            }
            lastPt = p;
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left || !mouseDown) return;
            mouseDown = false;
            if (resizeHandle >= 0) { resizeHandle = -1; OnChanged(); }
            if (current != null)
            {
                Shape s = current;
                current = null;
                TwoPointShape tp = s as TwoPointShape;
                bool ok = tp == null || Math.Abs(tp.P2.X - tp.P1.X) + Math.Abs(tp.P2.Y - tp.P1.Y) >= 3f;
                if (ok) AddShape(s);
            }
            else if (tool == Tool.Crop)
            {
                if (crop.Width < 3 || crop.Height < 3) hasCrop = false;
                OnChanged();
            }
            Invalidate();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (tool == Tool.Crop && hasCrop && crop.Contains(ToImage(e.Location))) ApplyCrop();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if ((ModifierKeys & Keys.Control) != 0)
            {
                Zoom = e.Delta > 0 ? zoom * 1.25f : zoom / 1.25f;
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
                return;
            }
            base.OnMouseWheel(e);
        }

        // ---------- psaní textu ----------

        void BeginText(PointF at)
        {
            textAt = at;
            TextBox tb = new TextBox();
            tb.Multiline = true;
            tb.WordWrap = false;
            tb.AcceptsReturn = true;
            tb.BorderStyle = BorderStyle.FixedSingle;
            tb.Font = TextShape.MakeFont(Math.Max(8f, TextSize * zoom));
            tb.ForeColor = DrawColor;
            bool light = DrawColor.R * 0.299 + DrawColor.G * 0.587 + DrawColor.B * 0.114 > 190;
            tb.BackColor = light ? Color.FromArgb(70, 70, 70) : Color.White;
            tb.Location = new Point((int)(at.X * zoom), (int)(at.Y * zoom));
            tb.TextChanged += delegate { SizeTextBox(); };
            tb.Leave += delegate { EndText(true); };
            tb.KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; EndText(false); }
                else if (e.KeyCode == Keys.Enter && e.Control) { e.SuppressKeyPress = true; EndText(true); }
            };
            textBox = tb;
            SizeTextBox();
            Controls.Add(tb);
            tb.Focus();
            OnChanged();
        }

        void SizeTextBox()
        {
            if (textBox == null) return;
            Size sz = TextRenderer.MeasureText(textBox.Text + "W", textBox.Font, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix);
            int lines = textBox.Text.Split('\n').Length;
            textBox.Size = new Size(Math.Max(UI.S(80), sz.Width + UI.S(16)), Math.Max(sz.Height, lines * textBox.Font.Height) + UI.S(8));
        }

        public void EndText(bool commit)
        {
            if (textBox == null) return;
            TextBox tb = textBox;
            textBox = null;
            string text = tb.Text.Replace("\r\n", "\n").TrimEnd();
            Controls.Remove(tb);
            if (IsHandleCreated) BeginInvoke(new MethodInvoker(tb.Dispose)); else tb.Dispose();
            if (commit && text.Trim().Length > 0)
            {
                TextShape ts = new TextShape();
                ts.Color = DrawColor; ts.Width = PenWidth; ts.FontSize = TextSize; ts.Text = text;
                ts.Location = new PointF(textAt.X + 4f / zoom, textAt.Y + 2f / zoom);
                AddShape(ts);
            }
            Invalidate();
            OnChanged();
        }

        // ---------- kreslení ----------

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Color.White);
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.InterpolationMode = zoom >= 1f ? InterpolationMode.NearestNeighbor : (zoom >= 0.5f ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBilinear);
            g.DrawImage(image, new RectangleF(0, 0, image.Width * zoom, image.Height * zoom), new RectangleF(0, 0, image.Width, image.Height), GraphicsUnit.Pixel);
            g.PixelOffsetMode = PixelOffsetMode.Default;
            g.ScaleTransform(zoom, zoom);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Bitmap src = BlurSource();
            foreach (Shape s in shapes) s.Draw(g, src);
            if (current != null) current.Draw(g, src);
            g.SmoothingMode = SmoothingMode.None;

            if (current is BlurShape) Outline(g, ((BlurShape)current).Rect);
            if (selected is ImageShape)
            {
                RectangleF r = ((ImageShape)selected).Rect;
                Outline(g, r);
                float hs = UI.S(7) / zoom;
                using (SolidBrush white = new SolidBrush(Color.White))
                using (Pen edge = new Pen(Color.FromArgb(0, 120, 215), 1f / zoom))
                    foreach (PointF hp in Handles(r))
                    {
                        g.FillRectangle(white, hp.X - hs / 2, hp.Y - hs / 2, hs, hs);
                        g.DrawRectangle(edge, hp.X - hs / 2, hp.Y - hs / 2, hs, hs);
                    }
            }
            else if (selected != null)
            {
                RectangleF r = selected.Bounds;
                r.Inflate(3f / zoom, 3f / zoom);
                Outline(g, r);
            }
            if (hasCrop)
            {
                using (Region outside = new Region(new RectangleF(0, 0, image.Width, image.Height)))
                using (SolidBrush shade = new SolidBrush(Color.FromArgb(120, 0, 0, 0)))
                {
                    outside.Exclude(crop);
                    g.FillRegion(shade, outside);
                }
                Outline(g, crop);
            }
        }

        void Outline(Graphics g, RectangleF r)
        {
            using (Pen white = new Pen(Color.White, 1f / zoom))
            using (Pen dash = new Pen(Color.FromArgb(0, 120, 215), 1f / zoom))
            {
                dash.DashPattern = new float[] { 4f, 3f };
                g.DrawRectangle(white, r.X, r.Y, r.Width, r.Height);
                g.DrawRectangle(dash, r.X, r.Y, r.Width, r.Height);
            }
        }
    }
}
