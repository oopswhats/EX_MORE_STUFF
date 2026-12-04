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
    // The View window's Parts tab: the Character Studio's editor (Studio; mockup StudioEdit). A part picked in the list or
    // on the fighter is recolored (this color or all), hidden, or put back as the game's costume it was copied from has it.
    partial class CostumeViewer
    {
        readonly FlatButton partsTab = new FlatButton("Parts");
        readonly Panel partsPage = Page();
        readonly ListBox partList = new ListBox { BorderStyle = BorderStyle.None, BackColor = Theme.Well, ForeColor = Theme.Text, Font = Theme.Font(10f), IntegralHeight = false, Height = S(160), AccessibleName = "Parts" };
        readonly Label partTitle = new Label { AutoSize = true, ForeColor = Theme.Text, BackColor = Color.Transparent, Font = Theme.Bold(11f), Margin = new Padding(0, S(8), 0, S(2)) };
        readonly FlatButton oneColor = new FlatButton("This color") { AccessibleName = "Change this color only" }, allColors = new FlatButton("All colors") { AccessibleName = "Change all colors" };
        readonly FlatButton partColor = new FlatButton("Change Color", true) { AccessibleName = "Change the part's color" };
        readonly Label allNote = Small("");   // All colors picked: says the changes go to every color (user 2026-12-04)
        readonly ValueSlider keep = new ValueSlider { Maximum = 100, Step = 5, Value = 80, Height = S(28), AccessibleName = "Keep folds and shading" };
        readonly Label keepText = Small("");
        readonly FlatButton hidePart = new FlatButton("Hide it") { AccessibleName = "Hide the part" }, putBack = new FlatButton("Put it back") { AccessibleName = "Put the part back as the game's costume has it" };
        readonly FlatButton glowColor = new FlatButton("Glow color...") { AccessibleName = "Glow color" };
        // the glow's strength (user 2026-12-04: the slider jumped to extremes): − and + buttons, 0.1 a step, or a value typed
        // in the box between them (Enter, or leaving it); 0 off, up to 3
        readonly FlatButton glowLess = new FlatButton("−") { AccessibleName = "Less glow" }, glowMore = new FlatButton("+") { AccessibleName = "More glow" };
        readonly TextBox glowBox = new TextBox { BackColor = Theme.Well, ForeColor = Theme.Text, BorderStyle = BorderStyle.FixedSingle, Font = Theme.Font(10.5f), TextAlign = HorizontalAlignment.Center, AccessibleName = "Glow strength, 0 is off" };
        const double GlowStep = 0.1, GlowMax = 3.0, GlowStart = 0.5;   // GlowStart: a glow color picked while it's off
        double glowValue;
        readonly Label glowText = Small("");
        readonly FlatButton trimLine = new FlatButton("Neon line along its edges") { AccessibleName = "Neon line along the part's edges" };
        readonly FlatButton takePart = new FlatButton("Take it from another costume...") { AccessibleName = "Take the part from another costume" };
        byte[] baseModel;   // the model as copied, before trims (Studio.BaseModel)
        bool remodel;       // the model changed: posed again at the next drawing
        readonly FlatButton checkSave = new FlatButton("Check and save...", true) { AccessibleName = "Check and save" };
        List<string> partNames = new List<string>();
        bool everyColor;
        byte[] firstModel;   // the model as opened, for a part shown again when the game's costume isn't known
        readonly Dictionary<int, byte[]> firstCol = new Dictionary<int, byte[]>(), firstEmm = new Dictionary<int, byte[]>();   // the colors as opened, likewise

        string Fighter { get { return stem.Substring(0, 3).ToUpperInvariant(); } }
        string Part { get { return partList.SelectedIndex >= 0 && partList.SelectedIndex < partNames.Count ? partNames[partList.SelectedIndex] : null; } }
        int Source { get { return Studio.Source(edit.Package); } }   // the game costume it was copied from, 0 unknown
        IEnumerable<int> Scope { get { return everyColor ? Enumerable.Range(1, 10).Where(c => edit.Col(c) != null) : new[] { Own }; } }

        /// <summary>Opens on the Parts tab (the Character Studio's editor).</summary>
        public void StartOnParts() { ShowPage("parts"); }

        void BuildParts()
        {
            var table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoScroll = true, BackColor = Color.Transparent, Padding = new Padding(Inset - S(3), 0, Inset - S(3), 0) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            Action<Control, int> row = (c, span) =>
            {
                c.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
                table.Controls.Add(c);
                table.SetColumnSpan(c, span);
            };
            Func<string, Label> heading = text => { var l = Small(text); l.AutoSize = true; l.Margin = new Padding(0, S(10), 0, S(2)); return l; };
            checkSave.Height = S(36);
            row(checkSave, 2);
            row(heading("Parts: pick one here or click it on the fighter"), 2);
            row(partList, 2);
            row(partTitle, 2);
            row(heading("Color"), 2);
            foreach (FlatButton b in new[] { oneColor, allColors, partColor, hidePart, putBack }) b.Height = S(36);
            row(partColor, 2);   // first, the toggles for which colors it changes under it (user 2026-12-04)
            row(oneColor, 1); row(allColors, 1);
            allNote.AutoSize = true; allNote.MaximumSize = new Size(Inner, 0); allNote.ForeColor = Theme.Warning; allNote.Margin = new Padding(0, S(4), 0, S(2));
            allNote.Text = "⚠ Changes now go to all colors of this costume, not only color 1.";
            allNote.Visible = false;
            row(allNote, 2);
            row(heading("Keep folds and shading"), 1); keepText.TextAlign = ContentAlignment.TopRight; keepText.Margin = new Padding(0, S(10), 0, S(2)); row(keepText, 1);
            row(keep, 2);
            row(heading("Glow"), 1); glowText.TextAlign = ContentAlignment.TopRight; glowText.Margin = new Padding(0, S(10), 0, S(2)); row(glowText, 1);
            glowColor.Height = S(36);
            var stepper = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.Transparent, Margin = new Padding(0) };
            glowLess.Size = glowMore.Size = new Size(S(40), S(36));
            glowBox.Width = S(56);
            glowLess.Margin = glowMore.Margin = new Padding(0, 0, S(4), 0);
            glowBox.Margin = new Padding(0, S(5), S(4), 0);
            stepper.Controls.AddRange(new Control[] { glowLess, glowBox, glowMore });
            row(stepper, 1); row(glowColor, 1);
            trimLine.Height = S(36);
            row(trimLine, 2);
            row(heading("Shape"), 2);
            row(hidePart, 1); row(putBack, 1);
            takePart.Height = S(36);
            row(takePart, 2);
            var note = Small("Hiding only changes the look: hits still land where the fighter's body is, as on the Original.");
            note.AutoSize = true; note.MaximumSize = new Size(Inner, 0);
            row(note, 2);
            partsPage.Controls.Add(table);

            partList.SelectedIndexChanged += (s, e) => { SyncPart(); if (!quietParts) FlashPart(); };
            partList.Disposed += (s, e) => StopFlash();
            oneColor.Click += (s, e) => { everyColor = false; SyncPart(); };
            allColors.Click += (s, e) => { everyColor = true; SyncPart(); };
            keep.ValueChanged += () => keepText.Text = keep.Value + "%";
            keepText.Text = keep.Value + "%";
            partColor.Click += (s, e) => TurnPart();
            hidePart.Click += (s, e) => HidePart();
            putBack.Click += (s, e) => PutPartBack();
            glowLess.Click += (s, e) => StepGlow(-1);
            glowMore.Click += (s, e) => StepGlow(+1);
            glowBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; TypedGlow(); } };
            glowBox.Leave += (s, e) => TypedGlow();
            glowColor.Click += (s, e) => PickGlow();
            trimLine.Click += (s, e) => ToggleTrim();
            takePart.Click += (s, e) => TakePart();
            checkSave.Click += async (s, e) => await CheckAndSave();
            tips.SetToolTip(takePart, "The same part (or another) from one of the fighter's other costumes in your game, put in this one's place");
            tips.SetToolTip(trimLine, "A glowing line along the part's open edges (cuffs, hems, collar), in its glow color: one for all colors");
            tips.SetToolTip(glowLess, "Less glow (0.1 a click); 0 is off");
            tips.SetToolTip(glowMore, "More glow (0.1 a click): the game's own glowing material, as C.Viper's neon lines");
            tips.SetToolTip(glowBox, "Type a strength from 0 (off) to 3, then Enter");
            tips.SetToolTip(partColor, "Pick the color the part turns to; its folds and shading stay as the slider below says");
            tips.SetToolTip(keep, "100%: every fold and shadow as it was. Lower: a flatter color");
            tips.SetToolTip(putBack, "The part as the game's costume this was copied from has it: its colors, shown again");
        }

        // the parts list follows the model (a part hidden says so)
        void ShowParts()
        {
            if (edit == null || costume == null) return;
            byte[] emo = edit.Get(".obj.emo");
            if (emo == null) return;
            if (firstModel == null)
            {
                firstModel = emo;
                for (int c = 1; c <= 10; c++) { firstCol[c] = edit.Col(c); firstEmm[c] = edit.Emm(c); }
            }
            string kept = Part;
            partNames = Studio.Parts(emo, Fighter);
            partList.BeginUpdate();
            partList.Items.Clear();
            foreach (string p in partNames) partList.Items.Add(Pretty(p) + (Studio.IsHidden(emo, p) ? "   (hidden)" : ""));
            partList.EndUpdate();
            int at = kept != null ? partNames.FindIndex(p => string.Equals(p, kept, StringComparison.OrdinalIgnoreCase)) : -1;
            quietParts = true;   // the list refilled after an edit: no flash
            partList.SelectedIndex = at >= 0 ? at : partNames.Count > 0 ? 0 : -1;
            quietParts = false;
            SyncPart();
        }

        // A part picked (in the list or on the fighter) flashes 3 times white and back in the picture shown (user
        // 2026-12-04), from the last drawing's map of what each pixel shows (CostumeRender.Pick): no drawing again.
        bool quietParts;
        Timer flashTimer;
        Bitmap flashPlain, flashWhite;
        int flashStep;

        void FlashPart()
        {
            StopFlash();
            string part = Part;
            var plain = picture.Image as Bitmap;
            var pick = shownPick;
            if (part == null || plain == null || pick == null || plain.Width != pick.Width || plain.Height != pick.Height) return;
            var white = new Bitmap(plain);
            var data = white.LockBits(new Rectangle(0, 0, white.Width, white.Height), System.Drawing.Imaging.ImageLockMode.ReadWrite, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            var px = new byte[data.Stride * white.Height];
            System.Runtime.InteropServices.Marshal.Copy(data.Scan0, px, 0, px.Length);
            bool any = false;
            for (int y = 0; y < white.Height; y++)
                for (int x = 0; x < white.Width; x++)
                {
                    if (!string.Equals(pick.MaterialAt(x, y), part, StringComparison.OrdinalIgnoreCase)) continue;
                    int o = y * data.Stride + x * 4;
                    for (int k = 0; k < 3; k++) px[o + k] = (byte)(px[o + k] + (255 - px[o + k]) * 0.85);   // nearly white, a trace of its shading
                    any = true;
                }
            System.Runtime.InteropServices.Marshal.Copy(px, 0, data.Scan0, px.Length);
            white.UnlockBits(data);
            if (!any) { white.Dispose(); return; }   // not in sight (hidden, or behind)
            flashPlain = plain; flashWhite = white; flashStep = 1;
            picture.Image = white;
            flashTimer = new Timer { Interval = 150 };
            flashTimer.Tick += (s, e) =>
            {
                flashStep++;
                if (flashStep >= 6) { StopFlash(); return; }   // white, back, white, back, white, back
                picture.Image = flashStep % 2 == 1 ? flashWhite : flashPlain;
            };
            flashTimer.Start();
        }

        // the flash ends (or a new drawing comes): the plain picture back, the white copy gone
        void StopFlash()
        {
            if (flashTimer != null) { flashTimer.Stop(); flashTimer.Dispose(); flashTimer = null; }
            if (flashWhite != null)
            {
                if (picture.Image == flashWhite) picture.Image = flashPlain;
                flashWhite.Dispose();
                flashWhite = null;
            }
            flashPlain = null;
        }

        static string Pretty(string material) { return Studio.Label(material); }

        void SyncPart()
        {
            string part = Part;
            bool on = part != null && Editable;
            int source = edit != null ? Source : 0;
            var taken = part != null && source > 0 ? Studio.Swaps(edit.Package).FirstOrDefault(s => Same(s.Part, Studio.RecordOf(edit.Get(".obj.emo"), part))) : null;
            partTitle.Text = part == null ? "No part picked" : Pretty(part) + "   (" + part + (source > 0 ? ", from " + CostumeGrid.CostumeName(taken != null ? taken.Costume : source) : "") + ")";
            partList.AccessibleDescription = part == null ? null : "Material " + part;
            oneColor.Text = "Color " + Own + " only";
            oneColor.Primary = !everyColor; allColors.Primary = everyColor;
            allNote.Text = "⚠ Changes now go to all colors of this costume, not only color " + Own + ".";
            allNote.Visible = everyColor;
            oneColor.AccessibleName = "Change color " + Own + " only" + (everyColor ? "" : ", picked");
            allColors.AccessibleName = "Change all colors" + (everyColor ? ", picked" : "");
            bool hidden = on && Studio.IsHidden(edit.Get(".obj.emo"), part);
            hidePart.Text = hidden ? "Show it" : "Hide it";
            hidePart.AccessibleName = (hidden ? "Show " : "Hide ") + (part ?? "the part");
            putBack.Text = "Put it back";
            Color glow; double strength;
            Studio.Glow(on ? edit.Emm(Own) : null, part, out glow, out strength);
            glowValue = Math.Round(Math.Max(0, Math.Min(GlowMax, strength)), 2);
            SyncGlowText();
            glowColor.Fill = glow != Color.Empty ? glow : (Color?)null;
            foreach (Control c in new Control[] { oneColor, allColors, partColor, keep, hidePart, glowLess, glowMore, glowBox, glowColor }) c.Enabled = on;
            glowLess.Enabled = on && glowValue > 0;
            glowMore.Enabled = on && glowValue < GlowMax;
            trimLine.Enabled = on && Base() != null;
            trimLine.Primary = trimLine.Enabled && Studio.Trimmed(edit.Get(".obj.emo"), Base()).Contains(part, StringComparer.OrdinalIgnoreCase);
            trimLine.AccessibleName = "Neon line along the part's edges, " + (trimLine.Primary ? "on" : "off");
            putBack.Enabled = on && source > 0;
            string record = on ? Studio.RecordOf(edit.Get(".obj.emo"), part) : null;
            takePart.Text = "Take " + (record != null ? Pretty(record).ToLowerInvariant() : "it") + " from another costume...";
            takePart.AccessibleName = "Take " + (record != null ? Pretty(record) : "the part") + " from another costume";
            takePart.Enabled = record != null && Base() != null;
            foreach (FlatButton b in new[] { oneColor, allColors, hidePart, putBack, partColor, glowColor, trimLine, takePart }) b.Invalidate();
        }

        // a click on the fighter: its part picked
        void PickPart(string material)
        {
            int at = partNames.FindIndex(p => string.Equals(p, material, StringComparison.OrdinalIgnoreCase));
            if (at < 0) { info.ForeColor = Theme.Muted; info.Text = "That's " + material + ", not a part of this model"; return; }
            partList.SelectedIndex = at;
            info.ForeColor = Theme.Muted;
            info.Text = "Part " + Pretty(material);
        }

        // The part turned to a color picked (Studio.Recolor): this color drawn as it's picked, the others (All colors) after.
        void TurnPart()
        {
            string part = Part;
            if (part == null || !Editable) return;
            byte[] emo = edit.Get(".obj.emo");
            string fighter = Fighter;
            int own = Own;
            var colors = Scope.ToList();
            var before = colors.ToDictionary(c => c, c => edit.Col(c));
            double k = keep.Value / 100.0;
            Color asked = Color.Empty, drawing = Color.Empty;
            Action preview = null;
            preview = () =>
            {
                if (drawing != Color.Empty || asked == Color.Empty) return;
                drawing = asked;
                Color c = asked;
                Task.Run(() => Studio.Recolor(before[own], emo, fighter, part, c, k)).ContinueWith(t => OnWindow(() =>
                {
                    drawing = Color.Empty;
                    if (t.Exception == null) { edit.SetCol(own, t.Result); Changed(); }
                    if (asked != c) preview();
                }));
            };
            bool picked;
            using (var picker = new ColorPicker(Studio.MainColor(before[own], emo, fighter, part), "Turn " + Pretty(part) + " to"))
            {
                picker.Changing += c => { asked = c; preview(); };
                picked = picker.Pick(partColor);
            }
            if (!picked || asked == Color.Empty) { edit.SetCol(own, before[own]); Changed(); return; }
            Color final = asked;
            SetEnabled(false);
            info.ForeColor = Theme.Muted;
            info.Text = "Turning " + Pretty(part) + " to the color in " + (colors.Count == 1 ? "color " + own : colors.Count + " colors") + "...";
            Task.Run(() => colors.AsParallel().ToDictionary(c => c, c => Studio.Recolor(before[c], emo, fighter, part, final, k))).ContinueWith(t => OnWindow(() =>
            {
                SetEnabled(true);
                if (t.Exception != null) { info.ForeColor = Theme.Warning; info.Text = "It couldn't be recolored: " + t.Exception.GetBaseException().Message; return; }
                foreach (var p in t.Result) edit.SetCol(p.Key, p.Value);
                ShowColor();
                Changed();
            }));
        }

        void HidePart()
        {
            string part = Part;
            if (part == null) return;
            byte[] emo = edit.Get(".obj.emo");
            bool hide = !Studio.IsHidden(emo, part);
            var along = new List<string>();
            if (hide && Base() != null)
            {
                // a costume has no body under its clothes: hiding them can open holes; say where, and what covers them
                Studio.HideGap gap;
                Cursor = Cursors.WaitCursor;
                try { gap = Studio.HideGaps(game, Fighter, Source, edit.Package, Base(), emo, part); }
                finally { Cursor = Cursors.Default; }
                if (gap != null)
                {
                    // pieces that hang on it alone (an ankle band on the shoe) go with it, said so on the button
                    string what = Pretty(part).ToLowerInvariant(), with = Studio.Join(gap.Along.Select(p => Pretty(p).ToLowerInvariant()).ToList());
                    bool holes = gap.Gaps.Count > 0, fill = holes && gap.Fill != null && gap.Into != null;
                    // the first choice is Escape's and has the focus: keeping the part, when no fill closes the holes cleanly
                    var choices = new List<string> { gap.Clean ? "Cancel" : "Keep the " + what, gap.Along.Count > 0 ? "Hide the " + what + " and " + with : "Hide anyway" };
                    if (fill) choices.Add("Take " + CostumeGrid.CostumeName(gap.Fill.Costume) + "'s " + Pretty(gap.Fill.Part).ToLowerInvariant() + " instead");
                    int answer = Dialog.Choose(this, "Hiding the " + what + (holes ? " leaves holes" : " leaves pieces floating"),
                        (holes ? "Your copy has no body under its " + what + ": the " + Studio.Join(gap.Gaps) + " would show open. " +
                                 (fill ? gap.Fill.Why + " Taking it puts it in place of your " + Pretty(gap.Into).ToLowerInvariant() + "."
                                       : "No costume of " + Fighters.Name(Fighter) + " in your game has a part that covers them.") : "") +
                        (gap.Along.Count > 0 ? (holes ? " " : "") + "The " + with + " only " + (gap.Along.Count > 1 ? "hang" : "hangs") + " on it and would float, so " +
                                               (gap.Along.Count > 1 ? "they go" : "it goes") + " with it." : ""),
                        false, choices.ToArray());
                    if (answer == 0) return;
                    if (answer == 2) { Take(gap.Into, gap.Fill, false); return; }
                    along = gap.Along;
                }
            }
            if (Base() == null) { edit.Set(".obj.emo", Studio.Hidden(emo, part, hide, firstModel)); Remodel(); return; }
            var hidden = Hidden(emo).Where(p => !Same(p, part)).ToList();
            if (hide) hidden.Add(part);
            hidden.AddRange(along.Where(p => !hidden.Contains(p, StringComparer.OrdinalIgnoreCase)));
            SetModel(Studio.Trimmed(emo, Base()), hidden, null);
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        List<string> Hidden(byte[] emo) { return partNames.Where(p => Studio.IsHidden(emo, p)).ToList(); }

        byte[] Base() { return baseModel ?? (baseModel = Source > 0 ? Studio.BaseModel(game, Fighter, Source, stem, edit.Package, edit.Col(1)) : null); }

        void ToggleTrim()
        {
            string part = Part;
            if (part == null || Base() == null) return;
            byte[] emo = edit.Get(".obj.emo");
            var trim = Studio.Trimmed(emo, Base());
            if (trim.Any(p => Same(p, part))) trim.RemoveAll(p => Same(p, part)); else trim.Add(part);
            SetModel(trim, Hidden(emo), null);
        }

        // The model rebuilt from the copy's with a trim on `trim` and `hidden` hidden (Studio.Model). When the trims change,
        // every color's neon_trim material (the model takes it in all of them or none) and the lines on its textures follow:
        // the old lines put back as the game's costume has those pixels, the new painted in the part's glow color.
        void SetModel(List<string> trim, List<string> hidden, Action then, bool rebase = false)
        {
            byte[] b = Base(), emo = edit.Get(".obj.emo");
            string fighter = Fighter, part = Part;
            var before = Studio.Trimmed(emo, b);
            if (rebase) { baseModel = null; b = Base(); }   // a part taken or given back: the copy's model built again
            edit.Set(".obj.emo", Studio.Model(b, trim, hidden));
            if (before.Count == trim.Count && before.All(p => trim.Contains(p, StringComparer.OrdinalIgnoreCase))) { Remodel(); if (then != null) then(); return; }
            Color glow; double strength;
            Studio.Glow(edit.Emm(Own), part, out glow, out strength);
            if (glow == Color.Empty)
            {
                double h, s, v;
                ColorPicker.ToHsv(Studio.MainColor(edit.Col(Own), b, fighter, part), out h, out s, out v);
                glow = ColorPicker.FromHsv(h, Math.Max(0.8, s), 1);
            }
            var colors = Enumerable.Range(1, 10).Where(c => edit.Col(c) != null && edit.Emm(c) != null).ToList();
            var cols = colors.ToDictionary(c => c, c => edit.Col(c));
            var emms = colors.ToDictionary(c => c, c => edit.Emm(c));
            var stock = colors.ToDictionary(c => c, c => SourceFile("_" + c.ToString("D2") + ".col.emb", firstCol, c));
            SetEnabled(false);
            info.ForeColor = Theme.Muted;
            info.Text = "Drawing the neon lines in " + colors.Count + " colors...";
            Task.Run(() => colors.AsParallel().ToDictionary(c => c, c =>
            {
                byte[] emm = Studio.WithTrimMaterial(game, emms[c], trim.Count > 0 ? glow : Color.Empty);
                byte[] col = Studio.TrimTexture(cols[c], b, fighter, before, emm, Color.Empty, stock[c]);
                if (trim.Count > 0) col = Studio.TrimTexture(col, b, fighter, trim, emm, glow, null);
                return Tuple.Create(col, emm);
            })).ContinueWith(t => OnWindow(() =>
            {
                SetEnabled(true);
                if (t.Exception != null) { info.ForeColor = Theme.Warning; info.Text = "The neon lines couldn't be drawn: " + t.Exception.GetBaseException().Message; return; }
                foreach (var p in t.Result) { edit.SetCol(p.Key, p.Value.Item1); edit.SetEmm(p.Key, p.Value.Item2); }
                Remodel();
                if (then != null) then();
            }));
        }

        // Take a part from another costume (StudioSwap): the donor's textures and materials into every color, the model
        // built again with its part in this one's place
        void TakePart()
        {
            string part = Part;
            byte[] emo = edit.Get(".obj.emo");
            string record = part != null ? Studio.RecordOf(emo, part) : null;
            if (record == null || Base() == null) return;
            Studio.Donor donor;
            bool bring;
            using (var swap = new StudioSwap(game, Fighter, Source, Base(), record))
            {
                if (swap.ShowDialog(this) != DialogResult.OK) return;
                donor = swap.Picked;
                bring = swap.BringToo;
            }
            Take(record, donor, bring);
        }

        // `donor` taken in the place of the copy's part record `record` (its Bring along too, in place of its BringInto)
        void Take(string record, Studio.Donor donor, bool bring)
        {
            byte[] emo = edit.Get(".obj.emo");
            var places = bring ? new[] { record, donor.BringInto } : new[] { record };
            var colors = Enumerable.Range(1, 10).Where(c => edit.Col(c) != null && edit.Emm(c) != null).ToList();
            var cols = colors.ToDictionary(c => c, c => edit.Col(c));
            var emms = colors.ToDictionary(c => c, c => edit.Emm(c));
            byte[] nml = edit.Get(".nml.emb");
            string zip = edit.Package, fighter = Fighter;
            var trim = Studio.Trimmed(emo, Base());
            var hidden = Hidden(emo);
            SetEnabled(false);
            info.ForeColor = Theme.Muted;
            info.Text = "Taking " + CostumeGrid.CostumeName(donor.Costume) + "'s " + Pretty(donor.Part).ToLowerInvariant() + "...";
            Task.Run(() =>
            {
                Studio.Take(game, fighter, zip, record, donor.Costume, donor.Part, cols, emms, ref nml);
                if (bring) Studio.Take(game, fighter, zip, donor.BringInto, donor.BringFrom, donor.Bring, cols, emms, ref nml);
                return nml;
            }).ContinueWith(t => OnWindow(() =>
            {
                SetEnabled(true);
                if (t.Exception != null) { info.ForeColor = Theme.Warning; info.Text = "It couldn't be taken: " + t.Exception.GetBaseException().Message; return; }
                foreach (int c in colors) { edit.SetCol(c, cols[c]); edit.SetEmm(c, emms[c]); }
                if (t.Result != null) edit.Set(".nml.emb", t.Result);
                // a part taken over one taken before: that one's materials out, or the game finds more than the model takes
                SetModel(trim.Where(p => !places.Any(r => Same(Studio.RecordOf(emo, p), r))).ToList(), hidden.Where(p => !places.Any(r => Same(Studio.RecordOf(emo, p), r))).ToList(), () => { TidyMaterials(); ShowParts(); }, true);
            }));
        }

        // every color's materials down to the game costume's and what the model draws with (a taken part's, gone again)
        void TidyMaterials()
        {
            byte[] now = edit.Get(".obj.emo");
            foreach (int c in Enumerable.Range(1, 10).Where(c => edit.Emm(c) != null))
            {
                byte[] stock = SourceFile("_" + c.ToString("D2") + ".obj.emm", firstEmm, c);
                if (stock != null) edit.SetEmm(c, Studio.Tidy(edit.Emm(c), stock, now));
            }
        }

        // the part as the game's costume it was copied from has it: its pixels on every color in scope, shown again
        void PutPartBack()
        {
            string part = Part;
            int source = Source;
            if (part == null || source == 0) return;
            byte[] emo = edit.Get(".obj.emo");
            string record = Studio.RecordOf(emo, part);
            if (Base() != null && Studio.Swaps(edit.Package).Any(s => Same(s.Part, record)))
            {
                Studio.Untake(edit.Package, record);
                SetModel(Studio.Trimmed(emo, Base()), Hidden(emo), () => { TidyMaterials(); ShowParts(); }, true);
                return;
            }
            if (Base() != null && (Studio.Trimmed(emo, Base()).Any(p => Same(p, part)) || Studio.IsHidden(emo, part)))
            {
                SetModel(Studio.Trimmed(emo, Base()).Where(p => !Same(p, part)).ToList(), Hidden(emo).Where(p => !Same(p, part)).ToList(), PutPartBack);
                return;
            }
            var files = CostumeSwaps.CostumeFiles(game, Fighter, source);
            string col, emm;
            foreach (int c in Scope)
            {
                if (files.TryGetValue("_" + c.ToString("D2") + ".col.emb", out col))
                    edit.SetCol(c, Studio.PutBack(edit.Col(c), File.ReadAllBytes(col), emo, Fighter, part));
                if (files.TryGetValue("_" + c.ToString("D2") + ".obj.emm", out emm))
                    edit.SetEmm(c, Studio.NotGlowing(edit.Emm(c), File.ReadAllBytes(emm), part));
            }
            Remodel();
        }

        void SyncGlowText()
        {
            glowText.Text = glowValue <= 0 ? "off" : glowValue.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture);
            glowBox.Text = glowValue.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture);
        }

        // − or + clicked: one step, then the part glows at it (0: its glow put out)
        void StepGlow(int direction) { GlowAt(glowValue + direction * GlowStep); }

        // a strength typed in the box (a comma for the point works too); not a number: the box shows the one in use again
        void TypedGlow()
        {
            double typed;
            string text = glowBox.Text.Trim().Replace(',', '.');
            if (text.Length == 0 || !double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out typed)) { SyncGlowText(); return; }
            GlowAt(typed);
        }

        // the glow at `strength` (kept within 0-3, to 2 places), then the part glows at it (0: its glow put out)
        void GlowAt(double strength)
        {
            double next = Math.Round(Math.Max(0, Math.Min(GlowMax, strength)), 2);
            if (next == glowValue) { SyncGlowText(); return; }
            glowValue = next;
            SyncGlowText();
            glowLess.Enabled = glowValue > 0;
            glowMore.Enabled = glowValue < GlowMax;
            SetGlow(Color.Empty);
        }

        // the game costume's file (`suffix` after the stem) it was copied from, else the costume's as opened
        byte[] SourceFile(string suffix, Dictionary<int, byte[]> first, int c)
        {
            string path;
            if (Source > 0 && CostumeSwaps.CostumeFiles(game, Fighter, Source).TryGetValue(suffix, out path)) return File.ReadAllBytes(path);
            byte[] b;
            return first.TryGetValue(c, out b) ? b : null;
        }

        // The part glowing at the slider's strength in `color` (Empty: the color it glows in, or its own), on every color in
        // scope; 0 puts its material back. Its alpha (the glow's mask) changes only when it starts or stops glowing.
        void SetGlow(Color color)
        {
            string part = Part, fighter = Fighter;
            if (part == null || !Editable) return;
            double strength = glowValue;
            byte[] emo = edit.Get(".obj.emo");
            var alpha = new Dictionary<int, bool>();   // colors whose glow goes on (true) or off on the textures
            try
            {
                foreach (int c in Scope)
                {
                    byte[] emm = edit.Emm(c);
                    bool was = Studio.IsGlowing(emm, part);
                    if (strength > 0)
                    {
                        Color use = color, now; double s;
                        Studio.Glow(emm, part, out now, out s);
                        if (use == Color.Empty) use = now != Color.Empty ? now : Studio.MainColor(edit.Col(c), emo, fighter, part);
                        edit.SetEmm(c, Studio.Glowing(game, emm, part, use, strength));
                        if (!was) alpha[c] = true;
                    }
                    else if (was)
                    {
                        string suffix = "_" + c.ToString("D2");
                        edit.SetEmm(c, Studio.NotGlowing(emm, SourceFile(suffix + ".obj.emm", firstEmm, c), part));
                        alpha[c] = false;
                    }
                }
            }
            catch (Exception ex) { info.ForeColor = Theme.Warning; info.Text = "It can't glow: " + ex.Message; return; }
            Changed();
            if (alpha.Count == 0) { SyncPart(); SyncEdits(); return; }
            SetEnabled(false);
            info.ForeColor = Theme.Muted;
            info.Text = (strength > 0 ? "Lighting " : "Putting out ") + Pretty(part) + "...";
            var cols = alpha.Keys.ToDictionary(c => c, c => edit.Col(c));
            var sources = alpha.Keys.ToDictionary(c => c, c => SourceFile("_" + c.ToString("D2") + ".col.emb", firstCol, c));
            // a recolor under the glow: its color kept beside the costume (studio.json), to come back when the glow goes out
            string zip = edit.Package;
            var tints = alpha.Keys.ToDictionary(c => c, c => zip != null ? Studio.Tint(zip, part, c) : Color.Empty);
            Task.Run(() => alpha.AsParallel().ToDictionary(p => p.Key, p =>
            {
                Color tint = tints[p.Key];
                byte[] col = Studio.GlowAlpha(cols[p.Key], emo, fighter, part, sources[p.Key], p.Value, ref tint);
                return Tuple.Create(col, tint);
            })).ContinueWith(t => OnWindow(() =>
            {
                SetEnabled(true);
                if (t.Exception != null) { info.ForeColor = Theme.Warning; info.Text = "It can't glow: " + t.Exception.GetBaseException().Message; return; }
                foreach (var p in t.Result)
                {
                    edit.SetCol(p.Key, p.Value.Item1);
                    if (zip != null) Studio.SetTint(zip, part, p.Key, alpha[p.Key] ? p.Value.Item2 : Color.Empty);
                }
                SyncPart();
                Changed();
            }));
        }

        void PickGlow()
        {
            string part = Part;
            if (part == null || !Editable) return;
            Color now; double s;
            Studio.Glow(edit.Emm(Own), part, out now, out s);
            if (now == Color.Empty) now = Studio.MainColor(edit.Col(Own), edit.Get(".obj.emo"), Fighter, part);
            using (var picker = new ColorPicker(now, Pretty(part) + "'s glow"))
            {
                if (!picker.Pick(glowColor)) return;
                if (glowValue <= 0) { glowValue = GlowStart; SyncGlowText(); }
                SetGlow(picker.Color);
            }
        }

        // Check and save (StudioSave): the changes saved into its zip first; once it's in the game, this window is done with it
        async Task CheckAndSave()
        {
            if (edit.Changed().Count > 0) await SaveEdits();
            if (edit.Changed().Count > 0) return;   // not saved: SaveEdits said why
            Installed record = Docked.Load().Concat(Installer.Load(game))
                .FirstOrDefault(r => r.Item.IsCostume && r.Item.Prefix == stem && string.Equals(r.Package, edit.Package, StringComparison.OrdinalIgnoreCase));
            if (record == null || Source == 0) { info.ForeColor = Theme.Warning; info.Text = "Only a Character Studio costume has this check"; return; }
            using (var save = new StudioSave(game, record, Source))
            {
                save.ShowDialog(this);
                if (save.PutIn) { Saved = PutIn = true; Close(); }
            }
        }

        // the model changed: posed again, its parts listed again
        void Remodel()
        {
            remodel = true;
            ShowColor();
            Changed();
        }
    }
}
