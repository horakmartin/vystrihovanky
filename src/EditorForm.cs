using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Printing;
using System.IO;
using System.Windows.Forms;

namespace Vystrihovanky
{
    class EditorForm : Form
    {
        readonly ToolStrip mainBar = new ToolStrip();
        readonly ToolStrip toolBar = new ToolStrip();
        readonly StatusStrip status = new StatusStrip();
        readonly TabControl tabs = new TabControl();
        readonly Panel home = new Panel();
        readonly Label homeTitle = new Label();
        readonly List<Button> homeButtons = new List<Button>();
        readonly Dictionary<Tool, ToolStripButton> toolButtons = new Dictionary<Tool, ToolStripButton>();
        readonly List<ToolStripItem> docItems = new List<ToolStripItem>();
        ToolStripDropDownButton captureButton;
        ToolStripButton undoButton, redoButton, colorButton, fillButton;
        ToolStripComboBox widthBox, fontBox;
        ToolStripStatusLabel hintLabel, sizeLabel, zoomLabel;
        Tool tool = Tool.Arrow;
        Color color;
        int counter;

        static readonly int[] Widths = { 1, 2, 3, 4, 6, 8, 12, 16 };
        static readonly int[] FontSizes = { 12, 14, 16, 20, 24, 32, 48, 72 };

        const string ImageFilter = "Obrázky|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Všechny soubory|*.*";
        const string SaveFilter = "PNG (*.png)|*.png|JPEG (*.jpg)|*.jpg|BMP (*.bmp)|*.bmp|GIF (*.gif)|*.gif";

        public EditorForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = App.Title;
            Icon = Icons.AppIcon(32);
            MinimumSize = new Size(UI.S(640), UI.S(420));
            AllowDrop = true;
            color = App.Settings.PenColor;

            Rectangle wb = App.Settings.WindowBounds;
            bool visible = false;
            foreach (Screen s in Screen.AllScreens)
                if (wb.Width > 100 && wb.Height > 100 && s.WorkingArea.IntersectsWith(wb)) visible = true;
            if (visible) { StartPosition = FormStartPosition.Manual; Bounds = wb; }
            else { StartPosition = FormStartPosition.CenterScreen; Size = new Size(UI.S(1120), UI.S(740)); }
            if (App.Settings.Maximized) WindowState = FormWindowState.Maximized;

            BuildMainBar();
            BuildToolBar();
            BuildStatus();
            BuildHome();

            tabs.Dock = DockStyle.Fill;
            tabs.Visible = false;
            tabs.SelectedIndexChanged += delegate { ApplyPendingFit(); UpdateUi(); };
            tabs.MouseUp += TabsMouseUp;

            Controls.Add(tabs);
            Controls.Add(home);
            Controls.Add(toolBar);
            Controls.Add(mainBar);
            Controls.Add(status);

            SelectTool(tool);
            UpdateUi();
        }

        public Canvas ActiveCanvas
        {
            get { return tabs.SelectedTab == null ? null : tabs.SelectedTab.Tag as Canvas; }
        }

        // ---------- sestavení rozhraní ----------

        ToolStripButton Btn(ToolStrip ts, string icon, string text, string tip, bool showText, bool needsDoc, EventHandler onClick)
        {
            ToolStripButton b = new ToolStripButton(text, Icons.Get(icon, UI.S(20)));
            b.DisplayStyle = showText ? ToolStripItemDisplayStyle.ImageAndText : ToolStripItemDisplayStyle.Image;
            b.ToolTipText = tip;
            b.Click += onClick;
            ts.Items.Add(b);
            if (needsDoc) docItems.Add(b);
            return b;
        }

        void SetupStrip(ToolStrip ts)
        {
            ts.GripStyle = ToolStripGripStyle.Hidden;
            ts.ImageScalingSize = new Size(UI.S(20), UI.S(20));
            ts.Padding = new Padding(UI.S(4), UI.S(2), UI.S(4), UI.S(2));
            ts.Dock = DockStyle.Top;
        }

