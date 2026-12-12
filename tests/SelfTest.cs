#if SELFTEST
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;

namespace Vystrihovanky
{
    // Samotest: Vystrihovanky.Test.exe --selftest <slozka>
    // Zapise log.txt a obrazky oken. Skutecny obsah obrazovky se nikam neuklada, jen jeho statistika.
    static class SelfTest
    {
        static readonly StringBuilder log = new StringBuilder();
        static int failures;

        static void Check(string name, bool ok, string detail)
        {
            if (!ok) failures++;
            log.AppendLine((ok ? "OK    " : "CHYBA ") + name + (detail == null ? "" : "  [" + detail + "]"));
        }

        static void Snapshot(Form f, string path)
        {
            Application.DoEvents();
            using (Bitmap bmp = new Bitmap(f.Width, f.Height))
            {
                f.DrawToBitmap(bmp, new Rectangle(0, 0, f.Width, f.Height));
                bmp.Save(path, ImageFormat.Png);
            }
        }

        static Bitmap Synthetic(int w, int h)
        {
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb);
            using (Graphics g = Graphics.FromImage(bmp))
            using (LinearGradientBrush b = new LinearGradientBrush(new Rectangle(0, 0, w, h), Color.FromArgb(245, 247, 250), Color.FromArgb(200, 215, 235), 45f))
            using (Font f = new Font("Segoe UI", 13f))
            {
                g.FillRectangle(b, 0, 0, w, h);
                g.FillRectangle(Brushes.White, 40, 40, w - 80, h - 80);
                g.DrawRectangle(Pens.Gray, 40, 40, w - 80, h - 80);
                for (int i = 0; i < 9; i++)
                    g.DrawString("Ukázkový řádek textu číslo " + (i + 1) + " – příliš žluťoučký kůň", f, Brushes.Black, 60, 60 + i * 34);
            }
            return bmp;
        }

        static void Mouse(Control c, string method, MouseButtons button, int x, int y)
        {
            MethodInfo mi = c.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            mi.Invoke(c, new object[] { new MouseEventArgs(button, 1, x, y, 0) });
        }

