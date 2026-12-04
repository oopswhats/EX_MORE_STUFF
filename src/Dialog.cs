using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using static ExMoreStuff.Dpi;

namespace ExMoreStuff
{
    // The app's own dialog (redesign: the Dialogs board), in place of Windows' message box: a heading (the question, or what
    // happened), the text under it, and its choices on the right, the safe one first. Focus starts on the safe one, Escape and
    // the window's X pick it, Enter or Space picks the focused one, the arrow keys go between them. Laid out from the font, so
    // it grows with the text size and Windows' scaling.
    class Dialog : Form
    {
        readonly FlatButton[] buttons;
        int picked;

        Dialog(string title, string text, bool problem, string[] choices, Color? danger, int start = 0, bool stacked = false)
        {
            Text = Program.Title;
            Font = Theme.Font(9.5f);
            BackColor = Color.FromArgb(Theme.Card.R, Theme.Card.G, Theme.Card.B);
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.Font;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            AccessibleRole = AccessibleRole.Dialog;
            AccessibleName = title;
            AccessibleDescription = text;
            int em = Font.Height, wide = em * 30;
            Padding = new Padding(em + em / 3);

            var heading = new Label { Text = title, AutoSize = true, MaximumSize = new Size(wide, 0), Font = Theme.Bold(13f), ForeColor = problem ? Theme.Warning : Theme.Text,
                                      BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, em / 2), AccessibleRole = AccessibleRole.TitleBar };
            Control about = null;
            if (!string.IsNullOrEmpty(text))
            {
                // a long report (what was added, what failed) scrolls in a box instead of growing past the screen
                bool tall = TextRenderer.MeasureText(text, Font, new Size(wide, 0), TextFormatFlags.WordBreak).Height > em * 20;
                about = tall ? (Control)new TextBox { Text = text.Replace("\n", "\r\n"), Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                                                       BackColor = BackColor, ForeColor = Theme.Text, Size = new Size(wide, em * 20), TabStop = false }
                             : new Label { Text = text, AutoSize = true, MaximumSize = new Size(wide, 0), ForeColor = Theme.Text, BackColor = Color.Transparent };
                about.Margin = new Padding(0, 0, 0, em);
                about.AccessibleName = text;
            }

            // stacked: the choices one under the other, as wide as the widest (PickOne), the first (Cancel) on its own below
            buttons = choices.Select((c, i) => new FlatButton(c, stacked ? false : i == choices.Length - 1 && danger == null) { AccessibleName = c, AccessibleRole = AccessibleRole.PushButton,
                                                                                                           Margin = new Padding(em / 2, 0, 0, 0) }).ToArray();
            if (danger != null) buttons[buttons.Length - 1].Fill = danger;
            var row = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Anchor = AnchorStyles.Right,
                                            Padding = new Padding(S(4)), Margin = Padding.Empty, BackColor = Color.Transparent };
            for (int i = 0; i < buttons.Length; i++)
            {
                int index = i;
                FlatButton b = buttons[i];
                b.TabIndex = i;
                b.Click += (s, e) => Pick(index);
                b.GotFocus += (s, e) => row.Invalidate();
                b.LostFocus += (s, e) => row.Invalidate();
                row.Controls.Add(b);
            }
            // the focus ring around the focused choice (FlatButton draws none of its own)
            row.Paint += (s, e) =>
            {
                Control focused = buttons.FirstOrDefault(b => b == ActiveControl && b.Parent == row);
                if (focused == null) return;
                Rectangle r = focused.Bounds;
                r.Inflate(S(3), S(3));
                using (var pen = new Pen(Theme.Accent, S(2f))) e.Graphics.DrawRectangle(pen, r);
            };

