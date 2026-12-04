using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // The Character Studio's check and save (mockup StudioSave): what makes the costume safe online, each a line that holds
    // or not (Studio.Checks), the colors still as the game's costume has them, then the color pictures drawn and the
    // costume put in the game or its zip saved for GameBanana.
    class StudioSave : Form
    {
        readonly string game;
        readonly Installed record;
        readonly int source;
        readonly Label summary = new Label { AutoSize = true, ForeColor = Theme.Text, Font = Theme.Bold(11f), Margin = new Padding(0, S(4), 0, S(8)) };
        readonly TableLayoutPanel checks = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top, BackColor = Theme.Button, Padding = new Padding(S(10)), AccessibleName = "Check" };
        readonly Label untouched = Note(""), status = Note("");
        readonly FlatButton keep = new FlatButton("Keep editing") { AccessibleName = "Keep editing" }, install = new FlatButton("Put it in my game", true) { AccessibleName = "Put it in my game" },
                            zip = new FlatButton("Save zip for GameBanana...") { AccessibleName = "Save zip for GameBanana" };
        bool ok;

        /// <summary>Whether it went into the game (the Studio's lists are read again).</summary>
        public bool PutIn { get; private set; }

        public StudioSave(string game, Installed record, int source)
        {
            this.game = game; this.record = record; this.source = source;
            Text = "Check and save - " + Weight.Name(record);
            Font = Theme.Font(9.5f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            ClientSize = new Size(S(980), S(600));
            MinimumSize = new Size(S(760), S(480));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(S(16)), BackColor = Theme.Base };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
            var left = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Theme.Base };
            var title = new Label { Text = Weight.Name(record), AutoSize = true, ForeColor = Theme.Text, Font = Theme.Bold(14f) };
            var sub = Note("costume " + record.Item.Slot.ToString("D2") + " · from " + CostumeGrid.CostumeName(source));
            keep.Size = new Size(S(150), S(34));
            checks.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(34)));
            checks.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            checks.MinimumSize = new Size(S(520), 0);
            untouched.MaximumSize = new Size(S(540), 0);
            left.Controls.AddRange(new Control[] { keep, title, sub, Heading("Check"), summary, checks, untouched });

            var right = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, BackColor = Theme.Button, Padding = new Padding(S(16)) };
            var pictures = Note(PerfTest.ColorCount + " color pictures drawn by EX More Stuff for character select go into it first.");
            var after = Note("Players without it see " + Fighters.Name(record.Item.Fighter) + "'s Original. Your studio file stays, so you can open it and change it again.");
            foreach (Label l in new[] { pictures, after, status }) l.MaximumSize = new Size(S(320), 0);
            foreach (FlatButton b in new[] { install, zip }) { b.Size = new Size(S(320), S(40)); b.Margin = new Padding(0, S(6), 0, S(6)); }
            right.Controls.AddRange(new Control[] { Heading("Save"), pictures, install, zip, after, status });

            grid.Controls.Add(left, 0, 0);
            grid.Controls.Add(right, 1, 0);
            Controls.Add(grid);
            keep.Click += (s, e) => Close();
            install.Click += async (s, e) => await Save(false);
            zip.Click += async (s, e) => await Save(true);
            install.Enabled = zip.Enabled = false;
            Shown += async (s, e) => await Run();
        }

        static Label Heading(string text) { return new Label { Text = text, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Bold(10f), Margin = new Padding(0, S(14), 0, S(4)) }; }

        static Label Note(string text) { return new Label { Text = text, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Font(9.5f), Margin = new Padding(0, S(2), 0, S(6)) }; }

        async Task Run()
        {
            summary.Text = "Checking...";
            List<Studio.Check> list;
            List<int> same;
            try
            {
                var pair = await Task.Run(() => Tuple.Create(Studio.Checks(game, record, source), Studio.Untouched(game, record, source)));
                list = pair.Item1; same = pair.Item2;
            }
            catch (Exception ex) { summary.Text = "The check stopped: " + ex.Message; summary.ForeColor = Theme.Warning; return; }
            if (IsDisposed) return;
            int pass = list.Count(c => c.Pass);
            ok = pass == list.Count;
            summary.Text = (ok ? "Plays fine online" : "Not safe online yet") + " · " + pass + " of " + list.Count + " pass";
            summary.ForeColor = ok ? Theme.GoodText : Theme.Warning;
            checks.Controls.Clear();
            foreach (var c in list)
            {
                var mark = new Label { Text = c.Pass ? "✓" : "✗", AutoSize = true, ForeColor = c.Pass ? Theme.GoodText : Theme.Warning, Font = Theme.Bold(12f), Margin = new Padding(S(4), S(6), S(4), 0) };
                var text = new Label { Text = c.Title + "\n" + c.Detail, AutoSize = true, MaximumSize = new Size(S(470), 0), ForeColor = Theme.Text, Font = Theme.Font(9.5f), Margin = new Padding(0, S(6), 0, S(6)),
                                       AccessibleName = (c.Pass ? "Passes: " : "Fails: ") + c.Title + ". " + c.Detail };
                checks.Controls.Add(mark);
                checks.Controls.Add(text);
            }
            untouched.Text = same.Count == 0 ? "" : "Color" + (same.Count == 1 ? " " : "s ") + string.Join(", ", same) + (same.Count == 1 ? " is" : " are") + " still " +
                                                    CostumeGrid.CostumeName(source) + "'s. Fine to save.";
            install.Enabled = ok && record.Source == Docked.Source;
            install.Text = install.AccessibleName = record.Source == Docked.Source ? "Put it in my game" : "It's in your game";
            zip.Enabled = ok;
            foreach (FlatButton b in new[] { install, zip }) b.Invalidate();
        }

        // the color pictures into its zip, then a copy in the community number picked saved where the player picks (the
        // banner maker after), or the costume put in the game
        async Task Save(bool share)
        {
            string target = null;
            int slot = record.Item.Slot;
            if (share)
            {
                slot = await PickNumber();
                if (slot == 0 || IsDisposed) return;
                using (var dialog = new SaveFileDialog { Filter = "Zip|*.zip", FileName = ShareName(record, slot), Title = "Save the zip for GameBanana" })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    target = dialog.FileName;
                }
            }
            else
            {
                // a mod in the same costume slot comes out when this goes in (Installer.InstallPackage): asked first, as
                // Add from file asks
                Installed there = Installer.Load(game).FirstOrDefault(r => r.Item.Key == record.Item.Key && !string.Equals(r.Package, record.Package, StringComparison.OrdinalIgnoreCase));
                if (there != null && !Dialog.Ask(this, Weight.Name(there) + " is in costume " + record.Item.Slot.ToString("D2") + " of " + Fighters.Name(record.Item.Fighter),
                                                 "Putting " + Weight.Name(record) + " in takes " + Weight.Name(there) + " out of the game.", "Replace", "Keep it")) return;
            }
            install.Enabled = zip.Enabled = keep.Enabled = false;
            string problem = null;
            try
            {
                await Task.Run(() =>
                {
                    Studio.Pictures(game, record, text => BeginInvoke((Action)(() => status.Text = text)));
                    if (share) CodeChange.CopyAs(record, slot, target);
                    else Studio.Install(game, record);
                });
            }
            catch (Exception ex) { problem = ex.Message; }
            if (IsDisposed) return;
            keep.Enabled = true;
            if (problem != null) { status.ForeColor = Theme.Warning; status.Text = "It wasn't saved: " + problem; zip.Enabled = ok; install.Enabled = ok && record.Source == Docked.Source; return; }
            status.ForeColor = Theme.GoodText;
            status.Text = share ? "Saved " + Path.GetFileName(target) + " in costume " + slot.ToString("D2") + ", its " + PerfTest.ColorCount + " color pictures in it." :
                                  "It's in your game, its " + PerfTest.ColorCount + " color pictures in its zip.";
            PutIn |= !share;
            zip.Enabled = true;
            install.Text = install.AccessibleName = PutIn ? "It's in your game" : install.Text;
            foreach (FlatButton b in new[] { install, zip }) b.Invalidate();
            if (share) OpenBanner(target);
        }

        /// <summary>The GameBanana zip's name: "&lt;name&gt; - SET_84.zip" in 12 is "&lt;name&gt; - SET_12.zip" (another name stays).</summary>
        public static string ShareName(Installed record, int slot)
        {
            string name = Path.GetFileName(record.Package), was = record.Item.Prefix + ".zip";
            return name.EndsWith(was, StringComparison.OrdinalIgnoreCase) ? name.Substring(0, name.Length - was.Length) + record.Item.Fighter + "_" + slot.ToString("D2") + ".zip" : name;
        }

        // The community number the GameBanana zip goes in (user 2026-12-04: "ask what code you want to use and say if its
        // free. uploading 84 does nothing for the community"), or 0: who holds what on GameBanana read first, the
        // fighter's numbers this PC's own mods use counted as taken (as a docked file's slot picker does)
        async Task<int> PickNumber()
        {
            string offline = null;
            if (SharedCodes.HeldBy.Count == 0)
            {
                zip.Enabled = false; zip.Invalidate();
                status.ForeColor = Theme.Muted; status.Text = "Reading GameBanana...";
                try { SharedCodes.Holders(await GameBanana.All()); }
                catch (Exception) { offline = "GameBanana isn't answering right now, so numbers taken there can't be checked."; }
                if (IsDisposed) return 0;
                status.Text = ""; zip.Enabled = ok; zip.Invalidate();
            }
            if (offline == null && GameBanana.Stale)
                offline = "GameBanana isn't answering right now, so numbers are checked against its list " + (GameBanana.ReadAt == DateTime.MinValue ? "as EX More Stuff came with it." : "from " + GameBanana.ReadAt.ToString("d MMM yyyy") + ".");
            string fighter = record.Item.Fighter;
            var others = Installer.Load(game).Concat(Installer.Removed(game)).Concat(Docked.Load())
                                 .Where(r => r.Item.IsCostume && r.Item.Fighter == fighter && r.Item.Key != record.Item.Key).ToList();
            Func<int, Seats.Answer> answer = n =>
            {
                Installed used = others.FirstOrDefault(r => r.Item.Slot == n);
                return used != null ? new Seats.Answer { Kind = Seats.Kind.Personal, Text = Fighters.Name(fighter) + " " + n.ToString("D2") + " is used by " + Weight.Name(used) + " on this PC" }
                                    : Seats.Costume(fighter, n);
            };
            using (var window = new ShareNumberWindow(record, answer, offline))
                return window.ShowDialog(this) == DialogResult.OK ? window.Number : 0;
        }

        // the banner maker next (user 2026-12-04: "it should open the thumbnail creator when you're done"): the color
        // pictures on one picture for the mod's page, saved next to the GameBanana zip
        void OpenBanner(string target)
        {
            SortedDictionary<int, Bitmap> pictures;
            try { pictures = CreationPanel.BannerPictures(record); }
            catch (Exception ex) { status.Text += " Its banner maker couldn't open: " + ex.Message; return; }
            if (pictures.Count == 0) return;
            string saveTo = Path.Combine(Path.GetDirectoryName(target), Path.GetFileNameWithoutExtension(target) + " - banner.png");
            using (var window = new BannerWindow(Weight.Name(record), pictures, saveTo)) window.ShowDialog(this);
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }

    // Save zip for GameBanana's question: the fighter's community numbers (08-79) as Free codes shows them, the lowest
    // free one picked to begin with (its own number when that's one of them and free), what the picked one is under them.
    // A taken one warns, never forbids.
    class ShareNumberWindow : Form
    {
        readonly SeatGrid grid;
        readonly Func<int, Seats.Answer> answerFor;
        readonly Label answer = new Label { AutoSize = true, Font = Theme.Bold(10f), Margin = new Padding(0, S(10), 0, S(4)) };
        readonly FlatButton save = new FlatButton("Save zip...", true) { AccessibleName = "Save zip" }, cancel = new FlatButton("Cancel") { AccessibleName = "Cancel" };

        /// <summary>The number picked.</summary>
        public int Number { get { return grid.Selected; } }

        public ShareNumberWindow(Installed record, Func<int, Seats.Answer> answerFor, string offline)
        {
            this.answerFor = answerFor;
            Text = "Save zip for GameBanana - " + Weight.Name(record);
            Font = Theme.Font(9.5f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            int first = Catalog.FirstCustomCostume, last = Catalog.LastShared;
            grid = new SeatGrid { Fighter = record.Item.Fighter, First = first, Last = last, Answer = answerFor, Margin = Padding.Empty };
            grid.Width = 13 * S(43) - S(5);   // thirteen across, as the docked file's slot picker
            var card = new Panel { BackColor = Theme.Card, Size = new Size(grid.Width + S(20), grid.Height + S(20)), Margin = new Padding(0, S(8), 0, 0) };
            grid.Location = new Point(S(10), S(10));
            card.Controls.Add(grid);
            int width = card.Width;

            var heading = new Label { Text = "Which costume number should it use?", AutoSize = true, ForeColor = Theme.Text, Font = Theme.Bold(12f) };
            var note = new Label { Text = "Players who download it get it in this number. Uploads use " + first.ToString("D2") + "-" + last + "; " + Catalog.FirstPersonal + "-" + Catalog.LastPersonal +
                                          " are kept for players' own edits. Your own copy stays in costume " + record.Item.Slot.ToString("D2") + ".",
                                   AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = Theme.Muted, Font = Theme.Font(9.5f), Margin = new Padding(0, S(6), 0, 0) };
            answer.MaximumSize = new Size(width, 0);
            var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(S(16)), BackColor = Theme.Base };
            flow.Controls.AddRange(new Control[] { heading, note });
            if (offline != null) flow.Controls.Add(new Label { Text = offline, AutoSize = true, MaximumSize = new Size(width, 0), ForeColor = Theme.Warning, Font = Theme.Font(9.5f), Margin = new Padding(0, S(6), 0, 0) });
            save.Size = new Size(S(150), S(38));
            cancel.Size = new Size(S(110), S(38));
            var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoSize = true, BackColor = Theme.Base, Margin = new Padding(0, S(10), 0, 0) };
            save.Margin = new Padding(0, 0, S(10), 0);
            cancel.Margin = Padding.Empty;
            buttons.Controls.AddRange(new Control[] { save, cancel });
            flow.Controls.AddRange(new Control[] { card, answer, buttons });
            Controls.Add(flow);

            // the community fills from 8 up (user 2026-10-12, SkinImport.FreeSlot: the user's own uploads go 79 down, players'
            // own edits past 80-84 go 40 down)
            int own = record.Item.Slot;
            grid.Selected = own >= first && own <= last && answerFor(own).Kind == Seats.Kind.Free ? own
                          : Enumerable.Range(first, last - first + 1).FirstOrDefault(n => answerFor(n).Kind == Seats.Kind.Free);
            grid.Picked += n => { grid.Selected = n; grid.Invalidate(); Tell(); };
            save.Click += (s, e) => { if (Number == 0) return; DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Tell();
        }

        // what the picked number is: free in green, else what holds it (the player's call)
        void Tell()
        {
            if (Number == 0) { answer.Text = "Pick a number."; answer.ForeColor = Theme.Muted; }
            else
            {
                Seats.Answer a = answerFor(Number);
                bool free = a.Kind == Seats.Kind.Free;
                answer.Text = a.Text + (free ? "" : " (you can still use it)");
                answer.ForeColor = free ? Theme.GoodText : Theme.Warning;
            }
            save.Enabled = Number != 0;
            save.Invalidate();
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); grid.Focus(); }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