        void BuildMainBar()
        {
            SetupStrip(mainBar);
            captureButton = new ToolStripDropDownButton("Zachytit", Icons.Get("capture", UI.S(20)));
            captureButton.ToolTipText = "Zachytit obrazovku";
            captureButton.DropDown.ImageScalingSize = new Size(UI.S(16), UI.S(16));
            mainBar.Items.Add(captureButton);
            mainBar.Items.Add(new ToolStripSeparator());
            Btn(mainBar, "open", "Otevřít", "Otevřít obrázek (Ctrl+O)", true, false, delegate { OpenFile(); });
            Btn(mainBar, "save", "Uložit", "Uložit (Ctrl+S), Uložit jako (Ctrl+Shift+S)", true, true, delegate { Save(false); });
            Btn(mainBar, "copy", "Kopírovat", "Kopírovat do schránky (Ctrl+C)", true, true, delegate { CopyToClipboard(); });
            Btn(mainBar, "paste", "Vložit", "Vložit obrázek ze schránky (Ctrl+V): do otevřeného výstřižku jako vrstvu, jinak jako nový výstřižek", false, false, delegate { PasteSmart(); });
            Btn(mainBar, "print", "Tisk", "Tisk (Ctrl+P)", false, true, delegate { Print(); });
            mainBar.Items.Add(new ToolStripSeparator());
            undoButton = Btn(mainBar, "undo", "Zpět", "Zpět (Ctrl+Z)", false, false, delegate { if (ActiveCanvas != null) ActiveCanvas.Undo(); });
            redoButton = Btn(mainBar, "redo", "Znovu", "Znovu (Ctrl+Y)", false, false, delegate { if (ActiveCanvas != null) ActiveCanvas.Redo(); });
            mainBar.Items.Add(new ToolStripSeparator());
            Btn(mainBar, "rotl", "Otočit vlevo", "Otočit o 90° vlevo", false, true, delegate { ActiveCanvas.Rotate(false); });
            Btn(mainBar, "rotr", "Otočit vpravo", "Otočit o 90° vpravo", false, true, delegate { ActiveCanvas.Rotate(true); });
            Btn(mainBar, "canvas", "Plátno", "Velikost plátna – rozšíření nebo zmenšení plochy obrázku (Ctrl+E)", true, true, delegate { CanvasSize(); });
            ToolStripDropDownButton insert = new ToolStripDropDownButton("Vložit obrázek", Icons.Get("insertimg", UI.S(20)));
            insert.DisplayStyle = ToolStripItemDisplayStyle.ImageAndText;
            insert.ToolTipText = "Vložit do otevřeného výstřižku jiný obrázek jako samostatnou vrstvu (ze schránky Ctrl+Shift+V, ze souboru Ctrl+Shift+O)";
            insert.DropDownItems.Add("Ze schránky\tCtrl+Shift+V", Icons.Get("paste", UI.S(16)), delegate { PasteIntoImage(); });
            insert.DropDownItems.Add("Ze souboru…\tCtrl+Shift+O", Icons.Get("open", UI.S(16)), delegate { InsertFromFile(); });
            mainBar.Items.Add(insert);
            docItems.Add(insert);
            mainBar.Items.Add(new ToolStripSeparator());
            Btn(mainBar, "zoomout", "Zmenšit", "Zmenšit (Ctrl+−, Ctrl+kolečko)", false, true, delegate { ActiveCanvas.Zoom /= 1.25f; });
            Btn(mainBar, "zoomin", "Zvětšit", "Zvětšit (Ctrl++, Ctrl+kolečko)", false, true, delegate { ActiveCanvas.Zoom *= 1.25f; });
            Btn(mainBar, "zoom100", "100 %", "Skutečná velikost (Ctrl+0)", false, true, delegate { ActiveCanvas.Zoom = 1f; });
            Btn(mainBar, "fit", "Přizpůsobit", "Přizpůsobit oknu", false, true, delegate { Fit(ActiveCanvas, false); });
            mainBar.Items.Add(new ToolStripSeparator());
            Btn(mainBar, "close", "Zavřít", "Zavřít výstřižek (Ctrl+W)", false, true, delegate { CloseTab(tabs.SelectedTab); });
            ToolStripButton settings = Btn(mainBar, "settings", "Nastavení", "Nastavení programu", true, false, delegate { App.ShowSettings(); });
            settings.Alignment = ToolStripItemAlignment.Right;
            RebuildCaptureUi();
        }

