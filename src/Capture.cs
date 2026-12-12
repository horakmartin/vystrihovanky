using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace Vystrihovanky
{
    enum CaptureMode { FullScreen, ActiveWindow, Window, Region, Freehand, LastRegion, ColorPicker }

    class WindowInfo
    {
        public IntPtr Handle;
        public Rectangle Bounds;
        public string Title;
        public string ClassName;
    }

    static class ScreenCapture
    {
        static readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;

        public static Rectangle VirtualBounds { get { return SystemInformation.VirtualScreen; } }

        public static Bitmap CaptureRect(Rectangle r, bool withCursor)
        {
            Bitmap bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(r.Location, Point.Empty, r.Size, CopyPixelOperation.SourceCopy);
                if (withCursor) DrawCursor(g, r.Location);
            }
            return bmp;
        }

        static void DrawCursor(Graphics g, Point origin)
        {
            Native.CURSORINFO ci = new Native.CURSORINFO();
            ci.cbSize = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO));
            if (!Native.GetCursorInfo(ref ci) || ci.flags != 1 || ci.hCursor == IntPtr.Zero) return;
            int hotX = 0, hotY = 0;
            Native.ICONINFO ii;
            if (Native.GetIconInfo(ci.hCursor, out ii))
            {
                hotX = ii.xHotspot; hotY = ii.yHotspot;
                if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask);
                if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor);
            }
            IntPtr hdc = g.GetHdc();
            try { Native.DrawIconEx(hdc, ci.pt.X - origin.X - hotX, ci.pt.Y - origin.Y - hotY, ci.hCursor, 0, 0, 0, IntPtr.Zero, 3); }
            finally { g.ReleaseHdc(hdc); }
        }

        public static bool IsOwnWindow(IntPtr hwnd)
        {
            uint pid;
            Native.GetWindowThreadProcessId(hwnd, out pid);
            return pid == ownPid;
        }

        // Viditelný obdélník okna bez neviditelných okrajů (Windows 10/11).
        public static Rectangle GetWindowBounds(IntPtr hwnd)
        {
            Native.RECT r;
            if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_EXTENDED_FRAME_BOUNDS, out r, 16) != 0)
            {
                if (!Native.GetWindowRect(hwnd, out r)) return Rectangle.Empty;
            }
            Rectangle rect = Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
            if (Native.IsZoomed(hwnd)) rect.Intersect(Screen.FromHandle(hwnd).Bounds);
            rect.Intersect(VirtualBounds);
            return rect;
        }

        // Okna nejvyšší úrovně v pořadí odshora dolů.
        public static List<WindowInfo> EnumerateWindows()
        {
            List<WindowInfo> list = new List<WindowInfo>();
            Native.EnumWindowsProc proc = delegate(IntPtr hwnd, IntPtr lParam)
            {
                if (!Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd) || IsOwnWindow(hwnd)) return true;
                int cloaked;
                if (Native.DwmGetWindowAttribute(hwnd, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0) return true;
                if ((Native.GetWindowLong(hwnd, Native.GWL_EXSTYLE) & Native.WS_EX_TRANSPARENT) != 0) return true;
                Rectangle b = GetWindowBounds(hwnd);
                if (b.Width < 4 || b.Height < 4) return true;
                StringBuilder sb = new StringBuilder(256);
                Native.GetWindowText(hwnd, sb, sb.Capacity);
                StringBuilder cn = new StringBuilder(256);
                Native.GetClassName(hwnd, cn, cn.Capacity);
                WindowInfo w = new WindowInfo();
                w.Handle = hwnd; w.Bounds = b; w.Title = sb.ToString(); w.ClassName = cn.ToString();
                list.Add(w);
                return true;
            };
            Native.EnumWindows(proc, IntPtr.Zero);
            GC.KeepAlive(proc);
            return list;
        }

        // Nejvyšší běžné okno aplikace (bez plochy a hlavního panelu).
        public static WindowInfo TopWindow()
        {
            foreach (WindowInfo w in EnumerateWindows())
            {
                if (w.Title.Length == 0) continue;
                if (w.ClassName == "Progman" || w.ClassName == "WorkerW" || w.ClassName == "Shell_TrayWnd" || w.ClassName == "Shell_SecondaryTrayWnd") continue;
                return w;
            }
            return null;
        }

        public static Bitmap Crop(Bitmap src, Rectangle r)
        {
            r.Intersect(new Rectangle(0, 0, src.Width, src.Height));
            if (r.Width < 1 || r.Height < 1) return null;
            return src.Clone(r, src.PixelFormat);
        }

        // Výřez volného tvaru; okolí zůstane průhledné.
        public static Bitmap CropPath(Bitmap src, Point[] pts)
        {
            if (pts == null || pts.Length < 3) return null;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddPolygon(pts);
                Rectangle b = Rectangle.Ceiling(path.GetBounds());
                b.Intersect(new Rectangle(0, 0, src.Width, src.Height));
                if (b.Width < 2 || b.Height < 2) return null;
                Bitmap bmp = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                using (TextureBrush brush = new TextureBrush(src))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TranslateTransform(-b.X, -b.Y);
                    g.FillPath(brush, path);
                }
                return bmp;
            }
        }

        public static Bitmap LoadImage(string path)
        {
            using (Image tmp = Image.FromFile(path))
            {
                Bitmap bmp = new Bitmap(tmp.Width, tmp.Height, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                    g.DrawImage(tmp, new Rectangle(0, 0, bmp.Width, bmp.Height), new Rectangle(0, 0, tmp.Width, tmp.Height), GraphicsUnit.Pixel);
                return bmp;
            }
        }

        public static bool IsOpaqueFormat(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext != ".png";
        }

        public static void SaveImage(Bitmap bmp, string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg")
            {
                ImageCodecInfo codec = null;
                foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                    if (c.FormatID == ImageFormat.Jpeg.Guid) codec = c;
                using (EncoderParameters ep = new EncoderParameters(1))
                {
                    ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 92L);
                    bmp.Save(path, codec, ep);
                }
            }
            else if (ext == ".bmp") bmp.Save(path, ImageFormat.Bmp);
            else if (ext == ".gif") bmp.Save(path, ImageFormat.Gif);
            else bmp.Save(path, ImageFormat.Png);
        }

        public static string DefaultFileName()
        {
            return "Výstřižek_" + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss");
        }
    }
}