        static Bitmap Solid(int w, int h, Color col)
        {
            Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(b)) g.Clear(col);
            return b;
        }

        static bool Px(Bitmap b, int x, int y, Color col) { return b.GetPixel(x, y).ToArgb() == col.ToArgb(); }

        static void TestLayers(EditorForm ed, Canvas c, string dir)
        {
            int shapes0 = c.ShapeCount;
            Check("vychozi stav pred vrstvami", c.Image.Width == 900 && c.Image.Height == 480, c.Image.Width + "x" + c.Image.Height);

            // rozsireni platna s posunem puvodniho obrazku
            c.ResizeCanvas(1000, 600, 50, 60, Color.White);
            using (Bitmap r = c.Render(true))
            {
                Check("rozsireni platna", c.Image.Width == 1000 && c.Image.Height == 600, c.Image.Width + "x" + c.Image.Height);
                Check("objekty se posunou s obrazkem", Px(r, 230, 373, Color.Black), "vyplneny obdelnik");
                Check("pridana plocha je bila", Px(r, 10, 10, Color.White), null);
            }
            c.Undo();
            Check("zpet po zmene platna", c.Image.Width == 900 && c.Image.Height == 480, null);

            // vetsi obrazek: na velikost vkladaneho
            c.Tool = Tool.Select;
            Color red = Color.FromArgb(255, 220, 30, 30);
            ImageShape layer = c.InsertImage(Solid(1200, 300, red), InsertMode.MatchPicture);
            Check("vlozeni: na velikost vkladaneho", c.Image.Width == 1200 && c.Image.Height == 480 && layer.Rect == new RectangleF(0, 0, 1200, 300), c.Image.Width + "x" + c.Image.Height);
            Check("vlozeny obrazek je vybrany", c.HasSelection && c.ShapeCount == shapes0 + 1, null);
            c.Undo();
            Check("zpet po vlozeni", c.Image.Width == 900 && c.ShapeCount == shapes0, null);

            // vetsi obrazek: aby se vesly oba, vpravo
            layer = c.InsertImage(Solid(1200, 300, red), InsertMode.Beside);
            using (Bitmap r = c.Render(true))
            {
                Check("vlozeni: oba vedle sebe", c.Image.Width == 2100 && c.Image.Height == 480 && layer.Rect.X == 900, c.Image.Width + "x" + c.Image.Height);
                Check("vlozeny obrazek vykreslen", Px(r, 1500, 100, red) && Px(r, 1500, 400, Color.White), null);
                Check("puvodni obrazek zustal", Px(r, 180, 313, Color.Black), null);
            }
            c.Undo();

            // vetsi obrazek: aby se vesly oba, dole
            layer = c.InsertImage(Solid(1200, 300, red), InsertMode.Below);
            Check("vlozeni: oba pod sebou", c.Image.Width == 1200 && c.Image.Height == 780 && layer.Rect.Y == 480, c.Image.Width + "x" + c.Image.Height);
            c.Undo();

            // vetsi obrazek: zmensit do platna
            layer = c.InsertImage(Solid(1800, 300, red), InsertMode.ShrinkToFit);
            Check("vlozeni: zmenseni do platna", c.Image.Width == 900 && layer.Rect.Width == 900 && layer.Rect.Height == 150, layer.Rect.ToString());
            c.Undo();

            // mensi obrazek: vrstva, presun mysi, zmena velikosti uchytem
            c.Zoom = 1f;
            Color green = Color.FromArgb(255, 30, 160, 60);
            layer = c.InsertImage(Solid(200, 100, green), InsertMode.Keep);
            Check("mensi obrazek se vejde", c.Image.Width == 900 && layer.Rect.Width == 200 && layer.Rect.Right <= 900 && layer.Rect.Bottom <= 480, layer.Rect.ToString());
            layer.Rect = new RectangleF(100, 100, 200, 100);
            c.Invalidate();
            Mouse(c, "OnMouseDown", MouseButtons.Left, 150, 150);
            Mouse(c, "OnMouseMove", MouseButtons.Left, 170, 160);
            Mouse(c, "OnMouseUp", MouseButtons.Left, 170, 160);
            Check("presun vrstvy mysi", layer.Rect == new RectangleF(120, 110, 200, 100), layer.Rect.ToString());
            Mouse(c, "OnMouseDown", MouseButtons.Left, 320, 210);   // pravy dolni uchyt
            Mouse(c, "OnMouseMove", MouseButtons.Left, 420, 260);
            Mouse(c, "OnMouseUp", MouseButtons.Left, 420, 260);
            Check("zmena velikosti uchytem (poměr zachovan)", layer.Rect == new RectangleF(120, 110, 300, 150), layer.Rect.ToString());
            Mouse(c, "OnMouseDown", MouseButtons.Left, 420, 185);   // pravy stredni uchyt
            Mouse(c, "OnMouseMove", MouseButtons.Left, 470, 300);
            Mouse(c, "OnMouseUp", MouseButtons.Left, 470, 300);
            Check("zmena sirky strednim uchytem", layer.Rect == new RectangleF(120, 110, 350, 150), layer.Rect.ToString());
            c.Undo();
            Check("zpet po zmene velikosti", layer != null && c.ShapeCount == shapes0 + 1, null);
            c.Redo();

            // rozmazani funguje i nad vlozenym obrazkem
            BlurShape blur = new BlurShape(); blur.P1 = new PointF(130, 120); blur.P2 = new PointF(300, 200); c.AddShape(blur);
            using (Bitmap r = c.Render(true))
            {
                Color px = r.GetPixel(200, 160);
                Check("rozmazani nad vrstvou", px.G > 120 && px.R < 100, px.ToString());
            }

            Snapshot(ed, Path.Combine(dir, "layers.png"));

            // otoceni s vrstvou
            c.Rotate(true);
            Check("otoceni vrstvy", c.Image.Width == 480, null);
            c.Rotate(false);
            using (Bitmap r = c.Render(true))
                Check("otoceni zpet vrati vrstvu", Px(r, 200, 240, green), null);
            c.Undo(); c.Undo();

            // dialogy
            using (InsertImageForm f = new InsertImageForm(new Size(900, 480), new Size(1200, 300)))
            {
                f.StartPosition = FormStartPosition.Manual; f.Location = new Point(ed.Left + 60, ed.Top + 60);
                f.Show();
                Snapshot(f, Path.Combine(dir, "dialog_insert.png"));
                Check("dialog vlozeni", f.Mode == InsertMode.MatchPicture, f.Mode.ToString());
            }
            using (CanvasSizeForm f = new CanvasSizeForm(new Size(900, 480)))
            {
                f.StartPosition = FormStartPosition.Manual; f.Location = new Point(ed.Left + 60, ed.Top + 60);
                f.Show();
                Snapshot(f, Path.Combine(dir, "dialog_canvas.png"));
                Check("dialog platna", f.NewSize == new Size(900, 480) && f.Offset == Point.Empty, null);
            }

            while (c.CanUndo && c.ShapeCount > shapes0) c.Undo();
            Check("uklid po vrstvach", c.ShapeCount == shapes0 && c.Image.Width == 900, c.ShapeCount + " " + c.Image.Width);
        }

        public static void Run(string dir)
        {
            Directory.CreateDirectory(dir);
            try { RunInner(dir); }
            catch (Exception ex)
            {
                failures++;
                Exception e = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                log.AppendLine("VYJIMKA " + e);
            }
            log.AppendLine(failures == 0 ? "VYSLEDEK: vse v poradku" : "VYSLEDEK: pocet chyb " + failures);
            File.WriteAllText(Path.Combine(dir, "log.txt"), log.ToString(), Encoding.UTF8);
        }

        static void RunInner(string dir)
        {
            App.Settings = new Settings();
            log.AppendLine("Meritko UI: " + UI.Scale);

            // --- zachyceni obrazovky ---
            Rectangle vb = ScreenCapture.VirtualBounds;
            using (Bitmap shot = ScreenCapture.CaptureRect(vb, true))
            {
                HashSet<int> colors = new HashSet<int>();
                for (int y = 0; y < shot.Height; y += Math.Max(1, shot.Height / 60))
                    for (int x = 0; x < shot.Width; x += Math.Max(1, shot.Width / 60))
                        colors.Add(shot.GetPixel(x, y).ToArgb());
                Check("zachyceni cele plochy", shot.Width == vb.Width && shot.Height == vb.Height, vb.Width + "x" + vb.Height + ", monitoru " + Screen.AllScreens.Length);
                Check("snimek neni jednobarevny", colors.Count > 3, "ruznych barev ve vzorku: " + colors.Count);
                Check("snimek je nepruhledny", shot.GetPixel(shot.Width / 2, shot.Height / 2).A == 255, null);

                using (Bitmap part = ScreenCapture.Crop(shot, new Rectangle(10, 10, 200, 100)))
                    Check("vyrez oblasti", part != null && part.Width == 200 && part.Height == 100, null);
                using (Bitmap free = ScreenCapture.CropPath(shot, new Point[] { new Point(100, 50), new Point(200, 200), new Point(20, 180) }))
                    Check("vyrez volneho tvaru", free != null && free.GetPixel(0, 0).A == 0 && free.GetPixel(free.Width / 2, free.Height * 2 / 3).A == 255, free == null ? "null" : free.Width + "x" + free.Height);
            }

            List<WindowInfo> wins = ScreenCapture.EnumerateWindows();
            Check("vycet oken", wins.Count > 0, "oken: " + wins.Count);
            WindowInfo top = ScreenCapture.TopWindow();
            Check("nejvyssi okno", top != null && top.Bounds.Width > 0, top == null ? "zadne" : top.Bounds.Width + "x" + top.Bounds.Height);

            // --- zkratky ---
            uint mods, vk;
            Check("zkratka PrintScreen", Settings.TryParseHotkey("PrintScreen", out mods, out vk) && mods == 0 && vk == 0x2C, null);
            Check("zkratka Ctrl+Shift+PrintScreen", Settings.TryParseHotkey("Ctrl+Shift+PrintScreen", out mods, out vk) && mods == 6 && vk == 0x2C, null);
            Check("zkratka Win+Shift+A", Settings.TryParseHotkey("Win+Shift+A", out mods, out vk) && mods == 12 && vk == 0x41, null);
            Check("zkratka Alt+5", Settings.TryParseHotkey("Alt+5", out mods, out vk) && mods == 1 && vk == 0x35, null);
            Check("neplatna zkratka", !Settings.TryParseHotkey("Ctrl+Nesmysl", out mods, out vk) && !Settings.TryParseHotkey("Ctrl+", out mods, out vk), null);
            HotkeyWindow hw = new HotkeyWindow();
            List<string> failed = hw.Register(App.Settings);
            log.AppendLine("INFO  registrace vychozich zkratek, nepodarilo se: " + (failed.Count == 0 ? "nic" : string.Join(", ", failed.ToArray())));
            // PrintScreen i Alt+PrintScreen si drzi system; musi je zachytit klavesova zadrz (low-level hook).
            Check("vychozi zkratky vc. PrintScreen zaregistrovany", failed.Count == 0, failed.Count == 0 ? null : "nepodarilo se: " + string.Join(", ", failed.ToArray()));
            List<string> again = hw.Register(App.Settings);
            Check("opakovana registrace zkratek", again.Count == 0, again.Count.ToString());
            hw.UnregisterAll();
            hw.DestroyHandle();

            // --- editor ---
            EditorForm ed = new EditorForm();
            App.Editor = ed;
            ed.StartPosition = FormStartPosition.Manual;
            ed.WindowState = FormWindowState.Normal;
            ed.Bounds = new Rectangle(vb.X + 40, vb.Y + 40, UI.S(1120), UI.S(740));
            ed.Show();
            Snapshot(ed, Path.Combine(dir, "home.png"));

            ed.AddDocument(Synthetic(900, 480), null, null);
            Application.DoEvents();
            Canvas c = ed.ActiveCanvas;
            Check("dokument v editoru", c != null && c.Image.Width == 900, null);

            LineShape arrow = new LineShape(); arrow.Arrow = true; arrow.P1 = new PointF(520, 300); arrow.P2 = new PointF(380, 110); arrow.Width = 4; c.AddShape(arrow);
            BoxShape rect = new BoxShape(); rect.P1 = new PointF(55, 58); rect.P2 = new PointF(470, 92); rect.Width = 3; c.AddShape(rect);
            BoxShape ell = new BoxShape(); ell.Ellipse = true; ell.Color = Color.Green; ell.P1 = new PointF(560, 60); ell.P2 = new PointF(760, 160); ell.Width = 3; c.AddShape(ell);
            BoxShape fill = new BoxShape(); fill.Filled = true; fill.Color = Color.Black; fill.P1 = new PointF(60, 300); fill.P2 = new PointF(300, 326); c.AddShape(fill);
            BlurShape blur = new BlurShape(); blur.P1 = new PointF(55, 160); blur.P2 = new PointF(470, 232); c.AddShape(blur);
            StrokeShape mark = new StrokeShape(); mark.Marker = true; mark.Color = Color.Yellow; mark.Width = 3; mark.Points.Add(new PointF(60, 144)); mark.Points.Add(new PointF(330, 144)); c.AddShape(mark);
            StrokeShape pen = new StrokeShape(); pen.Color = Color.Blue; pen.Width = 3;
            for (int i = 0; i < 60; i++) pen.Points.Add(new PointF(560 + i * 4, 240 + (float)Math.Sin(i / 4.0) * 25));
            c.AddShape(pen);
            TextShape text = new TextShape(); text.Text = "Poznámka: ěščřžýáíé"; text.Location = new PointF(530, 310); text.FontSize = 24; c.AddShape(text);
            for (int i = 1; i <= 3; i++) { NumberShape n = new NumberShape(); n.Number = i; n.Center = new PointF(560 + i * 50, 400); c.AddShape(n); }
            LineShape line = new LineShape(); line.Color = Color.Purple; line.P1 = new PointF(60, 420); line.P2 = new PointF(400, 420); line.Width = 6; c.AddShape(line);

            Snapshot(ed, Path.Combine(dir, "editor.png"));
            using (Bitmap r = c.Render(true))
            {
                r.Save(Path.Combine(dir, "render.png"), ImageFormat.Png);
                Check("vykresleni objektu", r.GetPixel(180, 313).ToArgb() == Color.Black.ToArgb(), "vyplneny obdelnik");
                string png = Path.Combine(dir, "save.png"), jpg = Path.Combine(dir, "save.jpg");
                ScreenCapture.SaveImage(r, png);
                ScreenCapture.SaveImage(r, jpg);
                Check("ulozeni PNG a JPG", new FileInfo(png).Length > 1000 && new FileInfo(jpg).Length > 1000, null);
                using (Bitmap back = ScreenCapture.LoadImage(jpg)) Check("nacteni souboru", back.Width == 900 && back.Height == 480, null);
            }

            // zpet / znovu
            c.Undo(); c.Undo();
            Check("zpet", c.CanUndo && c.CanRedo, null);
            c.Redo(); c.Redo();
            Check("znovu", !c.CanRedo, null);

            // kresleni mysi: sipka + vyber + smazani
            c.Zoom = 1f;
            c.Tool = Tool.Arrow;
            Mouse(c, "OnMouseDown", MouseButtons.Left, 700, 420);
            Mouse(c, "OnMouseMove", MouseButtons.Left, 800, 450);
            Mouse(c, "OnMouseUp", MouseButtons.Left, 800, 450);
            c.Tool = Tool.Select;
            Mouse(c, "OnMouseDown", MouseButtons.Left, 750, 435);
            Mouse(c, "OnMouseUp", MouseButtons.Left, 750, 435);
            Check("vyber objektu mysi", c.HasSelection, null);
            c.DeleteSelected();
            Check("smazani objektu", !c.HasSelection, null);

            // oriznuti
            c.Tool = Tool.Crop;
            Mouse(c, "OnMouseDown", MouseButtons.Left, 40, 40);
            Mouse(c, "OnMouseMove", MouseButtons.Left, 640, 340);
            Mouse(c, "OnMouseUp", MouseButtons.Left, 640, 340);
            Check("vyber k oriznuti", c.HasCrop, null);
            c.ApplyCrop();
            Check("oriznuti", c.Image.Width == 600 && c.Image.Height == 300, c.Image.Width + "x" + c.Image.Height);
            c.Undo();
            Check("zpet po oriznuti", c.Image.Width == 900, null);
            int count = c.ShapeCount;
            c.Rotate(true);
            Check("otoceni", c.Image.Width == 480 && c.Image.Height == 900, null);
            Check("otoceni zachova objekty", c.ShapeCount == count && count > 5, "objektu: " + c.ShapeCount);
            using (Bitmap r = c.Render(true))
            {
                Check("objekty otoceny s obrazkem", r.GetPixel(167, 180).ToArgb() == Color.Black.ToArgb(), "vyplneny obdelnik");
                r.Save(Path.Combine(dir, "rotated.png"), ImageFormat.Png);
            }
            c.Rotate(false);
            using (Bitmap r = c.Render(true))
                Check("otoceni zpet vrati objekty", c.Image.Width == 900 && r.GetPixel(180, 313).ToArgb() == Color.Black.ToArgb(), null);
            c.Undo(); c.Undo();

            // --- velikost platna a vkladani obrazku do obrazku ---
            TestLayers(ed, c, dir);

            // schranka
            string before = null;
            bool hadText = Clipboard.ContainsText();
            if (hadText) before = Clipboard.GetText();
            bool hadOther = !hadText && Clipboard.GetDataObject() != null && Clipboard.GetDataObject().GetFormats().Length > 0;
            if (!hadOther)
            {
                using (Bitmap r = c.Render(true)) Check("kopie do schranky", App.CopyImage(r) && Clipboard.ContainsImage(), null);
                if (hadText) Clipboard.SetText(before); else Clipboard.Clear();
            }
            else log.AppendLine("INFO  test schranky preskocen (schranka obsahuje data uzivatele)");

            // --- nastaveni ---
            using (SettingsForm sf = new SettingsForm(App.Settings))
            {
                sf.StartPosition = FormStartPosition.Manual;
                sf.Location = new Point(vb.X + 60, vb.Y + 60);
                sf.Show();
                Snapshot(sf, Path.Combine(dir, "settings.png"));
            }

            // --- vyberova vrstva ---
            Rectangle ob = new Rectangle(vb.X + 40, vb.Y + 40, 900, 480);
            using (Bitmap synth = Synthetic(900, 480))
            {
                using (OverlayForm ov = new OverlayForm(synth, ob, CaptureMode.Region, null))
                {
                    ov.Show();
                    Mouse(ov, "OnMouseDown", MouseButtons.Left, 120, 90);
                    Mouse(ov, "OnMouseMove", MouseButtons.Left, 520, 300);
                    Snapshot(ov, Path.Combine(dir, "overlay_region.png"));
                    Mouse(ov, "OnMouseUp", MouseButtons.Left, 520, 300);
                    Check("vyber oblasti", ov.ResultRect == new Rectangle(120, 90, 401, 211), ov.ResultRect.ToString());
                }
                using (OverlayForm ov = new OverlayForm(synth, ob, CaptureMode.ColorPicker, null))
                {
                    ov.Show();
                    Mouse(ov, "OnMouseMove", MouseButtons.None, 300, 200);
                    Snapshot(ov, Path.Combine(dir, "overlay_picker.png"));
                    Mouse(ov, "OnMouseDown", MouseButtons.Left, 20, 20);
                    Check("kapatko", ov.ResultColor.A == 255 && ov.ResultColor.B > 200, ov.ResultColor.ToString());
                }
                List<WindowInfo> fake = new List<WindowInfo>();
                WindowInfo fw = new WindowInfo(); fw.Bounds = new Rectangle(ob.X + 200, ob.Y + 100, 400, 250); fw.Title = "x"; fw.ClassName = "x";
                fake.Add(fw);
                using (OverlayForm ov = new OverlayForm(synth, ob, CaptureMode.Window, fake))
                {
                    ov.Show();
                    Mouse(ov, "OnMouseMove", MouseButtons.None, 300, 200);
                    Snapshot(ov, Path.Combine(dir, "overlay_window.png"));
                    Mouse(ov, "OnMouseDown", MouseButtons.Left, 300, 200);
                    Check("vyber okna", ov.ResultRect == new Rectangle(200, 100, 400, 250), ov.ResultRect.ToString());
                }
            }

            App.Exiting = true;
            ed.Close();
        }
    }
}
#endif