        void ToolBtn(Tool t, string icon, string text, string tip)
        {
            ToolStripButton b = Btn(toolBar, icon, text, tip, false, false, delegate { SelectTool(t); });
            toolButtons[t] = b;
        }

        void BuildToolBar()
        {
            SetupStrip(toolBar);
            ToolBtn(Tool.Select, "select", "Výběr", "Výběr a přesun objektů");
            ToolBtn(Tool.Crop, "crop", "Oříznout", "Oříznutí obrázku");
            toolBar.Items.Add(new ToolStripSeparator());
            ToolBtn(Tool.Pen, "pen", "Pero", "Pero – kreslení od ruky");
            ToolBtn(Tool.Marker, "marker", "Zvýrazňovač", "Zvýrazňovač");
            ToolBtn(Tool.Line, "line", "Čára", "Čára");
            ToolBtn(Tool.Arrow, "arrow", "Šipka", "Šipka");
            ToolBtn(Tool.Rect, "rect", "Obdélník", "Obdélník");
            ToolBtn(Tool.Ellipse, "ellipse", "Elipsa", "Elipsa");
            ToolBtn(Tool.Text, "text", "Text", "Text");
            ToolBtn(Tool.Number, "number", "Číslování", "Očíslované značky kroků");
            ToolBtn(Tool.Blur, "blur", "Rozmazat", "Rozmazání (pixelizace) části obrázku");
            toolBar.Items.Add(new ToolStripSeparator());

            colorButton = new ToolStripButton("Barva", Icons.Swatch(color, UI.S(20)));
            colorButton.ToolTipText = "Barva kreslení";
            colorButton.Click += delegate { PickColor(); };
            toolBar.Items.Add(colorButton);

            toolBar.Items.Add(new ToolStripLabel("  Tloušťka:"));
            widthBox = new ToolStripComboBox();
            widthBox.DropDownStyle = ComboBoxStyle.DropDownList;
            widthBox.AutoSize = false;
            widthBox.Width = UI.S(64);
            foreach (int w in Widths) widthBox.Items.Add(w + " px");
            widthBox.SelectedIndex = Math.Max(0, Array.IndexOf(Widths, App.Settings.PenWidth));
            widthBox.SelectedIndexChanged += delegate { DrawStyleChanged(); };
            toolBar.Items.Add(widthBox);

            toolBar.Items.Add(new ToolStripLabel("  Písmo:"));
            fontBox = new ToolStripComboBox();
            fontBox.DropDownStyle = ComboBoxStyle.DropDownList;
            fontBox.AutoSize = false;
            fontBox.Width = UI.S(64);
            foreach (int f in FontSizes) fontBox.Items.Add(f + " px");
            fontBox.SelectedIndex = Math.Max(0, Array.IndexOf(FontSizes, App.Settings.FontSize));
            fontBox.SelectedIndexChanged += delegate { DrawStyleChanged(); };
            toolBar.Items.Add(fontBox);

            toolBar.Items.Add(new ToolStripSeparator());
            fillButton = new ToolStripButton("Výplň", Icons.Get("fill", UI.S(20)));
            fillButton.CheckOnClick = true;
            fillButton.ToolTipText = "Kreslit obdélník a elipsu vyplněné (např. k začernění údajů)";
            fillButton.CheckedChanged += delegate { DrawStyleChanged(); };
            toolBar.Items.Add(fillButton);
        }

        void BuildStatus()
        {
            status.ShowItemToolTips = false;
            hintLabel = new ToolStripStatusLabel();
            hintLabel.Spring = true;
            hintLabel.TextAlign = ContentAlignment.MiddleLeft;
            sizeLabel = new ToolStripStatusLabel();
            zoomLabel = new ToolStripStatusLabel();
            status.Items.Add(hintLabel);
            status.Items.Add(sizeLabel);
            status.Items.Add(zoomLabel);
        }

