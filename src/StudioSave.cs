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

        // the 12 pictures into its zip, then the zip saved where the player picks, or the costume put in the game
        async Task Save(bool share)
        {
            string target = null;
            if (share)
                using (var dialog = new SaveFileDialog { Filter = "Zip|*.zip", FileName = Path.GetFileName(record.Package), Title = "Save the zip for GameBanana" })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    target = dialog.FileName;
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
                    if (share) File.Copy(record.Package, target, true);
                    else Studio.Install(game, record);
                });
            }
            catch (Exception ex) { problem = ex.Message; }
            if (IsDisposed) return;
            keep.Enabled = true;
            if (problem != null) { status.ForeColor = Theme.Warning; status.Text = "It wasn't saved: " + problem; zip.Enabled = ok; install.Enabled = ok && record.Source == Docked.Source; return; }
            status.ForeColor = Theme.GoodText;
            status.Text = share ? "Saved " + Path.GetFileName(target) + ", its " + PerfTest.ColorCount + " color pictures in it." : "It's in your game, its " + PerfTest.ColorCount + " color pictures in its zip.";
            PutIn |= !share;
            zip.Enabled = true;
            install.Text = install.AccessibleName = PutIn ? "It's in your game" : install.Text;
            foreach (FlatButton b in new[] { install, zip }) b.Invalidate();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
