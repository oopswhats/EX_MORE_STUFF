using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // Picking part of a texture (user 2026-10-25: "partially edit (certain color ranges aka magic wand, lasso) on the
    // textures, cause now the feet colored with the pants"): the costume editor's texture shown big, an area picked on it
    // with the magic wand (like colors, joined or anywhere), the lasso or a rectangle, added to (Shift) or taken from (Alt);
    // all, none, the rest; a soft edge. It sits in the View window beside the fighter (user 2026-10-26: "it is weird doing
    // it in 2 windows instead of 1"), its tools above it, the Colors tab's sliders beside; while it's shown they change only
    // the area picked (CostumeEdit.Recolored). Each texture keeps its own area meanwhile.
    class TextureAreas : Panel
    {
        sealed class State
        {
            public byte[] Area;
            public int Width, Height;
            public readonly List<byte[]> Undo = new List<byte[]>(), Redo = new List<byte[]>();   // the areas before (Ctrl+Z) and after (Ctrl+Y)
        }

        readonly Dictionary<string, State> states = new Dictionary<string, State>();
        readonly AreaCanvas canvas = new AreaCanvas();
        readonly FlatButton wand = Tool("Magic wand"), lasso = Tool("Lasso"), box = Tool("Rectangle");
        readonly FlatButton replace = Tool("New"), add = Tool("Add"), take = Tool("Subtract"), overlap = Tool("Intersect");
        readonly FlatButton undo = Tool("Undo"), redo = Tool("Redo");
        readonly FlatButton all = Tool("All"), none = Tool("None"), invert = Tool("The rest");
        readonly FlatButton joined = Tool("Joined"), anywhere = Tool("Anywhere"), done = Tool("Done");
        readonly ValueSlider tolerance = new ValueSlider { Maximum = 100, Step = 2, Size = new Size(S(110), S(26)), AccessibleName = "Tolerance" }, soft = new ValueSlider { Maximum = 12, Size = new Size(S(80), S(26)), AccessibleName = "Soft edge" };
        readonly Label toleranceText = Note(""), softText = Note(""), status = Note(""), title = Note("");
        readonly ToolTip tips = new ToolTip();
        string key;
        Func<byte[]> texture;
        string tool = "wand", mode = "replace";
        bool contiguous = true;
        byte[] pixels;   // the texture as it is now, B, G, R, A
        int width, height;

        /// <summary>The area changed (picked, taken away, softened).</summary>
        public event Action AreaChanged;
        /// <summary>Done was pressed: the pane is to go (the whole texture again).</summary>
        public event Action Closing;

        public TextureAreas()
        {
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, BackColor = Theme.Card, Padding = new Padding(S(8), S(6), S(8), S(4)) };
            Func<string, Label> group = text => { var l = Note(text); l.AutoSize = true; l.Margin = new Padding(S(8), S(8), S(2), 0); return l; };
            bar.Controls.AddRange(new Control[] { title });
            bar.SetFlowBreak(title, true);
            bar.Controls.AddRange(new Control[] { group("Tool"), wand, lasso, box, group("Picking"), replace, add, take, overlap });
            bar.SetFlowBreak(overlap, true);
            bar.Controls.AddRange(new Control[] { group("How alike"), tolerance, toleranceText, joined, anywhere, group("Soft edge"), soft, softText });
            bar.SetFlowBreak(softText, true);
            bar.Controls.AddRange(new Control[] { all, none, invert, undo, redo, done });
            foreach (Control c in new Control[] { tolerance, soft }) c.Margin = new Padding(S(2), S(4), S(2), 0);
            foreach (Label l in new[] { toleranceText, softText }) { l.AutoSize = false; l.Size = new Size(S(46), S(22)); l.Margin = new Padding(0, S(8), S(6), 0); }
            title.AutoSize = true; title.ForeColor = Theme.Text; title.Margin = new Padding(S(4), S(2), S(4), S(2));
            status.Dock = DockStyle.Bottom; status.AutoSize = false; status.Height = S(26); status.Padding = new Padding(S(10), S(4), 0, 0); status.BackColor = Theme.Card;
            canvas.Dock = DockStyle.Fill;
            Controls.Add(canvas);
            Controls.Add(status);
            Controls.Add(bar);

            tips.SetToolTip(wand, "Magic wand (W): click a color to pick it and the colors like it");
            tips.SetToolTip(lasso, "Lasso (L): draw around the part to pick");
            tips.SetToolTip(box, "Rectangle (M): drag a box around the part to pick");
            tips.SetToolTip(replace, "Each pick starts the area again");
            tips.SetToolTip(add, "Each pick adds to the area (or hold Shift or Ctrl)");
            tips.SetToolTip(take, "Each pick takes away from the area (or hold Alt)");
            tips.SetToolTip(overlap, "Each pick keeps only what's in both (or hold Shift and Alt)");
            tips.SetToolTip(tolerance, "How alike a color must be to the one clicked: low picks only that shade, high reaches into nearby colors");
            tips.SetToolTip(joined, "Only the colors touching the spot clicked, as one patch");
            tips.SetToolTip(anywhere, "That color everywhere on the texture, wherever it is");
            tips.SetToolTip(soft, "Blends the area's border over a few pixels, so the new color doesn't end in a hard line");
            tips.SetToolTip(all, "The whole texture (Ctrl+A)");
            tips.SetToolTip(none, "Nothing: the whole texture changes again (Ctrl+D)");
            tips.SetToolTip(invert, "Everything that isn't picked now (Ctrl+I)");
            tips.SetToolTip(undo, "The area as it was before the last pick (Ctrl+Z)");
            tips.SetToolTip(redo, "The pick undone again (Ctrl+Y)");
            tips.SetToolTip(done, "Hide the texture: the sliders change the whole texture again (the areas are kept)");

            wand.Click += (s, e) => SetTool("wand"); lasso.Click += (s, e) => SetTool("lasso"); box.Click += (s, e) => SetTool("box");
            replace.Click += (s, e) => Mode("replace"); add.Click += (s, e) => Mode("add"); take.Click += (s, e) => Mode("take"); overlap.Click += (s, e) => Mode("intersect");
            undo.Click += (s, e) => Step(true); redo.Click += (s, e) => Step(false);
            joined.Click += (s, e) => { contiguous = true; Sync(); };
            anywhere.Click += (s, e) => { contiguous = false; Sync(); };
            all.Click += (s, e) => SetArea(Filled(255));
            none.Click += (s, e) => SetArea(Filled(0));
            invert.Click += (s, e) => { var a = Current(); if (a != null) SetArea(a.Select(v => (byte)(v > 0 ? 0 : 255)).ToArray()); };
            done.Click += (s, e) => { if (Closing != null) Closing(); };
            tolerance.Value = 50;   // (Paint.NET's own starts at 50%)
            soft.Value = 1;
            tolerance.ValueChanged += Sync;
            soft.ValueChanged += () => { Sync(); if (AreaChanged != null) AreaChanged(); };
            canvas.Clicked += Wand;
            canvas.Drawn += Shape;
            canvas.ModeNow = () => ModeFor(ModifierKeys, mode);
            Sync();
        }

        static FlatButton Tool(string text)
        {
            var b = new FlatButton(text) { Margin = new Padding(S(2), S(2), S(2), S(2)) };
            b.Size = new Size(TextRenderer.MeasureText(text, b.Font).Width + S(22), S(30));
            return b;
        }

        static Label Note(string text)
        {
            return new Label { Text = text, AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.Font(9.5f) };
        }

        /// <summary>The selecting cursor again for the keys held (the window's key presses come here).</summary>
        public void ShowMode() { canvas.ShowMode(); }
        void SetTool(string t) { tool = t; canvas.Tool = t; Sync(); }
        void Mode(string m) { mode = m; Sync(); }

        void Sync()
        {
            wand.Primary = tool == "wand"; lasso.Primary = tool == "lasso"; box.Primary = tool == "box";
            replace.Primary = mode == "replace"; add.Primary = mode == "add"; take.Primary = mode == "take"; overlap.Primary = mode == "intersect";
            joined.Primary = contiguous; anywhere.Primary = !contiguous;
            foreach (FlatButton b in new[] { wand, lasso, box, replace, add, take, overlap, joined, anywhere }) b.Invalidate();
            State now;
            bool bound = key != null && states.TryGetValue(key, out now);
            undo.Enabled = bound && states[key].Undo.Count > 0;
            redo.Enabled = bound && states[key].Redo.Count > 0;
            canvas.ShowMode();
            joined.Enabled = anywhere.Enabled = tolerance.Enabled = tool == "wand";
            toleranceText.Text = tolerance.Value + "%";
            softText.Text = soft.Value == 0 ? "none" : soft.Value + " px";
            var a = Current();
            int picked = a == null ? 0 : a.Count(v => v > 0);
            status.Text = a == null ? "" : picked == 0 ? "Nothing picked: the whole texture changes" :
                          (picked * 100.0 / a.Length).ToString(picked * 100 < a.Length ? "0.0" : "0") + "% of the texture picked: only it changes";
            status.ForeColor = picked > 0 ? Theme.Text : Theme.Muted;
        }

        /// <summary>Shows texture `name` (its DDS as it is now: `dds`), its own area kept by `key`.</summary>
        public void Bind(string key, string name, Func<byte[]> dds)
        {
            this.key = key;
            texture = dds;
            title.Text = "Pick an area: " + name;
            Reload();
        }

        /// <summary>The texture again as it is now (after a recolor), its area as it was.</summary>
        public void Reload()
        {
            byte[] data = texture != null ? texture() : null;
            int w = 0, h = 0;
            pixels = data != null ? GameArt.DecodePixels(data, out w, out h) : null;
            width = w; height = h;
            State st;
            if (pixels != null && (!states.TryGetValue(key, out st) || st.Width != w || st.Height != h))
                states[key] = new State { Area = new byte[w * h], Width = w, Height = h };
            canvas.Show(pixels != null ? CostumeEdit.Pixels(pixels, w, h, true) : null, Current(), w, h);
            Sync();
        }

        byte[] Current() { State st; return key != null && states.TryGetValue(key, out st) ? st.Area : null; }
        byte[] Filled(byte v) { var a = new byte[width * height]; if (v != 0) for (int i = 0; i < a.Length; i++) a[i] = v; return a; }

        /// <summary>Whether texture `key` has an area picked that applies (this window open).</summary>
        public bool HasArea(string key) { State st; return Visible && states.TryGetValue(key, out st) && st.Area.Any(v => v > 0); }

        /// <summary>The area of texture `key` with its soft edge, or null when nothing is picked (the whole texture).</summary>
        public byte[] Area(string key)
        {
            State st;
            if (!Visible || !states.TryGetValue(key, out st) || !st.Area.Any(v => v > 0)) return null;
            return CostumeEdit.Feathered(st.Area, st.Width, st.Height, soft.Value);
        }

        /// <summary>The picking mode for the keys held, as selection tools have it: Shift adds, Alt subtracts, both
        /// intersect (Ctrl adds as well, Paint.NET's way); none: `buttons`, the one the buttons set ("replace" when null).</summary>
        public static string ModeFor(Keys keys, string buttons)
        {
            bool shift = (keys & (Keys.Shift | Keys.Control)) != 0, alt = (keys & Keys.Alt) != 0;   // (Ctrl adds too, as in Paint.NET)
            return shift && alt ? "intersect" : shift ? "add" : alt ? "take" : buttons ?? "replace";
        }

        /// <summary>The mode the buttons set (a click on the fighter uses it when no key is held).</summary>
        public string ButtonMode { get { return mode; } }

        // what was picked joined to the area in mode `m` (fixed when the mouse went down)
        void Combine(byte[] picked, string m)
        {
            var a = Current();
            if (a == null) return;
            var to = new byte[a.Length];
            for (int i = 0; i < a.Length; i++)
                to[i] = m == "replace" ? picked[i] : m == "add" ? (byte)Math.Max(a[i], picked[i]) : m == "intersect" ? (byte)Math.Min(a[i], picked[i]) : (byte)(picked[i] > 0 ? 0 : a[i]);
            SetArea(to);
        }

        void SetArea(byte[] area, bool history = true)
        {
            State st;
            if (key == null || !states.TryGetValue(key, out st)) return;
            if (history)
            {
                if (st.Area.SequenceEqual(area)) return;
                st.Undo.Add(st.Area);
                if (st.Undo.Count > 40) st.Undo.RemoveAt(0);
                st.Redo.Clear();
            }
            st.Area = area;
            canvas.Show(null, area, width, height);
            Sync();
            if (AreaChanged != null) AreaChanged();
        }

        // Ctrl+Z (back) and Ctrl+Y (forward) through the texture's areas
        void Step(bool back)
        {
            State st;
            if (key == null || !states.TryGetValue(key, out st)) return;
            List<byte[]> from = back ? st.Undo : st.Redo, to = back ? st.Redo : st.Undo;
            if (from.Count == 0) return;
            to.Add(st.Area);
            byte[] area = from[from.Count - 1];
            from.RemoveAt(from.Count - 1);
            SetArea(area, false);
        }

        /// <summary>The magic wand at a spot of the texture (0..1 across and down): a click on the fighter (CostumeViewer).</summary>
        public void WandAt(double u, double v, string m)
        {
            if (pixels == null) return;
            SetTool("wand");
            Wand(new Point(Math.Min(width - 1, (int)(u * width)), Math.Min(height - 1, (int)(v * height))), m);
        }

        // the magic wand at a pixel: the pixels as alike as the slider says, joined to it (4 ways) or anywhere
        void Wand(Point at, string m)
        {
            if (pixels == null || tool != "wand" || at.X < 0 || at.Y < 0 || at.X >= width || at.Y >= height) return;
            // as Paint.NET's (Pinta's ColorBgra.ColorsWithinTolerance): the distance over B, G, R and A (the alpha is the
            // materials' tint mask, so parts tinted otherwise stay apart) at most 512 x tolerance squared, finer low down
            int seed = (at.Y * width + at.X) * 4;
            double t = tolerance.Value / 100.0, limit = 512 * t * t;
            limit *= limit;
            Func<int, bool> alike = p =>
            {
                double db = pixels[p * 4] - pixels[seed], dg = pixels[p * 4 + 1] - pixels[seed + 1], dr = pixels[p * 4 + 2] - pixels[seed + 2], da = pixels[p * 4 + 3] - pixels[seed + 3];
                return db * db + dg * dg + dr * dr + da * da <= limit;
            };
            var picked = new byte[width * height];
            if (!contiguous) { for (int p = 0; p < picked.Length; p++) if (alike(p)) picked[p] = 255; }
            else
            {
                var stack = new Stack<int>();
                stack.Push(at.Y * width + at.X);
                picked[at.Y * width + at.X] = 255;
                while (stack.Count > 0)
                {
                    int p = stack.Pop(), px = p % width, py = p / width;
                    foreach (int q in new[] { px > 0 ? p - 1 : -1, px < width - 1 ? p + 1 : -1, py > 0 ? p - width : -1, py < height - 1 ? p + width : -1 })
                        if (q >= 0 && picked[q] == 0 && alike(q)) { picked[q] = 255; stack.Push(q); }
                }
            }
            Combine(picked, m);
        }

        // the lasso's outline or the rectangle (texture pixels), filled (even-odd, by each row's middle)
        void Shape(List<PointF> outline, string m)
        {
            if (pixels == null || outline.Count < 3) return;
            var picked = new byte[width * height];
            var crossings = new List<float>();
            for (int y = 0; y < height; y++)
            {
                float cy = y + 0.5f;
                crossings.Clear();
                for (int i = 0; i < outline.Count; i++)
                {
                    PointF a = outline[i], b = outline[(i + 1) % outline.Count];
                    if ((a.Y <= cy) == (b.Y <= cy)) continue;
                    crossings.Add(a.X + (cy - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
                crossings.Sort();
                for (int k = 0; k + 1 < crossings.Count; k += 2)
                {
                    int from = Math.Max(0, (int)Math.Ceiling(crossings[k] - 0.5f)), to = Math.Min(width - 1, (int)Math.Floor(crossings[k + 1] - 0.5f));
                    for (int x = from; x <= to; x++) picked[y * width + x] = 255;
                }
            }
            Combine(picked, m);
        }

        /// <summary>The area's keys, passed on by the window while the texture is shown: Ctrl+A all, Ctrl+D none, Ctrl+I the
        /// rest, Ctrl+Z / Ctrl+Y undo and redo, W / L / M the tools. Returns whether it was one.</summary>
        public bool HandleKey(Keys keys)
        {
            if (keys == (Keys.Control | Keys.A)) { all.PerformClickSafe(); return true; }
            if (keys == (Keys.Control | Keys.D)) { none.PerformClickSafe(); return true; }
            if (keys == (Keys.Control | Keys.I)) { invert.PerformClickSafe(); return true; }
            if (keys == (Keys.Control | Keys.Z)) { Step(true); return true; }
            if (keys == (Keys.Control | Keys.Y) || keys == (Keys.Control | Keys.Shift | Keys.Z)) { Step(false); return true; }
            if (keys == Keys.W) { SetTool("wand"); return true; }
            if (keys == Keys.L) { SetTool("lasso"); return true; }
            if (keys == Keys.M) { SetTool("box"); return true; }
            return false;
        }
    }
    static class FlatButtonClick
    {
        /// <summary>A FlatButton's Click, as a click on it would.</summary>
        public static void PerformClickSafe(this FlatButton b) { if (b.Enabled) typeof(Control).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(b, new object[] { EventArgs.Empty }); }
    }

    // The texture shown fitted, zoomed about the mouse with the wheel, moved with the right button; the area picked as a
    // cyan wash with its edge marked; the lasso's line or the rectangle while it's drawn.
    class AreaCanvas : Control
    {
        Bitmap image, overlay;
        int width, height;
        double zoom = 0;   // 0: fitted
        PointF offset;
        Point? panFrom;
        PointF panStart;
        readonly List<PointF> outline = new List<PointF>();
        bool drawing;
        public string Tool = "wand";
        public Func<string> ModeNow = () => "replace";   // the mode for the keys held now
        string pressMode = "replace";   // fixed when the button went down, whatever is let go after
        public event Action<Point, string> Clicked;
        public event Action<List<PointF>, string> Drawn;

        /// <summary>The cursor for the mode the keys held say (not while moving the texture).</summary>
        public void ShowMode() { if (panFrom == null) Cursor = SelectCursor.For(drawing ? pressMode : ModeNow()); }

        public AreaCanvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Well;
            Cursor = SelectCursor.For("replace");
        }

        /// <summary>The texture (null: the one shown stays) and its area.</summary>
        public void Show(Bitmap texture, byte[] area, int w, int h)
        {
            if (texture != null) { if (image != null) image.Dispose(); image = texture; if (w != width || h != height) zoom = 0; }
            width = w; height = h;
            if (overlay != null) overlay.Dispose();
            overlay = area != null ? Overlay(area, w, h) : null;
            Invalidate();
        }

        static Bitmap Overlay(byte[] area, int w, int h)
        {
            var px = new int[w * h];
            int wash = Color.FromArgb(110, 0, 210, 255).ToArgb(), edge = Color.FromArgb(255, 255, 255, 255).ToArgb();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (area[i] == 0) continue;
                    bool border = x == 0 || y == 0 || x == w - 1 || y == h - 1 || area[i - 1] == 0 || area[i + 1] == 0 || area[i - w] == 0 || area[i + w] == 0;
                    px[i] = border ? edge : wash;
                }
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, data.Scan0 + y * data.Stride, w);
            b.UnlockBits(data);
            return b;
        }

        double Zoom { get { return zoom > 0 ? zoom : width == 0 ? 1 : Math.Min((Width - S(24)) / (double)width, (Height - S(24)) / (double)height); } }
        PointF Origin
        {
            get
            {
                if (zoom > 0) return offset;
                double s = Zoom;
                return new PointF((float)((Width - width * s) / 2), (float)((Height - height * s) / 2));
            }
        }

        PointF ToTexture(Point p) { double s = Zoom; PointF o = Origin; return new PointF((float)((p.X - o.X) / s), (float)((p.Y - o.Y) / s)); }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (width == 0) return;
            PointF at = ToTexture(e.Location);
            double s = Math.Max(0.05, Math.Min(32, Zoom * (e.Delta > 0 ? 1.25 : 0.8)));
            offset = Origin; zoom = s;
            offset = new PointF((float)(e.X - at.X * s), (float)(e.Y - at.Y * s));
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle)
            {
                if (zoom == 0) { offset = Origin; zoom = Zoom; }
                panFrom = e.Location; panStart = offset; Cursor = Cursors.SizeAll;
                return;
            }
            if (e.Button != MouseButtons.Left) return;
            pressMode = ModeNow();
            PointF t = ToTexture(e.Location);
            if (Tool == "wand") { if (Clicked != null) Clicked(new Point((int)Math.Floor(t.X), (int)Math.Floor(t.Y)), pressMode); return; }
            drawing = true;
            outline.Clear();
            outline.Add(t);
            if (Tool == "box") outline.Add(t);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (panFrom != null) { offset = new PointF(panStart.X + e.X - panFrom.Value.X, panStart.Y + e.Y - panFrom.Value.Y); Invalidate(); return; }
            ShowMode();
            if (!drawing) return;
            PointF t = ToTexture(e.Location);
            if (Tool == "box") outline[1] = t;
            else if (outline.Count == 0 || Math.Abs(outline[outline.Count - 1].X - t.X) + Math.Abs(outline[outline.Count - 1].Y - t.Y) > 0.5) outline.Add(t);
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            if (panFrom != null) { panFrom = null; ShowMode(); return; }
            if (!drawing) return;
            drawing = false;
            List<PointF> shape = outline.ToList();
            if (Tool == "box" && shape.Count == 2)
            {
                PointF a = shape[0], b = shape[1];
                shape = new List<PointF> { a, new PointF(b.X, a.Y), b, new PointF(a.X, b.Y) };
            }
            outline.Clear();
            Invalidate();
            if (Drawn != null) Drawn(shape, pressMode);
            ShowMode();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (image == null) { TextRenderer.DrawText(g, "No texture", Font, ClientRectangle, Theme.Muted); return; }
            double s = Zoom;
            PointF o = Origin;
            var r = new RectangleF(o.X, o.Y, (float)(width * s), (float)(height * s));
            g.InterpolationMode = s >= 2 ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(image, r);
            if (overlay != null) g.DrawImage(overlay, r);
            using (var pen = new Pen(Theme.Line)) g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
            if (outline.Count > 1)
            {
                var points = outline.Select(p => new PointF((float)(o.X + p.X * s), (float)(o.Y + p.Y * s))).ToList();
                if (Tool == "box") { PointF a = points[0], b = points[1]; points = new List<PointF> { a, new PointF(b.X, a.Y), b, new PointF(a.X, b.Y), a }; }
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var dark = new Pen(Color.Black, S(3))) g.DrawLines(dark, points.ToArray());
                using (var light = new Pen(Color.White, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawLines(light, points.ToArray());
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (image != null) image.Dispose(); if (overlay != null) overlay.Dispose(); }
            base.Dispose(disposing);
        }
    }

    // The selecting cursors: a crosshair, with + (adding), - (subtracting) or x (intersecting) beside it, as selection
    // tools show them; made once.
    static class SelectCursor
    {
        static readonly Dictionary<string, Cursor> made = new Dictionary<string, Cursor>();

        [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref IconInfo info);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr handle);
        struct IconInfo { public bool Icon; public int HotX, HotY; public IntPtr Mask, Color; }

        public static Cursor For(string mode)
        {
            Cursor c;
            if (made.TryGetValue(mode, out c)) return c;
            using (var b = new Bitmap(32, 32, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.None;
                    Action<Pen> cross = pen =>
                    {
                        g.DrawLine(pen, S(10), 0, S(10), S(7)); g.DrawLine(pen, S(10), S(13), S(10), S(20));
                        g.DrawLine(pen, 0, S(10), S(7), S(10)); g.DrawLine(pen, S(13), S(10), S(20), S(10));
                    };
                    using (var dark = new Pen(Color.Black, S(3))) cross(dark);
                    using (var light = new Pen(Color.White, 1)) cross(light);
                    if (mode != "replace")
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        using (var back = new SolidBrush(Color.FromArgb(230, 20, 20, 24))) g.FillEllipse(back, S(17), S(17), S(14), S(14));
                        using (var pen = new Pen(Color.White, S(2)))
                        {
                            if (mode == "add" || mode == "take") g.DrawLine(pen, S(20), S(24), S(28), S(24));
                            if (mode == "add") g.DrawLine(pen, S(24), S(20), S(24), S(28));
                            if (mode == "intersect") { g.DrawLine(pen, S(21), S(21), S(27), S(27)); g.DrawLine(pen, S(27), S(21), S(21), S(27)); }
                        }
                    }
                }
                IntPtr mask;
                using (var empty = new Bitmap(32, 32)) mask = empty.GetHbitmap();
                var info = new IconInfo { Icon = false, HotX = 10, HotY = 10, Color = b.GetHbitmap(Color.FromArgb(0, 0, 0, 0)), Mask = mask };
                IntPtr handle = CreateIconIndirect(ref info);
                DeleteObject(info.Color); DeleteObject(info.Mask);
                c = handle != IntPtr.Zero ? new Cursor(handle) : Cursors.Cross;
            }
            made[mode] = c;
            return c;
        }

        /// <summary>Whether a window message is Windows opening the window menu because Alt was let go alone.</summary>
        public static bool IsKeyMenu(Message m)
        {
            const int SysCommand = 0x0112, KeyMenu = 0xF100;
            return m.Msg == SysCommand && ((int)m.WParam & 0xFFF0) == KeyMenu && m.LParam == IntPtr.Zero;
        }
    }
}