        void BuildHome()
        {
            home.Dock = DockStyle.Fill;
            home.BackColor = Color.White;
            homeTitle.Text = "Co chcete zachytit?";
            homeTitle.Font = new Font("Segoe UI", 16f);
            homeTitle.AutoSize = true;
            home.Controls.Add(homeTitle);
            home.Resize += delegate { LayoutHome(); };
            RebuildHomeButtons();
        }

        void HomeButton(string text, string icon, string hotkey, EventHandler onClick)
        {
            Button b = new Button();
            b.Text = (App.Settings.HotkeysEnabled && !string.IsNullOrEmpty(hotkey)) ? text + "\n" + hotkey : text;
            b.Image = Icons.Get(icon, UI.S(36));
            b.TextImageRelation = TextImageRelation.ImageAboveText;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Color.FromArgb(205, 205, 205);
            b.FlatAppearance.MouseOverBackColor = Color.FromArgb(229, 241, 251);
            b.BackColor = Color.FromArgb(250, 250, 250);
            b.Size = new Size(UI.S(168), UI.S(112));
            b.Click += onClick;
            home.Controls.Add(b);
            homeButtons.Add(b);
        }

        void RebuildHomeButtons()
        {
            foreach (Button b in homeButtons) { home.Controls.Remove(b); b.Dispose(); }
            homeButtons.Clear();
            Settings s = App.Settings;
            HomeButton("Oblast", "region", s.HkRegion, delegate { App.RequestCapture(CaptureMode.Region); });
            HomeButton("Celá obrazovka", "full", s.HkFull, delegate { App.RequestCapture(CaptureMode.FullScreen); });
            HomeButton("Aktivní okno", "window", s.HkActive, delegate { App.RequestCapture(CaptureMode.ActiveWindow); });
            HomeButton("Výběr okna", "pickwin", s.HkWindow, delegate { App.RequestCapture(CaptureMode.Window); });
            HomeButton("Volný tvar", "freehand", s.HkFreehand, delegate { App.RequestCapture(CaptureMode.Freehand); });
            HomeButton("Kapátko barvy", "picker", s.HkPicker, delegate { App.RequestCapture(CaptureMode.ColorPicker); });
            HomeButton("Otevřít obrázek", "open", "Ctrl+O", delegate { OpenFile(); });
            HomeButton("Vložit ze schránky", "paste", "Ctrl+V", delegate { PasteFromClipboard(); });
            LayoutHome();
        }

        void LayoutHome()
        {
            if (homeButtons.Count == 0) return;
            int bw = homeButtons[0].Width, bh = homeButtons[0].Height, gap = UI.S(12);
            int n = homeButtons.Count;
            int cols = Math.Max(1, Math.Min(4, (home.ClientSize.Width - gap) / (bw + gap)));
            int rows = (n + cols - 1) / cols;
            int totalW = cols * bw + (cols - 1) * gap;
            int titleH = homeTitle.Height + UI.S(20);
            int totalH = titleH + rows * bh + (rows - 1) * gap;
            int x0 = Math.Max(gap, (home.ClientSize.Width - totalW) / 2);
            int y0 = Math.Max(gap, (home.ClientSize.Height - totalH) / 2);
            homeTitle.Location = new Point(x0, y0);
            for (int i = 0; i < n; i++)
                homeButtons[i].Location = new Point(x0 + (i % cols) * (bw + gap), y0 + titleH + (i / cols) * (bh + gap));
        }

        public void RebuildCaptureUi()
        {
            captureButton.DropDownItems.Clear();
            App.AddCaptureItems(captureButton.DropDownItems);
            if (homeTitle.Parent != null) RebuildHomeButtons();
        }

        // ---------- nástroje a styl ----------

        void SelectTool(Tool t)
        {
            tool = t;
            foreach (KeyValuePair<Tool, ToolStripButton> kv in toolButtons) kv.Value.Checked = kv.Key == t;
            foreach (TabPage page in tabs.TabPages) ((Canvas)page.Tag).Tool = t;
            UpdateUi();
        }

