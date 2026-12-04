using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExMoreStuff
{
    // Costume creation's New costume... (user 2026-10-25: "how do I start from a new char/costume"): the fighter, the
    // costume it starts from (the Original, or one of the player's own installed: CostumeEdit.NewCostume), and its name.
    class NewCostumeDialog : Form
    {
        readonly string game;
        readonly ComboBox fighter = Combo(), from = Combo();
        readonly TextBox name = new TextBox { BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(10.5f) };
        readonly Label note = new Label { AutoSize = false, ForeColor = Theme.Muted, BackColor = Color.Transparent, Font = Theme.Font(9f) };
        readonly FlatButton make = new FlatButton("Make it and edit", true), cancel = new FlatButton("Cancel");
        readonly List<string> codes;
        List<int> starts = new List<int>();
        bool named;   // the player typed a name of their own: it isn't made up again

        public string Fighter { get { return fighter.SelectedIndex >= 0 ? codes[fighter.SelectedIndex] : null; } }
        public int From { get { return from.SelectedIndex >= 0 ? starts[from.SelectedIndex] : 0; } }
        public string CostumeName { get { return name.Text.Trim(); } }

        public NewCostumeDialog(string game, string selected)
        {
            this.game = game;
            Text = "New costume";
            Font = Theme.Font(9.5f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 372);
            int x = 22, w = 416, y = 20;
            Controls.Add(Small("Fighter", x, y)); y += 24;
            fighter.Bounds = new Rectangle(x, y, w, 30); y += 44;
            Controls.Add(Small("Start from", x, y)); y += 24;
            from.Bounds = new Rectangle(x, y, w, 30); y += 44;
            Controls.Add(Small("Name", x, y)); y += 24;
            name.Bounds = new Rectangle(x, y, w, 28); y += 40;
            note.Bounds = new Rectangle(x, y, w, 76);
            note.Text = "It's a copy in a free slot of your own, docked: out of the game while you edit it. Install it (or share it) when it's ready. " +
                        "Only the Original or a costume of your own can be the start: the game's alternates and DLC costumes are bought.";
            make.Bounds = new Rectangle(ClientSize.Width - 22 - 170, ClientSize.Height - 22 - 40, 170, 40);
            cancel.Bounds = new Rectangle(make.Left - 8 - 110, make.Top, 110, 40);
            Controls.AddRange(new Control[] { fighter, from, name, note, make, cancel });

            // the fighters this game has (their Original there)
            codes = Fighters.Codes.Where(f => CostumeSwaps.GameCostumes(game, f).Contains(1)).OrderBy(Fighters.Name).ToList();
            foreach (string f in codes) fighter.Items.Add(Fighters.Name(f));
            fighter.SelectedIndexChanged += (s, e) => Starts();
            from.SelectedIndexChanged += (s, e) => Suggest();
            name.TextChanged += (s, e) => { if (name.Focused) named = name.Text.Trim().Length > 0; make.Enabled = CostumeName.Length > 0 && From > 0; };
            make.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            AcceptButton = null;
            int at = selected != null ? codes.IndexOf(selected) : -1;
            fighter.SelectedIndex = at >= 0 ? at : codes.Count > 0 ? 0 : -1;
        }

        static Label Small(string text, int x, int y)
        {
            return new Label { Text = text, Bounds = new Rectangle(x, y, 300, 22), ForeColor = Theme.Muted, BackColor = Color.Transparent, Font = Theme.Font(9.5f) };
        }

        static ComboBox Combo()
        {
            var box = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, BackColor = Theme.Button, ForeColor = Theme.Text, Font = Theme.Font(10f), DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 24, MaxDropDownItems = 16 };
            box.DrawItem += (s, e) =>
            {
                if (e.Index < 0) return;
                bool lit = (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0;
                using (var back = new SolidBrush(lit ? Theme.ButtonHover : Theme.Button)) e.Graphics.FillRectangle(back, e.Bounds);
                TextRenderer.DrawText(e.Graphics, box.Items[e.Index].ToString(), box.Font, Rectangle.Inflate(e.Bounds, -6, 0), Theme.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            };
            return box;
        }

        // the costumes the fighter can start from: the Original, then the player's own installed
        void Starts()
        {
            from.Items.Clear();
            starts = new List<int>();
            if (Fighter == null) return;
            starts.Add(1);
            from.Items.Add("Original (the game's)");
            foreach (Installed r in Installer.Load(game).Where(r => r.Item.IsCostume && r.Item.Fighter == Fighter).OrderBy(r => r.Item.Slot))
            {
                if (!CostumeSwaps.CostumeFiles(game, Fighter, r.Item.Slot).ContainsKey(".obj.emo")) continue;
                starts.Add(r.Item.Slot);
                from.Items.Add(Weight.Name(r) + "   (slot " + r.Item.Slot.ToString("D2") + ")");
            }
            from.SelectedIndex = 0;
        }

        void Suggest()
        {
            if (!named && Fighter != null) name.Text = "My " + Fighters.Name(Fighter) + (From == 1 ? "" : " " + From.ToString("D2"));
            make.Enabled = CostumeName.Length > 0 && From > 0;
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); return true; }
            if (keys == Keys.Enter && make.Enabled) { DialogResult = DialogResult.OK; Close(); return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
