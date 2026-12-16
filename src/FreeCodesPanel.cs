using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // Advanced > Free codes: for a creator about to share a costume or stage on GameBanana. A character's seats 8-99 at a
    // glance (free, taken on GameBanana, not free), and any slot or stage code checked (Seats). It warns, never forbids.
    class FreeCodesPanel : Clear
    {
        public Func<string, Image> Portrait;   // the roster's portraits, for the Character list
        string fighter = Fighters.Codes[Fighters.DisplayOrder[0]];
        bool read, reading;
        readonly ScrollList list = new ScrollList { Dock = DockStyle.Fill };
        readonly FlatButton character = new FlatButton("Character  ▾");
        readonly TextBox slot = new TextBox { AccessibleName = "Slot", Width = S(64), MaxLength = 2, BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Bold(11f), TextAlign = HorizontalAlignment.Center };
        readonly TextBox stage = new TextBox { AccessibleName = "Stage code", Width = S(76), MaxLength = 3, BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Bold(11f),
                                               TextAlign = HorizontalAlignment.Center, CharacterCasing = CharacterCasing.Upper };
        readonly ShadowLabel slotAnswer = new ShadowLabel { Wrap = false, Height = ShadowLabel.LineHeight }, stageAnswer = new ShadowLabel { Wrap = false, Height = ShadowLabel.LineHeight };
        readonly ShadowLabel status = new ShadowLabel { Wrap = false, Height = ShadowLabel.LineHeight, Margin = new Padding(S(8), 0, S(8), S(4)), Visible = false };
        readonly SeatGrid grid = new SeatGrid { Margin = new Padding(S(8), S(4), S(8), S(4)) };
        readonly Clear costumeRow = new Clear { Height = S(44), Margin = new Padding(S(8), S(6), S(8), S(2)) }, stageRow = new Clear { Height = S(44), Margin = new Padding(S(8), S(10), S(8), S(2)) };
        ShadowLabel note, stageNote;
        Heading heading;
        int builtWidth;

        public FreeCodesPanel()
        {
            Controls.Add(list);
            character.Click += (s, e) => CharacterPicker.Show(character, fighter, Portrait,
                code => Enumerable.Range(Catalog.FirstCustomCostume, Catalog.LastShared - Catalog.FirstCustomCostume + 1).Count(n => SharedCodes.HeldBy.ContainsKey(SharedCodes.Code(code, n))),
                code => { fighter = code; ShowSeats(); });
            slot.KeyPress += (s, e) => { if (!char.IsControl(e.KeyChar) && !char.IsDigit(e.KeyChar)) e.Handled = true; };
            slot.TextChanged += (s, e) => Answer();
            stage.KeyPress += (s, e) => { if (!char.IsControl(e.KeyChar) && !(char.IsLetterOrDigit(e.KeyChar) && e.KeyChar < 128)) e.Handled = true; };
            stage.TextChanged += (s, e) => Answer();
            status.TextChanged += (s, e) => status.Visible = status.Text.Length > 0;   // no gap when there's nothing to say
            grid.Picked += n => { slot.Text = n.ToString("D2"); slot.Focus(); };
            slotLabel = new ShadowLabel { Text = "Slot", Wrap = false, Height = ShadowLabel.LineHeight };
            costumeRow.Controls.AddRange(new Control[] { character, slotLabel, slot, slotAnswer });
            stageLabel = new ShadowLabel { Text = "Stage code", Wrap = false, Height = ShadowLabel.LineHeight };
            stageRow.Controls.AddRange(new Control[] { stageLabel, stage, stageAnswer });
            character.Location = new Point(0, S(4));
            costumeRow.Resize += (s, e) => LayOutRows();
            stageRow.Resize += (s, e) => LayOutRows();
        }

        readonly ShadowLabel slotLabel, stageLabel;

        static readonly int RowHeight = S(44);

        void LayOutRows()
        {
            int line = ShadowLabel.LineHeight, y = (RowHeight - line) / 2 + S(2);
            foreach (ShadowLabel label in new[] { slotLabel, stageLabel }) label.Width = TextRenderer.MeasureText(label.Text, label.Font).Width + S(8);
            slotLabel.Location = new Point(character.Right + S(18), y);
            slot.Location = new Point(slotLabel.Right + S(2), (RowHeight - slot.Height) / 2);
            slotAnswer.Bounds = new Rectangle(slot.Right + S(14), y, Math.Max(S(10), costumeRow.Width - slot.Right - S(14)), slotAnswer.Height);
            stageLabel.Location = new Point(0, y);
            stage.Location = new Point(stageLabel.Right + S(2), (RowHeight - stage.Height) / 2);
            stageAnswer.Bounds = new Rectangle(stage.Right + S(14), y, Math.Max(S(10), stageRow.Width - stage.Right - S(14)), stageAnswer.Height);
            FitAnswer(slotAnswer, costumeRow);
            FitAnswer(stageAnswer, stageRow);
        }

        // an answer too long for its line (a mod's long name) goes on two, its row taller (it was cut off: "you can still u...")
        static void FitAnswer(ShadowLabel label, Clear row)
        {
            int line = ShadowLabel.LineHeight;
            bool two = TextRenderer.MeasureText(label.Text, label.Font).Width + S(4) > label.Width;
            label.Wrap = two;
            label.Height = two ? 2 * line : line;
            label.Invalidate();
            row.Height = two ? RowHeight + line : RowHeight;   // a change lays the rows out again (Resize)
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (!Visible) return;
            Build();
            if (!read && !reading) { var ignored = Read(); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (Visible && Math.Abs(list.ClientSize.Width - builtWidth) > 4) Build();
        }

        // GameBanana's list (read once per run, shared with Browse Mods): who holds which seat
        async Task Read()
        {
            reading = true;
            status.Text = "Reading GameBanana...";
            try
            {
                SharedCodes.Holders(await GameBanana.All());
                read = true;
                status.Text = !GameBanana.Stale ? "" : "GameBanana isn't answering right now, so seats are checked against its list " +
                              (GameBanana.ReadAt == DateTime.MinValue ? "as EX More Stuff came with it" : "from " + GameBanana.ReadAt.ToString("d MMM yyyy"));
                status.ForeColor = Theme.Warning;
            }
            catch (Exception) { status.Text = "GameBanana isn't answering right now: seats taken there can't be checked. Try again later"; status.ForeColor = Theme.Warning; }
            finally { reading = false; }
            ShowSeats();
        }

        void Build()
        {
            builtWidth = list.ClientSize.Width;
            int width = Math.Max(S(400), list.ClientSize.Width - SystemInformation.VerticalScrollBarWidth - S(16));
            if (heading != null) { heading.Dispose(); note.Dispose(); stageNote.Dispose(); }
            heading = new Heading("Vacant codes", width);
            note = ShadowLabel.Note("Making a costume or stage to share on GameBanana? Check its code here first. Costume slots " + Catalog.FirstCustomCostume + "-" + Catalog.LastShared +
                        " are for sharing; " + Catalog.FirstPersonal + "-" + Catalog.LastPersonal + " are kept for players' own mods. A slot or code the game has, one a mod on GameBanana already uses, " +
                        "one kept for players' own mods or one that isn't vacant shows a warning. Hover a taken seat to see whose it is.", width);
            stageNote = ShadowLabel.Note("Stage codes are three letters or digits that aren't one of the game's (C01-C99 are the catalog's); U12, 1U2, 12U ... are kept for players' own mods.", width);
            foreach (Control c in new Control[] { costumeRow, stageRow, status }) c.Width = width - S(16);
            grid.Width = width - S(16);
            list.SuspendLayout();
            list.Controls.Clear();
            foreach (Control c in new Control[] { heading, note, status, costumeRow, grid, stageRow, stageNote }) { list.Controls.Add(c); list.SetFlowBreak(c, true); }
            list.ResumeLayout();
            ShowSeats();
        }

        // the chosen character's seats, and the answers for what's typed
        void ShowSeats()
        {
            character.Text = Fighters.Name(fighter) + "  ▾";
            character.Width = TextRenderer.MeasureText(character.Text, character.Font).Width + S(36);
            character.Invalidate();
            LayOutRows();
            grid.Fighter = fighter;
            grid.Invalidate();
            Answer();
        }

        void Answer()
        {
            int n;
            Seats.Answer a = int.TryParse(slot.Text, out n) ? Seats.Costume(fighter, n) : null;
            grid.Selected = a != null ? n : 0;
            grid.Invalidate();
            Tell(slotAnswer, a);
            Tell(stageAnswer, stage.Text.Length == 3 ? Seats.Stage(stage.Text) : null);
            FitAnswer(slotAnswer, costumeRow);
            FitAnswer(stageAnswer, stageRow);
        }

        static void Tell(ShadowLabel label, Seats.Answer a)
        {
            label.Text = a == null ? "" : a.Text + (a.Kind == Seats.Kind.Free || a.Kind == Seats.Kind.Invalid ? "" : " (you can still use it)");
            label.ForeColor = a == null || a.Kind == Seats.Kind.Free ? Theme.GoodText : Theme.Warning;
        }
    }

    // A character's seats 8-99 as little numbered chips: free (green number), taken on GameBanana (orange; hover: whose),
    // not free (dim). Clicking one checks it.
    class SeatGrid : Clear
    {
        public string Fighter;
        public int Selected;
        public event Action<int> Picked;
        // another range and its own answers (a docked file's slot picker, user 2026-10-21: colors 30-99, slots its own mods
        // use), and what a pick takes from the one picked (a color pack: its colors' spacing), shown together on hover
        public int First = Catalog.FirstCustomCostume, Last = Catalog.LastSlot;
        public Func<int, Seats.Answer> Answer;
        public int[] Takes = { 0 };
        static readonly int Chip = S(38), Gap = S(5), LegendHeight = S(34), Swatch = S(16);
        readonly ToolTip tip = new ToolTip { InitialDelay = 200 };
        int hover;

        // the legend: a swatch painted here, its word a shadowed label like the page's other text
        static readonly Tuple<Color, string>[] Legend = { Tuple.Create(Theme.Card, "vacant"), Tuple.Create(Color.FromArgb(170, Theme.Accent), "taken on GameBanana"),
                                                          Tuple.Create(Color.FromArgb(170, Theme.OwnBadge), "your own mods"), Tuple.Create(Theme.Well, "not vacant") };
        readonly ShadowLabel[] words;

        public SeatGrid()
        {
            Cursor = Cursors.Hand;
            words = Legend.Select(key => new ShadowLabel { Text = key.Item2, Wrap = false, Height = ShadowLabel.LineHeight, Cursor = Cursors.Default }).ToArray();
            int x = 0;
            foreach (ShadowLabel word in words)
            {
                word.Width = TextRenderer.MeasureText(word.Text, word.Font).Width + S(8);
                word.Left = x + Swatch + S(6);
                x = word.Right + S(16);
            }
            Controls.AddRange(words);
            Clickable(AccessibleRole.Table);
            ArrowKeys = true;
        }

        // the keyboard: the arrow keys go over the seats (whose each is, said as the pointer's tip says it), Space or Enter picks
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int to = Arrow(e.KeyCode, hover > 0 ? hover - First : -1, Count, PerRow);
            if (to >= 0) { hover = First + to; Invalidate(); Said(); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void Press() { var picked = Picked; if (hover > 0 && picked != null) picked(hover); }

        protected override string Spoken
        {
            get { return hover == 0 || (Fighter == null && Answer == null) ? "Slots: the arrow keys go over them" : hover.ToString("D2") + ": " + AnswerFor(hover).Text; }
        }

        int LegendTop { get { return Height - LegendHeight + S(10); } }

        int PerRow { get { return Math.Max(1, (Width + Gap) / (Chip + Gap)); } }
        int Count { get { return Last - First + 1; } }

        Seats.Answer AnswerFor(int n) { return Answer != null ? Answer(n) : Seats.Costume(Fighter, n); }

        // the chips a pick at `n` takes (hovered): n and its pack's other colors
        bool Taking(int n) { return hover > 0 && Takes.Any(t => hover + t == n); }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            int rows = (Count + PerRow - 1) / PerRow;
            int height = rows * (Chip + Gap) + LegendHeight;
            if (Height != height) Height = height;
            foreach (ShadowLabel word in words) word.Top = LegendTop + Swatch / 2 - word.Height / 2 + 1;
        }

        Rectangle ChipAt(int index) { return new Rectangle(index % PerRow * (Chip + Gap), index / PerRow * (Chip + Gap), Chip, Chip); }

        int At(Point p)
        {
            for (int i = 0; i < Count; i++) if (ChipAt(i).Contains(p)) return First + i;
            return 0;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int n = At(e.Location);
            if (n == hover) return;
            hover = n;
            Invalidate();
            tip.SetToolTip(this, n == 0 || (Fighter == null && Answer == null) ? "" : AnswerFor(n).Text);
        }

        protected override void OnMouseLeave(EventArgs e) { hover = 0; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int n = At(e.Location);
            var picked = Picked;
            if (n > 0 && picked != null) picked(n);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Fighter == null && Answer == null) return;
            Graphics g = e.Graphics;
            Smooth(g);
            for (int i = 0; i < Count; i++)
            {
                int n = First + i;
                var kind = AnswerFor(n).Kind;
                Rectangle chip = ChipAt(i);
                Color fill = kind == Seats.Kind.Held ? Color.FromArgb(170, Theme.Accent) : kind == Seats.Kind.Personal ? Color.FromArgb(170, Theme.OwnBadge)
                           : kind == Seats.Kind.NotFree ? Theme.Well : Theme.Card;
                Color text = kind == Seats.Kind.Held ? Theme.OnAccent : kind == Seats.Kind.Personal ? Color.White
                           : kind == Seats.Kind.NotFree ? Color.FromArgb(90, Theme.Muted) : Theme.GoodText;
                using (var path = Theme.Rounded(new RectangleF(chip.X + 0.5f, chip.Y + 0.5f, chip.Width - 1, chip.Height - 1), S(6)))
                {
                    bool taking = Taking(n);
                    using (var brush = new SolidBrush(taking ? ControlPaint.Light(fill, 0.15f) : fill)) g.FillPath(brush, path);
                    Color edge = n == Selected || (taking && Takes.Length > 1) ? Theme.AccentHover : taking ? Color.FromArgb(120, 255, 255, 255) : Theme.Line;
                    using (var pen = new Pen(edge, n == Selected || (taking && Takes.Length > 1) ? S(2f) : 1f)) g.DrawPath(pen, path);
                }
                Theme.Draw(g, n.ToString("D2"), Theme.Bold(9.5f), text, chip, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            // the legend's swatches (its words are labels)
            for (int i = 0; i < Legend.Length; i++)
                using (var path = Theme.Rounded(new RectangleF(words[i].Left - Swatch - S(6), LegendTop, Swatch, Swatch), S(4)))
                using (var brush = new SolidBrush(Legend[i].Item1)) { g.FillPath(brush, path); using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, path); }
        }
    }
}
