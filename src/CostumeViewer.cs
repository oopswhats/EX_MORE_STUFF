using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // A costume's renders (user 2026-10-23: "just the renders per costume with the renderer we made (pose/rotation/frame)"):
    // Costume creation's View... draws it (CostumeRender) in any color, any frame of any of the fighter's animations, turned
    // and on either side, and saves the picture. Character select's look (the fighting stance, frame 0, 1P, turned 90
    // degrees) is where it starts. Drawing runs off the window's thread, one picture at a time; what was asked meanwhile is
    // drawn after (only the last). While a slider moves or the picture is dragged, a quick look (CostumeRender's quick:
    // half size, one sample a pixel); the full picture once nothing has moved for Settle ms. Colors 11 and 12 (color 1 in
    // the game's two styles) are here only: they are no package's (PerfTest.ColorCount).
    // With a costume to edit (CostumeEdit; user 2026-10-25: "colors and materials in the View window first"), Colors and
    // Materials tabs change the color picked: its textures recolored, exported or replaced, another color copied in, its
    // materials' parameters set. The picture shows each change at once; Save puts them into the costume's package.
    partial class CostumeViewer : Form
    {
        const int DrawWidth = 600, DrawHeight = 800, Settle = 250;
        static readonly int Inset = S(22), Inner = S(336);
        readonly string game, stem, title;
        readonly Func<CostumeRender.Costume> open;
        readonly CostumeEdit edit;   // null: only viewing
        CostumeRender.Costume costume;
        List<KeyValuePair<string, int>> animations = new List<KeyValuePair<string, int>>();

        readonly PictureBox picture = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Well };
        readonly Label info = new Label { AutoSize = false, BackColor = Theme.Well, ForeColor = Theme.Muted, Font = Theme.Font(9f) };
        readonly FlatButton[] colorButtons = new FlatButton[CostumeRender.Colors];
        readonly ComboBox stance = Combo("Stance");
        // (turn: the arrow keys turn the fighter as dragging across the picture does)
        readonly ValueSlider frame = new ValueSlider { AccessibleName = "Pose frame" }, turn = new ValueSlider { Maximum = 359, Step = 5, AccessibleName = "Turn the fighter, degrees" };
        readonly Label frameText = Small(""), turnText = Small("");
        readonly FlatButton side1 = new FlatButton("1P"), side2 = new FlatButton("2P");
        readonly FlatButton reset = new FlatButton("Back to character select's look"), save = new FlatButton("Save picture...", true), saveAll = new FlatButton("Save all 12 colors...");

        // the tabs (with a costume to edit) and their pages
        readonly FlatButton poseTab = new FlatButton("Pose"), colorsTab = new FlatButton("Colors"), materialsTab = new FlatButton("Materials");
        readonly Panel posePage = Page(), colorsPage = Page(), materialsPage = Page();
        readonly FlatButton saveEdits = new FlatButton("Save changes", true), undoEdits = new FlatButton("Undo this color's changes");
        readonly Label editNote = Small("");
        // Colors
        readonly FlatButton allTextures = new FlatButton("All textures"), turnTo = new FlatButton("Turn to a color...", true);
        readonly Panel thumbs = new Panel { BackColor = Color.Transparent };
        readonly Label textureInfo = Small("");
        readonly ValueSlider hue = new ValueSlider { Maximum = 360, Step = 5, AccessibleName = "Hue" }, saturation = new ValueSlider { Maximum = 200, Step = 5, AccessibleName = "Saturation" },
                             brightness = new ValueSlider { Maximum = 200, Step = 5, AccessibleName = "Brightness" };
        readonly Label hueText = Small(""), saturationText = Small(""), brightnessText = Small("");
        readonly FlatButton exportTexture = new FlatButton("Export..."), replaceTexture = new FlatButton("Replace..."), copyColor = new FlatButton("Copy in"), pickArea = new FlatButton("Pick an area...");
        TextureAreas areas;   // part of a texture picked (made when first opened), beside the fighter
        Splitter areaSplit;
        Panel leftPane;
        readonly ComboBox copyFrom = Combo("Copy from color");
        // Materials
        readonly ComboBox materialBox = Combo("Material");
        readonly Label shaderText = Small("");
        readonly Panel parameters = new Panel { AutoScroll = true, BackColor = Theme.Card };

        int color = 1, texture = -1;   // texture: the one picked in Colors, -1 all
        bool mirror = true, busy, saving, closed, loading = true, quiet, recoloring, recolorAgain;
        bool? pending;   // asked while drawing: the full picture (true) or a quick look (false), drawn after
        readonly Timer settle = new Timer { Interval = Settle };   // the full picture after a quick look
        byte[] recolorFrom;   // the color's .col.emb as it was when the sliders left the middle
        string posed;   // the pose the costume has: animation, frame, side
        int dragX = -1, dragTurn;
        Point downAt;
        string pressMode = "replace";   // Shift, Alt as the button went down (a click on the fighter)
        CostumeRender.Pick shownPick;   // what each pixel of the picture shown shows
        string page = "pose";
        readonly Panel side = new Panel { Dock = DockStyle.Right, Width = S(380), BackColor = Theme.Card };

        /// <summary>Whether changes were saved into the costume's package (the caller shows it again).</summary>
        public bool Saved { get; private set; }

        /// <summary>Whether Check and save put the studio costume in the game (the main window reads its lists again).</summary>
        public bool PutIn { get; private set; }

        public CostumeViewer(string game, string stem, string title, Func<CostumeRender.Costume> open, CostumeEdit edit = null)
        {
            this.game = game; this.stem = stem; this.title = title; this.edit = edit;
            this.open = edit != null ? edit.Open : open;
            Text = edit != null ? title + " - View and edit" : title;
            Font = Theme.Font(9f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            ClientSize = new Size(S(1160), S(860));
            MinimumSize = new Size(S(900), S(780));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;

            var panel = side;
            var left = leftPane = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Well };
            picture.Dock = DockStyle.Fill;
            info.Dock = DockStyle.Bottom;
            info.Height = S(30);
            info.Padding = new Padding(S(14), 0, 0, S(8));
            left.Controls.Add(picture);
            left.Controls.Add(info);

            int y = S(22), x = Inset, w = Inner;
            panel.Controls.Add(Small("Color", x, y)); y += S(24);
            int cell = (w - 5 * S(6)) / 6;
            for (int i = 0; i < colorButtons.Length; i++)
            {
                int c = i + 1;
                var b = new FlatButton(c.ToString()) { Size = new Size(cell, S(40)), Location = new Point(x + i % 6 * (cell + S(6)), y + i / 6 * S(46)) };
                b.Click += (s, e) => { if (c == color) return; Commit(); color = c; Changed(); ShowColor(); };
                colorButtons[i] = b;
                panel.Controls.Add(b);
            }
            y += 2 * S(46) + S(8);
            if (edit != null)
            {
                int tab = (w - S(18)) / 4;
                poseTab.Bounds = new Rectangle(x, y, tab, S(34));
                partsTab.Bounds = new Rectangle(x + tab + S(6), y, tab, S(34));
                colorsTab.Bounds = new Rectangle(x + 2 * (tab + S(6)), y, tab, S(34));
                materialsTab.Bounds = new Rectangle(x + 3 * (tab + S(6)), y, w - 3 * (tab + S(6)), S(34));
                poseTab.Click += (s, e) => ShowPage("pose");
                partsTab.Click += (s, e) => ShowPage("parts");
                colorsTab.Click += (s, e) => ShowPage("colors");
                materialsTab.Click += (s, e) => ShowPage("materials");
                panel.Controls.AddRange(new Control[] { poseTab, partsTab, colorsTab, materialsTab });
                y += S(44);
            }
            int top = y;
            foreach (Panel p in new[] { posePage, colorsPage, materialsPage, partsPage }) panel.Controls.Add(p);
            BuildPose();
            if (edit != null) { BuildColors(); BuildMaterials(); BuildParts(); }
            foreach (FlatButton b in new[] { saveEdits, undoEdits }) { b.Size = new Size(w, S(40)); panel.Controls.Add(b); }
            editNote.Size = new Size(w, S(40));
            panel.Controls.Add(editNote);
            saveEdits.Click += async (s, e) => { if (edit != null && edit.Changed().Count > 0) await SaveEdits(); else Close(); };   // nothing left to save: Close
            undoEdits.Click += (s, e) => { Commit(); edit.Undo(Own); Changed(); ShowColor(); };
            panel.Layout += (s, e) =>
            {
                int bottom = panel.ClientSize.Height - S(22);
                saveEdits.Location = new Point(x, bottom - S(40));
                undoEdits.Location = new Point(x, saveEdits.Top - S(48));
                editNote.Location = new Point(x, undoEdits.Top - S(44));
                int end = page == "pose" ? panel.ClientSize.Height : editNote.Top - S(4);
                foreach (Panel p in new[] { posePage, colorsPage, materialsPage, partsPage }) p.Bounds = new Rectangle(0, top, panel.Width, Math.Max(0, end - top));
            };

            // dragging across the picture turns the fighter; on Colors and Materials a click (no drag) picks what's there
            picture.Cursor = Cursors.SizeWE;
            settle.Tick += (s, e) => { settle.Stop(); Ask(true); };
            picture.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left && turn.Enabled) { dragX = e.X; dragTurn = turn.Value; downAt = e.Location; pressMode = TextureAreas.ModeFor(ModifierKeys, areas != null ? areas.ButtonMode : null); } };
            picture.MouseUp += (s, e) =>
            {
                bool click = dragX >= 0 && Math.Abs(e.X - downAt.X) + Math.Abs(e.Y - downAt.Y) < S(5);
                dragX = -1;
                if (click) { turn.Value = dragTurn; PickOnFighter(e.Location, pressMode); }
            };
            picture.MouseMove += (s, e) => PickCursor();
            KeyPreview = true;
            KeyDown += (s, e) => { PickCursor(); if (areas != null) areas.ShowMode(); };
            KeyUp += (s, e) => { PickCursor(); if (areas != null) areas.ShowMode(); };
            picture.MouseMove += (s, e) => { if (dragX >= 0) turn.Value = ((dragTurn - (e.X - dragX) / S(2)) % 360 + 360) % 360; };

            Controls.Add(left);
            Controls.Add(panel);
            Shown += async (s, e) => await Open();
            FormClosing += (s, e) => e.Cancel = !MayClose();
            ShowPage("pose");
            Sync();
        }

        static Label Small(string text, int x = 0, int y = 0)
        {
            return new Label { Text = text, AutoSize = false, Bounds = new Rectangle(x, y, S(200), S(22)), BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.Font(9.5f) };
        }

        static Panel Page() { return new Panel { BackColor = Theme.Card }; }

        // a drop-down list in the app's colors, the box and its list
        static ComboBox Combo(string name)
        {
            var box = new ComboBox { AccessibleName = name, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Button, ForeColor = Theme.Text, Font = Theme.Font(10f), DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(24) };
            box.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool lit = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var back = new SolidBrush(lit ? Theme.ButtonHover : Theme.Button)) e.Graphics.FillRectangle(back, e.Bounds);
                TextRenderer.DrawText(e.Graphics, box.Items[e.Index].ToString(), box.Font, Rectangle.Inflate(e.Bounds, -S(6), 0), box.Enabled ? Theme.Text : Theme.Muted,
                                      TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            return box;
        }

        void BuildPose()
        {
            int y = 0, x = Inset, w = Inner;
            posePage.Controls.Add(Small("Stance", x, y)); y += S(24);
            stance.Bounds = new Rectangle(x, y, w, S(30));
            stance.SelectedIndexChanged += (s, e) =>
            {
                if (loading) return;
                loading = true;   // the frame back to 0 with it: one full picture, no quick look first
                frame.Maximum = Math.Max(0, Frames(stance.SelectedIndex) - 1); frame.Value = 0;
                loading = false;
                Changed();
            };
            posePage.Controls.Add(stance); y += S(46);
            posePage.Controls.Add(Small("Frame", x, y));
            frameText.Bounds = new Rectangle(x + w - S(160), y, S(160), S(22)); frameText.TextAlign = ContentAlignment.TopRight;
            posePage.Controls.Add(frameText); y += S(24);
            frame.Bounds = new Rectangle(x, y, w, S(28));
            frame.ValueChanged += Moved;
            posePage.Controls.Add(frame); y += S(44);
            posePage.Controls.Add(Small("Turn", x, y));
            turnText.Bounds = new Rectangle(x + w - S(220), y, S(220), S(22)); turnText.TextAlign = ContentAlignment.TopRight;
            posePage.Controls.Add(turnText); y += S(24);
            turn.Bounds = new Rectangle(x, y, w, S(28));
            turn.Value = (int)CostumeRender.YawDegrees;
            turn.ValueChanged += Moved;
            posePage.Controls.Add(turn); y += S(44);
            posePage.Controls.Add(Small("Side", x, y)); y += S(24);
            side1.Bounds = new Rectangle(x, y, (w - S(6)) / 2, S(40));
            side2.Bounds = new Rectangle(x + (w - S(6)) / 2 + S(6), y, (w - S(6)) / 2, S(40));
            side1.Click += (s, e) => { mirror = true; Changed(); };
            side2.Click += (s, e) => { mirror = false; Changed(); };
            posePage.Controls.Add(side1); posePage.Controls.Add(side2);
            foreach (FlatButton b in new[] { saveAll, save, reset }) { b.Size = new Size(w, S(40)); posePage.Controls.Add(b); }
            posePage.Layout += (s, e) =>
            {
                saveAll.Location = new Point(x, posePage.ClientSize.Height - S(22) - S(40));
                save.Location = new Point(x, saveAll.Top - S(48));
                reset.Location = new Point(x, save.Top - S(56));
            };
            reset.Click += (s, e) =>
            {
                loading = true;
                if (stance.Items.Count > 0) stance.SelectedIndex = 0;
                frame.Maximum = Math.Max(0, Frames(0) - 1);
                frame.Value = 0; turn.Value = (int)CostumeRender.YawDegrees; mirror = true;
                loading = false;
                Changed();
            };
            save.Click += (s, e) => SavePicture();
            saveAll.Click += (s, e) => SaveAll();
        }

        // ---- Colors: the textures of the color picked ----

        void BuildColors()
        {
            int y = 0, x = Inset, w = Inner;
            turnTo.Bounds = new Rectangle(x, y, w - S(126), S(32));
            turnTo.Click += (s, e) => TurnToColor();
            new ToolTip().SetToolTip(turnTo, "Pick the color the texture picked (or all of them) should turn to: the sliders follow");
            colorsPage.Controls.Add(turnTo);
            allTextures.Bounds = new Rectangle(x + w - S(120), y, S(120), S(32));
            allTextures.Click += (s, e) => { Commit(); texture = -1; ShowTextures(); };
            colorsPage.Controls.Add(allTextures); y += S(40);
            thumbs.Bounds = new Rectangle(x, y, w, 2 * S(68));
            colorsPage.Controls.Add(thumbs); y += 2 * S(68) + S(4);
            textureInfo.Bounds = new Rectangle(x, y, w, S(22));
            colorsPage.Controls.Add(textureInfo); y += S(28);
            foreach (var row in new[] { Tuple.Create("Hue", hue, hueText), Tuple.Create("Saturation", saturation, saturationText), Tuple.Create("Brightness", brightness, brightnessText) })
            {
                colorsPage.Controls.Add(Small(row.Item1, x, y));
                row.Item3.Bounds = new Rectangle(x + w - S(160), y, S(160), S(22)); row.Item3.TextAlign = ContentAlignment.TopRight;
                colorsPage.Controls.Add(row.Item3); y += S(24);
                row.Item2.Bounds = new Rectangle(x, y, w, S(28));
                row.Item2.ValueChanged += Recolor;
                colorsPage.Controls.Add(row.Item2); y += S(38);
            }
            Neutral();
            tips.SetToolTip(hue, "Turns every color of the texture (or the area picked) around the color wheel: red toward yellow, green, blue ...");
            tips.SetToolTip(saturation, "How colorful: lower toward gray, higher more vivid");
            tips.SetToolTip(brightness, "Lighter or darker, the shading in the texture kept");
            tips.SetToolTip(allTextures, "The sliders change every texture of this color at once (click a texture above for one only)");
            tips.SetToolTip(thumbs, "This color's textures: click one to change only it. The alpha (the tint mask the materials use) is left as it is");
            tips.SetToolTip(copyColor, "This color's textures and materials become the other color's, to start from");
            int third = (w - S(12)) / 3;
            pickArea.Bounds = new Rectangle(x, y, third, S(36));
            exportTexture.Bounds = new Rectangle(x + third + S(6), y, third, S(36));
            replaceTexture.Bounds = new Rectangle(x + 2 * (third + S(6)), y, w - 2 * (third + S(6)), S(36));
            pickArea.Click += (s, e) => OpenAreas();
            new ToolTip().SetToolTip(pickArea, "Pick part of the texture (magic wand, lasso, rectangle): the sliders and Turn to a color change only it");
            exportTexture.Click += (s, e) => ExportTexture();
            replaceTexture.Click += (s, e) => ReplaceTexture();
            colorsPage.Controls.Add(pickArea); colorsPage.Controls.Add(exportTexture); colorsPage.Controls.Add(replaceTexture); y += S(48);
            var startFrom = Small("Start from another color (its textures and materials)", x, y);
            startFrom.Width = w;
            colorsPage.Controls.Add(startFrom); y += S(24);
            copyFrom.Bounds = new Rectangle(x, y, w - S(110), S(30));
            copyColor.Bounds = new Rectangle(x + w - S(100), y - S(2), S(100), S(34));
            copyColor.Click += (s, e) => CopyColor();
            colorsPage.Controls.Add(copyFrom); colorsPage.Controls.Add(copyColor);
        }

        // the sliders back in the middle (no change), without recoloring
        void Neutral()
        {
            quiet = true;
            hue.Value = 180; saturation.Value = 100; brightness.Value = 100;
            quiet = false;
            SyncSliders();
        }

        void SyncSliders()
        {
            hueText.Text = (hue.Value - 180 > 0 ? "+" : "") + (hue.Value - 180) + "°";
            saturationText.Text = saturation.Value + "%";
            brightnessText.Text = brightness.Value + "%";
        }

        bool AtRest { get { return hue.Value == 180 && saturation.Value == 100 && brightness.Value == 100; } }

        // what the sliders did kept as it is: the next move starts from there
        void Commit() { recolorFrom = null; if (edit != null && colorsPage.Controls.Count > 0) Neutral(); }

        bool Editable { get { return edit != null && costume != null && edit.Col(Own) != null; } }

        // the color whose files the edits change: colors 11 and 12 have none, the game draws color 1's in its two styles
        // (CostumeRender: 11 with a dark rim, 12 in ink), so with them picked the edits are color 1's, seen in that style
        int Own { get { return color > 10 ? 1 : color; } }

        string Style { get { return color == 11 ? "with a dark rim" : "in ink hatching"; } }

        // the sliders' recoloring, from the color as it was when they left the middle; one at a time, the last asked after
        void Recolor()
        {
            SyncSliders();
            if (quiet || !Editable) return;
            if (recolorFrom == null) { if (AtRest) return; recolorFrom = edit.Col(Own); }
            if (recoloring) { recolorAgain = true; return; }
            recoloring = true;
            byte[] from = recolorFrom;
            int c = Own, which = texture;
            byte[] area = which >= 0 && areas != null ? areas.Area(AreaKey) : null;   // part of the texture picked: only it
            double h = hue.Value - 180, s = saturation.Value / 100.0, b = brightness.Value / 100.0;
            info.ForeColor = Theme.Muted;
            info.Text = "Recoloring...";
            Task.Run(() =>
            {
                byte[] col = from;
                var textures = CostumeEdit.Textures(from);
                for (int i = 0; i < textures.Count; i++)
                    if (which < 0 || which == i) col = CostumeEdit.WithTexture(col, i, CostumeEdit.Recolored(textures[i], h, s, b, which == i ? area : null));
                return col;
            }).ContinueWith(t => OnWindow(() =>
            {
                recoloring = false;
                try
                {
                    if (t.Exception != null) throw t.Exception.GetBaseException();
                    if (c == Own && recolorFrom == from) { edit.SetCol(c, t.Result); ShowTextures(); Moved(); }   // a quick look while the sliders move
                }
                catch (Exception ex) { info.ForeColor = Theme.Warning; info.Text = "It couldn't be recolored: " + ex.Message; }
                if (recolorAgain) { recolorAgain = false; Recolor(); }
            }));
        }

        // the texture picked, by color: the area picked on it (TextureAreas) is its own
        string AreaKey { get { return Own + "/" + texture; } }

        // The texture picked (TextureAreas) beside the fighter in this window (user 2026-10-26: one window, not two), the
        // window made wider for it when the screen has room; picking on it recolors again with the sliders as they are, so
        // the area can be picked after the color too. Done (or leaving Colors) hides it: the whole texture again.
        void OpenAreas()
        {
            if (!Editable || texture < 0) return;
            if (areas == null)
            {
                areas = new TextureAreas { Dock = DockStyle.Right, Visible = false };
                areaSplit = new Splitter { Dock = DockStyle.Right, Width = S(6), BackColor = Theme.Base, Visible = false, MinSize = S(320), MinExtra = S(320) };
                areas.AreaChanged += () =>
                {
                    if (recolorFrom != null) Recolor();   // the sliders' change, on the new area
                    ShowTextures();
                };
                areas.Closing += CloseAreas;
                leftPane.Controls.Add(areaSplit);
                leftPane.Controls.Add(areas);
                picture.BringToFront();   // docked last: what's left of the pane
            }
            BindAreas();
            if (!areas.Visible)
            {
                Rectangle screen = Screen.FromControl(this).WorkingArea;
                int wide = Math.Min(screen.Width, S(1640));
                if (Width < wide)
                {
                    int grow = wide - Width;
                    Bounds = new Rectangle(Math.Max(screen.Left, Math.Min(Left - grow / 2, screen.Right - wide)), Top, wide, Height);
                }
                areas.Width = Math.Max(S(420), (leftPane.ClientSize.Width - S(6)) * 11 / 20);
                areas.Visible = areaSplit.Visible = true;
                ShowTextures();
            }
        }

        void CloseAreas()
        {
            if (areas == null || !areas.Visible) return;
            areas.Visible = areaSplit.Visible = false;
            if (recolorFrom != null) Recolor();   // the sliders' change, on the whole texture again
            ShowTextures();
        }

        void BindAreas()
        {
            int c = Own, t = texture;
            areas.Bind(AreaKey, "color " + c + ", texture " + (t + 1), () => { var all = CostumeEdit.Textures(edit.Col(c)); return t < all.Count ? all[t] : null; });
        }

        // Pose: the turning cursor; Colors: the selecting one for the keys held (Shift adds ...); Materials: a hand
        void PickCursor()
        {
            if (dragX >= 0) return;
            picture.Cursor = edit == null || page == "pose" ? Cursors.SizeWE : page == "materials" || page == "parts" ? Cursors.Cross   // a picker: the Material box and the Parts list are its keyboard route
                           : SelectCursor.For(TextureAreas.ModeFor(ModifierKeys, areas != null ? areas.ButtonMode : null));
        }

        // Alt let go alone opens the window menu in Windows; here Alt is for subtracting
        protected override void WndProc(ref Message m)
        {
            if (edit != null && SelectCursor.IsKeyMenu(m)) return;
            base.WndProc(ref m);
        }

        // on the window's thread (the window still open)
        void OnWindow(Action action)
        {
            if (IsDisposed || Disposing) return;
            if (InvokeRequired) { try { BeginInvoke(action); } catch (ObjectDisposedException) { } catch (InvalidOperationException) { } }
            else action();
        }

        // A color picked for the texture picked (or all): its main color (CostumeEdit.MainColor) is where the picker starts,
        // and what's picked sets the sliders, the hue turned from that main color's to the picked one's and saturation and
        // brightness by as much; drawn as it's picked. Cancel puts the color back as it was.
        void TurnToColor()
        {
            if (!Editable) return;
            Commit();
            byte[] col = edit.Col(Own);
            var textures = CostumeEdit.Textures(col).Where((t, i) => texture < 0 || texture == i).ToList();
            double h0, s0, v0;
            if (!CostumeEdit.MainColor(textures, out h0, out s0, out v0, texture >= 0 && areas != null ? areas.Area(AreaKey) : null))
            {
                info.ForeColor = Theme.Warning;
                info.Text = (texture < 0 ? "These textures are" : "This texture is") + " all but gray: turning the hue can't color it. Replace it with a colored one instead";
                return;
            }
            bool kept;
            using (var picker = new ColorPicker(ColorPicker.FromHsv(h0, s0, v0), "Turn " + (texture < 0 ? "color " + Own + "'s textures" : "texture " + (texture + 1)) + " to"))
            {
                picker.Changing += c =>
                {
                    double h, s, v;
                    ColorPicker.ToHsv(c, out h, out s, out v);
                    quiet = true;
                    hue.Value = 180 + (int)Math.Round(((h - h0) % 360 + 540) % 360 - 180);
                    saturation.Value = (int)Math.Round(Math.Min(2, s / Math.Max(0.01, s0)) * 100);
                    brightness.Value = (int)Math.Round(Math.Min(2, v / Math.Max(0.01, v0)) * 100);
                    quiet = false;
                    Recolor();
                };
                kept = picker.Pick(turnTo);
            }
            if (kept) return;
            if (recolorFrom != null) edit.SetCol(Own, recolorFrom);
            Commit();
            ShowTextures();
            Changed();
        }

        // the color's textures as small pictures; a click picks one (framed), All textures picks them all
        void ShowTextures()
        {
            foreach (Control c in thumbs.Controls.Cast<Control>().ToList()) { var p = c as PictureBox; if (p != null && p.Image != null) p.Image.Dispose(); c.Dispose(); }
            thumbs.Controls.Clear();
            var textures = Editable ? CostumeEdit.Textures(edit.Col(Own)) : new List<byte[]>();
            if (texture >= textures.Count) texture = -1;
            int size = S(62);
            for (int i = 0; i < textures.Count && i < 10; i++)
            {
                int n = i;
                Bitmap full = CostumeEdit.Picture(textures[i], true);
                Bitmap small = null;
                if (full != null) using (full) small = new Bitmap(full, new Size(size - S(6), size - S(6)));
                var box = new PictureBox { Bounds = new Rectangle(i % 5 * (size + S(6)), i / 5 * (size + S(6)), size, size), Image = small, SizeMode = PictureBoxSizeMode.CenterImage,
                                           BackColor = texture == -1 || texture == i ? Theme.Accent : Theme.Well, Cursor = Cursors.Hand };
                new ToolTip().SetToolTip(box, "Texture " + (i + 1));
                box.Click += (s, e) => { Commit(); texture = texture == n ? -1 : n; ShowTextures(); };
                thumbs.Controls.Add(box);
            }
            allTextures.Primary = texture == -1;
            allTextures.Invalidate();
            if (!Editable) textureInfo.Text = "This color has no textures of its own";
            else if (texture < 0 && color > 10) textureInfo.Text = "Color " + color + " is color 1 drawn " + Style + ": these are color 1's";
            else if (texture < 0) textureInfo.Text = textures.Count + " texture" + (textures.Count == 1 ? "" : "s") + (textures.Count > 10 ? " (the first 10 shown)" : "") + ": the sliders change them all";
            else
            {
                Size sz = CostumeEdit.SizeOf(textures[texture]);
                textureInfo.Text = "Texture " + (texture + 1) + ": " + sz.Width + " x " + sz.Height + ", " + (CostumeEdit.Format(textures[texture]) ?? "a kind not read here") +
                                   (areas != null && areas.HasArea(AreaKey) ? " · only the area picked" : "");
            }
            exportTexture.Enabled = replaceTexture.Enabled = pickArea.Enabled = Editable && texture >= 0;
            if (areas != null && areas.Visible)
            {
                if (Editable && texture >= 0) BindAreas();
                else CloseAreas();
            }
            foreach (Control c in new Control[] { hue, saturation, brightness, allTextures, turnTo, copyFrom, copyColor }) c.Enabled = Editable;
        }

        void ExportTexture()
        {
            byte[] dds = CostumeEdit.Textures(edit.Col(Own))[texture];
            string name = stem + "_" + Own.ToString("D2") + " texture " + (texture + 1);
            using (var dialog = new SaveFileDialog { Filter = "PNG picture|*.png|DDS texture (as the game has it)|*.dds", FileName = name, Title = "Export the texture" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    if (dialog.FilterIndex == 2) File.WriteAllBytes(dialog.FileName, dds);
                    else using (Bitmap b = CostumeEdit.Picture(dds, false))
                        {
                            if (b == null) throw new InvalidDataException("it's a kind of texture not read here; export it as DDS");
                            b.Save(dialog.FileName, ImageFormat.Png);
                        }
                    info.ForeColor = Theme.Muted;
                    info.Text = "Exported " + Path.GetFileName(dialog.FileName) + (dialog.FilterIndex == 1 ? " (its alpha is the material's tint mask: keep it when you edit it)" : "");
                }
                catch (Exception ex) { info.ForeColor = Theme.Warning; info.Text = "It couldn't be exported: " + ex.Message; }
            }
        }

        void ReplaceTexture()
        {
            using (var dialog = new OpenFileDialog { Filter = "Pictures and textures|*.png;*.dds;*.jpg;*.jpeg;*.bmp;*.tga|All files|*.*", Title = "Replace texture " + (texture + 1) })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                Commit();
                try
                {
                    byte[] col = edit.Col(Own);
                    edit.SetCol(Own, CostumeEdit.WithTexture(col, texture, CostumeEdit.Imported(dialog.FileName, CostumeEdit.Textures(col)[texture])));
                    ShowTextures();
                    Changed();
                }
                catch (Exception ex) { info.ForeColor = Theme.Warning; info.Text = "It couldn't be put in: " + ex.Message; }
            }
        }

        void CopyColor()
        {
            int from = copyFrom.SelectedIndex + 1;
            if (from < 1 || from == Own || edit.Col(from) == null) return;
            Commit();
            edit.SetCol(Own, edit.Col(from));
            if (edit.Emm(from) != null) edit.SetEmm(Own, edit.Emm(from));
            ShowColor();
            Changed();
        }

        // ---- Materials: the color's materials and their parameters ----

        void BuildMaterials()
        {
            int y = 0, x = Inset, w = Inner;
            materialsPage.Controls.Add(Small("Material", x, y)); y += S(24);
            materialBox.Bounds = new Rectangle(x, y, w, S(30));
            materialBox.SelectedIndexChanged += (s, e) => ShowParameters();
            materialsPage.Controls.Add(materialBox); y += S(38);
            shaderText.Bounds = new Rectangle(x, y, w, S(60));
            materialsPage.Controls.Add(shaderText); y += S(64);
            parameters.Location = new Point(x, y);
            materialsPage.Controls.Add(parameters);
            materialsPage.Layout += (s, e) => parameters.Size = new Size(w + S(18), Math.Max(S(40), materialsPage.ClientSize.Height - parameters.Top));
        }

        static readonly Dictionary<string, string> Friendly = new Dictionary<string, string>
        {
            { "MatDif", "Diffuse" }, { "MatAmb", "Ambient" }, { "MatSpc", "Specular" }, { "Sss", "Subsurface (skin)" }, { "MatCol0", "Color 0" }, { "MatCol1", "Color 1" },
            { "MatCol2", "Color 2" }, { "MatCol3", "Color 3" }, { "MatDifScale", "Diffuse strength" }, { "MatAmbScale", "Ambient strength" }, { "SpcCoeff", "Shine" },
            { "SpcPower", "Shine sharpness" }, { "AlphaTest", "Alpha cut-off" }, { "AlphaBlend", "See-through" }, { "BackFace", "Both sides drawn" }, { "Glare", "Glare" },
            { "ReflectCoeff", "Reflection" }, { "ReflectFresnelBias", "Reflection head-on" }, { "ReflectFresnelCoeff", "Reflection at edges" },
            { "BrushA", "Shading edge" }, { "BrushB", "Shadow start" }, { "BrushC", "Rim light width" }, { "BrushD", "Rim light cut" },
            { "TextureFilter0", "Texture filter" }, { "TextureFilter1", "Texture filter 2" }, { "AlphaBlendType", "See-through kind" }, { "TwoSidedRender", "Both sides drawn" },
            { "AlphaSortMask", "See-through order" }, { "ZWriteMask", "Hides what's behind" }, { "NoEdge", "No outline" }, { "TexScrl0U", "Scroll across" }, { "TexScrl0V", "Scroll down" },
            { "MatScale0", "Shader setting A" }, { "MatScale1", "Shader setting B" }, { "MatOffset0", "Shader offset A" }, { "MatOffset1", "Shader offset B" },
        };

        readonly ToolTip tips = new ToolTip { AutoPopDelay = 20000 };

        // What each setting does, as the renderer (CostumeRender, after the game's shaders) uses it (user 2026-10-26: "a
        // better explanation on all the materials and options"); one a shader keeps to itself says so.
        static readonly Dictionary<string, string> Explain = new Dictionary<string, string>
        {
            { "MatDif", "Tints the light the stage's lamps put on it: 1, 1, 1 shows the texture as painted, lower darkens it, one channel lower shifts its hue." },
            { "MatDifScale", "How strongly it takes the lamps' light: 1 as painted." },
            { "MatAmb", "Tints the soft light from all around: mostly what's seen on the side away from the lamps." },
            { "MatAmbScale", "How strongly it takes that soft light: 1 as painted." },
            { "MatSpc", "The color of its shine, the bright highlight." },
            { "SpcCoeff", "How bright the shine is: 0 is matte, higher is glossier." },
            { "SpcPower", "How tight the shine is: low spreads it wide and soft, high makes a small sharp glint." },
            { "Sss", "Skin glow: light that seems to shine through where light turns to shadow, as on skin or wax. Its color (and strength)." },
            { "BrushA", "SF4's painted shading: how hard the edge between lit and shadow is. Higher is a sharper, more inked edge." },
            { "BrushB", "Painted shading: where the shadow starts. Higher puts more of it in shadow." },
            { "BrushC", "Painted rim light: how wide the light rim along the outline is." },
            { "BrushD", "Painted rim light: higher cuts the rim thinner." },
            { "AlphaTest", "Cut-off, 0 to 255: where the texture's alpha is below it nothing is drawn (hair tips, lace, holes)." },
            { "AlphaBlend", "See-through: 1 blends it by the texture's alpha (glass, hair cards, veils), 0 is solid." },
            { "AlphaBlendType", "How a see-through material mixes with what's behind it (the game's blend kind)." },
            { "AlphaSortMask", "Drawing order of see-through parts (leave it as it is)." },
            { "ZWriteMask", "Whether it hides what's drawn after it (leave it as it is)." },
            { "BackFace", "1 draws its back side too: capes, skirts and sleeves seen from inside." },
            { "TwoSidedRender", "1 draws its back side too: capes, skirts and sleeves seen from inside." },
            { "TextureFilter", "How the texture is smoothed when it's drawn (the game's filter setting: leave it as it is)." },
            { "Glare", "1 lets it glow into the screen's bloom, the soft halo around bright things." },
            { "MatScale", "A setting the shader uses its own way: on glowing ones the glow's color, W its strength. Change it a little at a time." },
            { "MatOffset", "A setting the shader uses its own way (an offset). Leave it unless you know the shader." },
            { "MatCol", "A color the shader uses itself, as velvet's sheen at the edges." },
            { "ReflectCoeff", "How much of its surroundings it mirrors: metal, glass, wet." },
            { "ReflectFresnelBias", "Mirroring head-on: added to all of it." },
            { "ReflectFresnelCoeff", "Mirroring toward the outline, as real surfaces mirror more at a slant." },
            { "NoEdge", "1: no outline is drawn around it." },
            { "TexScrl0U", "Moves the texture across over time (water, energy)." },
            { "TexScrl0V", "Moves the texture down over time (water, energy)." },
        };

        // A shader's name read out (SpcBumpBrushSSS_UV1_W: shine, bumps, painted shading, skin glow)
        static string ShaderMeaning(string shader)
        {
            var parts = new List<string>();
            Action<string, string> has = (token, meaning) => { if (shader.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0 && !parts.Contains(meaning)) parts.Add(meaning); };
            has("Emission", "glows by itself, lamps don't light it");
            has("Nega", "drawn inverted");
            has("Eye", "an eye");
            has("Spc", "shine");
            has("Bump", "bumps from its normal map");
            has("Brush", "SF4's painted shading");
            has("SSS", "skin glow");
            has("Oil", "an oily sheen");
            has("Velvet", "a velvet sheen at the edges");
            has("Env", "mirrors its surroundings");
            has("Shadow", "takes shadows");
            has("AlphaMask", "cut out by its alpha");
            has("Alpha", "see-through by its alpha");
            has("NoRim", "no rim light");
            has("Scroll", "a moving texture");
            has("Dif_", "plain lit color");
            has("Color_", "colored shadows");
            return parts.Count == 0 ? "Shader " + shader : char.ToUpper(parts[0][0]) + string.Join(", ", parts).Substring(1) + " (" + shader + ")";
        }

        void ShowMaterials()
        {
            string kept = materialBox.SelectedItem as string;
            materialBox.Items.Clear();
            var materials = Editable ? CostumeEdit.Materials(edit.Emm(Own)) : new List<CostumeEdit.Material>();
            foreach (var m in materials) materialBox.Items.Add(m.Name);
            if (materialBox.Items.Count > 0) materialBox.SelectedIndex = Math.Max(0, kept != null ? materialBox.Items.IndexOf(kept) : 0);
            materialBox.Enabled = materials.Count > 0;
            ShowParameters();
        }

        void ShowParameters()
        {
            parameters.SuspendLayout();
            foreach (Control c in parameters.Controls.Cast<Control>().ToList()) c.Dispose();
            parameters.Controls.Clear();
            var mat = Editable && materialBox.SelectedIndex >= 0 ? CostumeEdit.Materials(edit.Emm(Own)).FirstOrDefault(m => m.Name == (string)materialBox.SelectedItem) : null;
            if (mat == null)
            {
                shaderText.Text = !Editable ? "This color has no materials of its own" : "";
                parameters.ResumeLayout();
                return;
            }
            shaderText.Text = ShaderMeaning(mat.Shader) + "\r\n" + (color > 10 ? "Color " + color + " is color 1 drawn " + Style + ": these are color 1's" : "Color " + color + "'s own: the other colors keep theirs");
            tips.SetToolTip(shaderText, "Shader " + mat.Shader + ": the game's drawing program for this material, which decides what its settings below do");
            var byName = new Dictionary<string, CostumeEdit.Param>();   // (a material may name a parameter twice: the first one)
            foreach (var p in mat.Params) if (!byName.ContainsKey(p.Name)) byName[p.Name] = p;
            var done = new HashSet<string>();
            int y = 0;
            foreach (var p in mat.Params)
            {
                if (done.Contains(p.Name)) continue;
                // R, G, B (and A) of one color: a row with a swatch
                string group = p.Name.Length > 1 && "RGB".Contains(p.Name[p.Name.Length - 1]) ? p.Name.Substring(0, p.Name.Length - 1) : null;
                var parts = group != null && "RGB".All(ch => byName.ContainsKey(group + ch)) ? "RGBA".Where(ch => byName.ContainsKey(group + ch)).Select(ch => byName[group + ch]).ToList() : new List<CostumeEdit.Param> { p };
                foreach (var q in parts) done.Add(q.Name);
                string key = parts.Count > 1 ? group : p.Name, label;
                label = Friendly.TryGetValue(key, out label) ? label : key;
                var name = Small(label, 0, y + S(6));
                name.Width = S(130);
                new ToolTip().SetToolTip(name, key);
                parameters.Controls.Add(name);
                int bx = S(132);
                if (parts.Count > 1)
                {
                    var rgb = parts.Take(3).ToList();
                    var swatch = new FlatButton("") { Bounds = new Rectangle(bx, y + S(2), S(44), S(28)), Fill = Swatch(rgb), Tag = rgb };
                    new ToolTip().SetToolTip(swatch, "Pick " + label.ToLowerInvariant() + "'s color");
                    string what = label;
                    swatch.Click += (s, e) => PickColor(rgb, swatch, what);
                    parameters.Controls.Add(swatch);
                    bx += S(50);
                }
                int box = parts.Count > 1 ? (Inner - bx - (parts.Count - 1) * S(4)) / parts.Count : S(90);
                foreach (var q in parts)
                {
                    var field = new TextBox { AccessibleName = label + " " + q.Name, Bounds = new Rectangle(bx, y + S(3), box, S(26)), BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(9.5f),
                                              Text = CostumeEdit.Number(q.Value, q.Integer) };
                    new ToolTip().SetToolTip(field, q.Name + (q.Integer ? " (a whole number)" : ""));
                    var param = q;
                    Action apply = () => SetParam(param, field);
                    field.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; apply(); } };
                    field.Leave += (s, e) => apply();
                    parameters.Controls.Add(field);
                    bx += box + S(4);
                }
                string meaning;
                if (Explain.TryGetValue(key, out meaning) || Explain.TryGetValue(key.TrimEnd('0', '1', '2', '3'), out meaning))
                {
                    Font small = Theme.Font(8.5f);
                    int tall = TextRenderer.MeasureText(meaning, small, new Size(Inner, 0), TextFormatFlags.WordBreak).Height + S(4);
                    var about = new Label { Text = meaning, AutoSize = false, Bounds = new Rectangle(0, y + S(32), Inner, tall), BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = small };
                    parameters.Controls.Add(about);
                    y += S(34) + tall + S(6);
                }
                else y += S(34);
            }
            parameters.ResumeLayout();
        }

        static Color Swatch(List<CostumeEdit.Param> rgb)
        {
            Func<double, int> v = d => (int)Math.Max(0, Math.Min(255, Math.Round(d * 255)));
            return Color.FromArgb(v(rgb[0].Value), v(rgb[1].Value), v(rgb[2].Value));
        }

        void SetParam(CostumeEdit.Param param, TextBox field)
        {
            double value;
            if (!double.TryParse(field.Text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                field.Text = CostumeEdit.Number(param.Value, param.Integer);
                return;
            }
            if (param.Integer) value = Math.Max(0, Math.Round(value));
            field.Text = CostumeEdit.Number(value, param.Integer);
            if (value == param.Value) return;
            edit.SetEmm(Own, CostumeEdit.WithParam(edit.Emm(Own), param, value));
            param.Value = value;
            foreach (FlatButton swatch in parameters.Controls.OfType<FlatButton>()) { swatch.Fill = Swatch((List<CostumeEdit.Param>)swatch.Tag); swatch.Invalidate(); }
            Changed();
        }

        // R, G, B picked on the color picker (ColorPicker), drawn as it's picked; Cancel puts the material back. A color
        // brighter than white (a value over 1) keeps its strength: the picker shows it as bright as it goes, and what's
        // picked is made as strong again.
        void PickColor(List<CostumeEdit.Param> rgb, Control near, string what)
        {
            byte[] start = edit.Emm(Own);
            double strength = Math.Max(1, rgb.Max(p => p.Value));
            Func<double, int> to = d => (int)Math.Max(0, Math.Min(255, Math.Round(d / strength * 255)));
            using (var picker = new ColorPicker(Color.FromArgb(to(rgb[0].Value), to(rgb[1].Value), to(rgb[2].Value)), what + ", color " + Own))
            {
                picker.Changing += c =>
                {
                    byte[] emm = start;
                    double[] v = { c.R / 255.0 * strength, c.G / 255.0 * strength, c.B / 255.0 * strength };
                    for (int i = 0; i < 3; i++) emm = CostumeEdit.WithParam(emm, rgb[i], v[i]);
                    edit.SetEmm(Own, emm);
                    Moved();   // a quick look while the picker moves
                };
                if (!picker.Pick(near)) edit.SetEmm(Own, start);
            }
            ShowParameters();
            Changed();
        }
        // ---- the pages, and saving ----

        void ShowPage(string name)
        {
            if (name != "colors") { Commit(); CloseAreas(); }
            page = name;
            PickCursor();
            posePage.Visible = name == "pose";
            colorsPage.Visible = name == "colors";
            materialsPage.Visible = name == "materials";
            partsPage.Visible = name == "parts";
            poseTab.Primary = name == "pose"; colorsTab.Primary = name == "colors"; materialsTab.Primary = name == "materials"; partsTab.Primary = name == "parts";
            foreach (FlatButton b in new[] { poseTab, colorsTab, materialsTab, partsTab }) { b.AccessibleName = b.Text + (b.Primary ? ", picked" : ""); b.Invalidate(); }
            saveEdits.Visible = undoEdits.Visible = editNote.Visible = edit != null && name != "pose";
            side.PerformLayout();
            ShowColor();
        }

        // the edit pages follow the color picked and its changes
        void ShowColor()
        {
            if (edit == null || costume == null) return;
            copyFrom.Items.Clear();
            for (int c = 1; c <= 10; c++) copyFrom.Items.Add("Color " + c + (c == Own ? " (this one)" : edit.Col(c) == null ? " (none)" : ""));
            copyFrom.SelectedIndex = Own == 1 ? 1 : 0;
            ShowTextures();
            ShowMaterials();
            ShowParts();
            SyncEdits();
        }

        void SyncEdits()
        {
            if (edit == null) return;
            var colors = edit.ChangedColors();
            // changes not saved (the model too: a part hidden): Save changes; none left: Close (user 2026-12-04)
            bool unsaved = edit.Changed().Count > 0;
            saveEdits.Text = unsaved ? "Save changes" : "Close";
            saveEdits.AccessibleName = unsaved ? "Save changes" : "Close the editor";
            saveEdits.Enabled = true;
            undoEdits.Enabled = colors.Contains(Own);
            undoEdits.Text = "Undo color " + Own + "'s changes";
            bool model = edit.Changed().Any(k => !k.StartsWith("_"));
            editNote.Text = colors.Count == 0 && !model ? "No changes yet" : "Not saved: " + (model ? "the model" + (colors.Count > 0 ? ", " : "") : "") +
                            (colors.Count == 0 ? "" : "color" + (colors.Count == 1 ? " " : "s ") + string.Join(", ", colors.OrderBy(c => c))) +
                            (edit.InGame ? ". Save puts them into its package and the game" : ". Save puts them into its package");
            editNote.ForeColor = colors.Count == 0 && !model ? Theme.Muted : Theme.Text;
        }

        async Task SaveEdits()
        {
            Commit();
            SetEnabled(false);
            info.ForeColor = Theme.Muted;
            info.Text = "Saving...";
            string problem = null;
            List<string> done = null;
            try { done = await Task.Run(() => edit.Save()); }
            catch (Exception ex) { problem = ex.Message; }
            if (IsDisposed) return;
            SetEnabled(true);
            ShowColor();
            Sync();   // the color buttons' "edited" go with the changes saved
            if (problem != null) { info.ForeColor = Theme.Warning; info.Text = "It wasn't saved: " + problem; return; }
            Saved = true;
            info.Text = done.Count + " file" + (done.Count == 1 ? "" : "s") + " saved into its package" + (edit.InGame ? " and the game" : "") + ". Make its color pictures again to show the new look";
        }

        // unsaved changes: saved, left, or the window stays
        bool MayClose()
        {
            if (edit == null || edit.Changed().Count == 0) return true;
            int answer = Dialog.Choose(this, "Save the changes to " + title + "?", editNote.Text + ".", false, "Keep editing", "Close without saving", "Save");
            if (answer == 0) return false;
            if (answer == 1) return true;
            try { edit.Save(); Saved = true; return true; }
            catch (Exception ex) { Dialog.Tell(this, "It wasn't saved", ex.Message, true); return false; }
        }

        int Frames(int animation) { return animation >= 0 && animation < animations.Count ? animations[animation].Value : 1; }

        async Task Open()
        {
            info.Text = "Reading the costume...";
            SetEnabled(false);
            try
            {
                await Task.Run(() => { costume = open(); animations = costume.Animations(); });
            }
            catch (Exception ex)
            {
                info.Text = "It can't be drawn: " + ex.Message;
                info.ForeColor = Theme.Warning;
                return;
            }
            stance.Items.Clear();
            for (int i = 0; i < animations.Count; i++)
                stance.Items.Add(i == 0 ? "Fighting stance (as character select)" : (animations[i].Key.Length > 0 ? animations[i].Key : "Animation " + i) + "   (" + animations[i].Value + " frames)");
            if (stance.Items.Count == 0) stance.Items.Add("As the model is made (no animations found)");
            stance.SelectedIndex = 0;
            frame.Maximum = Math.Max(0, Frames(0) - 1);
            posed = Pose();   // the costume comes posed as character select
            loading = false;
            SetEnabled(true);
            ShowColor();
            Changed();
        }

        void SetEnabled(bool on)
        {
            foreach (Control c in colorButtons.Cast<Control>().Concat(new Control[] { stance, frame, turn, side1, side2, reset, save, saveAll, poseTab, partsTab, colorsTab, materialsTab, partsPage, colorsPage, materialsPage, saveEdits, undoEdits })) c.Enabled = on;
            if (on) SyncEdits();
        }

        string Pose() { return Math.Max(0, stance.SelectedIndex) + "/" + frame.Value + "/" + mirror; }

        // the buttons and texts follow what's picked
        void Sync()
        {
            for (int i = 0; i < colorButtons.Length; i++)
            {
                colorButtons[i].Primary = i + 1 == color;
                colorButtons[i].Sub = edit != null && edit.ChangedColors().Contains(i + 1) ? "edited" : null;
            }
            side1.Primary = mirror; side2.Primary = !mirror;
            foreach (Control c in colorButtons.Cast<Control>().Concat(new Control[] { side1, side2 })) c.Invalidate();
            frameText.Text = frame.Value + " of " + frame.Maximum;
            turnText.Text = turn.Value + "°" + (turn.Value == (int)CostumeRender.YawDegrees ? " (as character select)" : "");
            SyncEdits();
        }

        // a button or the stance: the full picture
        void Changed()
        {
            Sync();
            if (loading) return;
            settle.Stop();
            Ask(true);
        }

        // a slider moved (the turn slider by a drag on the picture too): a quick look, the full picture when it rests
        void Moved()
        {
            Sync();
            if (loading || costume == null) return;
            Ask(false);
            settle.Stop();
            settle.Start();
        }

        // one drawing at a time (and none while all colors are being saved): what's asked meanwhile waits, the last only
        void Ask(bool full)
        {
            if (loading || costume == null || closed) return;
            if (busy || saving) { pending = full; return; }
            busy = true;
            int c = color, yaw = turn.Value, animation = Math.Max(0, stance.SelectedIndex), f = frame.Value;
            bool m = mirror, repose = Pose() != posed || remodel;   // (remodel: the model changed, Parts)
            remodel = false;
            string pose = Pose();
            info.ForeColor = Theme.Muted;
            if (full || repose) info.Text = repose ? "Posing..." : "Drawing...";
            var watch = System.Diagnostics.Stopwatch.StartNew();
            Task.Run(() =>
            {
                if (repose) costume.Pose(animation, f, m);
                if (full) { Bitmap drawn = costume.Draw(c, DrawWidth, DrawHeight, yaw); return Tuple.Create(drawn, drawn != null ? costume.LastPick : null); }
                Bitmap quick = costume.Draw(c, DrawWidth / 2, DrawHeight / 2, yaw, true);
                return Tuple.Create(quick, quick != null ? costume.LastPick : null);   // (read here: another drawing may follow)
            }).ContinueWith(t =>
            {
                if (IsDisposed) { if (t.Status == TaskStatus.RanToCompletion && t.Result.Item1 != null) t.Result.Item1.Dispose(); return; }
                busy = false;
                if (t.Status == TaskStatus.RanToCompletion && t.Result.Item1 != null)
                {
                    posed = pose;
                    StopFlash();   // a part's flash (Parts) ends on the picture it was made of
                    Image old = picture.Image;
                    picture.Image = t.Result.Item1;
                    shownPick = t.Result.Item2;
                    if (old != null) old.Dispose();
                    info.Text = "Color " + c + (edit != null && c > 10 ? " (color 1 drawn " + (c == 11 ? "with a dark rim" : "in ink hatching") + ": edits change color 1)" : "") +
                                (full ? ", drawn in " + (watch.ElapsedMilliseconds / 1000.0).ToString("0.0") + " s" : "") + "   ·   drag to turn" +
                                (page == "colors" || page == "parts" ? ", click to pick that part" : page == "materials" ? ", click to pick that material" : "");
                }
                else
                {
                    if (t.Exception != null) posed = null;
                    info.ForeColor = Theme.Warning;
                    info.Text = t.Exception != null ? "It couldn't be drawn: " + t.Exception.GetBaseException().Message : "Color " + c + " has no textures";
                }
                if (pending != null && !saving) { bool next = pending.Value; pending = null; Ask(next); }
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        // A click on the fighter (Colors, Materials): what the pixel shows (CostumeRender.Pick). Colors picks its texture
        // and the area around the spot with the magic wand (Shift adds, Alt takes away, as in the area window); Materials
        // picks its material.
        void PickOnFighter(Point at, string mode)
        {
            if (edit == null || page == "pose" || shownPick == null || picture.Image == null || !Editable) return;
            Size box = picture.ClientSize;
            double scale = Math.Min((double)box.Width / shownPick.Width, (double)box.Height / shownPick.Height);
            int x = (int)((at.X - (box.Width - shownPick.Width * scale) / 2) / scale), y = (int)((at.Y - (box.Height - shownPick.Height * scale) / 2) / scale);
            int tex; double u, v; string mat;
            if (!shownPick.At(x, y, out tex, out u, out v, out mat)) { info.ForeColor = Theme.Muted; info.Text = "Nothing of the fighter there"; return; }
            if (page == "parts") { PickPart(mat); return; }
            if (page == "materials")
            {
                int i = materialBox.Items.Cast<string>().ToList().FindIndex(n => string.Equals(n, mat, StringComparison.OrdinalIgnoreCase));
                if (i < 0) { info.ForeColor = Theme.Muted; info.Text = "That's " + mat + ", which color " + Own + " has no material for"; return; }
                materialBox.SelectedIndex = i;
                info.ForeColor = Theme.Muted;
                info.Text = "Material " + mat;
                return;
            }
            if (tex >= CostumeEdit.Textures(edit.Col(Own)).Count) return;   // one of the .nml.emb's: not this color's
            if (texture != tex) { Commit(); texture = tex; ShowTextures(); }
            OpenAreas();
            areas.WandAt(u, v, mode);
            Activate();   // back here, for the sliders
        }

        string FileName(int c) { return stem + "_" + c.ToString("D2") + ".png"; }

        void SavePicture()
        {
            if (picture.Image == null) return;
            using (var dialog = new SaveFileDialog { Filter = "PNG picture|*.png", FileName = FileName(color), Title = "Save the picture" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { picture.Image.Save(dialog.FileName, ImageFormat.Png); info.Text = "Saved " + Path.GetFileName(dialog.FileName); }
                catch (Exception ex) { info.ForeColor = Theme.Warning; info.Text = "It couldn't be saved: " + ex.Message; }
            }
        }

        // every color in the pose and turn shown, <CHR>_<NN>_<CC>.png each into a folder
        async void SaveAll()
        {
            string folder;
            using (var dialog = new FolderBrowserDialog { Description = "The folder for " + title + "'s 12 pictures (" + FileName(1) + " ...)" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                folder = dialog.SelectedPath;
            }
            SetEnabled(false);
            saving = true;
            settle.Stop();
            while (busy) { await Task.Delay(50); if (closed) return; }   // the picture being drawn first: one drawing at a time
            busy = true;
            int yaw = turn.Value, done = 0;
            string problem = null;
            try
            {
                for (int c = 1; c <= CostumeRender.Colors && !closed; c++)   // the window closed: no more
                {
                    info.ForeColor = Theme.Muted;
                    info.Text = "Saving color " + c + " of " + CostumeRender.Colors + "...";
                    int cc = c;
                    using (Bitmap b = await Task.Run(() => costume.Draw(cc, DrawWidth, DrawHeight, yaw)))
                        if (b != null && !closed) { b.Save(Path.Combine(folder, FileName(cc)), ImageFormat.Png); done++; }
                }
            }
            catch (Exception ex) { problem = ex.Message; }
            busy = false;
            saving = false;
            if (closed || IsDisposed) return;
            SetEnabled(true);
            info.ForeColor = problem != null ? Theme.Warning : Theme.Muted;
            info.Text = problem != null ? "It stopped: " + problem : done + " pictures saved in " + folder;
            if (problem == null) try { System.Diagnostics.Process.Start("explorer.exe", "\"" + folder + "\""); } catch (Exception) { }
            if (pending != null) { bool next = pending.Value; pending = null; Ask(next); }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            closed = true;   // a save of all colors stops; nothing more is drawn
            settle.Stop();
            base.OnFormClosed(e);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            // the area's keys (Ctrl+Z ...) while the texture is shown, unless a box is being typed in
            if (areas != null && areas.Visible && !(ActiveControl is TextBox) && areas.HandleKey(keys)) return true;
            if (keys == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { settle.Dispose(); if (picture.Image != null) picture.Image.Dispose(); }
            base.Dispose(disposing);
        }
    }


    // The fighter page's preview (redesign): the picked costume as character select has it, drawn (CostumeRender) in the
    // color picked; View... opens every stance and turn (CostumeViewer). A costume that can't be drawn (not on this PC) shows
    // its card's picture. Only the last costume and color asked are drawn.
    class CostumePreview : Clear
    {
        public static readonly int PaneWidth = S(380);
        const int DrawWidth = 450, DrawHeight = 600;
        static readonly int Gap = S(20), Pad = S(16);
        readonly Label name = new Label { AutoEllipsis = true, BackColor = Color.Transparent, ForeColor = Theme.Text, Font = Theme.Bold(11f) };
        readonly Label info = new Label { AutoSize = false, BackColor = Color.Transparent, ForeColor = Theme.Muted, Font = Theme.Font(9f) };
        readonly PictureBox picture = new PictureBox { SizeMode = PictureBoxSizeMode.Zoom, BackColor = Theme.Well };
        readonly FlatButton[] colorButtons = new FlatButton[PerfTest.ColorCount];
        readonly FlatButton view = new FlatButton("View...");
        string game, stem, title;
        Func<CostumeRender.Costume> open;
        CostumeRender.Costume costume;
        Image still;
        int color = 1, asked;   // asked: which Show the drawing in flight is for

        public CostumePreview()
        {
            picture.AccessibleName = "Preview";
            Controls.AddRange(new Control[] { name, info, picture, view });
            for (int i = 0; i < colorButtons.Length; i++)
            {
                int c = i + 1;
                var b = new FlatButton(c.ToString()) { AccessibleName = "Color " + c };
                b.Click += (s, e) => { color = c; Draw(); };
                colorButtons[i] = b;
                Controls.Add(b);
            }
            view.Click += (s, e) =>
            {
                if (open == null) return;
                using (var viewer = new CostumeViewer(game, stem, title, open)) viewer.ShowDialog(FindForm());
            };
            Width = PaneWidth;
        }

        /// <summary>A costume to show: drawn by `open` (null: only `picture`, the card's).</summary>
        public void Show(string game, string stem, string title, Func<CostumeRender.Costume> open, Image picture)
        {
            this.game = game; this.stem = stem; this.title = title; this.open = open;
            costume = null;
            still = picture;
            color = 1;
            name.Text = title;
            asked++;
            Draw();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (colorButtons[colorButtons.Length - 1] == null) return;   // still being made
            int x = Gap + Pad, w = Width - x - Pad, y = Pad;
            name.Bounds = new Rectangle(x, y, w - S(70), S(26));
            info.Bounds = new Rectangle(x + w - S(70), y + S(4), S(70), S(22));
            info.TextAlign = ContentAlignment.MiddleRight;
            int cell = (w - 5 * S(6)) / 6, below = S(2 * 42 + 12 + 36) + Pad;
            picture.Bounds = new Rectangle(x, y + S(36), w, Math.Max(S(120), Height - Gap - y - S(36) - below - S(12)));
            for (int i = 0; i < colorButtons.Length; i++)
                colorButtons[i].Bounds = new Rectangle(x + i % 6 * (cell + S(6)), picture.Bottom + S(12) + i / 6 * S(42), cell, S(36));
            view.Location = new Point(x, picture.Bottom + S(12) + 2 * S(42) + S(6));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Smooth(e.Graphics);
            using (var path = Theme.Rounded(new RectangleF(Gap, 0, Width - Gap - 1, Height - Gap), S(12)))
            using (var fill = new SolidBrush(Theme.Card)) e.Graphics.FillPath(fill, path);
        }

        void Sync()
        {
            for (int i = 0; i < colorButtons.Length; i++) { colorButtons[i].Primary = i + 1 == color; colorButtons[i].Enabled = open != null; colorButtons[i].Invalidate(); }
            view.Enabled = open != null;
            info.Text = open != null ? "color " + color : "";
        }

        // The drawings made, by costume, name and color (user 2026-12-04): a costume or color seen before shows at once. Kept
        // for the open fighter only (Forget); the costumes' first colors are drawn ahead in the background (Preload).
        readonly Dictionary<string, Image> drawn = new Dictionary<string, Image>();
        string keptFighter;
        int generation;               // which Forget the drawings belong to
        volatile int preloading;      // which Preload runs: an older one stops before its next costume

        static string Key(string stem, string title, int color) { return stem + "|" + title + "|" + color; }

        /// <summary>Another fighter's page: the drawings kept of the last one go, and its preloading stops.</summary>
        public void Forget(string fighter)
        {
            if (fighter == keptFighter) return;
            keptFighter = fighter;
            generation++;
            preloading++;
            if (picture.Image != null && drawn.ContainsValue(picture.Image)) picture.Image = null;
            foreach (Image image in drawn.Values) image.Dispose();
            drawn.Clear();
        }

        /// <summary>Draws the first color of these costumes (stem, title, how to open it) in the background, one at a time,
        /// the ones not drawn yet; a later Preload or Forget stops it.</summary>
        public void Preload(List<Tuple<string, string, Func<CostumeRender.Costume>>> costumes)
        {
            int run = ++preloading, gen = generation;
            var todo = costumes.Where(c => c.Item3 != null && !drawn.ContainsKey(Key(c.Item1, c.Item2, 1))).ToList();
            if (todo.Count == 0) return;
            var ui = TaskScheduler.FromCurrentSynchronizationContext();
            Task.Run(() =>
            {
                foreach (var c in todo)
                {
                    if (run != preloading || IsDisposed) return;
                    Image image = null;
                    try
                    {
                        var drawing = c.Item3();
                        lock (drawing) image = drawing.Draw(1, DrawWidth, DrawHeight, (int)CostumeRender.YawDegrees);
                    }
                    catch (Exception) { }
                    if (image == null) continue;
                    string key = Key(c.Item1, c.Item2, 1);
                    Image done = image;
                    Task.Factory.StartNew(() => Keep(key, done, gen), System.Threading.CancellationToken.None, TaskCreationOptions.None, ui);
                }
            });
        }

        // a drawing made: kept unless its fighter's page was left, or one was kept meanwhile
        bool Keep(string key, Image image, int gen)
        {
            if (IsDisposed || gen != generation || drawn.ContainsKey(key)) { image.Dispose(); return false; }
            drawn[key] = image;
            return true;
        }

        void Draw()
        {
            Sync();
            if (open == null) { Picture(still, false); return; }
            string key = Key(stem, title, color);
            Image kept;
            if (drawn.TryGetValue(key, out kept)) { Picture(kept, false); return; }
            int mine = asked, c = color, gen = generation;
            Func<CostumeRender.Costume> opening = costume == null ? open : null;
            Task.Run(() =>
            {
                var drawing = opening != null ? opening() : costume;
                // one drawing of a costume at a time: Draw keeps the color it last drew (its textures) in the costume, so
                // two colors clicked fast would mix
                lock (drawing) return Tuple.Create(drawing, drawing.Draw(c, DrawWidth, DrawHeight, (int)CostumeRender.YawDegrees));
            }).ContinueWith(t =>
            {
                bool current = !IsDisposed && mine == asked && c == color;
                if (t.Status != TaskStatus.RanToCompletion) { if (current) Picture(still, false); return; }
                if (!IsDisposed && mine == asked) costume = t.Result.Item1;
                Image image = t.Result.Item2;
                if (image == null) return;
                if (!Keep(key, image, gen)) drawn.TryGetValue(key, out image);   // one kept meanwhile (the preload's): that one
                if (current && image != null) Picture(image, false);
            }, TaskScheduler.FromCurrentSynchronizationContext());
        }

        bool owned;   // the picture shown was drawn here (disposed when replaced), not the card's
        void Picture(Image image, bool drawn)
        {
            Image old = picture.Image;
            picture.Image = image;
            if (old != null && owned && old != image) old.Dispose();
            owned = drawn;
        }
    }

    // A slider in the app's colors (Windows' TrackBar can't take them): a track, the part up to the value in the accent,
    // a round thumb. Click or drag sets it; the arrow keys step it (Step), Home and End go to the ends.
    class ValueSlider : Clear
    {
        int value, maximum = 1;
        bool dragging;
        public int Step = 1;
        public event Action ValueChanged;

        public ValueSlider() { Clickable(AccessibleRole.Slider); Cursor = Cursors.Hand; }
        protected override string Spoken { get { return AccessibleName + " " + value; } }

        public int Maximum { get { return maximum; } set { maximum = Math.Max(0, value); if (this.value > maximum) Value = maximum; Invalidate(); } }

        public int Value
        {
            get { return value; }
            set
            {
                int v = Math.Max(0, Math.Min(maximum, value));
                if (v == this.value) return;
                this.value = v;
                Invalidate();
                Said();
                if (ValueChanged != null) ValueChanged();
            }
        }

        int At(int x) { return maximum == 0 ? 0 : (int)Math.Round((double)(x - Height / 2) * maximum / Math.Max(1, Width - Height)); }

        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); Focus(); if (e.Button == MouseButtons.Left) { dragging = true; Value = At(e.X); } }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) Value = At(e.X); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); dragging = false; }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        protected override bool IsInputKey(Keys keys)
        {
            return keys == Keys.Left || keys == Keys.Right || keys == Keys.Up || keys == Keys.Down || base.IsInputKey(keys);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Down) Value -= Step;
            else if (e.KeyCode == Keys.Right || e.KeyCode == Keys.Up) Value += Step;
            else if (e.KeyCode == Keys.Home) Value = 0;
            else if (e.KeyCode == Keys.End) Value = maximum;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Smooth(g);
            float r = Height / 2f, cx = r + (maximum == 0 ? 0 : (Width - Height) * (float)value / maximum);
            using (var track = Theme.Rounded(new RectangleF(r, r - S(3), Width - Height, S(6)), S(3)))
            using (var brush = new SolidBrush(Theme.Button)) g.FillPath(brush, track);
            using (var brush = new SolidBrush(Enabled ? Theme.Accent : Theme.Off)) g.FillRectangle(brush, r, r - S(3), cx - r, S(6));
            using (var brush = new SolidBrush(Enabled ? (Focused ? Theme.AccentHover : Theme.Accent) : Theme.Off)) g.FillEllipse(brush, cx - r + S(4), S(4), Height - S(8), Height - S(8));
            if (Focused) using (var pen = new Pen(Theme.Text, 1.5f)) g.DrawEllipse(pen, cx - r + S(3), S(3), Height - S(6), Height - S(6));
        }
    }
}
