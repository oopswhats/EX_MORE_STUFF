using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace ExMoreStuff
{
    // The Character Studio (user 2026-10-25): a costume of the game the player has, copied into a free slot of their own
    // (CostumeEdit.NewCostume: its bones set to the Original's) and changed part by part. A part is a material the model
    // draws with: its submeshes, and their place on the color's textures (the model's UVs). Only the look changes, so it
    // plays as the Original online: a part recolored, glowing (C.Viper's neon line material, as lab make_cammy_neon.py),
    // or hidden (its triangles drawn as nothing). The bones, the cloth (.bsr) and the size stay as the copy has them.
    static class Studio
    {
        // ---------- where each studio costume started ----------

        // studio.json beside the program: a studio costume's zip -> the game costume it was copied from
        static string ListPath { get { return AppFolders.DataFile("studio.json"); } }

        static Dictionary<string, object> Load()
        {
            try { return File.Exists(ListPath) ? new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ListPath)) ?? new Dictionary<string, object>() : new Dictionary<string, object>(); }
            catch (Exception) { return new Dictionary<string, object>(); }
        }

        static string Key(string zip) { return Path.GetFullPath(zip).ToLowerInvariant(); }

        /// <summary>The game costume a studio costume's zip was copied from, or 0 (not a studio costume).</summary>
        public static int Source(string zip)
        {
            object from;
            return zip != null && Load().TryGetValue(Key(zip), out from) ? Convert.ToInt32(from) : 0;
        }

        public static void Remember(string zip, int from)
        {
            var list = Load();
            list[Key(zip)] = from;
            SafeFile.WriteAllText(ListPath, new JavaScriptSerializer().Serialize(list), true);
        }

        /// <summary>A studio costume deleted: its rows in studio.json go too (where it started, its tints, swaps ...).</summary>
        public static void Forget(string zip)
        {
            if (zip == null) return;
            var list = Load();
            string key = Key(zip);
            var gone = list.Keys.Where(k => k == key || k.StartsWith(key + "|", StringComparison.Ordinal)).ToList();
            if (gone.Count == 0) return;
            foreach (string k in gone) list.Remove(k);
            try { SafeFile.WriteAllText(ListPath, new JavaScriptSerializer().Serialize(list), true); } catch (Exception) { }
        }

        /// <summary>A studio costume: costume `from` of `fighter` copied into a free slot (CostumeEdit.NewCostume), noted as
        /// the studio's. Returns its zip.</summary>
        public static string Copy(string game, string fighter, int from, string name)
        {
            string zip = CostumeEdit.NewCostume(game, fighter, from, name);
            Remember(zip, from);
            return zip;
        }

        /// <summary>The fighter's game costumes the player has (1-7, a DLC one when it's in the game).</summary>
        public static List<int> Owned(string game, string fighter) { return CostumeSwaps.GameCostumes(game, fighter); }

        /// <summary>The studio costume put in the game: installed from its zip (its bones set to the Original's again, and
        /// refused when they can't be, Installer.InstallPackage), no longer docked.</summary>
        public static void Install(string game, Installed docked)
        {
            Installer.InstallPackage(game, docked.Item, docked.Package, "file", true);
            Docked.Remove(docked.Package);
        }

        /// <summary>Why the costume's model isn't safe online (bones off the Original's), or null.</summary>
        public static string Unsafe(string game, string stem, byte[] emo)
        {
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { { stem + ".obj.emo", emo } };
            var done = new List<string>();
            string problem = CostumeCheck.MakeSafe(game, files, done);
            return problem ?? (done.Count > 0 ? "its bones aren't the Original's (" + string.Join("; ", done) + ")" : null);
        }

        // ---------- parts ----------

        /// <summary>The parts of a model: the materials its submeshes draw with, in the model's order.</summary>
        public static List<string> Parts(byte[] emo, string fighter)
        {
            return CostumePose.ReadEmo(emo, fighter).SelectMany(p => p.Subs).Select(s => s.Material).Where(m => m != "" && !Same(m, TrimMaterial))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The textures (by number in the color's .col.emb) a part draws with.</summary>
        public static List<int> TexturesOf(byte[] emo, string fighter, string part)
        {
            return CostumePose.ReadEmo(emo, fighter).SelectMany(p => p.Subs).Where(s => Same(s.Material, part)).Select(s => s.Texture).Distinct().ToList();
        }

        static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }

        /// <summary>Where a part sits on texture `texture` (`width` x `height`): 255 on its triangles (a pixel more around
        /// them, for the texture's filtering), 0 elsewhere.</summary>
        public static byte[] Area(byte[] emo, string fighter, string part, int texture, int width, int height)
        {
            using (var b = new Bitmap(width, height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                using (var pen = new Pen(Color.White, 2f))
                {
                    g.Clear(Color.Black);
                    g.SmoothingMode = SmoothingMode.None;
                    foreach (var p in CostumePose.ReadEmo(emo, fighter))
                        foreach (var s in p.Subs.Where(s => s.Texture == texture && Same(s.Material, part)))
                            for (int t = 0; t + 2 < s.Triangles.Length; t += 3)
                            {
                                var pts = new PointF[3];
                                for (int k = 0; k < 3; k++)
                                {
                                    int v = s.Triangles[t + k];
                                    pts[k] = new PointF((float)(Wrap(p.Uvs[v * 2]) * width), (float)(Wrap(p.Uvs[v * 2 + 1]) * height));
                                }
                                g.FillPolygon(Brushes.White, pts);
                                g.DrawPolygon(pen, pts);
                            }
                }
                var data = b.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var px = new byte[width * height * 4];
                for (int y = 0; y < height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, px, y * width * 4, width * 4);
                b.UnlockBits(data);
                var area = new byte[width * height];
                for (int i = 0; i < area.Length; i++) area[i] = px[i * 4];
                return area;
            }
        }

        // ponytail: a triangle across the texture's edge (u from 0.9 to 1.1) is drawn stretched; the game's costumes keep inside 0..1
        static double Wrap(double v) { return v - Math.Floor(v); }

        /// <summary>A color's .col.emb with a part turned to `color`: its shading kept by `keep` (0 flat, 1 every fold as it
        /// was: each pixel's brightness against the part's average), its alpha (the materials' tint and glow masks) kept.</summary>
        public static byte[] Recolor(byte[] col, byte[] emo, string fighter, string part, Color color, double keep)
        {
            var textures = CostumeEdit.Textures(col);
            foreach (int t in TexturesOf(emo, fighter, part).Where(t => t < textures.Count))
            {
                byte[] dds = textures[t];
                string format = CostumeEdit.Format(dds);
                int w = 0, h = 0;
                byte[] px = format != null ? GameArt.DecodePixels(dds, out w, out h) : null;
                if (px == null) continue;
                byte[] area = Area(emo, fighter, part, t, w, h);
                double sum = 0; int n = 0;
                for (int i = 0; i < area.Length; i++) if (area[i] != 0) { sum += Math.Max(px[i * 4], Math.Max(px[i * 4 + 1], px[i * 4 + 2])); n++; }
                if (n == 0) continue;
                double mean = Math.Max(8, sum / n);
                for (int i = 0; i < area.Length; i++)
                {
                    if (area[i] == 0) continue;
                    double shade = Math.Min(2.5, Math.Max(px[i * 4], Math.Max(px[i * 4 + 1], px[i * 4 + 2])) / mean), k = keep * shade + (1 - keep);
                    px[i * 4] = Byte(color.B * k); px[i * 4 + 1] = Byte(color.G * k); px[i * 4 + 2] = Byte(color.R * k);
                }
                col = CostumeEdit.WithTexture(col, t, CostumeEdit.Patched(dds, px, area));
            }
            return col;
        }

        static byte Byte(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v))); }

        /// <summary>The part's main color in a color's textures (the average of its pixels), for the picker to start at.</summary>
        public static Color MainColor(byte[] col, byte[] emo, string fighter, string part)
        {
            var textures = CostumeEdit.Textures(col);
            foreach (int t in TexturesOf(emo, fighter, part).Where(t => t < textures.Count))
            {
                int w = 0, h = 0;
                byte[] px = CostumeEdit.Format(textures[t]) != null ? GameArt.DecodePixels(textures[t], out w, out h) : null;
                if (px == null) continue;
                byte[] area = Area(emo, fighter, part, t, w, h);
                double r = 0, g = 0, b = 0; int n = 0;
                for (int i = 0; i < area.Length; i++) if (area[i] != 0) { b += px[i * 4]; g += px[i * 4 + 1]; r += px[i * 4 + 2]; n++; }
                if (n > 0) return Color.FromArgb(Byte(r / n), Byte(g / n), Byte(b / n));
            }
            return Color.Gray;
        }

        /// <summary>A part's pixels on a color's textures put back as `source` (the same textures as the game's costume has
        /// them) has them, the rest as it is.</summary>
        public static byte[] PutBack(byte[] col, byte[] source, byte[] emo, string fighter, string part)
        {
            var textures = CostumeEdit.Textures(col);
            var stock = CostumeEdit.Textures(source);
            foreach (int t in TexturesOf(emo, fighter, part).Where(t => t < textures.Count && t < stock.Count))
            {
                int w = 0, h = 0, sw = 0, sh = 0;
                string format = CostumeEdit.Format(textures[t]);
                byte[] px = format != null ? GameArt.DecodePixels(textures[t], out w, out h) : null;
                byte[] from = CostumeEdit.Format(stock[t]) != null ? GameArt.DecodePixels(stock[t], out sw, out sh) : null;
                if (px == null || from == null || sw != w || sh != h) continue;
                byte[] area = Area(emo, fighter, part, t, w, h);
                for (int i = 0; i < area.Length; i++) if (area[i] != 0) Buffer.BlockCopy(from, i * 4, px, i * 4, 4);
                col = CostumeEdit.WithTexture(col, t, CostumeEdit.Patched(textures[t], px, area));
            }
            return col;
        }

        // ---------- glow ----------

        // C.Viper costume 3's neon line (Emission_W: unlit, its texture's alpha the glow's strength; Glare 1: the game's
        // bloom picks it up), as lab make_cammy_neon.py gives Cammy's: the game's own glowing material, nothing new
        const string GlowFile = "AGL_03_01.obj.emm", GlowMaterial = "LINE_PINK";

        // an .obj.emm's materials as blocks (name, shader, parameters), and what comes before their table
        static List<KeyValuePair<string, byte[]>> Blocks(byte[] emm, out byte[] header)
        {
            int b = BitConverter.ToInt32(emm, 0x0C);
            header = emm.Take(b).ToArray();
            var blocks = new List<KeyValuePair<string, byte[]>>();
            for (int i = 0; i < BitConverter.ToInt32(emm, b); i++)
            {
                int m = b + BitConverter.ToInt32(emm, b + 4 + 4 * i), end = m;
                while (end < m + 32 && emm[end] != 0) end++;
                blocks.Add(new KeyValuePair<string, byte[]>(Encoding.GetEncoding(28591).GetString(emm, m, end - m), emm.Skip(m).Take(68 + 40 * BitConverter.ToUInt16(emm, m + 64)).ToArray()));
            }
            return blocks;
        }

        static byte[] Emm(byte[] header, List<KeyValuePair<string, byte[]>> blocks)
        {
            using (var m = new MemoryStream())
            using (var w = new BinaryWriter(m))
            {
                w.Write(header);
                w.Write(blocks.Count);
                int at = 4 + 4 * blocks.Count;
                foreach (var b in blocks) { w.Write(at); at += b.Value.Length; }
                foreach (var b in blocks) w.Write(b.Value);
                return m.ToArray();
            }
        }

        static byte[] Block(byte[] emm, string part)
        {
            byte[] header;
            return Blocks(emm, out header).Where(b => Same(b.Key, part)).Select(b => b.Value).FirstOrDefault();
        }

        /// <summary>Whether the part glows in this color (its material's shader is an Emission one).</summary>
        public static bool IsGlowing(byte[] emm, string part)
        {
            byte[] b = emm != null ? Block(emm, part) : null;
            return b != null && Encoding.ASCII.GetString(b, 32, 32).StartsWith("Emission", StringComparison.Ordinal);
        }

        /// <summary>The glow's color and strength of a glowing part (its material's MatScale1), else the part's own.</summary>
        public static void Glow(byte[] emm, string part, out Color color, out double strength)
        {
            color = Color.Empty; strength = 0;
            var mat = IsGlowing(emm, part) ? CostumeEdit.Materials(emm).FirstOrDefault(m => Same(m.Name, part)) : null;
            if (mat == null) return;
            Func<string, double> get = n => mat.Params.Where(p => p.Name == n).Select(p => p.Value).FirstOrDefault();
            color = Color.FromArgb(Byte(get("MatScale1X") / 1.4 * 255), Byte(get("MatScale1Y") / 1.4 * 255), Byte(get("MatScale1Z") / 1.4 * 255));
            strength = get("MatScale1W");
        }

        /// <summary>A color's .obj.emm with the part glowing in `color` at `strength` (C.Viper's neon line material under
        /// the part's name: Emission_PS draws the texture times 1 + alpha x (MatScale1.rgb x MatScale1.w - 1)).</summary>
        public static byte[] Glowing(string game, byte[] emm, string part, Color color, double strength)
        {
            return WithBlock(emm, part, GlowBlock(game, part, color, strength));
        }

        static byte[] GlowBlock(string game, string part, Color color, double strength)
        {
            string path = SkinImport.GameFile(game, "AGL", GlowFile);
            if (path == null) throw new FileNotFoundException("C.Viper's " + GlowFile + " (the game's glowing material) wasn't found");
            byte[] template = Block(File.ReadAllBytes(path), GlowMaterial);
            if (template == null) throw new InvalidDataException(GlowFile + " has no " + GlowMaterial);
            byte[] block = (byte[])template.Clone();
            Array.Clear(block, 0, 32);
            byte[] name = Encoding.GetEncoding(28591).GetBytes(part);
            Buffer.BlockCopy(name, 0, block, 0, Math.Min(31, name.Length));
            double[] scale = { color.R / 255.0 * 1.4, color.G / 255.0 * 1.4, color.B / 255.0 * 1.4, strength };
            for (int k = 0; k < BitConverter.ToUInt16(block, 64); k++)
            {
                int p = 68 + 40 * k;
                string key = Encoding.ASCII.GetString(block, p, 32).TrimEnd('\0');
                if (key.StartsWith("MatScale1") && key.Length == 10) Buffer.BlockCopy(BitConverter.GetBytes((float)scale["XYZW".IndexOf(key[9])]), 0, block, p + 36, 4);
            }
            return block;
        }

        /// <summary>A color's .obj.emm with the part's material as `source` (the game costume's .obj.emm) has it.</summary>
        public static byte[] NotGlowing(byte[] emm, byte[] source, string part)
        {
            byte[] block = source != null ? Block(source, part) : null;
            return block != null ? WithBlock(emm, part, block) : emm;
        }

        static byte[] WithBlock(byte[] emm, string part, byte[] block)
        {
            byte[] header;
            var blocks = Blocks(emm, out header);
            int at = blocks.FindIndex(b => Same(b.Key, part));
            if (at < 0) return emm;   // a color without the part's material draws it white anyway; nothing added (EMM>CAP)
            blocks[at] = new KeyValuePair<string, byte[]>(blocks[at].Key, block);
            return Emm(header, blocks);
        }

        /// <summary>A color's .col.emb with the part's glow put on or off. On: its alpha (the glow's strength under
        /// Emission_PS) full and its color grey, each pixel its brightest channel (Emission_PS multiplies the texture by the
        /// glow color: blue on a yellow glove draws green); `tint` the color the part was recolored to when its pixels aren't
        /// `source`'s (the game costume's .col.emb), else Empty. Recolor draws one color times a brightness, so off with a
        /// `tint` brings the recolor back from the grey; without one the pixels go back as `source` has them.</summary>
        public static byte[] GlowAlpha(byte[] col, byte[] emo, string fighter, string part, byte[] source, bool on, ref Color tint)
        {
            var textures = CostumeEdit.Textures(col);
            var stock = source != null ? CostumeEdit.Textures(source) : null;
            double[] sum = new double[3];
            int changed = 0, all = 0;
            var patched = new Dictionary<int, byte[]>();
            foreach (int t in TexturesOf(emo, fighter, part).Where(t => t < textures.Count))
            {
                int w = 0, h = 0, sw = 0, sh = 0;
                string format = CostumeEdit.Format(textures[t]);
                byte[] px = format != null ? GameArt.DecodePixels(textures[t], out w, out h) : null;
                byte[] from = stock != null && t < stock.Count && CostumeEdit.Format(stock[t]) != null ? GameArt.DecodePixels(stock[t], out sw, out sh) : null;
                if (px == null || (stock != null && (from == null || sw != w || sh != h))) continue;
                byte[] area = Area(emo, fighter, part, t, w, h);
                for (int i = 0; i < area.Length; i++)
                {
                    if (area[i] == 0) continue;
                    int o = i * 4;
                    byte v = Math.Max(px[o], Math.Max(px[o + 1], px[o + 2]));
                    if (on)
                    {
                        all++;
                        if (from != null && Enumerable.Range(0, 3).Any(k => Math.Abs(px[o + k] - from[o + k]) > 24))
                        {
                            changed++;
                            for (int k = 0; k < 3; k++) sum[k] += px[o + k];
                        }
                        px[o] = px[o + 1] = px[o + 2] = v;
                        px[o + 3] = 255;
                    }
                    else if (tint != Color.Empty)
                    {
                        px[o] = Byte(v * tint.B / 255.0); px[o + 1] = Byte(v * tint.G / 255.0); px[o + 2] = Byte(v * tint.R / 255.0);
                        if (from != null) px[o + 3] = from[o + 3];
                    }
                    else if (from != null) Buffer.BlockCopy(from, o, px, o, 4);
                }
                col = CostumeEdit.WithTexture(col, t, CostumeEdit.Patched(textures[t], px, area));
            }
            if (on)
            {
                // ponytail: recolored when a tenth of its pixels moved off the game's; a recolor over only a corner reads as none
                double top = Math.Max(sum[0], Math.Max(sum[1], sum[2]));
                tint = changed * 10 > all && top > 0 ? Color.FromArgb(Byte(sum[2] / top * 255), Byte(sum[1] / top * 255), Byte(sum[0] / top * 255)) : Color.Empty;
            }
            return col;
        }

        /// <summary>The color a part was recolored to in color `color` before it glowed (studio.json), else Empty.</summary>
        public static Color Tint(string zip, string part, int color)
        {
            return Rows(zip, "tints").Where(r => Same(r[0], part) && r[1] == color.ToString()).Select(r => Color.FromArgb(255, Color.FromArgb(Convert.ToInt32(r[2], 16)))).FirstOrDefault();
        }

        public static void SetTint(string zip, string part, int color, Color tint)
        {
            var rows = Rows(zip, "tints").Where(r => !(Same(r[0], part) && r[1] == color.ToString())).Select(r => (object[])r).ToList();
            if (tint != Color.Empty) rows.Add(new object[] { part, color, (tint.ToArgb() & 0xFFFFFF).ToString("X6") });
            SetRows(zip, "tints", rows);
        }

        // ---------- neon trim ----------

        // Lab make_cammy_neon.py's trim: the triangles along a part's open edges (cuffs, hems, collar) moved to their own
        // submeshes with material "neon_trim" (C.Viper's neon line, one for the whole costume), a line painted along the
        // edge on the texture glowing. The new submeshes and their tables go at the end of the .obj.emo; the old stay as
        // bytes nothing points at. The bones stay as they are.
        public const string TrimMaterial = "neon_trim";
        const double MinLoop = 0.25;   // the shortest edge loop that gets a line (model units): shorter ones are holes, flaps

        /// <summary>The model as copied, before any trim (the game costume `source`'s, bones set to the Original's as the
        /// copy's were) with the parts taken from other costumes (`zip`'s, Swapped; `col` its color 1's .col.emb), or null.</summary>
        public static byte[] BaseModel(string game, string fighter, int source, string stem, string zip = null, byte[] col = null)
        {
            string path;
            if (source == 0 || !CostumeSwaps.CostumeFiles(game, fighter, source).TryGetValue(".obj.emo", out path)) return null;
            var files = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase) { { stem + ".obj.emo", File.ReadAllBytes(path) } };
            CostumeCheck.MakeSafe(game, files, new List<string>());
            return Swapped(game, fighter, source, files[stem + ".obj.emo"], zip, col);
        }

        /// <summary>The parts with a trim in `emo` (their submeshes moved past the end of `base`).</summary>
        public static List<string> Trimmed(byte[] emo, byte[] baseModel)
        {
            return Subs(emo).Where(s => s.At >= baseModel.Length && !Same(s.Material, TrimMaterial)).Select(s => s.Material).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>`base` with a trim on `parts` and `hidden` hidden.</summary>
        public static byte[] Model(byte[] baseModel, ICollection<string> parts, ICollection<string> hidden)
        {
            List<TrimLine> lines;
            byte[] emo = parts.Count > 0 ? Trim(baseModel, parts, out lines) : baseModel;
            foreach (string p in hidden) emo = Hidden(emo, p, true, null);
            return emo;
        }

        sealed class TrimLine { public string Part; public PointF[][] Under, Lines; }

        static int StripCount(List<int> strip, int a, int b, int c)
        {
            if (strip.Count > 0) { strip.Add(strip[strip.Count - 1]); strip.Add(a); if (strip.Count % 2 == 1) strip.Add(a); }
            strip.Add(a); strip.Add(b); strip.Add(c);
            return strip.Count;
        }

        static byte[] Trim(byte[] emo, ICollection<string> parts, out List<TrimLine> found)
        {
            found = new List<TrimLine>();
            var data = new List<byte>(emo);
            int count = BitConverter.ToUInt16(emo, 0x20), namesAt = BitConverter.ToInt32(emo, 0x24);
            Func<byte[], int> append = blob =>
            {
                while (data.Count % 16 != 0) data.Add(0);
                int at = data.Count;
                data.AddRange(blob);
                return at;
            };
            for (int i = 0; i < count; i++)
            {
                int no = 0x20 + BitConverter.ToInt32(emo, 0x20 + namesAt + i * 4);
                if (Encoding.ASCII.GetString(emo, no, 3).ToUpperInvariant() == "GIM") continue;
                int h = 0x20 + BitConverter.ToInt32(emo, 0x28 + i * 4) + 0x20;
                int vCount = BitConverter.ToUInt16(emo, h + 16), vSize = BitConverter.ToUInt16(emo, h + 18), vOff = BitConverter.ToInt32(emo, h + 20);
                bool strip = BitConverter.ToUInt16(emo, h + 24) != 0;
                int subCount = BitConverter.ToUInt16(emo, h + 26), subList = BitConverter.ToInt32(emo, h + 28);
                Func<int, int, float> f = (v, k) => BitConverter.ToSingle(emo, h + vOff + v * vSize + k * 4);
                var offsets = new List<int>();
                bool changed = false;
                for (int s = 0; s < subCount; s++)
                {
                    int off = BitConverter.ToInt32(emo, h + subList + s * 4), p = h + off + 0x10;
                    int texEntry = BitConverter.ToUInt16(emo, p), idxCount = BitConverter.ToUInt16(emo, p + 2), nodeCount = BitConverter.ToUInt16(emo, p + 4);
                    int end = p + 6;
                    while (end < p + 38 && emo[end] != 0) end++;
                    string material = Encoding.GetEncoding(28591).GetString(emo, p + 6, end - p - 6);
                    if (!parts.Contains(material, StringComparer.OrdinalIgnoreCase)) { offsets.Add(off); continue; }
                    var idx = Enumerable.Range(0, idxCount).Select(k => (int)BitConverter.ToUInt16(emo, p + 38 + 2 * k)).ToArray();
                    var tris = new List<int[]>();
                    if (strip)
                        for (int k = 0; k + 2 < idx.Length; k++)
                        {
                            int a = idx[k], b = idx[k + 1], c = idx[k + 2];
                            if (a == b || b == c || a == c) continue;
                            tris.Add(k % 2 == 0 ? new[] { a, b, c } : new[] { b, a, c });
                        }
                    else for (int k = 0; k + 2 < idx.Length; k += 3) tris.Add(new[] { idx[k], idx[k + 1], idx[k + 2] });
                    // the open edges, the vertices welded by place (a UV seam isn't an edge), in loops long enough
                    var weld = new Dictionary<string, int>();
                    Func<int, int> w = v =>
                    {
                        string key = Math.Round(f(v, 0), 4) + "," + Math.Round(f(v, 1), 4) + "," + Math.Round(f(v, 2), 4);
                        int id;
                        if (!weld.TryGetValue(key, out id)) weld[key] = id = weld.Count;
                        return id;
                    };
                    var edges = new Dictionary<long, int>();
                    Func<int, int, long> edge = (a, b) => Math.Min(a, b) * 1000000L + Math.Max(a, b);
                    var welded = tris.Select(t => t.Select(w).ToArray()).ToList();
                    foreach (var t in welded) for (int k = 0; k < 3; k++) { long e = edge(t[k], t[(k + 1) % 3]); int n; edges.TryGetValue(e, out n); edges[e] = n + 1; }
                    var open = new List<int[]>();   // triangle, vertex a, vertex b, welded a, welded b
                    for (int t = 0; t < tris.Count; t++)
                        for (int k = 0; k < 3; k++)
                            if (edges[edge(welded[t][k], welded[t][(k + 1) % 3])] == 1) open.Add(new[] { t, tris[t][k], tris[t][(k + 1) % 3], welded[t][k], welded[t][(k + 1) % 3] });
                    var root = Enumerable.Range(0, weld.Count).ToArray();
                    Func<int, int> find = null;
                    find = x => root[x] == x ? x : (root[x] = find(root[x]));
                    foreach (var o in open) root[find(o[3])] = find(o[4]);
                    var length = new Dictionary<int, double>();
                    foreach (var o in open)
                    {
                        double dx = f(o[1], 0) - f(o[2], 0), dy = f(o[1], 1) - f(o[2], 1), dz = f(o[1], 2) - f(o[2], 2), l;
                        length.TryGetValue(find(o[3]), out l);
                        length[find(o[3])] = l + Math.Sqrt(dx * dx + dy * dy + dz * dz);
                    }
                    var kept = open.Where(o => length[find(o[3])] >= MinLoop).ToList();
                    var chosen = new HashSet<int>(kept.Select(o => o[0]));
                    if (chosen.Count == 0) { offsets.Add(off); continue; }
                    byte[] prefix = emo.Skip(p - 0x10).Take(0x10).ToArray(), nodes = emo.Skip(p + 38 + 2 * idxCount).Take(2 * nodeCount).ToArray();
                    foreach (var piece in new[] { Tuple.Create(material, tris.Where((t, n) => !chosen.Contains(n)).ToList()), Tuple.Create(TrimMaterial, tris.Where((t, n) => chosen.Contains(n)).ToList()) })
                    {
                        if (piece.Item2.Count == 0) continue;
                        var ind = new List<int>();
                        if (strip) foreach (var t in piece.Item2) StripCount(ind, t[0], t[1], t[2]);
                        else foreach (var t in piece.Item2) ind.AddRange(t);
                        if (ind.Count >= 0x10000) throw new InvalidDataException(material + " is too big for a trim");
                        var blob = new List<byte>(prefix);
                        blob.AddRange(BitConverter.GetBytes((ushort)texEntry)); blob.AddRange(BitConverter.GetBytes((ushort)ind.Count)); blob.AddRange(BitConverter.GetBytes((ushort)nodeCount));
                        var name = new byte[32];
                        Encoding.GetEncoding(28591).GetBytes(piece.Item1, 0, Math.Min(31, piece.Item1.Length), name, 0);
                        blob.AddRange(name);
                        foreach (int v in ind) blob.AddRange(BitConverter.GetBytes((ushort)v));
                        blob.AddRange(nodes);
                        offsets.Add(append(blob.ToArray()) - h);
                    }
                    Func<int, PointF> uv = v => new PointF((float)Wrap(f(v, 6)), (float)Wrap(f(v, 7)));
                    found.Add(new TrimLine
                    {
                        Part = material,
                        Under = chosen.Select(n => tris[n].Select(uv).ToArray()).ToArray(),
                        Lines = kept.Select(o => new[] { uv(o[1]), uv(o[2]) }).ToArray(),
                    });
                    changed = true;
                }
                if (!changed) continue;
                int table = append(offsets.SelectMany(BitConverter.GetBytes).ToArray());
                byte[] head = data.ToArray();
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)offsets.Count), 0, head, h + 26, 2);
                Buffer.BlockCopy(BitConverter.GetBytes(table - h), 0, head, h + 28, 4);
                data = new List<byte>(head);
            }
            if (found.Count > 0)
            {
                byte[] head = data.ToArray();
                int capacity = BitConverter.ToInt32(head, 0x0C) + 2;   // the materials the model takes (CostumeCheck.MaterialCapacity): + neon_trim
                Buffer.BlockCopy(BitConverter.GetBytes((ushort)(BitConverter.ToUInt16(head, capacity) + 1)), 0, head, capacity, 2);
                return head;
            }
            return data.ToArray();
        }

        /// <summary>A color's .col.emb with the trim of `parts` painted (`color`, white-hot where the part glows: its alpha,
        /// the glow, full on the line, none on the rest of the trim's triangles), or put back as `source` (the game
        /// costume's .col.emb) has those pixels when `color` is Empty.</summary>
        public static byte[] TrimTexture(byte[] col, byte[] baseModel, string fighter, ICollection<string> parts, byte[] emm, Color color, byte[] source)
        {
            List<TrimLine> found;
            Trim(baseModel, parts, out found);
            var textures = CostumeEdit.Textures(col);
            var stock = source != null ? CostumeEdit.Textures(source) : null;
            foreach (var group in found.GroupBy(l => TexturesOf(baseModel, fighter, l.Part).FirstOrDefault()))
            {
                int t = group.Key;
                if (t >= textures.Count) continue;
                int w = 0, h = 0, sw = 0, sh = 0;
                string format = CostumeEdit.Format(textures[t]);
                byte[] px = format != null ? GameArt.DecodePixels(textures[t], out w, out h) : null;
                byte[] from = stock != null && t < stock.Count && CostumeEdit.Format(stock[t]) != null ? GameArt.DecodePixels(stock[t], out sw, out sh) : null;
                if (px == null || (color == Color.Empty && (from == null || sw != w || sh != h))) continue;
                var area = new byte[w * h];   // what changed
                foreach (TrimLine line in group)
                {
                    bool glows = emm != null && IsGlowing(emm, line.Part);
                    byte[] under = Draw(w, h, g => { foreach (var tri in line.Under) g.FillPolygon(Brushes.White, Scale(tri, w, h)); });
                    byte[] on = Draw(w, h, g => { using (var pen = new Pen(Color.White, Math.Max(2f, 7f * w / 1024))) foreach (var l in line.Lines) g.DrawLine(pen, Scale(l, w, h)[0], Scale(l, w, h)[1]); });
                    Color hot = glows ? Color.FromArgb((color.R + 255 * 2) / 3, (color.G + 255 * 2) / 3, (color.B + 255 * 2) / 3) : color;
                    for (int i = 0; i < w * h; i++)
                    {
                        if (under[i] == 0 && on[i] == 0) continue;
                        area[i] = 255;
                        if (color == Color.Empty) { Buffer.BlockCopy(from, i * 4, px, i * 4, 4); continue; }
                        if (on[i] != 0) { px[i * 4] = hot.B; px[i * 4 + 1] = hot.G; px[i * 4 + 2] = hot.R; px[i * 4 + 3] = 255; }
                        else if (!glows) px[i * 4 + 3] = 0;   // Emission_PS: alpha 0 is the plain texture, unlit
                    }
                }
                col = CostumeEdit.WithTexture(col, t, CostumeEdit.Patched(textures[t], px, area));
            }
            return col;
        }

        static PointF[] Scale(PointF[] uv, int w, int h) { return uv.Select(p => new PointF(p.X * w, p.Y * h)).ToArray(); }

        static byte[] Draw(int w, int h, Action<Graphics> draw)
        {
            using (var b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.Black); draw(g); }
                var data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var px = new byte[w * h * 4];
                for (int y = 0; y < h; y++) Marshal.Copy(data.Scan0 + y * data.Stride, px, y * w * 4, w * 4);
                b.UnlockBits(data);
                var mask = new byte[w * h];
                for (int i = 0; i < mask.Length; i++) mask[i] = px[i * 4];
                return mask;
            }
        }

        /// <summary>A color's .obj.emm with the neon_trim material (glowing in `color`), or without it (Empty).</summary>
        public static byte[] WithTrimMaterial(string game, byte[] emm, Color color)
        {
            byte[] header;
            var blocks = Blocks(emm, out header);
            blocks.RemoveAll(b => Same(b.Key, TrimMaterial));
            if (color != Color.Empty) blocks.Add(new KeyValuePair<string, byte[]>(TrimMaterial, GlowBlock(game, TrimMaterial, color, 1.2)));
            return Emm(header, blocks);
        }

        // ---------- a part from another costume ----------

        // A part (a part record of the model: Wear_env, hand ...) taken from another of the fighter's game costumes: the
        // donor's record copied to the end of the .obj.emo and the part table pointed at it, skinned to the copy's bones
        // by name (CostumeCheck.Rebone), its textures added after the color's own in every .col.emb (its normal maps in the
        // .nml.emb; the model's normal map numbers count on from the color's textures, so every part's move up), its
        // materials added to every .obj.emm. studio.json keeps what was taken; the model is built again from it (BaseModel).

        /// <summary>A part of another costume and whether it fits the copy (mockup StudioSwap's rows).</summary>
        public sealed class Donor
        {
            public int Costume; public string Part, Tag, Why; public bool Fits; public List<string> Materials;
            public List<string> Gaps = new List<string>();   // where it leaves the copy open (body regions), none when it covers what it replaces
            public string Bring, BringInto;                  // a part that fills those gaps, and the copy's part it takes the place of
            public int BringFrom;                            // the costume Bring is of: this one's, else (none there fits) another's
            public string Clash;                             // (a fill) the part of the copy it shows through, null when none
        }

        /// <summary>A part taken: the copy's part record `Part` is costume `Costume`'s `From`.</summary>
        public sealed class Swap { public string Part, From; public int Costume; }

        // where a donor costume's textures went in the copy's .col.emb and .nml.emb, and how many
        sealed class Added { public int Costume, ColAt, ColCount, NmlAt, NmlCount; }

        static string Name(byte[] d, int o)
        {
            int end = o;
            while (end < d.Length && end < o + 32 && d[end] != 0) end++;
            return Encoding.GetEncoding(28591).GetString(d, o, end - o);
        }

        /// <summary>The model's part records: name, where.</summary>
        public static List<KeyValuePair<string, int>> Records(byte[] d)
        {
            int count = BitConverter.ToUInt16(d, 0x20), names = BitConverter.ToInt32(d, 0x24);
            return Enumerable.Range(0, count).Select(i => new KeyValuePair<string, int>(Name(d, 0x20 + BitConverter.ToInt32(d, 0x20 + names + i * 4)), 0x20 + BitConverter.ToInt32(d, 0x28 + i * 4))).ToList();
        }

        // the materials of part record `po` (one EMG with one model at +0x20, as Trim reads it)
        static List<string> RecordMaterials(byte[] d, int po)
        {
            int h = po + 0x20, subList = BitConverter.ToInt32(d, h + 28);
            return Enumerable.Range(0, BitConverter.ToUInt16(d, h + 26)).Select(s => Name(d, h + BitConverter.ToInt32(d, h + subList + s * 4) + 0x10 + 6))
                .Where(m => !Same(m, TrimMaterial)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>The part record a material is drawn in, or null.</summary>
        public static string RecordOf(byte[] emo, string material)
        {
            return Records(emo).Where(r => RecordMaterials(emo, r.Value).Contains(material, StringComparer.OrdinalIgnoreCase)).Select(r => r.Key).FirstOrDefault();
        }

        // where part record `po` ends: whatever comes next in a game's model (another record, the names, the skeleton)
        static int RecordEnd(byte[] d, int po)
        {
            return Records(d).Select(r => r.Value).Concat(new[] { 0x20 + BitConverter.ToInt32(d, 0x24), BitConverter.ToInt32(d, 0x10), d.Length }).Where(s => s > po).Min();
        }

        // every texture entry of part record `po`: its color texture number + `col`, its normal map's + `nml`
        static void MoveTextures(byte[] d, int po, int col, int nml)
        {
            int h = po + 0x20, texList = BitConverter.ToInt32(d, h + 12);
            for (int t = 0; t < BitConverter.ToInt32(d, h + 4); t++)
            {
                int e = h + BitConverter.ToInt32(d, h + texList + t * 4), samplers = BitConverter.ToInt32(d, e);
                if (samplers > 0) d[e + 5] = checked((byte)(d[e + 5] + col));
                if (samplers > 1) d[e + 17] = checked((byte)(d[e + 17] + nml));
            }
        }

        /// <summary>Every part of the fighter's other game costumes (1-7 but `source`) and whether it fits the copy's
        /// model (`base`: its bones); a costume not in the game is one row.</summary>
        public static List<Donor> Donors(string game, string fighter, int source, byte[] baseModel, string record = null)
        {
            var owned = Owned(game, fighter);
            var list = new List<Donor>();
            // what the copy's part covers that nothing else of the copy does (its body under it, when it has one): what a part
            // taken in its place must cover not to leave a hole (swinging cloth left out: a flap gone is no hole)
            var mine = Spots(baseModel);
            List<Spot> open = new List<Spot>();
            if (record != null && mine.ContainsKey(record))
            {
                var others = new Cloud(mine.Where(m => !Same(m.Key, record)).SelectMany(m => m.Value));
                open = mine[record].Where(p => !others.Near(p) && !p.Bone.StartsWith("SCD", StringComparison.OrdinalIgnoreCase)).ToList();
            }
            for (int c = 1; c <= 7; c++)
            {
                string path;
                if (c == source) continue;
                if (!owned.Contains(c) || !CostumeSwaps.CostumeFiles(game, fighter, c).TryGetValue(".obj.emo", out path))
                {
                    list.Add(new Donor { Costume = c, Tag = "Not in your game", Why = "Get " + CostumeGrid.CostumeName(c) + " to use its parts.", Materials = new List<string>() });
                    continue;
                }
                byte[] donor = File.ReadAllBytes(path);
                var theirs = open.Count > 0 ? Spots(donor) : null;
                foreach (var r in Records(donor).Where(r => !r.Key.StartsWith("GIM", StringComparison.OrdinalIgnoreCase)))
                {
                    bool bent;
                    var missing = CostumeCheck.Fit(donor, r.Value, baseModel, out bent);
                    var row = new Donor
                    {
                        Costume = c, Part = r.Key, Materials = RecordMaterials(donor, r.Value), Fits = missing.Count == 0,
                        Tag = missing.Count > 0 ? "Can't fit" : bent ? "Fits, bent to " + Fighters.Name(fighter) : "Fits",
                        Why = missing.Count > 0 ? "It swings by its own cloth bones (" + string.Join(", ", missing.Take(3)) + (missing.Count > 3 ? " ..." : "") + "). Your copy keeps " +
                                                  CostumeGrid.CostumeName(source) + "'s cloth, so it would hang still or break."
                            : bent ? "Its bones rest a little apart from your copy's; it's moved onto them. Look at it on the fighter." : "Same bones as your copy.",
                    };
                    if (row.Fits && theirs != null && theirs.ContainsKey(r.Key)) LeftOpen(row, open, theirs, mine, record, donor, baseModel, game, fighter, source);
                    list.Add(row);
                }
            }
            return list;
        }

        // ---- holes: a part taken that covers less than the one it replaces ----

        // A costume's body is only where its clothes don't cover it (Alternate 1's arms have no skin under the sleeves), so
        // a part that fits the bones can still leave holes. Compared as surface points in the model's rest pose: a vertex
        // drawn, and the bone it follows most. Two points closer than Reach count as the same place. ponytail: point to
        // point, not point to triangle; Reach is wider than the models' vertex spacing (2-6 cm), so a sleeve a few cm off
        // the arm it replaces still covers it.
        const double Reach = 0.08;
        const int GapPoints = 10;   // fewer open points on a bone: a seam, not a hole

        sealed class Spot { public double X, Y, Z; public string Bone, Part; }

        sealed class Cloud
        {
            readonly Dictionary<long, List<Spot>> cells = new Dictionary<long, List<Spot>>();
            static long Cell(double x, double y, double z) { return ((long)Math.Floor(x / Reach) + 4096) * 67108864L + ((long)Math.Floor(y / Reach) + 4096) * 8192L + ((long)Math.Floor(z / Reach) + 4096); }
            public Cloud(IEnumerable<Spot> spots)
            {
                foreach (Spot p in spots)
                {
                    long c = Cell(p.X, p.Y, p.Z);
                    List<Spot> list;
                    if (!cells.TryGetValue(c, out list)) cells[c] = list = new List<Spot>();
                    list.Add(p);
                }
            }
            public bool Near(Spot p) { return Nearest(p) != null; }

            public Spot Nearest(Spot p)
            {
                Spot best = null;
                double bestD = Reach * Reach;
                for (int dx = -1; dx <= 1; dx++)
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            List<Spot> list;
                            if (!cells.TryGetValue(Cell(p.X + dx * Reach, p.Y + dy * Reach, p.Z + dz * Reach), out list)) continue;
                            foreach (Spot q in list)
                            {
                                double d = (q.X - p.X) * (q.X - p.X) + (q.Y - p.Y) * (q.Y - p.Y) + (q.Z - p.Z) * (q.Z - p.Z);
                                if (d < bestD) { bestD = d; best = q; }
                            }
                        }
                return best;
            }
        }

        // a bone's limb as a line through its points (their middle, their longest spread): how far out from it a point is
        sealed class Axis
        {
            readonly double[] c = new double[3], a = { 0, 1, 0 };
            public Axis(List<Spot> spots)
            {
                foreach (Spot p in spots) { c[0] += p.X / spots.Count; c[1] += p.Y / spots.Count; c[2] += p.Z / spots.Count; }
                var m = new double[3, 3];
                foreach (Spot p in spots)
                {
                    double[] v = { p.X - c[0], p.Y - c[1], p.Z - c[2] };
                    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) m[i, j] += v[i] * v[j];
                }
                a = new double[] { 1, 1, 1 };
                for (int k = 0; k < 30; k++)   // the main direction by power iteration
                {
                    double[] n = { 0, 0, 0 };
                    for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) n[i] += m[i, j] * a[j];
                    double l = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
                    if (l == 0) break;
                    a = new[] { n[0] / l, n[1] / l, n[2] / l };
                }
            }
            public double Out(Spot p)
            {
                double[] v = { p.X - c[0], p.Y - c[1], p.Z - c[2] };
                double t = v[0] * a[0] + v[1] * a[1] + v[2] * a[2];
                return Math.Sqrt(Math.Max(0, v[0] * v[0] + v[1] * v[1] + v[2] * v[2] - t * t));
            }
        }

        // every part record's drawn vertices (hidden triangles, of no size, left out), or every material's
        static Dictionary<string, List<Spot>> Spots(byte[] d, bool byMaterial = false)
        {
            var bones = CostumeCheck.BoneNames(d);
            var spots = new Dictionary<string, List<Spot>>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in Records(d))
            {
                int h = r.Value + 0x20, vCount = BitConverter.ToUInt16(d, h + 16), vSize = BitConverter.ToUInt16(d, h + 18), vOff = BitConverter.ToInt32(d, h + 20);
                bool strip = BitConverter.ToUInt16(d, h + 24) != 0;
                int subList = BitConverter.ToInt32(d, h + 28);
                var list = new List<Spot>();
                var seen = new HashSet<int>();
                for (int s = 0; s < BitConverter.ToUInt16(d, h + 26); s++)
                {
                    int p = h + BitConverter.ToInt32(d, h + subList + s * 4) + 0x10, idxCount = BitConverter.ToUInt16(d, p + 2), nodeCount = BitConverter.ToUInt16(d, p + 4);
                    if (byMaterial)
                    {
                        string material = Name(d, p + 6);
                        if (!spots.TryGetValue(material, out list)) spots[material] = list = new List<Spot>();
                        seen = new HashSet<int>();   // ponytail: a vertex two submeshes share counts for each
                    }
                    Func<int, int> at = k => BitConverter.ToUInt16(d, p + 38 + 2 * k);
                    for (int k = 0; k + 2 < idxCount; k += strip ? 1 : 3)
                    {
                        int a = at(k), b = at(k + 1), c = at(k + 2);
                        if (a == b || b == c || a == c) continue;
                        foreach (int v in new[] { a, b, c })
                        {
                            if (v >= vCount || !seen.Add(v)) continue;
                            int o = h + vOff + v * vSize;
                            string bone = "";
                            if (vSize >= 64)
                            {
                                float[] w = { BitConverter.ToSingle(d, o + 52), BitConverter.ToSingle(d, o + 56), BitConverter.ToSingle(d, o + 60), 0 };
                                w[3] = 1 - w[0] - w[1] - w[2];
                                int most = Enumerable.Range(0, 4).OrderByDescending(j => w[j]).First(), id = d[o + 48 + most];
                                int node = id < nodeCount ? BitConverter.ToUInt16(d, p + 38 + 2 * idxCount + 2 * id) : -1;
                                if (node >= 0 && node < bones.Count) bone = bones[node];
                            }
                            list.Add(new Spot { X = BitConverter.ToSingle(d, o), Y = BitConverter.ToSingle(d, o + 4), Z = BitConverter.ToSingle(d, o + 8), Bone = bone, Part = byMaterial ? Name(d, p + 6) : r.Key });
                        }
                    }
                }
                if (!byMaterial) spots[r.Key] = list;
            }
            return spots;
        }

        // A row that fits the bones but leaves `open` (what the copy's part covers alone) uncovered: its gaps named, and the
        // part of the same costume that covers them there, to take along when it fits and the copy has a part in its place.
        static void LeftOpen(Donor row, List<Spot> open, Dictionary<string, List<Spot>> theirs, Dictionary<string, List<Spot>> mine, string record, byte[] donor, byte[] baseModel,
                             string game, string fighter, int source)
        {
            var part = new Cloud(theirs[row.Part]);
            var gaps = open.Where(p => !part.Near(p)).ToList();
            var bones = gaps.GroupBy(p => p.Bone).Where(g => g.Count() >= GapPoints).Select(g => g.Key).ToList();
            if (bones.Count == 0) return;
            gaps = gaps.Where(p => bones.Contains(p.Bone)).ToList();
            row.Gaps = Regions(bones);
            if (row.Gaps.Count == 0) row.Gaps.Add("its edges");
            string costume = CostumeGrid.CostumeName(row.Costume), what = Label(row.Part).ToLowerInvariant(), mineWhat = Label(record).ToLowerInvariant();
            row.Tag += ", leaves gaps";
            row.Why = "Your copy has no body under its " + mineWhat + " at the " + Join(row.Gaps) + ": with " + costume + "'s " + what + " in its place, holes show there.";
            var fill = theirs.Where(t => !Same(t.Key, row.Part) && !t.Key.StartsWith("GIM", StringComparison.OrdinalIgnoreCase))
                .Select(t => new { t.Key, Covers = gaps.Count(new Cloud(t.Value).Near) }).OrderByDescending(t => t.Covers).FirstOrDefault();
            bool bent;
            List<string> fillLeft = null;
            string clash = null, from = costume, fillKey = null, fillWhat = fill != null ? Label(fill.Key).ToLowerInvariant() : null;
            List<Spot> fillSpots = null;
            if (fill == null || fill.Covers * 2 < gaps.Count) row.Why += " " + costume + " has nothing there to bring along.";
            else if (CostumeCheck.Fit(donor, Records(donor).First(r => Same(r.Key, fill.Key)).Value, baseModel, out bent).Count > 0)
                row.Why += " " + costume + " covers them with its " + fillWhat + ", which swings by its own cloth bones and can't come over.";
            else { fillKey = fill.Key; fillSpots = theirs[fill.Key]; row.BringFrom = row.Costume; }
            if (fillKey == null)
            {
                // another costume's part then (the Original's arm skin under a T-shirt)
                var other = Cover(game, fighter, source, baseModel, gaps, mine.Where(m => !Same(m.Key, record)).SelectMany(m => m.Value).ToList(), out fillSpots);
                if (other == null) return;
                fillKey = other.Part;
                row.BringFrom = other.Costume;
                from = CostumeGrid.CostumeName(other.Costume);
                fillWhat = Label(other.Part).ToLowerInvariant();
                clash = other.Clash;
                fillLeft = other.Gaps;
            }
            var near = new Cloud(fillSpots);
            var into = mine.Where(m => !Same(m.Key, record) && !m.Key.StartsWith("GIM", StringComparison.OrdinalIgnoreCase))
                .Select(m => new { m.Key, Shared = m.Value.Count(near.Near), All = m.Value.Count })
                .Where(m => m.All > 0 && m.Shared * 5 >= m.All * 4)   // a part of the copy it covers (80%): taking its place hides nothing that shows
                .OrderByDescending(m => Same(m.Key, fillKey) || Label(m.Key) == Label(fillKey)).ThenByDescending(m => m.Shared).FirstOrDefault();
            if (into == null || into.Shared == 0) { row.Why += " " + from + "'s " + fillWhat + " covers them, but your copy has no part in its place."; row.BringFrom = 0; return; }
            row.Bring = fillKey;
            row.BringInto = into.Key;
            row.Why += " " + from + "'s " + fillWhat + " covers them" + (fillLeft != null && fillLeft.Count > 0 ? " but the " + Join(fillLeft) + " stay open" : "") +
                       (clash != null ? (fillLeft != null && fillLeft.Count > 0 ? ", and" : " but") + " shows through your " + Label(clash).ToLowerInvariant() + " in places" : "") +
                       ": take it too, in place of your " + Label(into.Key).ToLowerInvariant() + ".";
        }

        /// <summary>What hiding a part leaves open, what floats with it gone, and what fills the holes.</summary>
        public sealed class HideGap
        {
            public List<string> Gaps = new List<string>(), Along = new List<string>(); public Donor Fill; public string Into;
            /// <summary>Whether the fill closes every hole and shows through nothing: else keeping the part is the safe answer.</summary>
            public bool Clean { get { return Gaps.Count == 0 || (Fill != null && Fill.Gaps.Count == 0 && Fill.Clash == null); } }
        }

        /// <summary>Whether hiding `part` of `emo` opens holes (a costume has no body under its shoes: the feet show as
        /// stumps), named by body region, with the part of one of the fighter's game costumes that covers them, to take in
        /// the place of the hidden part's (`base`: the copy's bones, for the fit); and the pieces that only hang on it (an
        /// ankle band on the shoe), left floating; null when nothing opens or floats.</summary>
        public static HideGap HideGaps(string game, string fighter, int source, string zip, byte[] baseModel, byte[] emo, string part)
        {
            var mine = Spots(emo, true);
            List<Spot> own;
            if (!mine.TryGetValue(part, out own) || own.Count == 0) return null;
            var on = new Cloud(own);   // a piece smaller than the part, half of it on it, little on anything else: it hangs on it
            var along = mine.Where(m => !Same(m.Key, part) && !Same(m.Key, TrimMaterial) && m.Value.Count > 0 && m.Value.Count < own.Count && m.Value.Count(on.Near) * 2 >= m.Value.Count).Where(m =>
            {
                var rest = new Cloud(mine.Where(o => !Same(o.Key, part) && !Same(o.Key, m.Key)).SelectMany(o => o.Value));
                return m.Value.Count(rest.Near) * 4 < m.Value.Count;   // under a quarter of it on anything else
            }).Select(m => m.Key).ToList();
            var gone = new[] { part }.Concat(along).ToList();
            var others = new Cloud(mine.Where(m => !gone.Contains(m.Key, StringComparer.OrdinalIgnoreCase)).SelectMany(m => m.Value));
            var open = gone.SelectMany(g => mine[g]).Where(p => !others.Near(p) && !p.Bone.StartsWith("SCD", StringComparison.OrdinalIgnoreCase)).ToList();
            var bones = open.GroupBy(p => p.Bone).Where(g => g.Count() >= GapPoints).Select(g => g.Key).ToList();
            var gap = new HideGap { Along = along, Into = RecordOf(emo, part) };
            if (bones.Count == 0) return along.Count > 0 ? gap : null;
            open = open.Where(p => bones.Contains(p.Bone)).ToList();
            gap.Gaps = Regions(bones);
            if (gap.Gaps.Count == 0) gap.Gaps.Add("its place");
            List<Spot> spots;
            // what stays on: not the hidden, nor what the fill's place holds (it goes)
            var goes = Records(emo).Where(r => Same(r.Key, gap.Into)).Select(r => RecordMaterials(emo, r.Value)).FirstOrDefault() ?? new List<string>();
            var kept = mine.Where(m => !gone.Contains(m.Key, StringComparer.OrdinalIgnoreCase) && !goes.Contains(m.Key, StringComparer.OrdinalIgnoreCase)).SelectMany(m => m.Value).ToList();
            var now = Swaps(zip).FirstOrDefault(x => Same(x.Part, gap.Into));   // what the place holds now is no fill
            gap.Fill = Cover(game, fighter, source, baseModel, open, kept, out spots, now);
            return gap;
        }

        /// <summary>The body regions `part` of `before` covered alone that nothing drawn in `after` covers: the holes a part
        /// hidden or swapped left, read off the model as it is.</summary>
        public static List<string> Holes(byte[] before, string part, byte[] after)
        {
            List<Spot> own;
            var was = Spots(before, true);
            if (!was.TryGetValue(part, out own)) return new List<string>();
            var others = new Cloud(was.Where(m => !Same(m.Key, part)).SelectMany(m => m.Value));
            var now = new Cloud(Spots(after).SelectMany(m => m.Value));
            return Regions(own.Where(p => !others.Near(p) && !now.Near(p) && !p.Bone.StartsWith("SCD", StringComparison.OrdinalIgnoreCase))
                .GroupBy(p => p.Bone).Where(g => g.Count() >= GapPoints).Select(g => g.Key).ToList());
        }

        // the part of one of the fighter's game costumes (`source`'s aside: its own part is what's there) that covers `open`
        // and fits: one that doesn't show through what stays on (`kept`) first, then skin before clothes (bare feet for
        // shoes hidden), then the one covering the most, then the smallest (it brings the least else along); null when
        // none covers half
        static Donor Cover(string game, string fighter, int source, byte[] baseModel, List<Spot> open, List<Spot> kept, out List<Spot> spots, Swap skip = null)
        {
            Donor fill = null;
            spots = null;
            Tuple<int, int, int, int, int> best = null;
            var gapsAt = new Cloud(open);
            var bones = open.GroupBy(p => p.Bone).Where(g => g.Count() >= GapPoints).Select(g => g.Key).ToList();
            var on = new Cloud(kept);
            var axes = kept.Concat(open).GroupBy(p => p.Bone).Where(g => g.Count() >= GapPoints).ToDictionary(g => g.Key, g => new Axis(g.ToList()));
            foreach (int c in Owned(game, fighter).Where(c => c != source))
            {
                string path;
                if (!CostumeSwaps.CostumeFiles(game, fighter, c).TryGetValue(".obj.emo", out path)) continue;
                byte[] donor = File.ReadAllBytes(path);
                var theirs = Spots(donor);
                foreach (var r in Records(donor).Where(r => !r.Key.StartsWith("GIM", StringComparison.OrdinalIgnoreCase) && theirs.ContainsKey(r.Key)))
                {
                    if (skip != null && skip.Costume == c && Same(skip.From, r.Key)) continue;
                    int covers = open.Count(new Cloud(theirs[r.Key]).Near);
                    if (covers * 2 < open.Count) continue;
                    bool bent;
                    if (CostumeCheck.Fit(donor, r.Value, baseModel, out bent).Count > 0) continue;
                    bool skin = System.Text.RegularExpressions.Regex.IsMatch(Label(r.Key) + " " + string.Join(" ", RecordMaterials(donor, r.Value).Select(Label)), "skin|body|leg|feet|foot|bare", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    string clash = Clash(theirs[r.Key], gapsAt, on, axes);
                    var near = new Cloud(theirs[r.Key]);
                    var left = Regions(open.Where(p => !near.Near(p)).GroupBy(p => p.Bone).Where(g => g.Count() >= GapPoints).Select(g => g.Key).ToList());
                    var score = Tuple.Create(clash == null ? 1 : 0, left.Count == 0 ? 1 : 0, skin ? 1 : 0, covers, -theirs[r.Key].Count);
                    if (best != null && Comparer<Tuple<int, int, int, int, int>>.Default.Compare(score, best) <= 0) continue;
                    best = score;
                    spots = theirs[r.Key];
                    fill = new Donor { Costume = c, Part = r.Key, Materials = RecordMaterials(donor, r.Value), Fits = true, Tag = bent ? "Fits, bent to " + Fighters.Name(fighter) : "Fits", Clash = clash, Gaps = left,
                                       Why = CostumeGrid.CostumeName(c) + "'s " + Label(r.Key).ToLowerInvariant() + " covers " +
                                             (left.Count > 0 ? "the " + Join(Regions(bones).Except(left).ToList()) + ", not the " + Join(left) : "them") +
                                             (clash != null ? ", and it shows through your " + Label(clash).ToLowerInvariant() + " in places" : "") +
                                             (clash != null || left.Count > 0 ? "; nothing in your costumes covers them all cleanly." : ".") };
                }
            }
            return fill;
        }

        // the part of what stays on (`on`) that a fill's points away from the gaps stick out through, by limb (a point
        // farther from its bone's line than the kept surface next to it): the one most poked, when over a tenth of those
        // points do; else null. ponytail: point against nearest point, 1 cm slack; a loose sleeve over tight skin is fine
        static string Clash(List<Spot> fill, Cloud gaps, Cloud on, Dictionary<string, Axis> axes)
        {
            int under = 0;
            var poked = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Spot p in fill)
            {
                Axis axis;
                if (gaps.Near(p) || !axes.TryGetValue(p.Bone, out axis)) continue;
                Spot k = on.Nearest(p);
                if (k == null) continue;
                under++;
                if (axis.Out(p) > axis.Out(k) + 0.01) { int n; poked.TryGetValue(k.Part, out n); poked[k.Part] = n + 1; }
            }
            return under > 0 && poked.Values.Sum() * 10 > under ? poked.OrderByDescending(x => x.Value).First().Key : null;
        }

        // bones as body regions a player reads: LArm1 and RArm1 -> "upper arms"
        static readonly Dictionary<string, string> Regions_ = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "clavicle", "collarbone" }, { "shoulderarm", "shoulder" }, { "shoulder", "shoulder" }, { "arm1", "upper arm" }, { "arm2", "forearm" }, { "aroll1", "upper arm" },
            { "aroll2", "upper arm" }, { "aroll3", "forearm" }, { "aroll4", "forearm" }, { "roll1", "upper arm" }, { "roll2", "upper arm" }, { "roll3", "forearm" }, { "roll4", "forearm" },
            { "hand", "hand" }, { "handrot", "wrist" }, { "leg1", "thigh" }, { "leg2", "shin" }, { "legdir", "hip" }, { "foot", "foot" }, { "toe", "toes" }, { "chest", "chest" },
            { "stomach", "stomach" }, { "waist", "waist" }, { "neck", "neck" }, { "head", "head" }, { "spine", "back" }, { "trs", "body" },
            { "thumb", "thumb" }, { "index", "finger" }, { "middle", "finger" }, { "ring", "finger" }, { "pinky", "finger" }, { "knee", "knee" },
        };

        static List<string> Regions(List<string> bones)
        {
            var sides = new List<KeyValuePair<string, string>>();   // region, side ("" none)
            Func<string, string> known = n => { string r; return Regions_.TryGetValue(n, out r) ? r : Regions_.Where(x => n.ToLowerInvariant().StartsWith(x.Key)).Select(x => x.Value).FirstOrDefault(); };
            foreach (string b in bones)
            {
                string side = "", region = known(b);
                if (b.Length > 1 && (b[0] == 'L' || b[0] == 'R') && known(b.Substring(1)) != null) { side = b[0] == 'L' ? "left" : "right"; region = known(b.Substring(1)); }
                if (region != null) sides.Add(new KeyValuePair<string, string>(region, side));   // ponytail: a bone of no body region named (ChS, LHS) counts, unnamed
            }
            return sides.GroupBy(s => s.Key).OrderBy(g => sides.FindIndex(s => s.Key == g.Key)).Select(g =>
            {
                var at = g.Select(s => s.Value).Distinct().ToList();
                if ((at.Contains("left") && at.Contains("right")) || g.Key == "finger") return g.Key == "toes" ? "toes" : g.Key == "foot" ? "feet" : g.Key + "s";
                return at.Contains("left") ? "left " + g.Key : at.Contains("right") ? "right " + g.Key : g.Key;
            }).ToList();
        }

        public static string Join(List<string> words) { return words.Count < 2 ? string.Join("", words) : string.Join(", ", words.Take(words.Count - 1)) + " and " + words.Last(); }

        // studio.json rows beside a costume's source: "a:b:c;..."
        static List<string[]> Rows(string zip, string what)
        {
            object v;
            return zip != null && Load().TryGetValue(Key(zip) + "|" + what, out v) && v is string
                ? ((string)v).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(':')).ToList() : new List<string[]>();
        }

        static void SetRows(string zip, string what, IEnumerable<object[]> rows)
        {
            var list = Load();
            list[Key(zip) + "|" + what] = string.Join(";", rows.Select(r => string.Join(":", r)));
            SafeFile.WriteAllText(ListPath, new JavaScriptSerializer().Serialize(list), true);
        }

        /// <summary>The parts of a studio costume taken from other costumes.</summary>
        public static List<Swap> Swaps(string zip)
        {
            return Rows(zip, "swaps").Select(r => new Swap { Part = r[0], Costume = int.Parse(r[1]), From = r[2] }).ToList();
        }

        static void SetSwaps(string zip, IEnumerable<Swap> swaps) { SetRows(zip, "swaps", swaps.Select(s => new object[] { s.Part, s.Costume, s.From })); }

        static List<Added> AddedTextures(string zip)
        {
            return Rows(zip, "textures").Select(r => r.Select(int.Parse).ToArray()).Select(r => new Added { Costume = r[0], ColAt = r[1], ColCount = r[2], NmlAt = r[3], NmlCount = r[4] }).ToList();
        }

        /// <summary>`base` with the parts taken (studio.json), as the colors' textures (`col`: color 1's .col.emb) hold
        /// them; as it is when the textures aren't there (taken but never saved).</summary>
        static byte[] Swapped(string game, string fighter, int source, byte[] baseModel, string zip, byte[] col)
        {
            var swaps = Swaps(zip);
            var added = AddedTextures(zip);
            if (swaps.Count == 0 || added.Count == 0) return baseModel;
            int more = added.Sum(a => a.ColCount), colNow = added.Min(a => a.ColAt) + more;
            if (col == null || CostumeEdit.Textures(col).Count != colNow) return baseModel;
            byte[] emo = (byte[])baseModel.Clone();
            foreach (var r in Records(emo)) MoveTextures(emo, r.Value, 0, more);
            var files = CostumeSwaps.CostumeFiles(game, fighter, source);
            string path;
            byte[] header;
            var had = files.TryGetValue("_01.obj.emm", out path) ? Blocks(File.ReadAllBytes(path), out header).Select(b => b.Key).ToList() : new List<string>();
            var materials = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Swap s in swaps)
            {
                Added a = added.FirstOrDefault(x => x.Costume == s.Costume);
                int at = Records(emo).FindIndex(r => Same(r.Key, s.Part));
                if (a == null || at < 0 || !CostumeSwaps.CostumeFiles(game, fighter, s.Costume).TryGetValue(".obj.emo", out path)) continue;
                byte[] donor = File.ReadAllBytes(path);
                int from = Records(donor).Where(r => Same(r.Key, s.From)).Select(r => r.Value).DefaultIfEmpty(-1).First();
                if (from < 0) continue;
                int po = (emo.Length + 15) / 16 * 16, length = RecordEnd(donor, from) - from;
                Array.Resize(ref emo, po + length);
                Buffer.BlockCopy(donor, from, emo, po, length);
                CostumeCheck.Rebone(emo, po, donor);
                MoveTextures(emo, po, a.ColAt, colNow + a.NmlAt - a.ColCount);
                Buffer.BlockCopy(BitConverter.GetBytes(po - 0x20), 0, emo, 0x28 + at * 4, 4);
                materials.UnionWith(RecordMaterials(donor, from).Where(m => !had.Contains(m, StringComparer.OrdinalIgnoreCase)));
            }
            int capacity = BitConverter.ToInt32(emo, 0x0C) + 2;   // the materials the model takes (CostumeCheck.MaterialCapacity): + the donors' new ones
            Buffer.BlockCopy(BitConverter.GetBytes((ushort)(BitConverter.ToUInt16(emo, capacity) + materials.Count)), 0, emo, capacity, 2);
            return emo;
        }

        /// <summary>Part `from` of game costume `costume` for the copy's part record `part`: the donor's textures added to
        /// every color (`cols`) and its normal maps to `nml` once per donor costume, its materials to every color's .obj.emm
        /// (`emms`), noted in studio.json. The model follows from BaseModel.</summary>
        public static void Take(string game, string fighter, string zip, string part, int costume, string from, Dictionary<int, byte[]> cols, Dictionary<int, byte[]> emms, ref byte[] nml)
        {
            var files = CostumeSwaps.CostumeFiles(game, fighter, costume);
            Func<string, byte[]> read = k => { string p; return files.TryGetValue(k, out p) ? File.ReadAllBytes(p) : null; };
            Func<int, string, byte[]> color = (c, k) => read("_" + c.ToString("D2") + k) ?? read("_01" + k);
            byte[] donor = read(".obj.emo");
            if (donor == null) throw new FileNotFoundException(CostumeGrid.CostumeName(costume) + "'s model isn't in your game");
            int po = Records(donor).Where(r => Same(r.Key, from)).Select(r => r.Value).First();
            var added = AddedTextures(zip);
            if (!added.Any(a => a.Costume == costume))
            {
                var counts = cols.Values.Select(c => CostumeEdit.Textures(c).Count).Distinct().ToList();
                if (counts.Count != 1) throw new InvalidDataException("its colors hold different numbers of textures");
                var a = new Added { Costume = costume, ColAt = counts[0], ColCount = -1, NmlAt = nml != null ? CostumeEdit.Textures(nml).Count : 0 };
                foreach (int c in cols.Keys.ToList())
                {
                    var theirs = GameArt.ReadContainer(color(c, ".col.emb"));
                    if (a.ColCount >= 0 && theirs.Count != a.ColCount) throw new InvalidDataException(CostumeGrid.CostumeName(costume) + "'s colors hold different numbers of textures");
                    a.ColCount = theirs.Count;
                    var mine = GameArt.ReadContainer(cols[c]);
                    mine.AddRange(theirs);
                    cols[c] = CostumeEdit.WithTextures(cols[c], mine);
                }
                byte[] normals = read(".nml.emb");
                if (nml != null && normals != null)
                {
                    var mine = GameArt.ReadContainer(nml);
                    var theirs = GameArt.ReadContainer(normals);
                    a.NmlCount = theirs.Count;
                    mine.AddRange(theirs);
                    nml = CostumeEdit.WithTextures(nml, mine);
                }
                added.Add(a);
                SetRows(zip, "textures", added.Select(x => new object[] { x.Costume, x.ColAt, x.ColCount, x.NmlAt, x.NmlCount }));
            }
            foreach (int c in emms.Keys.ToList())
            {
                byte[] header, theirs = color(c, ".obj.emm");
                var blocks = Blocks(emms[c], out header);
                foreach (string m in RecordMaterials(donor, po).Where(m => !blocks.Any(b => Same(b.Key, m))))
                {
                    byte[] block = theirs != null ? Block(theirs, m) : null;
                    if (block != null) blocks.Add(new KeyValuePair<string, byte[]>(m, block));
                }
                emms[c] = Emm(header, blocks);
            }
            SetSwaps(zip, Swaps(zip).Where(s => !Same(s.Part, part)).Concat(new[] { new Swap { Part = part, Costume = costume, From = from } }));
        }

        /// <summary>The copy's part record `part` its own again. The donor's textures stay in the colors (nothing uses
        /// them; the normal map numbers count on them); Tidy takes its materials out.</summary>
        public static void Untake(string zip, string part) { SetSwaps(zip, Swaps(zip).Where(s => !Same(s.Part, part))); }

        /// <summary>A color's .obj.emm without the materials a part taken brought that `emo` no longer draws with
        /// (`source`: the game costume's .obj.emm, whose materials all stay).</summary>
        public static byte[] Tidy(byte[] emm, byte[] source, byte[] emo)
        {
            byte[] header;
            var blocks = Blocks(emm, out header);
            byte[] other;
            var keep = Blocks(source, out other).Select(b => b.Key).Concat(Subs(emo).Select(s => s.Material)).ToList();
            return Emm(header, blocks.Where(b => keep.Contains(b.Key, StringComparer.OrdinalIgnoreCase)).ToList());
        }

        // ---------- part names ----------

        // The models' material names (1,500 across the game's costumes) are the artists' own: English, misspelled, romaji,
        // fighter codes. A part's name for the player: the words read as English, the technical ones (alpha, cls, mat,
        // env ...) left out; the material's own name stays beside it (Label is for the list, the raw name for the title).
        static readonly Dictionary<string, string> Words = new Dictionary<string, string>
        {
            // romaji
            { "dougi", "gi" }, { "sode", "sleeve" }, { "suso", "hem" }, { "obi", "belt" }, { "hada", "skin" }, { "kao", "face" }, { "kuti", "mouth" },
            { "hige", "beard" }, { "kuchihige", "moustache" }, { "mayu", "eyebrows" }, { "mayuge", "eyebrows" }, { "matuge", "eyelashes" }, { "kutu", "shoes" },
            { "kutsu", "shoes" }, { "himo", "string" }, { "nuno", "cloth" }, { "kinzoku", "metal" }, { "zubon", "trousers" }, { "fuku", "clothes" },
            { "huku", "clothes" }, { "kawa", "leather" }, { "tsume", "nails" }, { "udewa", "bracelet" }, { "hachimaki", "headband" }, { "hatimaki", "headband" },
            { "tasuki", "sash" }, { "taoru", "towel" }, { "setta", "sandals" }, { "waraji", "sandals" }, { "warazi", "sandals" }, { "sandaru", "sandals" },
            { "ashi", "legs" }, { "kata", "shoulder" }, { "koshi", "waist" }, { "uti", "inner" }, { "ura", "inside" }, { "eri", "collar" }, { "kyahan", "leggings" },
            { "kosimaki", "waistcloth" }, { "momo", "thigh" }, { "utiwa", "fan" }, { "bousi", "hat" }, { "tetsu", "iron" }, { "kiiro", "yellow" },
            { "murasaki", "purple" }, { "gomu", "rubber" }, { "mage", "topknot" }, { "kazari", "ornament" }, { "kanagu", "metal fittings" }, { "mimiate", "earmuffs" },
            { "omen", "mask" }, { "syatsu", "shirt" }, { "sukafu", "scarf" }, { "sukafuf", "scarf" }, { "jyuzu", "prayer beads" }, { "juzu", "prayer beads" },
            { "jezu", "prayer beads" }, { "nawa", "rope" }, { "kusari", "chain" }, { "kote", "gauntlet" }, { "maekake", "apron" }, { "gantai", "eye patch" },
            { "fundoshi", "loincloth" }, { "fundosi", "loincloth" }, { "sarashi", "chest wrap" }, { "nagaobi", "long belt" }, { "obihimo", "belt string" },
            // spelling
            { "ancle", "ankle" }, { "neckless", "necklace" }, { "neckle", "necklace" }, { "trausers", "trousers" }, { "lether", "leather" }, { "leatcher", "leather" },
            { "letherb", "leather" }, { "glowes", "gloves" }, { "grove", "glove" }, { "schoes", "shoes" }, { "shues", "shoes" }, { "shose", "shoes" }, { "shoe", "shoes" },
            { "colth", "cloth" }, { "cltoh", "cloth" }, { "clotch", "cloth" }, { "clothe", "cloth" }, { "ware", "top" }, { "wear", "top" }, { "wearb", "top" },
            { "wear1", "top" }, { "bantage", "bandage" }, { "bantege", "bandage" }, { "boundage", "bandage" }, { "boundages", "bandages" }, { "vantage", "bandage" },
            { "gurad", "guard" }, { "gard", "guard" }, { "socs", "socks" }, { "jaket", "jacket" }, { "pontcho", "poncho" }, { "uwear", "underwear" }, { "gluss", "glass" },
            { "weist", "waist" }, { "west", "waist" }, { "tong", "tongue" }, { "eyebrew", "eyebrows" }, { "brow", "eyebrows" }, { "brows", "eyebrows" }, { "chane", "chain" },
            { "costiume", "costume" }, { "braceler", "bracelet" }, { "bucle", "buckle" }, { "backle", "buckle" }, { "ribon", "ribbon" }, { "juel", "jewel" },
            { "googles", "goggles" }, { "sharf", "scarf" }, { "schawl", "shawl" }, { "tishue", "tissue" }, { "pullower", "pullover" }, { "patnsfur", "pants fur" },
            { "bottan", "button" }, { "huriru", "frill" }, { "mustache", "moustache" }, { "pantu", "pants" }, { "foots", "feet" }, { "feets", "feet" },
            // a few run together
            { "bhalf", "back hair" }, { "fhalf", "front hair" }, { "bhaif", "back hair" }, { "bhairbase", "back hair base" }, { "fhairbase", "front hair base" },
            { "fhair", "front hair" }, { "bhair", "back hair" }, { "fbcloth", "front and back cloth" }, { "bbcloth", "back cloth" }, { "fcloth", "front cloth" }, { "lsuso", "hem" },
            { "lleg", "left leg" }, { "rleg", "right leg" }, { "lhand", "left hand" }, { "rhand", "right hand" }, { "rring", "right ring" }, { "wearfar", "top far" },
            { "farleg", "leg far" }, { "fararm", "arm far" }, { "farlleg", "left leg far" }, { "farrleg", "right leg far" }, { "farrarm", "right arm far" },
            { "farlegarm", "legs and arms far" }, { "pantsfar", "pants far" }, { "eyefar", "eye far" }, { "dtooth", "lower teeth" }, { "dthooth", "lower teeth" },
            { "utooth", "upper teeth" }, { "lteeth", "lower teeth" }, { "uteeth", "upper teeth" }, { "dteeth", "lower teeth" }, { "bodyskin", "body skin" },
            { "headskin", "head skin" }, { "chesthair", "chest hair" }, { "stomachhair", "stomach hair" }, { "bodysuit", "body suit" }, { "eyelashes", "eyelashes" },
            { "l", "left" }, { "r", "right" }, { "b", "back" }, { "bb", "back" }, { "f", "front" }, { "ff", "front" }, { "fb", "front and back" }, { "d", "lower" }, { "u", "upper" },
        };
        static readonly HashSet<string> Technical = new HashSet<string> { "alpha", "alpa", "alf", "cls", "mat", "env", "tg", "gim", "gims", "pro", "op", "noalfa", "nonalfa", "transparency", "c", "a", "geo", "lod" };
        static readonly string[] Codes = { "gkn", "jha", "dcp", "ric", "ros", "bos", "e" };

        /// <summary>A material's name read for the player ("BHAlf2" -> "Back hair 2", "dougi_sode" -> "Gi sleeve").</summary>
        public static string Label(string material)
        {
            var words = new List<string>();
            string number = "";
            bool far = false;
            var tokens = System.Text.RegularExpressions.Regex.Split(System.Text.RegularExpressions.Regex.Replace(material, "(?<=[a-z])(?=[A-Z])", "_").ToLowerInvariant(), @"[_\-\s]+|(?<=[a-z])(?=\d)|(?<=\d)(?=[a-z])").Where(t => t != "").ToList();
            if (tokens.Count > 1 && Codes.Contains(tokens[0])) tokens.RemoveAt(0);
            foreach (string t in tokens)
            {
                if (t.All(char.IsDigit)) { number = " " + int.Parse(t); continue; }
                if (Technical.Contains(t) || (t.Length == 1 && "bfdu".Contains(t) && words.Count > 0)) continue;   // necklaceB: a second necklace
                string w;
                if (!Words.TryGetValue(t, out w)) w = t;
                if (w.EndsWith(" far")) { far = true; w = w.Substring(0, w.Length - 4); }
                if (w == "far") { far = true; continue; }
                foreach (string part in w.Split(' ')) if (words.Count == 0 || words[words.Count - 1] != part) words.Add(part);
            }
            string label = string.Join(" ", words) + number + (far ? " (far side)" : "");
            label = label.Trim();
            return label.Length == 0 ? material : char.ToUpperInvariant(label[0]) + label.Substring(1);
        }

        // ---------- check and save ----------

        public sealed class Check { public string Title, Detail; public bool Pass; }

        /// <summary>A studio costume's files by what follows its prefix: its zip's when docked, else the game's copies.</summary>
        public static Dictionary<string, byte[]> Files(string game, Installed record)
        {
            return record.Source == Docked.Source ? PerfTest.ZipCostume(record.Package, record.Item)
                : CostumeSwaps.CostumeFiles(game, record.Item.Fighter, record.Item.Slot).ToDictionary(f => f.Key, f => File.ReadAllBytes(f.Value), StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>What the check-and-save screen lists (mockup StudioSave): each a sentence and whether it holds.</summary>
        public static List<Check> Checks(string game, Installed record, int source)
        {
            Item item = record.Item;
            string stem = item.Prefix, from = CostumeGrid.CostumeName(source);
            var mine = Files(game, record);
            var stock = CostumeSwaps.CostumeFiles(game, item.Fighter, source);
            Func<string, byte[]> theirs = k => { string path; return stock.TryGetValue(k, out path) ? File.ReadAllBytes(path) : null; };
            var source_ = new CostumeCheck.Source { Where = record.Package, Names = mine.Keys.Select(k => stem + k).ToList(), Read = n => { byte[] b; return mine.TryGetValue(n.Substring(stem.Length), out b) ? b : null; } };
            var found = CostumeCheck.Check(game, source_).SelectMany(r => r.Findings).ToList();
            var checks = new List<Check>();
            byte[] emo;
            string bones = mine.TryGetValue(".obj.emo", out emo) ? Unsafe(game, stem, emo) : "its model is missing";
            checks.Add(new Check { Title = "Bones match the Original", Pass = bones == null, Detail = bones ?? "Hits, throws and pushing play the same for both players." });
            bool cloth = new[] { ".bsr", ".csb" }.All(k => { byte[] a; mine.TryGetValue(k, out a); byte[] b = theirs(k); return a == null ? b == null : b != null && a.SequenceEqual(b); });
            checks.Add(new Check { Title = "Hair and cloth swing as in the game", Pass = cloth, Detail = cloth ? "Cloth bones and physics are " + from + "'s, unchanged." : "Its .bsr or .csb isn't " + from + "'s." });
            var white = found.Where(f => f.Kind == "WHITE" || f.Kind == "EMM>CAP").Select(f => f.Text).ToList();
            if (emo != null)   // a part taken from another costume draws with textures added after the color's own (Take)
            {
                int need = CostumePose.ReadEmo(emo, item.Fighter).SelectMany(p => p.Subs).Select(x => x.Texture + 1).DefaultIfEmpty(0).Max();
                var few = Enumerable.Range(1, 10).Where(c => { byte[] col; return mine.TryGetValue("_" + c.ToString("D2") + ".col.emb", out col) && CostumeEdit.Textures(col).Count < need; }).ToList();
                if (few.Count > 0) white.Add("color " + string.Join(", ", few) + " lacks the textures of a part taken from another costume: take it again");
            }
            checks.Add(new Check { Title = "Every part has its material", Pass = white.Count == 0, Detail = white.Count == 0 ? "Nothing draws white." : string.Join("; ", white) });
            byte[] template = null;
            string agl = SkinImport.GameFile(game, "AGL", GlowFile);
            if (agl != null) template = Block(File.ReadAllBytes(agl), GlowMaterial);
            var odd = new List<string>();
            for (int c = 1; c <= 10; c++)
            {
                byte[] emm, stockEmm = theirs("_" + c.ToString("D2") + ".obj.emm");
                if (!mine.TryGetValue("_" + c.ToString("D2") + ".obj.emm", out emm)) continue;
                byte[] header;
                foreach (var b in Blocks(emm, out header).Where(b => IsGlowing(emm, b.Key)))
                {
                    byte[] was = stockEmm != null ? Block(stockEmm, b.Key) : null;
                    if ((was != null && was.SequenceEqual(b.Value)) || (template != null && SameShape(b.Value, template))) continue;
                    odd.Add("color " + c + " " + b.Key);
                }
            }
            checks.Add(new Check { Title = "Glow uses the game's own glow material", Pass = odd.Count == 0, Detail = odd.Count == 0 ? "Copied from a costume of the game, nothing new." : "Not the game's: " + string.Join(", ", odd.Take(4)) });
            var colors = found.Where(f => f.Kind == "COLORS" || f.Kind == "FILES").ToList();
            checks.Add(new Check { Title = "All 12 colors are there", Pass = colors.Count == 0, Detail = colors.Count == 0 ? "Every color file has its textures (11 and 12 are color 1 in the game's two styles)." : string.Join("; ", colors.Select(f => f.Text)) });
            var seat = Seats.Costume(item.Fighter, item.Slot);
            bool free = seat.Kind == Seats.Kind.Free || seat.Kind == Seats.Kind.Personal;
            checks.Add(new Check { Title = "Costume " + item.Slot.ToString("D2") + " is OK to use", Pass = free,
                                   Detail = seat.Kind == Seats.Kind.Personal ? "It's one of your own numbers: fine in your game; to share it, give it a vacant shared number (Create, its docked card)." : seat.Text + "." });
            return checks;
        }

        // the game's glow material as the Studio writes it: the same shader and parameters, only the name and values its own
        static bool SameShape(byte[] block, byte[] template)
        {
            if (block.Length != template.Length) return false;
            for (int i = 32; i < block.Length; i++) if (block[i] != template[i] && !((i - 68) % 40 >= 36 && i >= 68)) return false;
            return true;
        }

        /// <summary>The colors whose textures and materials are still as the game's costume `source` has them.</summary>
        public static List<int> Untouched(string game, Installed record, int source)
        {
            var mine = Files(game, record);
            var stock = CostumeSwaps.CostumeFiles(game, record.Item.Fighter, source);
            return Enumerable.Range(1, 10).Where(c => new[] { ".col.emb", ".obj.emm" }.All(k =>
            {
                string key = "_" + c.ToString("D2") + k, path;
                byte[] b;
                return mine.TryGetValue(key, out b) && stock.TryGetValue(key, out path) && File.ReadAllBytes(path).SequenceEqual(b);
            })).ToList();
        }

        /// <summary>The color pictures (PerfTest.ColorCount, 1-10) drawn (CostumeRender, never the game) and put into the costume's zip.</summary>
        public static void Pictures(string game, Installed record, Action<string> say)
        {
            var files = Files(game, record);
            string why;
            var made = PerfTest.Drawn(game, record.Item.Prefix, () => files, Enumerable.Range(1, PerfTest.ColorCount).ToList(), say, false, out why);
            if (made == null) throw new InvalidDataException("it couldn't be drawn" + (why != null ? ": " + why : ""));
            try { PerfTest.PutPictures(game, record.Item, record, made); }
            finally { foreach (Bitmap b in made.Values) b.Dispose(); }
        }

        // ---------- hiding a part ----------

        // every submesh of the model, GIM props too: where its index list is and how long, and its material
        sealed class Sub { public int At, Count; public string Material; }

        static List<Sub> Subs(byte[] d)
        {
            var subs = new List<Sub>();
            int count = BitConverter.ToUInt16(d, 0x20);
            for (int i = 0; i < count; i++)
            {
                int h = 0x20 + BitConverter.ToInt32(d, 0x28 + i * 4) + 0x20;
                int subCount = BitConverter.ToUInt16(d, h + 26), subList = BitConverter.ToInt32(d, h + 28);
                for (int s = 0; s < subCount; s++)
                {
                    int p = h + BitConverter.ToInt32(d, h + subList + s * 4) + 0x10;
                    int end = p + 6;
                    while (end < p + 38 && d[end] != 0) end++;
                    subs.Add(new Sub { At = p + 38, Count = BitConverter.ToUInt16(d, p + 2), Material = Encoding.GetEncoding(28591).GetString(d, p + 6, end - p - 6) });
                }
            }
            return subs;
        }

        /// <summary>Whether every triangle of the part is drawn as nothing (Hidden).</summary>
        public static bool IsHidden(byte[] emo, string part)
        {
            var subs = Subs(emo).Where(s => Same(s.Material, part) && s.Count > 0).ToList();
            return subs.Count > 0 && subs.All(s => Enumerable.Range(1, s.Count - 1).All(k => BitConverter.ToUInt16(emo, s.At + 2 * k) == BitConverter.ToUInt16(emo, s.At)));
        }

        /// <summary>A copy of the model with the part hidden (every index of its submeshes the first: triangles of no size,
        /// nothing moves in the file) or shown again (its indices as `original` has them: the same model as copied).</summary>
        public static byte[] Hidden(byte[] emo, string part, bool hide, byte[] original)
        {
            var copy = (byte[])emo.Clone();
            foreach (Sub s in Subs(copy).Where(s => Same(s.Material, part) && s.Count > 0))
            {
                if (hide) for (int k = 1; k < s.Count; k++) Buffer.BlockCopy(copy, s.At, copy, s.At + 2 * k, 2);
                else Buffer.BlockCopy(original, s.At, copy, s.At, 2 * s.Count);
            }
            return copy;
        }
    }
}
