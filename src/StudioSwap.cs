using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // The Character Studio's "take a part" (mockup StudioSwap): every part of the fighter's other game costumes, whether
    // it fits the copy's bones (Studio.Donors): Fits, Fits bent to the fighter's bones, or Can't fit (its own cloth
    // bones). The same part first ("Same part"), every part on the other tab. OK with Picked: the part to take.
    class StudioSwap : Form
    {
        readonly string fighter, record;
        readonly List<string> mine;
        readonly FlatButton same = new FlatButton("Same part") { AccessibleName = "Show the same part only" }, every = new FlatButton("Every part") { AccessibleName = "Show every part" };
        readonly ListBox rows = new ListBox { Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Well, ForeColor = Theme.Text, Font = Theme.Font(10f), DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = S(50), IntegralHeight = false, AccessibleName = "Parts of other costumes" };
        readonly FlatButton bring = new FlatButton("") { Visible = false };
        readonly Label why = new Label { AutoSize = true, ForeColor = Theme.Text, Font = Theme.Font(9.5f), Margin = new Padding(0, S(8), 0, 0) };   // the picked row's reason, whole
        bool bringToo = true;
        readonly FlatButton cancel = new FlatButton("Cancel") { AccessibleName = "Cancel" }, use = new FlatButton("Use it", true) { AccessibleName = "Use the part" };
        List<Studio.Donor> donors = new List<Studio.Donor>();
        bool everyPart;

        /// <summary>The part picked (OK).</summary>
        public Studio.Donor Picked { get; private set; }

        /// <summary>Whether the part that fills its gaps (Picked.Bring) comes along.</summary>
        public bool BringToo { get { return bringToo && Picked != null && Picked.Bring != null; } }

        // a row as a screen reader says it, and as the list draws it
        sealed class Row
        {
            public Studio.Donor Donor;
            public string Name { get { return Donor.Part != null ? Studio.Label(Donor.Part) : "Every part"; } }
            public string From { get { return CostumeGrid.CostumeName(Donor.Costume); } }
            public override string ToString() { return Name + ", from " + From + ": " + Donor.Tag + ". " + Donor.Why; }
        }

        public StudioSwap(string game, string fighter, int source, byte[] baseModel, string record)
        {
            this.fighter = fighter; this.record = record;
            mine = Studio.Parts(baseModel, fighter).Where(m => string.Equals(Studio.RecordOf(baseModel, m), record, StringComparison.OrdinalIgnoreCase)).ToList();
            string name = Fighters.Name(fighter);
            Text = "Take a part";
            Font = Theme.Font(9.5f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            ClientSize = new Size(S(760), S(560));
            MinimumSize = new Size(S(560), S(420));
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            MinimizeBox = false;

            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(S(16)), BackColor = Theme.Base };
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var title = new Label { Text = "Take " + Studio.Label(record).ToLowerInvariant() + " from another costume", AutoSize = true, ForeColor = Theme.Text, Font = Theme.Bold(14f) };
            var sub = Note(name + "'s costumes in your game. Other fighters' parts can't fit: their bones are not " + name + "'s.");
            var filter = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Theme.Base, Margin = new Padding(0, S(8), 0, S(8)) };
            foreach (FlatButton b in new[] { same, every }) { b.Size = new Size(S(120), S(32)); b.Margin = new Padding(0, 0, S(8), 0); }
            filter.Controls.AddRange(new Control[] { same, every });
            var note = Note("A part you take comes with its own colors for all 12; change them after in the Color section. Only the look moves over: " + name + " still gets hit and thrown the same.");
            note.MaximumSize = new Size(S(700), 0);
            var buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, BackColor = Theme.Base };
            use.Size = new Size(S(260), S(38)); cancel.Size = new Size(S(110), S(38));
            cancel.Margin = new Padding(0, 0, S(8), 0);
            buttons.Controls.AddRange(new Control[] { use, cancel });
            grid.Controls.Add(title, 0, 0);
            grid.Controls.Add(sub, 0, 1);
            grid.Controls.Add(filter, 0, 2);
            grid.Controls.Add(rows, 0, 3);
            bring.Height = S(34);
            bring.Margin = new Padding(0, S(8), 0, 0);
            bring.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            why.MaximumSize = new Size(S(700), 0);
            grid.Controls.Add(why, 0, 4);
            grid.Controls.Add(bring, 0, 5);
            grid.Controls.Add(note, 0, 6);
            grid.Controls.Add(buttons, 0, 7);
            Controls.Add(grid);

            same.Click += (s, e) => { everyPart = false; Fill(); };
            every.Click += (s, e) => { everyPart = true; Fill(); };
            rows.DrawItem += DrawRow;
            rows.SelectedIndexChanged += (s, e) => Sync();
            rows.DoubleClick += (s, e) => Use();
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            use.Click += (s, e) => Use();
            bring.Click += (s, e) => { bringToo = !bringToo; Sync(); };
            rows.Items.Add("Reading " + name + "'s costumes...");
            Sync();
            Shown += async (s, e) =>
            {
                try { donors = await Task.Run(() => Studio.Donors(game, fighter, source, baseModel, record)); }
                catch (Exception ex) { rows.Items.Clear(); rows.Items.Add("They couldn't be read: " + ex.Message); return; }
                if (!IsDisposed) Fill();
            };
        }

        static Label Note(string text) { return new Label { Text = text, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.Font(9.5f), Margin = new Padding(0, S(2), 0, S(6)) }; }

        // the same part: its name, or a material of this part (Ken's Wear_env and Alternate 3's "wear")
        bool IsSame(Studio.Donor d)
        {
            return d.Part == null || string.Equals(d.Part, record, StringComparison.OrdinalIgnoreCase) || d.Materials.Any(m => mine.Contains(m, StringComparer.OrdinalIgnoreCase))
                || Studio.Label(d.Part) == Studio.Label(record);
        }

        void Fill()
        {
            var shown = donors.Where(d => everyPart || IsSame(d)).OrderByDescending(d => d.Fits).ThenBy(d => d.Gaps.Count).ThenBy(d => d.Costume).Select(d => new Row { Donor = d }).ToList();
            rows.BeginUpdate();
            rows.Items.Clear();
            foreach (Row r in shown) rows.Items.Add(r);
            if (shown.Count == 0) rows.Items.Add(everyPart ? "No other costume of " + Fighters.Name(fighter) + " is in your game" : "No other costume has this part: try Every part");
            rows.EndUpdate();
            int first = shown.FindIndex(r => r.Donor.Fits);
            if (first >= 0) rows.SelectedIndex = first;
            Sync();
        }

        void Sync()
        {
            same.Primary = !everyPart; every.Primary = everyPart;
            same.AccessibleName = "Show the same part only" + (everyPart ? "" : ", picked");
            every.AccessibleName = "Show every part" + (everyPart ? ", picked" : "");
            var row = rows.SelectedItem as Row;
            use.Enabled = row != null && row.Donor.Fits;
            use.Text = row != null && row.Donor.Fits ? "Use " + row.From + "'s " + row.Name.ToLowerInvariant() : "Use it";
            use.AccessibleName = use.Text;
            why.Text = row != null ? row.Donor.Why : "";
            bool can = row != null && row.Donor.Bring != null;
            bring.Visible = can;
            if (can)
            {
                bring.Text = (bringToo ? "✓ " : "") + "Also take " + CostumeGrid.CostumeName(row.Donor.BringFrom) + "'s " + Studio.Label(row.Donor.Bring).ToLowerInvariant() + ", in place of your " + Studio.Label(row.Donor.BringInto).ToLowerInvariant();
                bring.Primary = bringToo;
                bring.AccessibleName = "Also take " + CostumeGrid.CostumeName(row.Donor.BringFrom) + "'s " + Studio.Label(row.Donor.Bring) + " to fill the gaps, " + (bringToo ? "on" : "off");
            }
            foreach (FlatButton b in new[] { same, every, use, bring }) b.Invalidate();
        }

        void Use()
        {
            var row = rows.SelectedItem as Row;
            if (row == null || !row.Donor.Fits) return;
            Picked = row.Donor;
            DialogResult = DialogResult.OK;
            Close();
        }

        void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            using (var back = new SolidBrush(selected ? Theme.ButtonHover : Theme.Well)) e.Graphics.FillRectangle(back, e.Bounds);
            var row = rows.Items[e.Index] as Row;
            var r = Rectangle.Inflate(e.Bounds, -S(10), -S(4));
            if (row == null) { TextRenderer.DrawText(e.Graphics, rows.Items[e.Index].ToString(), rows.Font, r, Theme.Muted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter); return; }
            Color tag = !row.Donor.Fits ? Theme.Warning : row.Donor.Gaps.Count > 0 ? Theme.Accent : Theme.GoodText;
            Font bold = Theme.Bold(10f);   // Theme's own, not disposed
            {
                Size tagSize = TextRenderer.MeasureText(row.Donor.Tag, bold);
                TextRenderer.DrawText(e.Graphics, row.Donor.Tag, bold, new Rectangle(r.Right - tagSize.Width, r.Top, tagSize.Width, S(22)), tag, TextFormatFlags.Right);
                Size nameSize = TextRenderer.MeasureText(row.Name, bold);
                TextRenderer.DrawText(e.Graphics, row.Name, bold, new Point(r.Left, r.Top), Theme.Text);
                TextRenderer.DrawText(e.Graphics, row.From + (row.Donor.Part != null ? "  ·  " + row.Donor.Part : ""), rows.Font, new Point(r.Left + nameSize.Width + S(6), r.Top), Theme.Muted);
            }
            TextRenderer.DrawText(e.Graphics, row.Donor.Why, Theme.Font(9f), new Rectangle(r.Left, r.Top + S(22), r.Width, S(22)), Theme.Muted, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            if ((e.State & DrawItemState.Focus) != 0) e.DrawFocusRectangle();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
