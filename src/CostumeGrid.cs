using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // A fighter's game costumes on their Costumes page, to replace: a tile each (the costume's picture in color 1, from
    // CostumeArt, else the fighter's portrait; its name), and for one that plays as another a "Plays as" band and a thick
    // white border, as on the Stages page. Under them, the colors of the costume the mouse was last on (the first at
    // first), each with its number, and then its extra colors (color packs, 30-99) in a row of their own, each with a
    // small on/off switch above it (user 2026-10-17's mockup: "the on/off switch above each custom color").
    class CostumeGrid : Clear
    {
        // the costume pictures are CostumeArt.CellWidth x CellHeight pixels, drawn at the scaling
        public static readonly int TileWidth = S(CostumeArt.CellWidth + 24), NameHeight = S(26), TileHeight = S(CostumeArt.CellHeight + 8) + NameHeight, Gap = S(12);
        static readonly int SwatchWidth = S(CostumeArt.CellWidth * 2 / 3), SwatchHeight = S(CostumeArt.CellHeight * 2 / 3), SwatchGap = S(6), NumberHeight = S(16), StripTitle = S(30);
        public List<int> Costumes = new List<int>();
        public string Fighter;   // its code, for the pictures
        public Image Portrait;
        public Func<int, string> PlaysAs = n => null;   // what the costume plays as, or null
        public event Action<int> Clicked;
        int hover = -1, shown;

        /// <summary>An extra color of a costume: its number, its picture (null while it loads), whether it's on, and the
        /// switch's doing (on or off).</summary>
        public sealed class Extra { public int Number; public Func<Image> Picture; public Func<bool> On; public Action<bool> Switch; }
        public Func<int, List<Extra>> Extras = n => new List<Extra>();
        static readonly int SwitchHeight = S(18), SwitchWidth = S(34), SwitchGap = S(4);
        readonly List<Tuple<Rectangle, Extra>> switches = new List<Tuple<Rectangle, Extra>>();   // where each switch was drawn

        public static string CostumeName(int n) { return n == 1 ? "Original" : "Alternate " + (n - 1); }

        public CostumeGrid(int width)
        {
            Width = width;
            Margin = new Padding(S(6), 0, S(6), S(16));
            Clickable(AccessibleRole.Table);
            ArrowKeys = true;
        }

        // the keyboard: the arrow keys go over the costumes and then the shown one's extra colors' switches; Space or
        // Enter picks the costume or flips the switch
        int place = -1;

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int extras = shown < Costumes.Count ? Extras(Costumes[shown]).Count : 0;
            int to = place >= Costumes.Count && (e.KeyCode == Keys.Left || e.KeyCode == Keys.Right)
                ? Costumes.Count + Math.Max(0, Math.Min(extras - 1, place - Costumes.Count + (e.KeyCode == Keys.Left ? -1 : 1)))
                : Arrow(e.KeyCode, place, Costumes.Count + extras, PerRow);
            if (to >= 0)
            {
                place = to;
                if (place < Costumes.Count) hover = shown = place;
                Invalidate();
                Said();
                e.Handled = true;
            }
            base.OnKeyDown(e);
        }

        protected override void Press()
        {
            if (place < 0) return;
            if (place < Costumes.Count) { var clicked = Clicked; if (clicked != null) clicked(Costumes[place]); return; }
            var extras = Extras(Costumes[shown]);
            Extra x = place - Costumes.Count < extras.Count ? extras[place - Costumes.Count] : null;
            if (x != null) { x.Switch(!x.On()); Invalidate(); Said(); }
        }

        protected override string Spoken
        {
            get
            {
                if (place < 0 || shown >= Costumes.Count) return "Costumes: the arrow keys pick one";
                if (place < Costumes.Count)
                {
                    string playsAs = PlaysAs(Costumes[place]);
                    return CostumeName(Costumes[place]) + (playsAs != null ? ", plays as " + playsAs : "");
                }
                var extras = Extras(Costumes[shown]);
                Extra x = place - Costumes.Count < extras.Count ? extras[place - Costumes.Count] : null;
                return x == null ? "" : CostumeName(Costumes[shown]) + " extra color " + x.Number + (x.On() ? ", on" : ", off");
            }
        }

        int PerRow { get { return Math.Max(1, (Width + Gap) / (TileWidth + Gap)); } }
        int SwatchesPerRow { get { return Math.Max(1, (Width + SwatchGap) / (SwatchWidth + SwatchGap)); } }
        int TilesHeight { get { return (Costumes.Count + PerRow - 1) / PerRow * (TileHeight + Gap); } }

        // the colors' rows: as many as the costume with the most colors needs, so the page doesn't jump between costumes
        int StripRows { get { return Costumes.Count == 0 ? 0 : Costumes.Max(n => (CostumeArt.Colors(Fighter, n) + SwatchesPerRow - 1) / SwatchesPerRow); } }
        int ExtraRows(int costume) { int n = Extras(costume).Count; return n == 0 ? 0 : (n + SwatchesPerRow - 1) / SwatchesPerRow; }
        int ExtraRowHeight { get { return SwitchHeight + SwitchGap + SwatchHeight + NumberHeight + SwatchGap; } }

        public void Lay()
        {
            int rows = StripRows, extra = Costumes.Count == 0 ? 0 : Costumes.Max(n => ExtraRows(n));
            Height = Math.Max(1, TilesHeight + (rows > 0 || extra > 0 ? StripTitle + rows * (SwatchHeight + NumberHeight + SwatchGap) + (extra > 0 ? S(6) + extra * ExtraRowHeight : 0) : 0));
            Invalidate();
        }

        Rectangle Tile(int i) { return new Rectangle(i % PerRow * (TileWidth + Gap), i / PerRow * (TileHeight + Gap), TileWidth, TileHeight); }

        int At(Point p) { for (int i = 0; i < Costumes.Count; i++) if (Tile(i).Contains(p)) return i; return -1; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int at = At(e.Location);
            bool overSwitch = switches.Any(s => s.Item1.Contains(e.Location));
            if (at == hover) { Cursor = at >= 0 || overSwitch ? Cursors.Hand : Cursors.Default; return; }
            hover = at;
            if (at >= 0) shown = at;   // the colors stay on the last costume pointed at
            Cursor = at >= 0 || overSwitch ? Cursors.Hand : Cursors.Default;
            Invalidate();
        }

        protected override void OnMouseLeave(EventArgs e) { hover = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            var flip = switches.FirstOrDefault(s => s.Item1.Contains(e.Location));
            if (flip != null) { flip.Item2.Switch(!flip.Item2.On()); Invalidate(); return; }   // an extra color on or off
            int at = At(e.Location);
            var clicked = Clicked;
            if (at >= 0 && clicked != null) clicked(Costumes[at]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Smooth(g);
            for (int i = 0; i < Costumes.Count; i++)
            {
                Rectangle r = Tile(i);
                string playsAs = PlaysAs(Costumes[i]);
                using (var path = Theme.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), S(8)))
                {
                    using (var fill = new SolidBrush(i == hover ? Theme.TileHover : Theme.Card)) g.FillPath(fill, path);
                    g.SetClip(path);
                    var picture = new Rectangle(r.X, r.Y, r.Width, r.Height - NameHeight);
                    using (var well = new SolidBrush(Theme.Well)) g.FillRectangle(well, picture);
                    Image art = CostumeArt.Picture(Fighter, Costumes[i], 1);
                    if (art != null) g.DrawImage(art, picture.X + (picture.Width - S(art.Width)) / 2, picture.Bottom - S(art.Height) - S(4), S(art.Width), S(art.Height));
                    else if (Portrait != null) Theme.Fit(g, Portrait, picture, false);
                    if (playsAs != null)
                    {
                        var band = new Rectangle(r.X, picture.Bottom - S(26), r.Width, S(26));
                        using (var shade = new SolidBrush(Color.FromArgb(225, Theme.Well))) g.FillRectangle(shade, band);
                        Theme.Draw(g, "Plays as " + playsAs, Theme.Bold(8.5f), Theme.GoodText, new Rectangle(band.X + S(4), band.Y, band.Width - S(8), band.Height),
                            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    }
                    g.ResetClip();
                    if (playsAs != null)
                        using (var inner = Theme.Rounded(new RectangleF(r.X + S(2), r.Y + S(2), r.Width - S(4), r.Height - S(4)), S(7)))
                        using (var pen = new Pen(Color.White, S(4f))) g.DrawPath(pen, inner);
                    else
                        using (var pen = new Pen(i == hover || (i == shown && StripRows > 0) ? Theme.Accent : Theme.Line, i == hover ? S(2f) : 1f)) g.DrawPath(pen, path);
                }
                Theme.Draw(g, CostumeName(Costumes[i]), Theme.Font(9f), Theme.Text, new Rectangle(r.X + S(4), r.Bottom - NameHeight, r.Width - S(8), NameHeight),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
            PaintColors(g);
        }

        // the colors of the costume last pointed at, numbered like the game's color select
        void PaintColors(Graphics g)
        {
            switches.Clear();
            if ((StripRows == 0 && Costumes.All(n => ExtraRows(n) == 0)) || shown >= Costumes.Count) return;
            int costume = Costumes[shown], count = CostumeArt.Colors(Fighter, costume), top = TilesHeight;
            PaintExtras(g, costume, top + StripTitle + (count + SwatchesPerRow - 1) / SwatchesPerRow * (SwatchHeight + NumberHeight + SwatchGap) + (count > 0 ? S(6) : NumberHeight + S(10)));
            Theme.Draw(g, CostumeName(costume) + "'s colors", Theme.Bold(10.5f), Theme.Text, new Rectangle(0, top, Width, StripTitle - S(6)),
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            if (count == 0)
            {
                Theme.Draw(g, "No pictures of this costume's colors", Theme.Font(9f), Theme.Muted, new Rectangle(0, top + StripTitle, Width, NumberHeight + S(4)),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }
            for (int c = 1; c <= count; c++)
            {
                int column = (c - 1) % SwatchesPerRow, row = (c - 1) / SwatchesPerRow;
                var cell = new Rectangle(column * (SwatchWidth + SwatchGap), top + StripTitle + row * (SwatchHeight + NumberHeight + SwatchGap), SwatchWidth, SwatchHeight);
                using (var path = Theme.Rounded(new RectangleF(cell.X + 0.5f, cell.Y + 0.5f, cell.Width - 1, cell.Height - 1), S(6)))
                {
                    using (var well = new SolidBrush(Theme.Well)) g.FillPath(well, path);
                    Image art = CostumeArt.Picture(Fighter, costume, c);
                    if (art != null)
                    {
                        g.SetClip(path);
                        g.DrawImage(art, cell);
                        g.ResetClip();
                    }
                    using (var pen = new Pen(Theme.Line)) g.DrawPath(pen, path);
                    Theme.Draw(g, c.ToString(), Theme.Font(8.5f), art != null ? Theme.Text : Theme.Off, new Rectangle(cell.X, cell.Bottom, cell.Width, NumberHeight),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
            }
        }

        // the costume's extra colors from `top`: each a switch, its picture (dimmed while off) and its number in bold
        void PaintExtras(Graphics g, int costume, int top)
        {
            var extras = Extras(costume);
            for (int i = 0; i < extras.Count; i++)
            {
                Extra x = extras[i];
                bool on = x.On();
                int column = i % SwatchesPerRow, row = i / SwatchesPerRow, left = column * (SwatchWidth + SwatchGap), y = top + row * ExtraRowHeight;
                var knob = new Rectangle(left + (SwatchWidth - SwitchWidth) / 2, y, SwitchWidth, SwitchHeight);
                switches.Add(Tuple.Create(Rectangle.Inflate(knob, S(4), S(3)), x));
                if (Focused && place == Costumes.Count + i)
                    using (var ring = Theme.Rounded(Rectangle.Inflate(knob, S(3), S(3)), SwitchHeight / 2f + S(3)))
                    using (var pen = new Pen(Theme.AccentHover, S(2f))) g.DrawPath(pen, ring);
                using (var pill = Theme.Rounded(knob, SwitchHeight / 2f))
                using (var fill = new SolidBrush(on ? Theme.Accent : Theme.Off)) g.FillPath(fill, pill);
                int d = SwitchHeight - S(6);
                using (var white = new SolidBrush(Color.White)) g.FillEllipse(white, on ? knob.Right - S(3) - d : knob.X + S(3), knob.Y + S(3), d, d);
                var cell = new Rectangle(left, y + SwitchHeight + SwitchGap, SwatchWidth, SwatchHeight);
                using (var path = Theme.Rounded(new RectangleF(cell.X + 0.5f, cell.Y + 0.5f, cell.Width - 1, cell.Height - 1), S(6)))
                {
                    using (var well = new SolidBrush(Theme.Well)) g.FillPath(well, path);
                    Image art = x.Picture();
                    if (art != null)
                    {
                        g.SetClip(path);
                        Theme.Fit(g, art, cell, false);
                        if (!on) using (var dim = new SolidBrush(Color.FromArgb(150, Theme.Well))) g.FillRectangle(dim, cell);   // off
                        g.ResetClip();
                    }
                    using (var pen = new Pen(on ? Theme.Line : Theme.Off)) g.DrawPath(pen, path);
                }
                Theme.Draw(g, x.Number.ToString(), Theme.Bold(8.5f), on ? Theme.Text : Theme.Off, new Rectangle(cell.X, cell.Bottom, cell.Width, NumberHeight),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }
}