            var layout = new TableLayoutPanel { ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Color.Transparent, Dock = DockStyle.Fill };
            layout.Controls.Add(heading);
            if (about != null) layout.Controls.Add(about);
            if (stacked)
            {
                var list = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
                                                 Padding = new Padding(S(4)), Margin = new Padding(0, 0, 0, em / 2), BackColor = Color.Transparent };
                int width = Math.Min(wide, buttons.Skip(1).Max(b => b.Width));
                foreach (FlatButton b in buttons.Skip(1))
                {
                    row.Controls.Remove(b);
                    b.Width = width;
                    b.Margin = new Padding(0, 0, 0, em / 3);
                    list.Controls.Add(b);
                    b.GotFocus += (s, e) => list.Invalidate();
                    b.LostFocus += (s, e) => list.Invalidate();
                }
                list.Paint += (s, e) =>
                {
                    Control focused = buttons.FirstOrDefault(b => b == ActiveControl && b.Parent == list);
                    if (focused == null) return;
                    Rectangle r = focused.Bounds;
                    r.Inflate(S(3), S(3));
                    using (var pen = new Pen(Theme.Accent, S(2f))) e.Graphics.DrawRectangle(pen, r);
                };
                layout.Controls.Add(list);
            }
            layout.Controls.Add(row);
            Controls.Add(layout);
            ActiveControl = buttons[Math.Max(0, Math.Min(buttons.Length - 1, start))];
        }

        void Pick(int index) { picked = index; DialogResult = DialogResult.OK; }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            int focused = Array.IndexOf(buttons, ActiveControl);
            switch (keys)
            {
                case Keys.Escape: Pick(0); return true;
                case Keys.Enter:
                case Keys.Space: Pick(Math.Max(0, focused)); return true;
                case Keys.Left:
                case Keys.Up: ActiveControl = buttons[Math.Max(0, focused - 1)]; return true;
                case Keys.Right:
                case Keys.Down: ActiveControl = buttons[Math.Min(buttons.Length - 1, focused + 1)]; return true;
            }
            return base.ProcessCmdKey(ref msg, keys);
        }

        static int Run(Control owner, string title, string text, bool problem, Color? danger, string[] choices, int start = 0, bool stacked = false)
        {
            using (var dialog = new Dialog(title, text, problem, choices, danger, start, stacked))
            {
                Form form = owner == null ? null : owner.FindForm();
                if (form != null && form.Visible) dialog.ShowDialog(form);
                else { dialog.StartPosition = FormStartPosition.CenterScreen; dialog.ShowDialog(); }
                return dialog.picked;
            }
        }

        /// <summary>Asks `title` (the question), with `text` under it; returns which of `choices` was picked, left to right. The
        /// first is the safe one (where the focus starts, and Escape's), the last the one that does it (orange, or red with
        /// `danger`).</summary>
        public static int Choose(Control owner, string title, string text, bool danger, params string[] choices)
        {
            return Run(owner, title, text, false, danger ? Theme.Warning : (Color?)null, choices);
        }

        /// <summary>One of `options`, one under the other, with Cancel below them (also Escape and the X): its index, or -1.
        /// The focus starts on `start`.</summary>
        public static int PickOne(Control owner, string title, string text, string[] options, int start = 0)
        {
            return Run(owner, title, text, false, null, new[] { "Cancel" }.Concat(options).ToArray(), start + 1, true) - 1;
        }

        /// <summary>A question: true for `yes`, false for `no` (also Escape and the X).</summary>
        public static bool Ask(Control owner, string title, string text, string yes, string no = "Cancel", bool danger = false)
        {
            return Choose(owner, title, text, danger, no, yes) == 1;
        }

        /// <summary>A question most answer with `yes`, as the message box it took the place of had it: the focus starts on
        /// `yes`, so Enter says yes; Escape and the X still say `no`.</summary>
        public static bool AskYesFirst(Control owner, string title, string text, string yes, string no)
        {
            return Run(owner, title, text, false, null, new[] { no, yes }, 1) == 1;
        }

        /// <summary>Something to read before going on (a report, or why something stopped where no page shows it): one OK.
        /// `problem` heads it in the warning color.</summary>
        public static void Tell(Control owner, string title, string text, bool problem = false)
        {
            Run(owner, title, text, problem, null, new[] { "OK" });
        }
    }
}
