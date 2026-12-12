using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;

namespace Vystrihovanky
{
    static class UI
    {
        public static readonly float Scale;

        static UI()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) Scale = g.DpiX / 96f;
        }

        public static int S(int v) { return (int)Math.Round(v * Scale); }
    }

    // Všechny ikony se kreslí kódem, program proto nepotřebuje žádné další soubory.
    static class Icons
    {
        static readonly Dictionary<string, Bitmap> cache = new Dictionary<string, Bitmap>();
        static readonly Color Dark = Color.FromArgb(64, 64, 64);
        static readonly Color Accent = Color.FromArgb(0, 120, 215);

        public static Bitmap Get(string name, int px)
        {
            string key = name + "@" + px;
            Bitmap bmp;
            if (cache.TryGetValue(key, out bmp)) return bmp;
            bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAlias;
                g.ScaleTransform(px / 20f, px / 20f);
                Draw(g, name);
            }
            cache[key] = bmp;
            return bmp;
        }

        static PointF P(float x, float y) { return new PointF(x, y); }

        static void Cursor(Graphics g, float ox, float oy)
        {
            PointF[] pts = { P(ox, oy), P(ox, oy + 13), P(ox + 3.3f, oy + 10.2f), P(ox + 5.6f, oy + 15.4f), P(ox + 7.6f, oy + 14.5f), P(ox + 5.3f, oy + 9.5f), P(ox + 9.5f, oy + 9.5f) };
            g.FillPolygon(Brushes.White, pts);
            using (Pen p = new Pen(Dark, 1.3f)) { p.LineJoin = LineJoin.Round; g.DrawPolygon(p, pts); }
        }

        static void UndoArrow(Graphics g, Pen p, Brush b)
        {
            g.DrawArc(p, 4f, 6f, 12f, 10f, 190f, 220f);
            g.FillPolygon(b, new PointF[] { P(4.1f, 14.2f), P(0.9f, 9.2f), P(7.3f, 9.2f) });
        }

        static void RotateArrow(Graphics g, Pen p, Brush b)
        {
            g.DrawArc(p, 5f, 2.5f, 10f, 8f, 180f, 180f);
            g.FillPolygon(b, new PointF[] { P(5f, 9.5f), P(2.2f, 5.2f), P(7.8f, 5.2f) });
            g.DrawRectangle(p, 6f, 11f, 9f, 6.5f);
        }

        static void Magnifier(Graphics g, Pen p)
        {
            g.DrawEllipse(p, 3f, 3f, 10f, 10f);
            using (Pen thick = new Pen(Dark, 2.4f)) { thick.EndCap = LineCap.Round; g.DrawLine(thick, 12f, 12f, 17f, 17f); }
        }

        static void Draw(Graphics g, string name)
        {
            using (Pen p = new Pen(Dark, 1.6f))
            using (Pen dash = new Pen(Dark, 1.5f))
            using (SolidBrush dark = new SolidBrush(Dark))
            using (SolidBrush accent = new SolidBrush(Accent))
            {
                p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                dash.DashPattern = new float[] { 2f, 1.4f };
                switch (name)
                {
                    case "capture":
                        g.FillRectangle(dark, 7f, 3.5f, 6f, 2.5f);
                        g.DrawRectangle(p, 2f, 6f, 16f, 11f);
                        g.DrawEllipse(p, 7f, 8.5f, 6f, 6f);
                        break;
                    case "full":
                        g.DrawRectangle(p, 2f, 3f, 16f, 11f);
                        g.DrawLine(p, 10f, 14f, 10f, 17f);
                        g.DrawLine(p, 6f, 17f, 14f, 17f);
                        break;
                    case "window":
                        g.FillRectangle(accent, 2f, 3f, 16f, 4f);
                        g.DrawRectangle(p, 2f, 3f, 16f, 14f);
                        break;
                    case "pickwin":
                        g.FillRectangle(accent, 2f, 2f, 14f, 3.5f);
                        g.DrawRectangle(p, 2f, 2f, 14f, 11f);
                        Cursor(g, 9.5f, 6.5f);
                        break;
                    case "region":
                        g.DrawRectangle(dash, 3f, 3f, 14f, 14f);
                        break;
                    case "freehand":
                        g.DrawClosedCurve(dash, new PointF[] { P(4, 10), P(7, 4), P(13, 5), P(16.5f, 9), P(14, 15.5f), P(8, 16) });
                        break;
                    case "repeat":
                        g.DrawRectangle(dash, 2f, 2f, 12f, 12f);
                        g.FillEllipse(accent, 9.5f, 9.5f, 9.5f, 9.5f);
                        using (Pen w = new Pen(Color.White, 1.4f)) g.DrawArc(w, 12f, 12f, 4.5f, 4.5f, 30f, 280f);
                        break;
                    case "picker":
                        using (Pen thick = new Pen(Dark, 2.6f))
                        {
                            thick.StartCap = LineCap.Triangle; thick.EndCap = LineCap.Round;
                            g.DrawLine(thick, 3.5f, 16.5f, 11f, 9f);
                            g.DrawLine(thick, 9.5f, 7f, 13f, 10.5f);
                        }
                        g.FillEllipse(dark, 11f, 3.5f, 5.5f, 5.5f);
                        break;
                    case "open":
                        g.DrawPolygon(p, new PointF[] { P(2, 5), P(8, 5), P(10, 7), P(18, 7), P(18, 16), P(2, 16) });
                        break;
                    case "save":
                        g.DrawPolygon(p, new PointF[] { P(3, 3), P(14, 3), P(17, 6), P(17, 17), P(3, 17) });
                        g.DrawRectangle(p, 6f, 3f, 6f, 4f);
                        g.DrawRectangle(p, 6f, 11f, 8f, 6f);
                        break;
                    case "copy":
                        g.DrawRectangle(p, 7f, 7f, 10f, 10f);
                        g.DrawLines(p, new PointF[] { P(3, 13), P(3, 3), P(13, 3) });
                        break;
                    case "paste":
                        g.DrawRectangle(p, 4f, 4f, 12f, 13.5f);
                        g.FillRectangle(dark, 7f, 2.5f, 6f, 3.5f);
                        break;
                    case "print":
                        g.DrawRectangle(p, 3f, 8f, 14f, 7f);
                        g.DrawRectangle(p, 6f, 3f, 8f, 5f);
                        g.FillRectangle(Brushes.White, 6f, 12f, 8f, 5f);
                        g.DrawRectangle(p, 6f, 12f, 8f, 5f);
                        break;
                    case "undo":
                        UndoArrow(g, p, dark);
                        break;
                    case "redo":
                        g.TranslateTransform(20f, 0f); g.ScaleTransform(-1f, 1f);
                        UndoArrow(g, p, dark);
                        break;
                    case "rotl":
                        RotateArrow(g, p, dark);
                        break;
                    case "rotr":
                        g.TranslateTransform(20f, 0f); g.ScaleTransform(-1f, 1f);
                        RotateArrow(g, p, dark);
                        break;
                    case "zoomin":
                        Magnifier(g, p);
                        g.DrawLine(p, 5.5f, 8f, 10.5f, 8f);
                        g.DrawLine(p, 8f, 5.5f, 8f, 10.5f);
                        break;
                    case "zoomout":
                        Magnifier(g, p);
                        g.DrawLine(p, 5.5f, 8f, 10.5f, 8f);
                        break;
                    case "zoom100":
                        using (Font f = new Font("Segoe UI", 9.5f, FontStyle.Bold, GraphicsUnit.Pixel))
                        using (StringFormat sf = new StringFormat())
                        {
                            sf.Alignment = StringAlignment.Center; sf.LineAlignment = StringAlignment.Center;
                            g.DrawString("1:1", f, dark, new RectangleF(-2, 0, 24, 20), sf);
                        }
                        break;
                    case "fit":
                        g.DrawLines(p, new PointF[] { P(2, 7), P(2, 3), P(6, 3) });
                        g.DrawLines(p, new PointF[] { P(14, 3), P(18, 3), P(18, 7) });
                        g.DrawLines(p, new PointF[] { P(18, 13), P(18, 17), P(14, 17) });
                        g.DrawLines(p, new PointF[] { P(6, 17), P(2, 17), P(2, 13) });
                        g.FillRectangle(accent, 6f, 7f, 8f, 6f);
                        break;
                    case "settings":
                        using (Pen tooth = new Pen(Dark, 2.6f))
                        {
                            for (int i = 0; i < 8; i++)
                            {
                                double a = i * Math.PI / 4;
                                float c = (float)Math.Cos(a), s = (float)Math.Sin(a);
                                g.DrawLine(tooth, 10 + c * 5f, 10 + s * 5f, 10 + c * 8.3f, 10 + s * 8.3f);
                            }
                        }
                        using (Pen ring = new Pen(Dark, 2.4f)) g.DrawEllipse(ring, 5.2f, 5.2f, 9.6f, 9.6f);
                        break;
                    case "close":
                        g.DrawLine(p, 5f, 5f, 15f, 15f);
                        g.DrawLine(p, 15f, 5f, 5f, 15f);
                        break;
                    case "editor":
                        g.DrawRectangle(p, 2f, 3f, 16f, 14f);
                        g.DrawLines(p, new PointF[] { P(4, 15), P(8, 9), P(11, 13), P(13, 11), P(16, 15) });
                        g.FillEllipse(accent, 12f, 5f, 3.5f, 3.5f);
                        break;
                    case "select":
                        Cursor(g, 5f, 2.5f);
                        break;
                    case "crop":
                        g.DrawLines(p, new PointF[] { P(6, 2), P(6, 14), P(18, 14) });
                        g.DrawLines(p, new PointF[] { P(2, 6), P(14, 6), P(14, 18) });
                        break;
                    case "pen":
                        g.DrawPolygon(p, new PointF[] { P(14, 3), P(17, 6), P(7, 16), P(3, 17), P(4, 13) });
                        g.DrawLine(p, 12f, 5f, 15f, 8f);
                        break;
                    case "marker":
                        using (Pen y = new Pen(Color.FromArgb(255, 214, 0), 5f)) g.DrawLine(y, 2.5f, 15.5f, 17.5f, 15.5f);
                        g.DrawPolygon(p, new PointF[] { P(8, 2), P(12, 2), P(12, 8.5f), P(10, 11.5f), P(8, 8.5f) });
                        break;
                    case "line":
                        g.DrawLine(p, 3f, 17f, 17f, 3f);
                        break;
                    case "arrow":
                        g.DrawLine(p, 3f, 17f, 13f, 7f);
                        g.FillPolygon(dark, new PointF[] { P(17.5f, 2.5f), P(9.5f, 5.5f), P(14.5f, 10.5f) });
                        break;
                    case "rect":
                        g.DrawRectangle(p, 3f, 4f, 14f, 12f);
                        break;
                    case "ellipse":
                        g.DrawEllipse(p, 2.5f, 4f, 15f, 12f);
                        break;
                    case "text":
                        using (Pen t = new Pen(Dark, 2f))
                        {
                            t.LineJoin = LineJoin.Round; t.StartCap = LineCap.Round; t.EndCap = LineCap.Round;
                            g.DrawLines(t, new PointF[] { P(4, 17), P(10, 3), P(16, 17) });
                            g.DrawLine(t, 6.5f, 12f, 13.5f, 12f);
                        }
                        break;
                    case "number":
                        using (SolidBrush red = new SolidBrush(Color.FromArgb(220, 40, 40))) g.FillEllipse(red, 2f, 2f, 16f, 16f);
                        using (Pen w = new Pen(Color.White, 2f))
                        {
                            w.LineJoin = LineJoin.Round; w.StartCap = LineCap.Round; w.EndCap = LineCap.Round;
                            g.DrawLines(w, new PointF[] { P(7.5f, 7.5f), P(10.5f, 5.5f), P(10.5f, 14.5f) });
                        }
                        break;
                    case "blur":
                        using (SolidBrush light = new SolidBrush(Color.FromArgb(170, 170, 170)))
                        {
                            for (int y = 0; y < 3; y++)
                                for (int x = 0; x < 3; x++)
                                    g.FillRectangle(((x + y) % 2 == 0) ? (Brush)dark : light, 3f + x * 4.8f, 3f + y * 4.8f, 4.4f, 4.4f);
                        }
                        break;
                    case "insertimg":
                        g.DrawRectangle(p, 2f, 2f, 12f, 10f);
                        g.FillRectangle(Brushes.White, 7f, 7f, 11f, 11f);
                        g.FillRectangle(accent, 7f, 7f, 11f, 11f);
                        using (Pen w = new Pen(Color.White, 1.6f))
                        {
                            w.StartCap = LineCap.Round; w.EndCap = LineCap.Round;
                            g.DrawLine(w, 12.5f, 9.5f, 12.5f, 15.5f);
                            g.DrawLine(w, 9.5f, 12.5f, 15.5f, 12.5f);
                        }
                        break;
                    case "canvas":
                        g.DrawRectangle(dash, 2f, 2f, 16f, 16f);
                        g.FillRectangle(accent, 2f, 2f, 9f, 9f);
                        g.DrawLines(p, new PointF[] { P(13, 10), P(16, 13), P(13, 16) });
                        g.DrawLine(p, 8f, 13f, 16f, 13f);
                        break;
                    case "fill":
                        g.FillRectangle(accent, 3f, 4f, 14f, 12f);
                        g.DrawRectangle(p, 3f, 4f, 14f, 12f);
                        break;
                }
            }
        }

        public static Bitmap Swatch(Color c, int px)
        {
            Bitmap bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (SolidBrush b = new SolidBrush(c))
            {
                g.FillRectangle(b, 1, 1, px - 2, px - 2);
                g.DrawRectangle(Pens.DimGray, 1, 1, px - 3, px - 3);
            }
            return bmp;
        }

        public static Bitmap AppBitmap(int px)
        {
            Bitmap bmp = new Bitmap(px, px, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.ScaleTransform(px / 32f, px / 32f);
                using (GraphicsPath path = new GraphicsPath())
                {
                    float x = 1f, y = 1f, w = 30f, h = 30f, r = 7f;
                    path.AddArc(x, y, r * 2, r * 2, 180, 90);
                    path.AddArc(x + w - r * 2, y, r * 2, r * 2, 270, 90);
                    path.AddArc(x + w - r * 2, y + h - r * 2, r * 2, r * 2, 0, 90);
                    path.AddArc(x, y + h - r * 2, r * 2, r * 2, 90, 90);
                    path.CloseFigure();
                    using (LinearGradientBrush b = new LinearGradientBrush(new PointF(0, 0), new PointF(0, 32), Color.FromArgb(20, 150, 240), Color.FromArgb(0, 90, 190)))
                        g.FillPath(b, path);
                }
                using (Pen p = new Pen(Color.White, 3f))
                {
                    p.StartCap = LineCap.Round; p.EndCap = LineCap.Round; p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new PointF[] { P(8, 13), P(8, 8), P(13, 8) });
                    g.DrawLines(p, new PointF[] { P(19, 8), P(24, 8), P(24, 13) });
                    g.DrawLines(p, new PointF[] { P(24, 19), P(24, 24), P(19, 24) });
                    g.DrawLines(p, new PointF[] { P(13, 24), P(8, 24), P(8, 19) });
                }
                g.FillEllipse(Brushes.White, 13f, 13f, 6f, 6f);
            }
            return bmp;
        }

        public static Icon AppIcon(int px)
        {
            using (Bitmap bmp = AppBitmap(px))
                return Icon.FromHandle(bmp.GetHicon());
        }

        // Zapíše ikonu programu jako soubor .ico (používá sestavovací skript).
        public static void WriteIco(string path)
        {
            int[] sizes = { 16, 24, 32, 48, 64, 256 };
            List<byte[]> images = new List<byte[]>();
            foreach (int s in sizes)
            {
                using (Bitmap bmp = AppBitmap(s))
                using (MemoryStream ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    images.Add(ms.ToArray());
                }
            }
            using (FileStream fs = new FileStream(path, FileMode.Create))
            using (BinaryWriter w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(images[i].Length);
                    w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (byte[] img in images) w.Write(img);
            }
        }
    }
}
