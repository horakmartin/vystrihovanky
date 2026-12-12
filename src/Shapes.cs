using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Vystrihovanky
{
    // Kreslicí objekty zůstávají nad obrázkem samostatně, takže je lze přesouvat a mazat.
    abstract class Shape
    {
        public Color Color = Color.Red;
        public float Width = 3f;

        public abstract void Draw(Graphics g, Bitmap baseImage);
        public abstract RectangleF Bounds { get; }
        public abstract bool HitTest(PointF p, float tol);
        public abstract void Move(float dx, float dy);
        public virtual Shape Clone() { return (Shape)MemberwiseClone(); }

        // Otočí objekt o 90° spolu s obrázkem o rozměrech w × h (před otočením).
        public abstract void Rotate90(bool clockwise, float w, float h);

        protected static PointF Rot(PointF p, bool clockwise, float w, float h)
        {
            return clockwise ? new PointF(h - p.Y, p.X) : new PointF(p.Y, w - p.X);
        }

        protected static float SegDist(PointF p, PointF a, PointF b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float len2 = dx * dx + dy * dy;
            float t = len2 < 0.0001f ? 0f : ((p.X - a.X) * dx + (p.Y - a.Y) * dy) / len2;
            t = Math.Max(0f, Math.Min(1f, t));
            float cx = a.X + t * dx - p.X, cy = a.Y + t * dy - p.Y;
            return (float)Math.Sqrt(cx * cx + cy * cy);
        }

        public static RectangleF Norm(PointF a, PointF b)
        {
            return RectangleF.FromLTRB(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        }
    }

    class StrokeShape : Shape
    {
        public List<PointF> Points = new List<PointF>();
        public bool Marker;

        float W { get { return Marker ? Width * 4f + 8f : Width; } }
        Color C { get { return Marker ? Color.FromArgb(110, Color) : Color; } }

        public override void Draw(Graphics g, Bitmap baseImage)
        {
            if (Points.Count == 0) return;
            if (Points.Count == 1)
            {
                using (SolidBrush b = new SolidBrush(C)) g.FillEllipse(b, Points[0].X - W / 2, Points[0].Y - W / 2, W, W);
                return;
            }
            using (Pen p = new Pen(C, W))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                g.DrawLines(p, Points.ToArray());
            }
        }

        public override RectangleF Bounds
        {
            get
            {
                float l = float.MaxValue, t = float.MaxValue, r = float.MinValue, b = float.MinValue;
                foreach (PointF p in Points)
                {
                    l = Math.Min(l, p.X); t = Math.Min(t, p.Y); r = Math.Max(r, p.X); b = Math.Max(b, p.Y);
                }
                RectangleF rect = RectangleF.FromLTRB(l, t, r, b);
                rect.Inflate(W / 2, W / 2);
                return rect;
            }
        }

        public override bool HitTest(PointF p, float tol)
        {
            float limit = W / 2 + tol;
            if (Points.Count == 1) return SegDist(p, Points[0], Points[0]) <= limit;
            for (int i = 1; i < Points.Count; i++)
                if (SegDist(p, Points[i - 1], Points[i]) <= limit) return true;
            return false;
        }

        public override void Move(float dx, float dy)
        {
            for (int i = 0; i < Points.Count; i++) Points[i] = new PointF(Points[i].X + dx, Points[i].Y + dy);
        }

        public override void Rotate90(bool clockwise, float w, float h)
        {
            for (int i = 0; i < Points.Count; i++) Points[i] = Rot(Points[i], clockwise, w, h);
        }

        public override Shape Clone()
        {
            StrokeShape s = (StrokeShape)MemberwiseClone();
            s.Points = new List<PointF>(Points);
            return s;
        }
    }

    abstract class TwoPointShape : Shape
    {
        public PointF P1, P2;

        public RectangleF Rect { get { return Norm(P1, P2); } }

        public override RectangleF Bounds
        {
            get { RectangleF r = Rect; r.Inflate(Width / 2, Width / 2); return r; }
        }

        public override void Move(float dx, float dy)
        {
            P1 = new PointF(P1.X + dx, P1.Y + dy);
            P2 = new PointF(P2.X + dx, P2.Y + dy);
        }

        public override void Rotate90(bool clockwise, float w, float h)
        {
            P1 = Rot(P1, clockwise, w, h);
            P2 = Rot(P2, clockwise, w, h);
        }
    }

    class LineShape : TwoPointShape
    {
        public bool Arrow;

        float HeadLength { get { return Math.Max(12f, Width * 4.5f); } }

        public override void Draw(Graphics g, Bitmap baseImage)
        {
            float dx = P2.X - P1.X, dy = P2.Y - P1.Y;
            float len = (float)Math.Sqrt(dx * dx + dy * dy);
            if (len < 0.5f) return;
            using (Pen p = new Pen(Color, Width))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = Arrow ? LineCap.Flat : LineCap.Round;
                if (!Arrow) { g.DrawLine(p, P1, P2); return; }
                float ux = dx / len, uy = dy / len;
                float hl = Math.Min(HeadLength, len), hw = hl * 0.42f;
                PointF b = new PointF(P2.X - ux * hl, P2.Y - uy * hl);
                if (len > hl) g.DrawLine(p, P1, new PointF(P2.X - ux * hl * 0.9f, P2.Y - uy * hl * 0.9f));
                using (SolidBrush br = new SolidBrush(Color))
                    g.FillPolygon(br, new PointF[] { P2, new PointF(b.X - uy * hw, b.Y + ux * hw), new PointF(b.X + uy * hw, b.Y - ux * hw) });
            }
        }

        public override RectangleF Bounds
        {
            get
            {
                RectangleF r = Rect;
                float m = Arrow ? HeadLength * 0.45f : Width / 2;
                r.Inflate(m, m);
                return r;
            }
        }

        public override bool HitTest(PointF p, float tol)
        {
            return SegDist(p, P1, P2) <= Math.Max(Width / 2, Arrow ? 4f : 0f) + tol;
        }
    }

    class BoxShape : TwoPointShape
    {
        public bool Ellipse;
        public bool Filled;

        public override void Draw(Graphics g, Bitmap baseImage)
        {
            RectangleF r = Rect;
            if (r.Width < 0.5f && r.Height < 0.5f) return;
            if (Filled)
            {
                using (SolidBrush b = new SolidBrush(Color))
                {
                    if (Ellipse) g.FillEllipse(b, r); else g.FillRectangle(b, r);
                }
                return;
            }
            using (Pen p = new Pen(Color, Width))
            {
                p.LineJoin = LineJoin.Miter;
                if (Ellipse) g.DrawEllipse(p, r); else g.DrawRectangle(p, r.X, r.Y, r.Width, r.Height);
            }
        }

        public override bool HitTest(PointF p, float tol)
        {
            using (GraphicsPath path = new GraphicsPath())
            {
                RectangleF r = Rect;
                if (r.Width < 1f) r.Width = 1f;
                if (r.Height < 1f) r.Height = 1f;
                if (Ellipse) path.AddEllipse(r); else path.AddRectangle(r);
                if (Filled && path.IsVisible(p)) return true;
                using (Pen pen = new Pen(Color.Black, Width + tol * 2))
                    return path.IsOutlineVisible(p, pen);
            }
        }
    }

    // Rozmazání (pixelizace) části podkladového obrázku.
    class BlurShape : TwoPointShape
    {
        Bitmap cache;
        Rectangle cacheRect;
        Bitmap cacheBase;

        public override void Draw(Graphics g, Bitmap baseImage)
        {
            Rectangle r = Rectangle.Intersect(Rectangle.Round(Rect), new Rectangle(0, 0, baseImage.Width, baseImage.Height));
            if (r.Width < 2 || r.Height < 2) return;
            if (cache == null || cacheRect != r || cacheBase != baseImage)
            {
                int block = Math.Max(8, Math.Min(24, Math.Min(r.Width, r.Height) / 6));
                int cw = Math.Max(1, (r.Width + block - 1) / block), ch = Math.Max(1, (r.Height + block - 1) / block);
                Bitmap small = new Bitmap(cw, ch, PixelFormat.Format32bppArgb);
                using (Graphics sg = Graphics.FromImage(small))
                using (ImageAttributes ia = new ImageAttributes())
                {
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    sg.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    sg.PixelOffsetMode = PixelOffsetMode.Half;
                    sg.DrawImage(baseImage, new Rectangle(0, 0, cw, ch), r.X, r.Y, r.Width, r.Height, GraphicsUnit.Pixel, ia);
                }
                cache = small; cacheRect = r; cacheBase = baseImage;
            }
            GraphicsState st = g.Save();
            g.InterpolationMode = InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.SmoothingMode = SmoothingMode.None;
            g.DrawImage(cache, r, new Rectangle(0, 0, cache.Width, cache.Height), GraphicsUnit.Pixel);
            g.Restore(st);
        }

        public override RectangleF Bounds { get { return Rect; } }

        public override bool HitTest(PointF p, float tol) { return Rect.Contains(p); }
    }

    class TextShape : Shape
    {
        public string Text = "";
        public PointF Location;
        public float FontSize = 20f;
        public int Angle;   // 0, 90, 180 nebo 270 stupňů po směru hodin

        static readonly Bitmap measureBitmap = new Bitmap(1, 1);
        static readonly Graphics measure = Graphics.FromImage(measureBitmap);

        public static Font MakeFont(float px)
        {
            return new Font("Segoe UI", Math.Max(4f, px), FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public override void Draw(Graphics g, Bitmap baseImage)
        {
            TextRenderingHint old = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            GraphicsState st = g.Save();
            g.TranslateTransform(Location.X, Location.Y);
            g.RotateTransform(Angle);
            using (Font f = MakeFont(FontSize))
            using (SolidBrush b = new SolidBrush(Color))
                g.DrawString(Text, f, b, new PointF(0, 0), StringFormat.GenericTypographic);
            g.Restore(st);
            g.TextRenderingHint = old;
        }

        public override RectangleF Bounds
        {
            get
            {
                using (Font f = MakeFont(FontSize))
                {
                    SizeF sz = measure.MeasureString(Text, f, new PointF(0, 0), StringFormat.GenericTypographic);
                    // Protější roh textu po otočení kolem kotvicího bodu.
                    PointF far;
                    switch (Angle)
                    {
                        case 90: far = new PointF(Location.X - sz.Height, Location.Y + sz.Width); break;
                        case 180: far = new PointF(Location.X - sz.Width, Location.Y - sz.Height); break;
                        case 270: far = new PointF(Location.X + sz.Height, Location.Y - sz.Width); break;
                        default: far = new PointF(Location.X + sz.Width, Location.Y + sz.Height); break;
                    }
                    return Norm(Location, far);
                }
            }
        }

        public override void Rotate90(bool clockwise, float w, float h)
        {
            Location = Rot(Location, clockwise, w, h);
            Angle = (Angle + (clockwise ? 90 : 270)) % 360;
        }

        public override bool HitTest(PointF p, float tol)
        {
            RectangleF r = Bounds;
            r.Inflate(tol, tol);
            return r.Contains(p);
        }

        public override void Move(float dx, float dy) { Location = new PointF(Location.X + dx, Location.Y + dy); }
    }

    // Vložený obrázek jako samostatná vrstva: lze ho přesouvat, měnit mu velikost i mazat.
    // Bitmapa se nikdy nemění na místě (sdílí ji kopie pro zpět/znovu); otočení vytvoří novou.
    class ImageShape : Shape
    {
        public Bitmap Picture;
        public RectangleF Rect;

        public override void Draw(Graphics g, Bitmap baseImage)
        {
            if (Picture == null || Rect.Width < 0.5f || Rect.Height < 0.5f) return;
            GraphicsState st = g.Save();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);   // bez světlého lemu na okrajích při změně velikosti
                PointF[] dest = { Rect.Location, new PointF(Rect.Right, Rect.Top), new PointF(Rect.Left, Rect.Bottom) };
                g.DrawImage(Picture, dest, new RectangleF(0, 0, Picture.Width, Picture.Height), GraphicsUnit.Pixel, ia);
            }
            g.Restore(st);
        }

        public override RectangleF Bounds { get { return Rect; } }

        public override bool HitTest(PointF p, float tol)
        {
            RectangleF r = Rect;
            r.Inflate(tol, tol);
            return r.Contains(p);
        }

        public override void Move(float dx, float dy) { Rect.Offset(dx, dy); }

        public override void Rotate90(bool clockwise, float w, float h)
        {
            Bitmap turned = new Bitmap(Picture);
            turned.RotateFlip(clockwise ? RotateFlipType.Rotate90FlipNone : RotateFlipType.Rotate270FlipNone);
            Picture = turned;
            Rect = Norm(Rot(Rect.Location, clockwise, w, h), Rot(new PointF(Rect.Right, Rect.Bottom), clockwise, w, h));
        }
    }

    // Očíslovaná značka kroku.
    class NumberShape : Shape
    {
        public PointF Center;
        public int Number = 1;

        float R { get { return 9f + Width * 2.5f; } }

        public override void Draw(Graphics g, Bitmap baseImage)
        {
            float r = R;
            RectangleF rect = new RectangleF(Center.X - r, Center.Y - r, r * 2, r * 2);
            bool light = Color.R * 0.299 + Color.G * 0.587 + Color.B * 0.114 > 170;
            TextRenderingHint old = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            using (SolidBrush b = new SolidBrush(Color))
            using (Pen ring = new Pen(light ? Color.Black : Color.White, Math.Max(1.5f, r / 9f)))
            using (Font f = new Font("Segoe UI", r * (Number > 9 ? 0.95f : 1.15f), FontStyle.Bold, GraphicsUnit.Pixel))
            using (SolidBrush tb = new SolidBrush(light ? Color.Black : Color.White))
            using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                g.FillEllipse(b, rect);
                g.DrawEllipse(ring, rect);
                g.DrawString(Number.ToString(), f, tb, rect, sf);
            }
            g.TextRenderingHint = old;
        }

        public override RectangleF Bounds
        {
            get { float r = R + 1f; return new RectangleF(Center.X - r, Center.Y - r, r * 2, r * 2); }
        }

        public override bool HitTest(PointF p, float tol)
        {
            float dx = p.X - Center.X, dy = p.Y - Center.Y;
            return Math.Sqrt(dx * dx + dy * dy) <= R + tol;
        }

        public override void Move(float dx, float dy) { Center = new PointF(Center.X + dx, Center.Y + dy); }

        public override void Rotate90(bool clockwise, float w, float h) { Center = Rot(Center, clockwise, w, h); }
    }
}