        int PenWidth { get { return Widths[Math.Max(0, widthBox.SelectedIndex)]; } }
        int FontSize { get { return FontSizes[Math.Max(0, fontBox.SelectedIndex)]; } }

        void SyncCanvas(Canvas c)
        {
            c.DrawColor = color;
            c.PenWidth = PenWidth;
            c.TextSize = FontSize;
            c.Fill = fillButton.Checked;
        }

        void DrawStyleChanged()
        {
            App.Settings.PenColor = color;
            App.Settings.PenWidth = PenWidth;
            App.Settings.FontSize = FontSize;
            foreach (TabPage page in tabs.TabPages) SyncCanvas((Canvas)page.Tag);
            Canvas c = ActiveCanvas;
            if (c != null && c.HasSelection) c.ApplyStyleToSelected(color, PenWidth);
        }

        void PickColor()
        {
            using (ColorDialog dlg = new ColorDialog())
            {
                dlg.Color = color;
                dlg.FullOpen = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                color = dlg.Color;
                colorButton.Image = Icons.Swatch(color, UI.S(20));
                DrawStyleChanged();
            }
        }

        // ---------- dokumenty ----------

        public void AddDocument(Bitmap bmp, string title, string filePath)
        {
            Canvas c = new Canvas(bmp);
            SyncCanvas(c);
            c.Tool = tool;
            c.FilePath = filePath;
            c.Title = title ?? (filePath != null ? Path.GetFileName(filePath) : "Výstřižek " + (++counter));
            c.NeedsFit = true;
            c.Changed += delegate { UpdateUi(); };

            Panel p = new Panel();
            p.Dock = DockStyle.Fill;
            p.AutoScroll = true;
            p.BackColor = Color.FromArgb(225, 225, 225);
            p.AutoScrollMargin = new Size(UI.S(8), UI.S(8));
            c.Location = new Point(UI.S(8), UI.S(8));
            p.Controls.Add(c);
            p.MouseDown += delegate { c.Focus(); };

            TabPage page = new TabPage(c.Title);
            page.Tag = c;
            page.Controls.Add(p);
            tabs.TabPages.Add(page);
            tabs.SelectedTab = page;
            UpdateUi();
            ApplyPendingFit();
        }

        // Nový snímek větší než okno se zobrazí zmenšený; provede se, až má okno platné rozměry.
        public void ApplyPendingFit()
        {
            Canvas c = ActiveCanvas;
            if (c == null || !c.NeedsFit || !Visible || WindowState == FormWindowState.Minimized || !IsHandleCreated) return;
            BeginInvoke(new MethodInvoker(delegate
            {
                if (c.IsDisposed || !c.NeedsFit) return;
                c.NeedsFit = false;
                Fit(c, true);
                c.Focus();
            }));
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            ApplyPendingFit();
        }

        void Fit(Canvas c, bool onlyShrink)
        {
            if (c == null || c.Parent == null) return;
            Size avail = c.Parent.Size;
            float aw = avail.Width - UI.S(20), ah = avail.Height - UI.S(20);
            if (aw < 50 || ah < 50) return;
            float z = Math.Min(aw / c.Image.Width, ah / c.Image.Height);
            if (onlyShrink || z > 1f) z = Math.Min(1f, z);
            c.Zoom = z;
        }

        bool CloseTab(TabPage page)
        {
            if (page == null) return true;
            Canvas c = (Canvas)page.Tag;
            c.EndText(true);
            if (c.Modified)
            {
                tabs.SelectedTab = page;
                DialogResult r = MessageBox.Show(this, "Uložit změny v „" + c.Title + "“?", App.Title, MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return false;
                if (r == DialogResult.Yes && !Save(false)) return false;
            }
            tabs.TabPages.Remove(page);
            page.Dispose();
            UpdateUi();
            return true;
        }

        void TabsMouseUp(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Middle) return;
            for (int i = 0; i < tabs.TabCount; i++)
                if (tabs.GetTabRect(i).Contains(e.Location)) { CloseTab(tabs.TabPages[i]); return; }
        }

