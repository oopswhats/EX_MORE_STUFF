using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // Files docked for edits (user 2026-10-12: "dock file for edits?" after Add Mod From File): a package of the player's
    // that stays where it is and out of the game, off the character and stage lists, its card at the top of Advanced
    // while it's made ready to share (its color pictures, its code: edits go into the file itself). Kept in docked.json
    // beside the program; one whose file is gone leaves the list the next time it's read, as other content does.
    static class Docked
    {
        public const string Source = "docked";   // an Installed's Source for a docked file (it isn't installed)

        static string ListPath { get { return AppFolders.DataFile("docked.json"); } }

        /// <summary>The docked files still there that are packages, oldest first (Source "docked", Package the file).</summary>
        public static List<Installed> Load()
        {
            List<string> paths = Paths(), kept = paths.Where(File.Exists).ToList();
            if (kept.Count != paths.Count) Save(kept);   // a file gone: off the list
            var result = new List<Installed>();
            foreach (string path in kept)
            {
                // one that isn't a package any more stays listed, shown again once it is; a color pack's zip: each color
                foreach (Item item in Installer.Packages(path)) result.Add(new Installed { Item = item, Package = path, Source = Source });
            }
            return result;
        }

        public static bool Has(string path) { return Paths().Any(p => Same(p, path)); }

        public static void Add(string path)
        {
            var paths = Paths();
            if (paths.Any(p => Same(p, path))) return;
            paths.Add(Path.GetFullPath(path));
            Save(paths);
        }

        /// <summary>Off the list; the file itself stays where it is.</summary>
        public static void Remove(string path)
        {
            var paths = Paths();
            if (paths.RemoveAll(p => Same(p, path)) > 0) Save(paths);
        }

        static bool Same(string a, string b) { return string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase); }

        static List<string> Paths()
        {
            try
            {
                if (!File.Exists(ListPath)) return new List<string>();
                var root = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ListPath));
                object files;
                if (root == null || !root.TryGetValue("files", out files) || !(files is System.Collections.ArrayList)) return new List<string>();
                return ((System.Collections.ArrayList)files).OfType<string>().ToList();
            }
            catch (Exception) { return new List<string>(); }
        }

        static void Save(List<string> paths)
        {
            if (paths.Count == 0) { if (File.Exists(ListPath)) File.Delete(ListPath); return; }
            Directory.CreateDirectory(Path.GetDirectoryName(ListPath));
            SafeFile.WriteAllText(ListPath, new JavaScriptSerializer().Serialize(new Dictionary<string, object> { { "format", 1 }, { "files", paths } }), true);
        }
    }

    // A docked file at the top of Advanced: its picture, name, what it is, where the file is (a click shows it), its
    // code to change, Color pictures (a costume), and Remove (off the list; the file stays).
    class DockedRow : Clear
    {
        public Image Picture;
        public string Title, Kind, FilePath;
        public string CodeNote;       // its code isn't vacant or is taken on GameBanana (Seats.DockedNote), beside its kind
        public event Action Seen;     // once, when the card is first on screen (GameBanana's list is read then, not at the start)
        bool seen;
        bool Stage { get { return Kind == "Stage"; } }
        public readonly TextBox Code = new TextBox { AccessibleName = "Slot or stage code", BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Bold(11f),
                                                     CharacterCasing = CharacterCasing.Upper, TextAlign = HorizontalAlignment.Center };
        // (user 2026-10-21: "change "change" to "confirm" and "remove" to "remove docked file"", the unused stage code its own button)
        public readonly FlatButton Change = new FlatButton("Confirm"), Remove = new FlatButton("Remove docked file"), ColorPictures = new FlatButton("Color pictures") { Visible = false },
                                   Preview = new FlatButton("Preview in game") { Visible = false }, UnusedCode = new FlatButton("Get an unused stage code") { Visible = false };
        public readonly LinkLabel ShowFile = new LinkLabel { AutoSize = false, AutoEllipsis = true, BackColor = Color.Transparent, Font = Theme.Font(8.5f),
                                                         LinkColor = Theme.Muted, ActiveLinkColor = Theme.Text, LinkBehavior = LinkBehavior.HoverUnderline };
        // a stage's preview pictures (left, middle, right: PerfTest.StagePreview), under the card once there are some;
        // a click shows one full size (ShotClicked, its number)
        public readonly ShotThumb[] Thumbs = { new ShotThumb(), new ShotThumb(), new ShotThumb() };
        public event Action<int> ShotClicked;
        // right of the pictures: copies of them full size beside the zip (user 2026-11-18: "so i can use the images on gamebanana")
        public readonly FlatButton SavePictures = new FlatButton("Save pictures") { Visible = false };   // (where: its tooltip; a longer name didn't fit at 1000 wide)
        // taller (user 2026-10-21: "you can make the dock thing bigger vertically"): its name, kind and file across the top,
        // its buttons in a row along the bottom
        public static readonly int RowHeight = S(140), ShotsHeight = S(112), ThumbWidth = S(176), ThumbHeight = S(99);

        protected override string Spoken { get { return Title + ". " + Kind + ", docked for edits. " + (string.IsNullOrEmpty(CodeNote) ? "" : CodeNote + ". ") + FilePath; } }

        public DockedRow()
        {
            Clickable(AccessibleRole.ListItem);
            Controls.AddRange(new Control[] { Code, Change, Remove, ColorPictures, Preview, UnusedCode, ShowFile, SavePictures });
            SavePictures.Width = TextRenderer.MeasureText(SavePictures.Text, SavePictures.Font).Width + S(36);
            for (int i = 0; i < Thumbs.Length; i++)
            {
                int n = i;
                Thumbs[i].Visible = false;
                Thumbs[i].Click += (s, e) => { var clicked = ShotClicked; if (clicked != null) clicked(n); };
                Controls.Add(Thumbs[i]);
            }
            Code.KeyPress += (s, e) =>
            {
                if (char.IsControl(e.KeyChar)) return;
                bool ok = Stage ? char.IsLetterOrDigit(e.KeyChar) && e.KeyChar < 128 : char.IsDigit(e.KeyChar);
                if (!ok) e.Handled = true;
            };
            ShowFile.LinkClicked += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + FilePath + "\""); } catch (Exception) { } };
        }

        // a costume: its Color pictures button shows; a stage: Preview in game
        bool pictures, preview, unused;
        public bool CanMakePictures { set { pictures = value; ColorPictures.Visible = value; Arrange(); } }
        public bool CanPreview { set { preview = value; Preview.Visible = value; Arrange(); } }
        public bool CanGetCode { set { unused = value; UnusedCode.Visible = value; Arrange(); } }   // a stage: Get an unused stage code

        /// <summary>The preview's pictures (made small for the card), shown under it; the card is as tall as they need
        /// (the caller sizes it: RowHeight, plus ShotsHeight with pictures).</summary>
        public void SetShots(IList<Image> shots)
        {
            for (int i = 0; i < Thumbs.Length; i++)
            {
                Thumbs[i].Picture = i < shots.Count ? shots[i] : null;
                Thumbs[i].Visible = Thumbs[i].Picture != null;
            }
            SavePictures.Visible = shots.Count > 0;
            Arrange();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        void Arrange()
        {
            int h = RowHeight, y = h - S(14) - Change.Height;   // the button row; the pictures go under the card
            Remove.Location = new Point(Width - Remove.Width - S(14), y);
            Change.Location = new Point(Remove.Left - Change.Width - S(8), y);
            Code.Bounds = new Rectangle(Change.Left - S(74), y + (Change.Height - S(28)) / 2, S(64), S(28));
            int left = Code.Left - S(66) - S(12);   // left of the code box's label
            foreach (var shown in new[] { Tuple.Create(UnusedCode, unused), Tuple.Create(Preview, preview), Tuple.Create(ColorPictures, pictures) })
            {
                FlatButton b = shown.Item1;
                if (!shown.Item2) continue;   // (its own flag: Visible is false until the card shows)
                b.Location = new Point(left - b.Width, y);
                left = b.Left - S(8);
            }
            ShowFile.Bounds = new Rectangle(S(160), S(64), Math.Max(S(40), TextRight - S(160)), S(18));
            for (int i = 0; i < Thumbs.Length; i++) Thumbs[i].Bounds = new Rectangle(S(160) + i * (ThumbWidth + S(10)), h - S(2), ThumbWidth, ThumbHeight);
            SavePictures.Location = new Point(S(160) + Thumbs.Length * (ThumbWidth + S(10)) + S(6), h - S(2) + (ThumbHeight - SavePictures.Height) / 2);
            Invalidate();
        }

        int TextRight { get { return Width - S(14); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Smooth(g);
            using (var path = Theme.Rounded(new RectangleF(1, 1, Width - S(3), Height - S(3)), S(10)))
            {
                using (var fill = new SolidBrush(Theme.Card)) g.FillPath(fill, path);
                using (var pen = new Pen(Color.FromArgb(150, Theme.OwnBadge))) g.DrawPath(pen, path);
            }
            var picture = new RectangleF(S(10), S(10), S(136), RowHeight - S(20));
            using (var well = new SolidBrush(Theme.Well)) g.FillRectangle(well, picture);
            if (Picture != null) Theme.Fit(g, Picture, picture, false);
            int x = S(160), right = Math.Max(x + S(40), TextRight);
            Theme.Draw(g, Title, Theme.Bold(11f), Theme.Text, new Rectangle(x, S(14), right - x, S(24)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            string kind = Kind + "   ·   docked for edits";
            Theme.Draw(g, kind, Theme.Font(9f), Theme.Accent, new Rectangle(x, S(40), right - x, S(18)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (!string.IsNullOrEmpty(CodeNote))
            {
                int after = x + TextRenderer.MeasureText(kind, Theme.Font(9f)).Width + S(10);
                if (after < right) Theme.Draw(g, CodeNote, Theme.Bold(9f), Theme.Warning, new Rectangle(after, S(40), right - after, S(18)), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            if (!seen) { seen = true; var first = Seen; if (first != null && IsHandleCreated) BeginInvoke(first); }
            Theme.Draw(g, Stage ? "Code" : Kind == "Color" || Kind == "Colors" ? "Color" : "Slot", Theme.Font(9f), Theme.Muted, new Rectangle(Code.Left - S(60), Code.Top, S(54), Code.Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }

    // One of a stage preview's pictures on its card: a click shows it full size (ShotViewer).
    class ShotThumb : Clear
    {
        public Image Picture;
        bool hover;

        public ShotThumb() { Cursor = Cursors.Hand; Clickable(AccessibleRole.PushButton); AccessibleName = "Picture, full size"; }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            using (var well = new SolidBrush(Theme.Well)) e.Graphics.FillRectangle(well, ClientRectangle);
            if (Picture != null) Theme.Fit(e.Graphics, Picture, new RectangleF(0, 0, Width, Height), false);
            using (var pen = new Pen(hover ? Theme.Accent : Color.FromArgb(90, Theme.Muted))) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    // A stage preview's pictures full size (user 2026-10-14: "click it to see the full thing in the window of EXMS"):
    // fitted to the window; the arrows at its sides or the left and right keys go to the others; a click on the picture
    // or Esc closes it.
    // With `setPicture` (a docked stage's preview, user 2026-10-14), "Use as stage picture" at the bottom makes the shown
    // one its stage picture (true when done) and closes the viewer; the one that is already reads "This is the stage picture", greyed.
    class ShotViewer : Form
    {
        readonly IList<string> paths;
        int at;
        Image shown;
        static readonly int Side = S(64);   // the arrows' strips
        readonly Func<string, bool> setPicture;
        readonly FlatButton use = new FlatButton("Use as stage picture", true) { Visible = false };
        readonly string current;

        public ShotViewer(string title, IList<string> paths, int start, string current = null, Func<string, bool> setPicture = null)
        {
            this.paths = paths;
            this.current = current;
            this.setPicture = setPicture;
            if (setPicture != null)
            {
                use.Visible = true;
                use.Click += (s, e) => { if (this.setPicture(this.paths[at])) Close(); };   // set: the viewer closes (user 2026-10-14)
                Controls.Add(use);
            }
            at = start;
            Text = title;
            BackColor = Color.Black;
            DoubleBuffered = true;
            KeyPreview = true;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
            int width = Math.Min(area.Width * 85 / 100, S(1600));
            ClientSize = new Size(width, width * 9 / 16);
            Load(at);
        }

        new void Load(int i)
        {
            at = (i + paths.Count) % paths.Count;
            if (shown != null) shown.Dispose();
            try { shown = new Bitmap(new MemoryStream(File.ReadAllBytes(paths[at]))); }   // the file isn't kept open
            catch (Exception) { shown = null; }
            ShowUse();
            Invalidate();
        }

        // the button for the one shown: greyed when it's the stage picture already
        void ShowUse()
        {
            if (setPicture == null) return;
            bool already = current != null && string.Equals(Path.GetFullPath(current), Path.GetFullPath(paths[at]), StringComparison.OrdinalIgnoreCase);
            use.Text = already ? "This is the stage picture" : "Use as stage picture";
            use.Width = TextRenderer.MeasureText(use.Text, use.Font).Width + S(36);
            use.Enabled = !already;
            PlaceUse();
        }

        void PlaceUse() { use.Location = new Point((ClientSize.Width - use.Width) / 2, ClientSize.Height - use.Height - S(16)); }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override void OnResize(EventArgs e) { base.OnResize(e); PlaceUse(); Invalidate(); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            if (keys == Keys.Left) { Load(at - 1); return true; }
            if (keys == Keys.Right) { Load(at + 1); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (paths.Count > 1 && e.X < Side) Load(at - 1);
            else if (paths.Count > 1 && e.X > ClientSize.Width - Side) Load(at + 1);
            else Close();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Cursor = paths.Count > 1 && (e.X < Side || e.X > ClientSize.Width - Side) ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
            if (shown != null) Theme.Fit(g, shown, new RectangleF(0, 0, ClientSize.Width, ClientSize.Height), false);
            if (paths.Count < 2) return;
            // the arrows: a chevron on a dark round at each side
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            foreach (int side in new[] { -1, 1 })
            {
                float cx = side < 0 ? Side / 2f : ClientSize.Width - Side / 2f, cy = ClientSize.Height / 2f;
                using (var round = new SolidBrush(Color.FromArgb(140, 0, 0, 0))) g.FillEllipse(round, cx - S(22), cy - S(22), S(44), S(44));
                using (var pen = new Pen(Color.White, S(3f)) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round })
                    g.DrawLines(pen, new[] { new PointF(cx - S(4) * side, cy - S(9)), new PointF(cx + S(5) * side, cy), new PointF(cx - S(4) * side, cy + S(9)) });
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && shown != null) shown.Dispose();
            base.Dispose(disposing);
        }
    }

    // Add Mod From File's question once the files are picked (user 2026-10-12): into the game as before, or docked.
    class DockDialog : Form
    {
        public enum Choice { Cancel, Add, Dock }

        public Choice Picked { get; private set; }

        public DockDialog(IList<string> paths)
        {
            Text = "Add Mod From File";
            Font = Theme.Font(9f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            int width = S(560);
            string title = paths.Count == 1 ? "Dock " + Path.GetFileName(paths[0]) + " for edits?" : "Dock these " + paths.Count + " files for edits?";
            const string text = "Docked, it stays out of the game and off the character and stage lists. Its card waits at the top of Create while you " +
                                "make it ready to share: its color pictures and its code (Create > Uploading Guide says how). The file stays where it is and " +
                                "the edits go into it. Its card goes when you remove it, or when the file is gone the next time EX More Stuff opens.";
            int height = TextRenderer.MeasureText(text, Theme.Font(9.5f), new Size(width - S(44), 0), TextFormatFlags.WordBreak).Height + S(8);
            ClientSize = new Size(width, S(60) + height + S(66));
            var heading = new Label { Text = title, AutoSize = false, AutoEllipsis = true, BackColor = Color.Transparent, Font = Theme.Bold(13f), ForeColor = Theme.Text,
                                      Bounds = new Rectangle(S(22), S(18), width - S(44), S(30)) };
            var about = new Label { Text = text, AutoSize = false, BackColor = Color.Transparent, Font = Theme.Font(9.5f), ForeColor = Theme.Muted, Bounds = new Rectangle(S(22), S(54), width - S(44), height) };
            var add = new FlatButton("Add to the game", true);
            var dock = new FlatButton("Dock for edits");
            var cancel = new FlatButton("Cancel");
            int top = ClientSize.Height - S(54);
            add.Location = new Point(width - S(22) - add.Width, top);
            dock.Location = new Point(add.Left - S(10) - dock.Width, top);
            cancel.Location = new Point(dock.Left - S(10) - cancel.Width, top);
            add.Click += (s, e) => { Picked = Choice.Add; DialogResult = DialogResult.OK; };
            dock.Click += (s, e) => { Picked = Choice.Dock; DialogResult = DialogResult.OK; };
            cancel.Click += (s, e) => { Picked = Choice.Cancel; DialogResult = DialogResult.Cancel; };
            Controls.AddRange(new Control[] { heading, about, cancel, dock, add });
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Picked = Choice.Cancel; DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
