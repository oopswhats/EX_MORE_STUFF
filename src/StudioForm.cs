using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // The Character Studio's home (Create > Character Studio; mockup Studio): a fighter, the costume of the game to start
    // from (only those in the player's game), and the player's studio costumes. Make the copy puts it in a free slot of
    // their own, docked (Studio.Copy), and opens it on the View window's Parts tab; Put it in my game installs it.
    class StudioForm : Form
    {
        readonly string game;
        readonly ListBox fighters = List("Fighter");
        readonly FlowLayoutPanel costumes = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Theme.Base, AccessibleName = "Costumes in your game" };
        readonly Label costumesTitle = Title(""), newTitle = Title("");
        readonly ListBox mine = List("Your studio costumes");
        readonly FlatButton open = new FlatButton("Open") { AccessibleName = "Open the studio costume" }, install = new FlatButton("Put it in my game") { AccessibleName = "Put the studio costume in my game" },
                            delete = new FlatButton("Delete") { AccessibleName = "Delete the studio costume" };
        readonly TextBox name = new TextBox { BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(10.5f), AccessibleName = "Name" };
        readonly Label slot = Note(""), legs = Note("");
        readonly FlatButton make = new FlatButton("New Costume Edit", true) { AccessibleName = "New Costume Edit" };
        readonly ErrorNote problem = new ErrorNote { Dock = DockStyle.Bottom };   // what didn't work
        readonly List<string> codes;
        List<Installed> studio = new List<Installed>();
        int from;

        public StudioForm(string game)
        {
            this.game = game;
            Text = "Character Studio";
            Font = Theme.Font(9.5f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            ClientSize = new Size(S(1180), S(720));
            MinimumSize = new Size(S(900), S(560));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(S(12)), BackColor = Theme.Base };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(190)));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(340)));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var left = Column();
            left.Controls.Add(fighters, 0, 1);
            left.Controls.Add(Title("Fighter"), 0, 0);
            left.RowStyles[1] = new RowStyle(SizeType.Percent, 100);
            fighters.Dock = DockStyle.Fill;

            var middle = Column();
            middle.RowCount = 5;
            middle.Controls.Add(costumesTitle, 0, 0);
            middle.Controls.Add(Note("Pick the one to start from. The game's files stay as they are; you work on a copy."), 0, 1);
            middle.Controls.Add(costumes, 0, 2);
            middle.Controls.Add(Title("Your studio costumes"), 0, 3);
            middle.Controls.Add(mine, 0, 4);
            middle.RowStyles.Clear();
            foreach (var style in new[] { SizeType.AutoSize, SizeType.AutoSize, SizeType.Percent, SizeType.AutoSize, SizeType.Absolute })
                middle.RowStyles.Add(style == SizeType.Percent ? new RowStyle(SizeType.Percent, 100) : style == SizeType.Absolute ? new RowStyle(SizeType.Absolute, S(150)) : new RowStyle(SizeType.AutoSize));
            mine.Dock = DockStyle.Fill;

            var right = Column();
            right.BackColor = Theme.Button;
            right.Padding = new Padding(S(14));
            right.RowCount = 10;
            var nameLabel = Note("Name");
            name.Dock = DockStyle.Top;
            var can = Note("You can change\n  · Colors of each part, for all 12 colors\n  · Glow on a part\n  · Hide a part");
            var kept = Note("Kept as the game has it\n  · Bones: they decide hits and throws\n  · How hair and cloth swing\n  · The fighter's size and moves");
            make.Size = new Size(S(300), S(40));
            // Open and Put it in my game: under New Costume Edit, shown only with a studio costume picked in the list, in
            // the usual grey (user 2026-12-04)
            var buttons = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Button, WrapContents = true, MaximumSize = new Size(S(308), 0) };
            foreach (FlatButton b in new[] { open, install, delete })
            {
                b.Size = new Size(S(146), S(36));
                b.Fill = Theme.ButtonHover;   // grey, apart from this panel's own grey
                b.Margin = new Padding(0, 0, S(8), S(8));
                b.Visible = false;
                buttons.Controls.Add(b);
            }
            int r = 0;
            foreach (Control c in new Control[] { newTitle, nameLabel, name, slot, can, kept, legs, make, buttons })
            {
                c.Margin = new Padding(0, S(4), 0, S(8));
                right.Controls.Add(c, 0, r++);
            }
            right.RowStyles.Clear();
            for (int i = 0; i < 10; i++) right.RowStyles.Add(i == 9 ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            foreach (Label l in new[] { slot, can, kept, legs }) l.MaximumSize = new Size(S(300), 0);

            grid.Controls.Add(left, 0, 0);
            grid.Controls.Add(middle, 1, 0);
            grid.Controls.Add(right, 2, 0);
            Controls.Add(grid);
            Controls.Add(problem);

            codes = Fighters.Codes.Where(f => Studio.Owned(game, f).Contains(1)).OrderBy(Fighters.Name).ToList();
            foreach (string f in codes) fighters.Items.Add(Fighters.Name(f));
            fighters.SelectedIndexChanged += (s, e) => ShowFighter();
            mine.SelectedIndexChanged += (s, e) => SyncMine();
            mine.DoubleClick += (s, e) => Open();
            open.Click += (s, e) => Open();
            install.Click += (s, e) => Install();
            delete.Click += (s, e) => Delete();
            make.Click += (s, e) => Make();
            name.TextChanged += (s, e) => make.Enabled = from > 0 && name.Text.Trim().Length > 0;
            if (codes.Count > 0) fighters.SelectedIndex = 0;
        }

        string Fighter { get { return fighters.SelectedIndex >= 0 ? codes[fighters.SelectedIndex] : null; } }

        static ListBox List(string accessible)
        {
            return new ListBox { BorderStyle = BorderStyle.None, BackColor = Theme.Well, ForeColor = Theme.Text, Font = Theme.Font(10.5f), IntegralHeight = false, AccessibleName = accessible };
        }

        static Label Title(string text) { return new Label { Text = text, AutoSize = true, ForeColor = Theme.Text, Font = Theme.Bold(11f), Margin = new Padding(0, S(6), 0, S(6)) }; }

        static Label Note(string text) { return new Label { Text = text, AutoSize = true, MaximumSize = new Size(S(600), 0), ForeColor = Theme.Muted, Font = Theme.Font(9.5f), Margin = new Padding(0, 0, 0, S(6)) }; }

        static TableLayoutPanel Column()
        {
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Theme.Base, Margin = new Padding(S(6)) };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            t.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            return t;
        }

        // the fighter's game costumes (those not in the game greyed out) and the studio costumes made of them
        void ShowFighter()
        {
            string fighter = Fighter;
            if (fighter == null) return;
            costumesTitle.Text = Fighters.Name(fighter) + "'s costumes in your game";
            var owned = Studio.Owned(game, fighter);
            foreach (Control c in costumes.Controls.Cast<Control>().ToList()) c.Dispose();
            costumes.Controls.Clear();
            for (int n = 1; n < Catalog.FirstCustomCostume; n++)
            {
                if (CostumeArt.Colors(fighter, n) == 0 && !owned.Contains(n)) continue;   // no such costume
                int number = n;
                bool have = owned.Contains(n);
                var tile = new RadioButton
                {
                    Appearance = Appearance.Button, FlatStyle = FlatStyle.Flat, Size = new Size(S(118), S(196)), Margin = new Padding(S(4)),
                    Image = Scaled(CostumeArt.Picture(fighter, n, 1) ?? PortraitCell(fighter)), TextImageRelation = TextImageRelation.ImageAboveText, TextAlign = ContentAlignment.BottomCenter,
                    Text = CostumeGrid.CostumeName(n) + "\n" + (!have ? "Not in your game" : n == 1 ? "Stand-in online" : "From the game"),
                    ForeColor = have ? Theme.Text : Theme.Muted, BackColor = Theme.Button, Enabled = have, Font = Theme.Font(9f),
                    AccessibleName = CostumeGrid.CostumeName(n) + (have ? "" : ", not in your game"),
                };
                tile.FlatAppearance.BorderColor = Theme.Button;
                tile.Disposed += (s, e) => { if (tile.Image != null) tile.Image.Dispose(); };
                tile.FlatAppearance.CheckedBackColor = Theme.ButtonHover;
                tile.CheckedChanged += (s, e) =>
                {
                    tile.FlatAppearance.BorderColor = tile.Checked ? Theme.Accent : Theme.Button;
                    if (tile.Checked) Pick(number);
                };
                costumes.Controls.Add(tile);
            }
            var first = costumes.Controls.OfType<RadioButton>().FirstOrDefault(t => t.Enabled);
            if (first != null) first.Checked = true; else Pick(0);
            ShowMine();
        }

        // a costume with no picture built in (most Originals): the fighter's portrait from the game, fitted in a costume's
        // cell, as the Costumes page's grid shows it (user 2026-12-04: Hugo's and Ibuki's Original tiles were empty)
        readonly Dictionary<string, Image> portraitCells = new Dictionary<string, Image>();
        Image PortraitCell(string fighter)
        {
            Image cell;
            if (portraitCells.TryGetValue(fighter, out cell)) return cell;
            Bitmap portrait = null;
            try { portrait = GameArt.FighterPortrait(game, fighter, CostumeArt.CellHeight); } catch (Exception) { }
            if (portrait != null)
                using (portrait)
                {
                    var b = new Bitmap(CostumeArt.CellWidth, CostumeArt.CellHeight);
                    using (var g = Graphics.FromImage(b))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        float k = Math.Min((float)b.Width / portrait.Width, (float)b.Height / portrait.Height);
                        int w = (int)(portrait.Width * k), h = (int)(portrait.Height * k);
                        g.DrawImage(portrait, (b.Width - w) / 2, b.Height - h, w, h);
                    }
                    cell = b;
                }
            portraitCells[fighter] = cell;
            return cell;
        }

        // a costume's picture at the screen's scale (the art is drawn for 100%), as CostumeGrid draws it
        static Image Scaled(Image art)
        {
            if (art == null) return null;
            var b = new Bitmap(S(art.Width), S(art.Height));
            using (var g = Graphics.FromImage(b))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                g.DrawImage(art, 0, 0, b.Width, b.Height);
            }
            return b;
        }

        void Pick(int costume)
        {
            from = costume;
            string fighter = Fighter;
            newTitle.Text = costume > 0 ? "New costume from " + CostumeGrid.CostumeName(costume) : "No costume to start from";
            name.Text = costume > 0 ? Fighters.Name(fighter) + " " + CostumeGrid.CostumeName(costume).ToLowerInvariant() + " remix" : "";
            int free = costume > 0 ? SkinImport.FreeSlot(game, fighter) : 0;
            // its number shows in Your studio costumes and in Check and save's checks; only no room left is said here (user 2026-12-04)
            slot.Text = free > 0 ? "" : SkinImport.NoRoom(fighter);
            slot.Visible = free == 0 && costume > 0;
            legs.Text = costume > 1 ? CostumeGrid.CostumeName(costume) + "'s bones may sit a little apart from the Original's. The copy's are set to the Original's, " +
                                      "so the game plays the same for both players. It looks the same." : "";
            make.Enabled = costume > 0 && free > 0;
        }

        // the studio costumes of this fighter: docked ones being edited, and those put in the game
        void ShowMine()
        {
            string fighter = Fighter;
            studio = Docked.Load().Concat(Installer.Load(game).Where(r => r.Package != null && File.Exists(r.Package)))
                .Where(r => r.Item.IsCostume && r.Item.Fighter == fighter && Studio.Source(r.Package) > 0).ToList();
            mine.Items.Clear();
            foreach (Installed r in studio)
                mine.Items.Add(Weight.Name(r) + "   ·   costume " + r.Item.Slot.ToString("D2") + " from " + CostumeGrid.CostumeName(Studio.Source(r.Package)) +
                               (r.Source == Docked.Source ? "   ·   being edited" : "   ·   in your game"));
            if (mine.Items.Count > 0) mine.SelectedIndex = 0;
            SyncMine();
        }

        Installed Picked { get { return mine.SelectedIndex >= 0 && mine.SelectedIndex < studio.Count ? studio[mine.SelectedIndex] : null; } }

        void SyncMine()
        {
            // only for a studio costume picked: Open for any, Put it in my game for one still being edited
            open.Visible = Picked != null;
            install.Visible = Picked != null && Picked.Source == Docked.Source;
            delete.Visible = Picked != null;
            open.Invalidate(); install.Invalidate(); delete.Invalidate();
        }

        void Make()
        {
            // the personal numbers (84 down to 80) first; past them a community number (40 down, then 79 down) only once the
            // player says so (user 2026-12-04)
            int free = SkinImport.FreeSlot(game, Fighter);
            if (free > 0 && free < Catalog.FirstPersonal &&
                !Dialog.Ask(this, "Use a community number?",
                            Fighters.Name(Fighter) + "'s personal numbers (" + Catalog.FirstPersonal + "-" + Catalog.LastPersonal + ") are all taken. This edit goes in costume " +
                            free.ToString("D2") + ", a community number that GameBanana mods use too. If a mod you install later needs it, EX More Stuff asks you to move yours first.",
                            "Use " + free.ToString("D2"))) return;
            string zip;
            try { zip = Studio.Copy(game, Fighter, from, name.Text.Trim()); }
            catch (Exception ex) { ErrorNote.Show(this, "The copy wasn't made", ex.Message); return; }
            ShowMine();
            int at = studio.FindIndex(r => string.Equals(r.Package, zip, StringComparison.OrdinalIgnoreCase));
            if (at >= 0) { mine.SelectedIndex = at; Open(true); }
        }

        // `fresh`: the copy New Costume Edit just made. Closed with nothing saved into it (no changes, or Close without
        // saving), it's no edit at all: off the dock, its zip to the Recycle Bin (user 2026-12-04)
        void Open(bool fresh = false)
        {
            Installed record = Picked;
            if (record == null) return;
            string docked = record.Source == Docked.Source ? record.Package : null;
            bool kept;
            using (var viewer = new CostumeViewer(game, record.Item.Prefix, Weight.Name(record), null, new CostumeEdit(game, record, docked)))
            {
                viewer.StartOnParts();
                viewer.ShowDialog(this);
                PutIn |= viewer.PutIn;   // put in through Check and save
                kept = viewer.Saved || viewer.PutIn;
            }
            if (fresh && !kept && docked != null)
                try
                {
                    Docked.Remove(docked);
                    if (File.Exists(docked)) PackagesPanel.RecycleZip(docked);
                    Studio.Forget(docked);
                }
                catch (Exception) { }
            ShowMine();
        }

        // Put it in my game goes through Check and save (StudioSave), the same as from the View window: the checks that keep
        // it safe online, its color pictures, then in. Nothing goes in the game unchecked.
        void Install()
        {
            Installed record = Picked;
            if (record == null) return;
            using (var save = new StudioSave(game, record, Studio.Source(record.Package)))
            {
                save.ShowDialog(this);
                PutIn |= save.PutIn;
            }
            ShowMine();
        }

        // Delete (user 2026-12-04): the studio costume gone for good, its zip to the Recycle Bin (so the space comes back) and
        // its studio.json rows with it; one in the game is taken out of it first, as the Costumes page's trash can does
        void Delete()
        {
            Installed record = Picked;
            if (record == null) return;
            bool docked = record.Source == Docked.Source;
            if (!docked && Game.IsRunning()) { ErrorNote.Show(this, "Street Fighter IV is running", "Close the game, then try again."); return; }
            if (!Dialog.Ask(this, "Delete " + Weight.Name(record) + "?",
                            (docked ? "Its zip goes to the Recycle Bin. It isn't in your game." : "It's taken out of your game, and its zip goes to the Recycle Bin.") + " Your edits go with it.",
                            "Delete", "Keep it", true)) return;
            try
            {
                if (docked) Docked.Remove(record.Package);
                else { PackagesPanel.PurgeForGood(game, record); PutIn = true; }
                if (record.Package != null && File.Exists(record.Package)) PackagesPanel.RecycleZip(record.Package);
                Studio.Forget(record.Package);
            }
            catch (Exception ex) { ErrorNote.Show(this, "It wasn't all deleted", ex.Message); }
            ShowMine();
        }

        /// <summary>Whether the game changed: a studio costume went into it, or one in it was deleted (the main window
        /// reads its lists again).</summary>
        public bool PutIn { get; private set; }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