        public bool ConfirmDiscardAll()
        {
            int modified = 0;
            foreach (TabPage page in tabs.TabPages)
                if (((Canvas)page.Tag).Modified) modified++;
            if (modified == 0) return true;
            App.ShowEditor();
            return MessageBox.Show(this, "Některé výstřižky mají neuložené úpravy (" + modified + "). Opravdu ukončit program?", App.Title,
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        // ---------- soubor, schránka, tisk ----------

        void OpenFile()
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = ImageFilter;
                dlg.Multiselect = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                foreach (string f in dlg.FileNames) OpenPath(f);
            }
        }

        void OpenPath(string path)
        {
            try { AddDocument(ScreenCapture.LoadImage(path), null, path); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Soubor se nepodařilo otevřít:\n" + path + "\n\n" + ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        bool Save(bool saveAs)
        {
            Canvas c = ActiveCanvas;
            if (c == null) return false;
            string path = c.FilePath;
            if (saveAs || string.IsNullOrEmpty(path))
            {
                using (SaveFileDialog dlg = new SaveFileDialog())
                {
                    dlg.Filter = SaveFilter;
                    dlg.FileName = string.IsNullOrEmpty(c.FilePath) ? ScreenCapture.DefaultFileName() : Path.GetFileNameWithoutExtension(c.FilePath);
                    if (!string.IsNullOrEmpty(c.FilePath)) dlg.InitialDirectory = Path.GetDirectoryName(c.FilePath);
                    if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                    path = dlg.FileName;
                }
            }
            try
            {
                using (Bitmap bmp = c.Render(ScreenCapture.IsOpaqueFormat(path)))
                    ScreenCapture.SaveImage(bmp, path);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Soubor se nepodařilo uložit:\n" + path + "\n\n" + ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            c.FilePath = path;
            c.Title = Path.GetFileName(path);
            c.Modified = false;
            UpdateUi();
            hintLabel.Text = "Uloženo: " + path;
            return true;
        }

        void CopyToClipboard()
        {
            Canvas c = ActiveCanvas;
            if (c == null) return;
            using (Bitmap bmp = c.RenderForCopy())
            {
                if (App.CopyImage(bmp)) hintLabel.Text = c.HasCrop ? "Vybraná oblast zkopírována do schránky." : "Obrázek zkopírován do schránky.";
            }
        }

        static Bitmap ClipboardBitmap()
        {
            using (Image img = Clipboard.GetImage())
            {
                if (img == null) return null;
                Bitmap bmp = new Bitmap(img.Width, img.Height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                    g.DrawImage(img, new Rectangle(0, 0, bmp.Width, bmp.Height), new Rectangle(0, 0, img.Width, img.Height), GraphicsUnit.Pixel);
                return bmp;
            }
        }

        // Ctrl+V: je-li otevřený výstřižek, vloží obrázek do něj jako vrstvu; jinak založí nový výstřižek.
        void PasteSmart()
        {
            if (ActiveCanvas != null) PasteIntoImage();
            else PasteFromClipboard();
        }

        void PasteFromClipboard()
        {
            try
            {
                if (Clipboard.ContainsImage())
                {
                    Bitmap bmp = ClipboardBitmap();
                    if (bmp != null) AddDocument(bmp, "Ze schránky " + (++counter), null);
                }
                else if (Clipboard.ContainsFileDropList())
                {
                    foreach (string f in Clipboard.GetFileDropList()) OpenPath(f);
                }
                else hintLabel.Text = "Ve schránce není žádný obrázek.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Schránku se nepodařilo přečíst.\n\n" + ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ---------- plátno a vkládání obrázků do obrázku ----------

        void CanvasSize()
        {
            Canvas c = ActiveCanvas;
            if (c == null) return;
            c.EndText(true);
            using (CanvasSizeForm dlg = new CanvasSizeForm(c.Image.Size))
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Point off = dlg.Offset;
                c.ResizeCanvas(dlg.NewSize.Width, dlg.NewSize.Height, off.X, off.Y, dlg.Background);
            }
        }

        // Vloží obrázek do aktivního výstřižku jako samostatnou vrstvu; bez otevřeného výstřižku založí nový.
        void InsertPicture(Bitmap pic)
        {
            Canvas c = ActiveCanvas;
            if (c == null) { AddDocument(pic, "Ze schránky " + (++counter), null); return; }
            InsertMode mode = InsertMode.Keep;
            if (pic.Width > c.Image.Width || pic.Height > c.Image.Height)
            {
                using (InsertImageForm dlg = new InsertImageForm(c.Image.Size, pic.Size))
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) { pic.Dispose(); return; }
                    mode = dlg.Mode;
                }
            }
            if (tool != Tool.Select) SelectTool(Tool.Select);
            Size before = c.Image.Size;
            c.InsertImage(pic, mode);
            if (c.Image.Size != before) Fit(c, true);
            c.Focus();
        }

        void PasteIntoImage()
        {
            try
            {
                if (Clipboard.ContainsImage())
                {
                    Bitmap bmp = ClipboardBitmap();
                    if (bmp != null) InsertPicture(bmp);
                }
                else if (Clipboard.ContainsFileDropList())
                {
                    foreach (string f in Clipboard.GetFileDropList()) InsertPath(f);
                }
                else hintLabel.Text = "Ve schránce není žádný obrázek.";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Schránku se nepodařilo přečíst.\n\n" + ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void InsertFromFile()
        {
            if (ActiveCanvas == null) return;
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Filter = ImageFilter;
                dlg.Title = "Vložit obrázek do výstřižku";
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                InsertPath(dlg.FileName);
            }
        }

        void InsertPath(string path)
        {
            Bitmap bmp;
            try { bmp = ScreenCapture.LoadImage(path); }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Soubor se nepodařilo otevřít:\n" + path + "\n\n" + ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            InsertPicture(bmp);
        }

        void Print()
        {
            Canvas c = ActiveCanvas;
            if (c == null) return;
            using (Bitmap bmp = c.Render(true))
            using (PrintDocument doc = new PrintDocument())
            using (PrintDialog dlg = new PrintDialog())
            {
                doc.DocumentName = c.Title;
                doc.DefaultPageSettings.Landscape = bmp.Width > bmp.Height;
                doc.PrintPage += delegate(object s, PrintPageEventArgs e)
                {
                    Rectangle m = e.MarginBounds;
                    float scale = Math.Min(100f / 96f, Math.Min((float)m.Width / bmp.Width, (float)m.Height / bmp.Height));
                    e.Graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    e.Graphics.DrawImage(bmp, new RectangleF(m.X, m.Y, bmp.Width * scale, bmp.Height * scale), new RectangleF(0, 0, bmp.Width, bmp.Height), GraphicsUnit.Pixel);
                };
                dlg.Document = doc;
                dlg.UseEXDialog = true;
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                try { doc.Print(); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Tisk se nezdařil.\n\n" + ex.Message, App.Title, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy;
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null) return;
            // Puštěno do plochy otevřeného výstřižku = vložit do obrázku; jinam (záložky, úvodní obrazovka) = otevřít.
            Canvas c = ActiveCanvas;
            bool intoImage = c != null && c.Parent != null && c.Parent.RectangleToScreen(c.Parent.ClientRectangle).Contains(e.X, e.Y);
            foreach (string f in files)
            {
                if (intoImage) InsertPath(f); else OpenPath(f);
            }
        }

        // ---------- stav okna ----------

        static string Hint(Tool t)
        {
            switch (t)
            {
                case Tool.Select: return "Klepnutím vyberte objekt, tažením jej přesuňte, klávesou Delete smažte. Vložený obrázek zvětšíte úchyty (Shift = bez zachování poměru).";
                case Tool.Crop: return "Tažením vyberte oblast. Enter nebo dvojklik ořízne, Ctrl+C oblast zkopíruje, Esc zruší.";
                case Tool.Text: return "Klepněte do obrázku a pište. Ctrl+Enter nebo klepnutí mimo text potvrdí, Esc zruší.";
                case Tool.Number: return "Každým klepnutím vložíte další číslo.";
                case Tool.Pen:
                case Tool.Marker: return "Kreslete tažením myši.";
                case Tool.Blur: return "Tažením označte oblast, která se má rozmazat.";
                default: return "Kreslete tažením myši. Shift udrží rovný směr, resp. čtverec či kruh.";
            }
        }

        void UpdateUi()
        {
            Canvas c = ActiveCanvas;
            bool has = c != null;
            if (tabs.Visible != has)
            {
                tabs.Visible = has;
                home.Visible = !has;
            }
            foreach (ToolStripItem it in docItems) it.Enabled = has;
            undoButton.Enabled = has && c.CanUndo;
            redoButton.Enabled = has && c.CanRedo;
            toolBar.Enabled = has;
            foreach (TabPage page in tabs.TabPages)
            {
                Canvas pc = (Canvas)page.Tag;
                string t = pc.Title + (pc.Modified ? " *" : "");
                if (page.Text != t) page.Text = t;
            }
            Text = has ? c.Title + (c.Modified ? " *" : "") + " – " + App.Title : App.Title;
            hintLabel.Text = has ? Hint(tool) : "Vyberte způsob zachycení, nebo použijte klávesovou zkratku.";
            sizeLabel.Text = has ? c.Image.Width + " × " + c.Image.Height + " px" : "";
            zoomLabel.Text = has ? Math.Round(c.Zoom * 100) + " %" : "";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Control focused = Control.FromHandle(Native.GetFocus());
            if (focused is TextBoxBase || focused is ComboBox) return base.ProcessCmdKey(ref msg, keyData);
            Canvas c = ActiveCanvas;
            switch (keyData)
            {
                case Keys.Control | Keys.O: OpenFile(); return true;
                case Keys.Control | Keys.V: PasteSmart(); return true;
                case Keys.Control | Keys.Shift | Keys.V: PasteIntoImage(); return true;
            }
            if (c == null) return base.ProcessCmdKey(ref msg, keyData);
            switch (keyData)
            {
                case Keys.Control | Keys.S: Save(false); return true;
                case Keys.Control | Keys.Shift | Keys.S: Save(true); return true;
                case Keys.Control | Keys.C: CopyToClipboard(); return true;
                case Keys.Control | Keys.P: Print(); return true;
                case Keys.Control | Keys.Shift | Keys.O: InsertFromFile(); return true;
                case Keys.Control | Keys.E: CanvasSize(); return true;
                case Keys.Control | Keys.Z: c.Undo(); return true;
                case Keys.Control | Keys.Y:
                case Keys.Control | Keys.Shift | Keys.Z: c.Redo(); return true;
                case Keys.Control | Keys.W: CloseTab(tabs.SelectedTab); return true;
                case Keys.Delete: c.DeleteSelected(); return true;
                case Keys.Enter: if (c.HasCrop) { c.ApplyCrop(); return true; } break;
                case Keys.Escape: c.Cancel(); return true;
                case Keys.Control | Keys.Oemplus:
                case Keys.Control | Keys.Add: c.Zoom *= 1.25f; return true;
                case Keys.Control | Keys.OemMinus:
                case Keys.Control | Keys.Subtract: c.Zoom /= 1.25f; return true;
                case Keys.Control | Keys.D0:
                case Keys.Control | Keys.NumPad0: c.Zoom = 1f; return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        public void StoreWindowState()
        {
            App.Settings.Maximized = WindowState == FormWindowState.Maximized;
            App.Settings.WindowBounds = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            base.OnFormClosing(e);
            if (App.Exiting) return;
            if (e.CloseReason != CloseReason.UserClosing)
            {
                StoreWindowState();
                App.Settings.Save();
                return;
            }
            e.Cancel = true;
            if (App.Settings.CloseToTray)
            {
                Hide();
                App.TrayHint();
            }
            else BeginInvoke(new MethodInvoker(App.Exit));
        }
    }
}
