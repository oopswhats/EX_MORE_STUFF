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
            return CostumePose.ReadEmo(emo, fighter).SelectMany(p => p.Subs).Select(s => s.Material).Where(m => m != "")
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
                col = CostumeEdit.WithTexture(col, t, CostumeEdit.Dds(px, w, h, format, CostumeEdit.Mips(dds)));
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
                col = CostumeEdit.WithTexture(col, t, CostumeEdit.Dds(px, w, h, format, CostumeEdit.Mips(textures[t])));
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
            return WithBlock(emm, part, block);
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

        /// <summary>A color's .col.emb with the part's alpha (the glow's strength under Emission_PS) full, or (`source`, the
        /// game costume's .col.emb) as it was.</summary>
        public static byte[] GlowAlpha(byte[] col, byte[] emo, string fighter, string part, byte[] source)
        {
            var textures = CostumeEdit.Textures(col);
            var stock = source != null ? CostumeEdit.Textures(source) : null;
            foreach (int t in TexturesOf(emo, fighter, part).Where(t => t < textures.Count))
            {
                int w = 0, h = 0, sw = 0, sh = 0;
                string format = CostumeEdit.Format(textures[t]);
                byte[] px = format != null ? GameArt.DecodePixels(textures[t], out w, out h) : null;
                byte[] from = stock != null && t < stock.Count && CostumeEdit.Format(stock[t]) != null ? GameArt.DecodePixels(stock[t], out sw, out sh) : null;
                if (px == null || (stock != null && (from == null || sw != w || sh != h))) continue;
                byte[] area = Area(emo, fighter, part, t, w, h);
                for (int i = 0; i < area.Length; i++) if (area[i] != 0) px[i * 4 + 3] = from != null ? from[i * 4 + 3] : (byte)255;
                col = CostumeEdit.WithTexture(col, t, CostumeEdit.Dds(px, w, h, format, CostumeEdit.Mips(textures[t])));
            }
            return col;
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
