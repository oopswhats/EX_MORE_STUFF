using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // A color picker in the app's colors (user 2026-10-25: "We need a color picker at least so we don't have to manually
    // enter colors"): a square of saturation (across) and brightness (up) for the hue picked on the bar beside it, the
    // color before and now, and its hex. Changing says each color as it's picked, so what it's for shows it at once;
    // Cancel (or Escape) means the color it opened with.
    class ColorPicker : Form
    {
        static readonly int Square = S(240), Bar = S(22), Gap = S(12), Pad = S(18);
        double hue, saturation, value;
        readonly Color before;
        readonly PictureBox square = new PictureBox(), bar = new PictureBox();
        readonly Panel was = new Panel(), now = new Panel();
        readonly TextBox hex = new TextBox { AccessibleName = "Color, hex", BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(10.5f), CharacterCasing = CharacterCasing.Upper, MaxLength = 7 };
        readonly FlatButton ok = new FlatButton("OK", true), cancel = new FlatButton("Cancel");
        bool typing;

        /// <summary>Each color as it's picked (not after Cancel: then the one it opened with, once).</summary>
        public event Action<Color> Changing;

        public Color Color { get { return FromHsv(hue, saturation, value); } }

        public ColorPicker(Color start, string title)
        {
            before = start;
            ToHsv(start, out hue, out saturation, out value);
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedToolWindow;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            BackColor = Theme.Base;   // (Theme.Card is see-through: a window can't take it)
            ForeColor = Theme.Text;
            Font = Theme.Font(9.5f);
            ClientSize = new Size(Pad + Square + Gap + Bar + Gap + S(120) + Pad, Pad + Square + Gap + S(40) + Pad);
            KeyPreview = true;

            square.Bounds = new Rectangle(Pad, Pad, Square, Square);
            bar.Bounds = new Rectangle(square.Right + Gap, Pad, Bar, Square);
            square.Cursor = bar.Cursor = Cursors.Cross;
            int x = bar.Right + Gap;
            var wasLabel = Label("Before", x, Pad);
            was.Bounds = new Rectangle(x, Pad + S(22), S(120), S(44));
            var nowLabel = Label("Now", x, was.Bottom + S(8));
            now.Bounds = new Rectangle(x, nowLabel.Bottom, S(120), S(44));
            was.BackColor = before;
            was.Cursor = Cursors.Hand;
            was.Click += (s, e) => { ToHsv(before, out hue, out saturation, out value); Picked(); };
            new ToolTip().SetToolTip(was, "Back to the color it had");
            var hexLabel = Label("Hex", x, now.Bottom + S(8));
            hex.Bounds = new Rectangle(x, hexLabel.Bottom, S(120), S(28));
            hex.TextChanged += (s, e) => Typed();
            ok.Bounds = new Rectangle(ClientSize.Width - Pad - S(100), ClientSize.Height - Pad - S(40), S(100), S(40));
            cancel.Bounds = new Rectangle(ok.Left - S(8) - S(100), ok.Top, S(100), S(40));
            ok.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            FormClosed += (s, e) => { if (DialogResult != DialogResult.OK && Changing != null) Changing(before); };
            Controls.AddRange(new Control[] { square, bar, wasLabel, was, nowLabel, now, hexLabel, hex, ok, cancel });

            MouseEventHandler onSquare = (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                saturation = Clamp(e.X / (double)(Square - 1));
                value = Clamp(1 - e.Y / (double)(Square - 1));
                Picked();
            };
            square.MouseDown += onSquare; square.MouseMove += onSquare;
            MouseEventHandler onBar = (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                hue = Clamp(e.Y / (double)(Square - 1)) * 359.999;
                DrawSquare();
                Picked();
            };
            bar.MouseDown += onBar; bar.MouseMove += onBar;
            square.Paint += (s, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                float px = (float)(saturation * (Square - 1)), py = (float)((1 - value) * (Square - 1));
                using (var pen = new Pen(value > 0.5 && saturation < 0.5 ? Color.Black : Color.White, S(2))) e.Graphics.DrawEllipse(pen, px - S(6), py - S(6), S(12), S(12));
            };
            bar.Paint += (s, e) =>
            {
                float py = (float)(hue / 360 * (Square - 1));
                using (var pen = new Pen(Color.White, S(2))) e.Graphics.DrawRectangle(pen, 1, py - S(3), Bar - S(3), S(6));
            };
            DrawBar();
            DrawSquare();
            Picked();
        }

        /// <summary>Opens beside `near` (a control on the window it belongs to) and returns whether a color was kept.</summary>
        public bool Pick(Control near)
        {
            Point at = near.PointToScreen(new Point(near.Width + S(8), 0));
            Rectangle screen = Screen.FromControl(near).WorkingArea;
            Size size = SizeFromClientSize(ClientSize);
            Location = new Point(Math.Max(screen.Left, Math.Min(at.X, screen.Right - size.Width)), Math.Max(screen.Top, Math.Min(at.Y, screen.Bottom - size.Height)));
            return ShowDialog(near.FindForm()) == DialogResult.OK;
        }

        static Label Label(string text, int x, int y)
        {
            return new Label { Text = text, Bounds = new Rectangle(x, y, S(120), S(22)), ForeColor = Theme.Muted, BackColor = Color.Transparent, Font = Theme.Font(9.5f) };
        }

        static double Clamp(double v) { return v < 0 ? 0 : v > 1 ? 1 : v; }

        void Picked()
        {
            now.BackColor = Color;
            if (!typing) hex.Text = "#" + Color.R.ToString("X2") + Color.G.ToString("X2") + Color.B.ToString("X2");
            square.Invalidate(); bar.Invalidate();
            if (Changing != null) Changing(Color);
        }

        void Typed()
        {
            string t = hex.Text.Trim().TrimStart('#');
            int rgb;
            if (t.Length != 6 || !int.TryParse(t, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb)) return;
            Color c = Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
            if (c.ToArgb() == Color.ToArgb()) return;
            ToHsv(c, out hue, out saturation, out value);
            typing = true;
            DrawSquare();
            Picked();
            typing = false;
        }

        void DrawSquare()
        {
            var px = new int[Square * Square];
            for (int y = 0; y < Square; y++)
                for (int x = 0; x < Square; x++)
                    px[y * Square + x] = FromHsv(hue, x / (double)(Square - 1), 1 - y / (double)(Square - 1)).ToArgb();
            Set(square, Square, Square, px);
        }

        void DrawBar()
        {
            var px = new int[Bar * Square];
            for (int y = 0; y < Square; y++)
            {
                int c = FromHsv(y / (double)(Square - 1) * 359.999, 1, 1).ToArgb();
                for (int x = 0; x < Bar; x++) px[y * Bar + x] = c;
            }
            Set(bar, Bar, Square, px);
        }

        static void Set(PictureBox box, int w, int h, int[] px)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, data.Scan0 + y * data.Stride, w);
            b.UnlockBits(data);
            Image old = box.Image;
            box.Image = b;
            if (old != null) old.Dispose();
        }

        public static void ToHsv(Color c, out double h, out double s, out double v)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            v = max;
            s = max > 0 ? (max - min) / max : 0;
            h = 0;
            if (max > min)
            {
                double d = max - min;
                h = (max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d) * 60;
                if (h < 0) h += 360;
            }
        }

        public static Color FromHsv(double h, double s, double v)
        {
            double c = v * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = v - c, r, g, b;
            if (h < 60) { r = c; g = x; b = 0; } else if (h < 120) { r = x; g = c; b = 0; } else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; } else if (h < 300) { r = x; g = 0; b = c; } else { r = c; g = 0; b = x; }
            Func<double, int> to = d => (int)Math.Max(0, Math.Min(255, Math.Round((d + m) * 255)));
            return Color.FromArgb(to(r), to(g), to(b));
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keys == Keys.Enter) { DialogResult = DialogResult.OK; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { if (square.Image != null) square.Image.Dispose(); if (bar.Image != null) bar.Image.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
