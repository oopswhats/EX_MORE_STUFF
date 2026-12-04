using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ExMoreStuff
{
    // Which version of a mod goes in, when its downloads bring different models (ModVersions): one button per version, the
    // one picked last time focused, Cancel (also Escape and the X) installs nothing.
    class VersionDialog : Form
    {
        public int Picked = -1;

        public VersionDialog(string mod, string[] versions, int start)
        {
            Text = "Which version?";
            Font = Theme.Font(9f);
            BackColor = Theme.Base;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            var title = new Label { Text = "Which version of " + mod + "?", AutoSize = false, AutoEllipsis = true, BackColor = Color.Transparent, Font = Theme.Bold(13f), ForeColor = Theme.Text, Bounds = new Rectangle(22, 18, 456, 30) };
            var about = new Label
            {
                Text = "It comes in " + versions.Length + " versions with a look of their own. One goes in its costume slot; to change to another later, click Other version on its card.",
                AutoSize = false, BackColor = Color.Transparent, Font = Theme.Font(9f), ForeColor = Theme.Muted, Bounds = new Rectangle(22, 52, 456, 40),
            };
            Controls.AddRange(new Control[] { title, about });
            int y = 100;
            var buttons = versions.Select((v, i) =>
            {
                var b = new FlatButton(v, i == start) { Bounds = new Rectangle(24, y + i * 42, 452, 34), AccessibleName = v };
                int index = i;
                b.Click += (s, e) => { Picked = index; DialogResult = DialogResult.OK; };
                return b;
            }).ToArray();
            Controls.AddRange(buttons);
            y += versions.Length * 42 + 10;
            var cancel = new FlatButton("Cancel");
            cancel.Location = new Point(476 - cancel.Width, y);
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; };
            Controls.Add(cancel);
            ClientSize = new Size(500, y + cancel.Height + 20);
            if (start >= 0 && start < buttons.Length) Shown += (s, e) => buttons[start].Focus();
        }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitleBar(Handle); }

        protected override bool ProcessCmdKey(ref Message msg, Keys keys)
        {
            if (keys == Keys.Escape) { DialogResult = DialogResult.Cancel; return true; }
            return base.ProcessCmdKey(ref msg, keys);
        }
    }
}
