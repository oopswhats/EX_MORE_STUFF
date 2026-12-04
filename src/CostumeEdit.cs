using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Text;

namespace ExMoreStuff
{
    // The costume editor (user 2026-10-25: "colors and materials in the View window first, then effects"): a costume of
    // the player's own (Costume creation's View...) changed color by color. Its files are read once and the changes kept
    // here, so the viewer (CostumeRender reads through Read) draws them at once; Save puts them into its package, and into
    // the game's copy when it's installed (as ColorVariants.Force does). A color is its .col.emb (the textures, which the
    // materials use by number) and its .obj.emm (a material per name the model uses: its shader and parameters). Only
    // what a color looks like changes: the model, its bones and its materials' names stay, so it plays as before online.
    class CostumeEdit
    {
        public readonly string Game, Stem;
        readonly Installed record;
        readonly string docked;   // its zip when it's docked (not in the game), else null
        Dictionary<string, byte[]> files;   // by what follows the stem ("_03.col.emb")
        readonly Dictionary<string, byte[]> before = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);   // the files changed, as they were
        readonly object gate = new object();   // the viewer draws on another thread

        public CostumeEdit(string game, Installed record, string docked)
        {
            Game = game; this.record = record; this.docked = docked;
            Stem = record.Item.Prefix;
        }

        public bool InGame { get { return docked == null; } }

        /// <summary>Its zip (docked or the installed one's package), or null.</summary>
        public string Package { get { return docked ?? record.Package; } }

        /// <summary>A new costume to edit (user 2026-10-25: "how do I start from a new char/costume"): costume `from` of
        /// `fighter` (the Original, or a costume of the player's own installed: CostumeSwaps.MayStandIn, as the alternates
        /// and DLC costumes are bought) copied into a free slot of the player's own (SkinImport.FreeSlot) as a package
        /// named `name`, in the fighter's folder in Mods, docked (out of the game, Docked) for editing. Returns its zip.</summary>
        public static string NewCostume(string game, string fighter, int from, string name)
        {
            // the Character Studio starts from any costume of the game the player has (an alternate or DLC one in their game is
            // theirs): the copy is a custom slot, so a player without it sees the Original, never the bought one
            if (!CostumeSwaps.MayStandIn(from) && !CostumeSwaps.GameCostumes(game, fighter).Contains(from)) throw new InvalidOperationException("costume " + from + " isn't in your game");
            // colors 1-10 only: the DLC costumes (Alternate 4-6) also bring the game's colors 13-22, which a custom slot can't
            // hold yet (Catalog.FirstColor: its extra colors start at 30), so the copy wasn't a package ("Chun-Li's Alternate 4",
            // tester 2026-12-04); the Studio edits and draws 10 colors anyway
            var files = CostumeSwaps.CostumeFiles(game, fighter, from).Where(f => !Regex.IsMatch(f.Key, @"^_\d\d\.") || int.Parse(f.Key.Substring(1, 2)) <= 10)
                                                                      .ToDictionary(f => f.Key, f => f.Value, StringComparer.OrdinalIgnoreCase);
            if (!files.ContainsKey(".obj.emo") || !files.ContainsKey(".nml.emb")) throw new FileNotFoundException(Fighters.Name(fighter) + "'s " + CostumeGrid.CostumeName(from) + "'s files weren't found");
            for (int c = 1; c <= 10; c++)
                if (!files.ContainsKey("_" + c.ToString("D2") + ".col.emb") || !files.ContainsKey("_" + c.ToString("D2") + ".obj.emm"))
                    throw new FileNotFoundException("it doesn't have all ten colors (color " + c + " is missing)");
            int slot = SkinImport.FreeSlot(game, fighter);
            if (slot == 0) throw new InvalidOperationException(SkinImport.NoRoom(fighter));
            string prefix = fighter + "_" + slot.ToString("D2");
            string clean = new string(Installer.CleanName(name).Where(ch => !Path.GetInvalidFileNameChars().Contains(ch)).ToArray()).Trim();
            if (clean.Length == 0) clean = Fighters.Name(fighter) + " costume";
            string folder = AppFolders.FighterPackages(fighter);
            Directory.CreateDirectory(folder);
            string zip = Path.Combine(folder, clean + " - " + prefix + ".zip");
            for (int n = 2; File.Exists(zip); n++) zip = Path.Combine(folder, clean + " " + n + " - " + prefix + ".zip");
            // its bones set to the Original's (CostumeCheck.MakeSafe), as an install does: an alternate's legs sit otherwise
            var models = files.Where(f => f.Key == ".obj.emo" || f.Key == ".shd.emo").ToDictionary(f => prefix + f.Key, f => File.ReadAllBytes(f.Value), StringComparer.OrdinalIgnoreCase);
            string unsafeOnline = CostumeCheck.MakeSafe(game, models, new List<string>());
            if (unsafeOnline != null) throw new InvalidOperationException(unsafeOnline);
            string temp = zip + ".tmp";
            if (File.Exists(temp)) File.Delete(temp);
            using (var z = System.IO.Compression.ZipFile.Open(temp, System.IO.Compression.ZipArchiveMode.Create))
                foreach (var f in files.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
                    using (Stream s = z.CreateEntry(prefix + f.Key, System.IO.Compression.CompressionLevel.Optimal).Open())
                    {
                        byte[] data;
                        if (!models.TryGetValue(prefix + f.Key, out data)) data = File.ReadAllBytes(f.Value);
                        s.Write(data, 0, data.Length);
                    }
            File.Move(temp, zip);
            if (Installer.Package(zip) == null) { File.Delete(zip); throw new InvalidDataException("the copy didn't make a complete package"); }
            Docked.Add(zip);
            return zip;
        }

        /// <summary>The costume's files read (off the window's thread); then the renderer's costume reading through this.</summary>
        public CostumeRender.Costume Open()
        {
            var read = PerfTest.CostumeParts(Game, record.Item, docked);
            lock (gate) files = read;
            return new CostumeRender.Costume(Game, Stem, Read);
        }

        /// <summary>A file of the costume by its whole name, changes included (CostumeRender's read).</summary>
        public byte[] Read(string name)
        {
            if (!name.StartsWith(Stem, StringComparison.OrdinalIgnoreCase)) return null;
            return Get(name.Substring(Stem.Length));
        }

        public byte[] Get(string suffix)
        {
            lock (gate) { byte[] b; return files != null && files.TryGetValue(suffix, out b) ? b : null; }
        }

        public void Set(string suffix, byte[] data)
        {
            lock (gate)
            {
                if (!before.ContainsKey(suffix)) before[suffix] = files.ContainsKey(suffix) ? files[suffix] : null;
                files[suffix] = data;
            }
        }

        static string Color(int color) { return "_" + color.ToString("D2"); }
        public byte[] Col(int color) { return Get(Color(color) + ".col.emb"); }
        public byte[] Emm(int color) { return Get(Color(color) + ".obj.emm"); }
        public void SetCol(int color, byte[] data) { Set(Color(color) + ".col.emb", data); }
        public void SetEmm(int color, byte[] data) { Set(Color(color) + ".obj.emm", data); }

        /// <summary>The files changed and not saved (by what follows the stem).</summary>
        public List<string> Changed()
        {
            lock (gate) return before.Where(p => !Same(p.Value, files.ContainsKey(p.Key) ? files[p.Key] : null)).Select(p => p.Key).OrderBy(k => k).ToList();
        }

        /// <summary>The colors with changes not saved.</summary>
        public List<int> ChangedColors() { return Changed().Where(k => k.StartsWith("_")).Select(k => int.Parse(k.Substring(1, 2))).Distinct().ToList(); }

        static bool Same(byte[] a, byte[] b) { return a == b || (a != null && b != null && a.Length == b.Length && a.SequenceEqual(b)); }

        /// <summary>Every change not saved undone (or only `color`'s).</summary>
        public void Undo(int color = 0)
        {
            lock (gate)
                foreach (var p in before.Where(p => color == 0 || p.Key.StartsWith(Color(color), StringComparison.OrdinalIgnoreCase)).ToList())
                {
                    if (p.Value != null) files[p.Key] = p.Value; else files.Remove(p.Key);
                    before.Remove(p.Key);
                }
        }

        /// <summary>The changes into the package (its zip, written on a copy and swapped in) and, when it's installed, into
        /// the game's copies of those files. Returns the files saved.</summary>
        public List<string> Save()
        {
            var changed = Changed();
            if (changed.Count == 0) return changed;
            if (InGame && ExMoreStuff.Game.IsRunning()) throw new InvalidOperationException("close the game first");
            Dictionary<string, byte[]> data;
            lock (gate) data = changed.ToDictionary(k => Stem + k, k => files[k], StringComparer.OrdinalIgnoreCase);
            byte[] model;   // a part hidden (Studio): the bones must still be the Original's
            if (data.TryGetValue(Stem + ".obj.emo", out model))
            {
                string problem = Studio.Unsafe(Game, Stem, model);
                if (problem != null) throw new InvalidOperationException(problem);
            }
            string zip = docked ?? record.Package;
            if (zip != null && File.Exists(zip))
                SafeFile.EditZip(zip, z =>   // on a copy, swapped in when done
                {
                    foreach (var file in data)
                    {
                        var old = z.Entries.FirstOrDefault(e => string.Equals(e.Name, file.Key, StringComparison.OrdinalIgnoreCase));
                        string path = old != null ? old.FullName : file.Key;
                        if (old != null) old.Delete();
                        using (Stream s = z.CreateEntry(path, System.IO.Compression.CompressionLevel.Optimal).Open()) s.Write(file.Value, 0, file.Value.Length);
                    }
                });
            if (InGame)
                foreach (string file in record.Files)   // the record names where each went
                {
                    byte[] bytes;
                    if (data.TryGetValue(Path.GetFileName(file), out bytes)) SafeFile.WriteAllBytes(Path.Combine(ExMoreStuff.Game.PatchFolder(Game), file), bytes);
                }
            lock (gate) foreach (string k in changed) before.Remove(k);
            return changed;
        }

        // ---------- materials (.obj.emm) ----------

        public sealed class Param
        {
            public string Name;
            public bool Integer;   // type 1: a whole number (a switch, mostly), else a float
            public int At;         // where its value is in the file
            public double Value;
        }

        public sealed class Material
        {
            public string Name, Shader;
            public List<Param> Params = new List<Param>();
        }

        /// <summary>A color's materials as the file has them: name[32], shader[32], then 40-byte parameters (name[32], type,
        /// value), as CostumeRender.ReadEmm reads them.</summary>
        public static List<Material> Materials(byte[] emm)
        {
            var list = new List<Material>();
            if (emm == null || emm.Length < 16 || Encoding.ASCII.GetString(emm, 0, 4) != "#EMM") return list;
            int b = BitConverter.ToInt32(emm, 0x0C);
            for (int i = 0; i < BitConverter.ToInt32(emm, b); i++)
            {
                int m = b + BitConverter.ToInt32(emm, b + 4 + 4 * i);
                var mat = new Material { Name = Name(emm, m), Shader = Name(emm, m + 32) };
                for (int k = 0; k < BitConverter.ToUInt16(emm, m + 64); k++)
                {
                    int p = m + 68 + 40 * k;
                    bool integer = BitConverter.ToUInt16(emm, p + 32) == 1;
                    mat.Params.Add(new Param { Name = Name(emm, p), Integer = integer, At = p + 36, Value = integer ? BitConverter.ToUInt32(emm, p + 36) : (double)BitConverter.ToSingle(emm, p + 36) });
                }
                list.Add(mat);
            }
            return list;
        }

        static string Name(byte[] d, int at)
        {
            int end = at;
            while (end < d.Length && end - at < 32 && d[end] != 0) end++;
            return Encoding.GetEncoding(28591).GetString(d, at, end - at);
        }

        /// <summary>A copy of the .obj.emm with one parameter set (nothing moves: the value is written in its place).</summary>
        public static byte[] WithParam(byte[] emm, Param p, double value)
        {
            var copy = (byte[])emm.Clone();
            byte[] bytes = p.Integer ? BitConverter.GetBytes((uint)Math.Max(0, Math.Round(value))) : BitConverter.GetBytes((float)value);
            Buffer.BlockCopy(bytes, 0, copy, p.At, 4);
            return copy;
        }

        // ---------- textures (.col.emb) ----------

        public static List<byte[]> Textures(byte[] col)
        {
            return col == null ? new List<byte[]>() : GameArt.ReadContainer(col).Select(e => e.Value).ToList();
        }

        /// <summary>A copy of the .col.emb with texture `index` replaced: the color's own header, as many textures in the same
        /// order (the materials use them by number), each on a 64-byte boundary, their names after them when it had any.</summary>
        public static byte[] WithTexture(byte[] col, int index, byte[] dds)
        {
            var entries = GameArt.ReadContainer(col);
            entries[index] = new KeyValuePair<string, byte[]>(entries[index].Key, dds);
            return WithTextures(col, entries);
        }

        /// <summary>A copy of the .col.emb (or .nml.emb) holding `entries` (name, DDS), its own header kept.</summary>
        public static byte[] WithTextures(byte[] col, List<KeyValuePair<string, byte[]>> entries)
        {
            bool named = BitConverter.ToInt32(col, 28) != 0;
            using (var buffer = new MemoryStream())
            using (var w = new BinaryWriter(buffer))
            {
                w.Write(col, 0, 12);
                w.Write(entries.Count);
                w.Write(col, 16, 8);
                w.Write(32);
                w.Write(0);   // the names' table, when there is one, written below
                w.Write(new byte[8 * entries.Count]);
                for (int i = 0; i < entries.Count; i++)
                {
                    while (buffer.Position % 64 != 0) w.Write((byte)0);
                    long at = buffer.Position;
                    w.Write(entries[i].Value);
                    long end = buffer.Position;
                    buffer.Position = 32 + 8 * i;
                    w.Write((int)(at - (32 + 8 * i)));
                    w.Write(entries[i].Value.Length);
                    buffer.Position = end;
                }
                if (named)
                {
                    while (buffer.Position % 4 != 0) w.Write((byte)0);
                    long table = buffer.Position;
                    w.Write(new byte[4 * entries.Count]);
                    for (int i = 0; i < entries.Count; i++)
                    {
                        long at = buffer.Position;
                        w.Write(Encoding.ASCII.GetBytes(entries[i].Key));
                        w.Write((byte)0);
                        long end = buffer.Position;
                        buffer.Position = table + 4 * i;
                        w.Write((int)at);
                        buffer.Position = end;
                    }
                    buffer.Position = 28;
                    w.Write((int)table);
                    buffer.Position = buffer.Length;
                }
                w.Flush();
                return buffer.ToArray();
            }
        }

        /// <summary>A texture's kind as the editor writes it again: "DXT1", "DXT3", "DXT5" or "ARGB" (32 bits); null for one
        /// it doesn't read.</summary>
        public static string Format(byte[] dds)
        {
            if (dds == null || dds.Length < 128 || Encoding.ASCII.GetString(dds, 0, 4) != "DDS ") return null;
            string fourcc = Encoding.ASCII.GetString(dds, 84, 4);
            if (fourcc == "DXT1" || fourcc == "DXT3" || fourcc == "DXT5") return fourcc;
            return BitConverter.ToInt32(dds, 88) == 32 ? "ARGB" : null;
        }

        public static Size SizeOf(byte[] dds) { return new Size(BitConverter.ToInt32(dds, 16), BitConverter.ToInt32(dds, 12)); }

        internal static int Mips(byte[] dds) { return (BitConverter.ToInt32(dds, 8) & 0x20000) != 0 ? Math.Max(1, BitConverter.ToInt32(dds, 28)) : 1; }

        /// <summary>A texture recolored (hue turned `hue` degrees, saturation and brightness times `saturation`, `brightness`),
        /// its alpha kept (the materials' tint masks), written again in its own kind and with as many mip levels.</summary>
        public static byte[] Recolored(byte[] dds, double hue, double saturation, double brightness, byte[] area = null)
        {
            string format = Format(dds);
            int w = 0, h = 0;
            byte[] px = format != null ? GameArt.DecodePixels(dds, out w, out h) : null;
            if (px == null) return dds;
            if (area != null && area.Length != w * h) area = null;
            for (int i = 0; i < px.Length; i += 4)
            {
                int k = area != null ? area[i / 4] : 255;   // an area picked (TextureAreas): only it, its soft edge partly
                if (k == 0) continue;
                byte ob = px[i], og = px[i + 1], or = px[i + 2];
                double b = px[i] / 255.0, g = px[i + 1] / 255.0, r = px[i + 2] / 255.0;
                double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), v = max, s = max > 0 ? (max - min) / max : 0, H = 0;
                if (max > min)
                {
                    double d = max - min;
                    H = max == r ? (g - b) / d : max == g ? 2 + (b - r) / d : 4 + (r - g) / d;
                    H *= 60;
                }
                H = ((H + hue) % 360 + 360) % 360;
                s = Math.Min(1, s * saturation);
                v = Math.Min(1, v * brightness);
                double c = v * s, x = c * (1 - Math.Abs(H / 60 % 2 - 1)), m = v - c;
                double rr, gg, bb;
                if (H < 60) { rr = c; gg = x; bb = 0; } else if (H < 120) { rr = x; gg = c; bb = 0; } else if (H < 180) { rr = 0; gg = c; bb = x; }
                else if (H < 240) { rr = 0; gg = x; bb = c; } else if (H < 300) { rr = x; gg = 0; bb = c; } else { rr = c; gg = 0; bb = x; }
                px[i] = Byte(bb + m); px[i + 1] = Byte(gg + m); px[i + 2] = Byte(rr + m);
                if (k < 255)
                {
                    px[i] = (byte)((ob * (255 - k) + px[i] * k + 127) / 255);
                    px[i + 1] = (byte)((og * (255 - k) + px[i + 1] * k + 127) / 255);
                    px[i + 2] = (byte)((or * (255 - k) + px[i + 2] * k + 127) / 255);
                }
            }
            return Dds(px, w, h, format, Mips(dds));
        }

        /// <summary>An area (0 out, 255 in, a byte a pixel) with a soft edge `radius` pixels wide (a box blur, twice).</summary>
        public static byte[] Feathered(byte[] area, int w, int h, int radius)
        {
            if (radius <= 0) return area;
            var a = area.Select(v => (float)v).ToArray();
            var b = new float[a.Length];
            for (int pass = 0; pass < 2; pass++)
            {
                for (int y = 0; y < h; y++)   // across
                {
                    float sum = 0; int n = 0;
                    for (int x = -radius; x < w; x++)
                    {
                        if (x + radius < w) { sum += a[y * w + x + radius]; n++; }
                        if (x - radius - 1 >= 0) { sum -= a[y * w + x - radius - 1]; n--; }
                        if (x >= 0) b[y * w + x] = sum / n;
                    }
                }
                for (int x = 0; x < w; x++)   // down
                {
                    float sum = 0; int n = 0;
                    for (int y = -radius; y < h; y++)
                    {
                        if (y + radius < h) { sum += b[(y + radius) * w + x]; n++; }
                        if (y - radius - 1 >= 0) { sum -= b[(y - radius - 1) * w + x]; n--; }
                        if (y >= 0) a[y * w + x] = sum / n;
                    }
                }
            }
            return a.Select(v => (byte)Math.Max(0, Math.Min(255, Math.Round(v)))).ToArray();
        }

        /// <summary>The main color of textures (hue 0-360, saturation and brightness 0-1): their colored pixels' hue averaged
        /// around the wheel and their saturation and brightness, each pixel by how colored it is (grays count for little).
        /// Returns false when they're all but gray (a hue turn can't color those).</summary>
        public static bool MainColor(IEnumerable<byte[]> textures, out double hue, out double saturation, out double brightness, byte[] area = null)
        {
            double x = 0, y = 0, s = 0, v = 0, weight = 0;
            foreach (byte[] dds in textures)
            {
                int w = 0, h = 0;
                byte[] px = Format(dds) != null ? GameArt.DecodePixels(dds, out w, out h) : null;
                if (px == null) continue;
                byte[] only = area != null && area.Length == w * h ? area : null;   // (one texture's area: its pixels only)
                int step = Math.Max(1, w * h / 65536) * 4;   // about 65,000 pixels a texture
                for (int i = 0; i + 3 < px.Length; i += step)
                {
                    if (only != null && only[i / 4] < 128) continue;
                    double hh, ss, vv;
                    ColorPicker.ToHsv(System.Drawing.Color.FromArgb(px[i + 2], px[i + 1], px[i]), out hh, out ss, out vv);
                    double k = ss * vv;
                    x += Math.Cos(hh * Math.PI / 180) * k; y += Math.Sin(hh * Math.PI / 180) * k;
                    s += ss * k; v += vv * k; weight += k;
                }
            }
            hue = (Math.Atan2(y, x) * 180 / Math.PI + 360) % 360;
            saturation = weight > 0 ? s / weight : 0;
            brightness = weight > 0 ? v / weight : 0;
            return weight > 0 && saturation > 0.08;
        }

        static byte Byte(double v) { return (byte)Math.Max(0, Math.Min(255, Math.Round(v * 255))); }

        /// <summary>A picture (PNG, JPG ...) or a DDS as texture `like`'s replacement: made its size and written in its
        /// kind and mip count (a DDS of a kind the editor reads and the same size goes in as it is).</summary>
        public static byte[] Imported(string path, byte[] like)
        {
            Size size = SizeOf(like);
            byte[] data = File.ReadAllBytes(path);
            byte[] px;
            int w, h;
            if (data.Length >= 4 && Encoding.ASCII.GetString(data, 0, 4) == "DDS ")
            {
                if (Format(data) == null) throw new InvalidDataException("that DDS is of a kind EX More Stuff doesn't read (DXT1, DXT3, DXT5 or 32-bit)");
                if (SizeOf(data) == size) return data;
                px = GameArt.DecodePixels(data, out w, out h);
                using (Bitmap b = Pixels(px, w, h)) px = Scaled(b, size);
            }
            else
                using (var image = Image.FromFile(path)) px = Scaled(image, size);
            return Dds(px, size.Width, size.Height, Format(like) ?? "DXT5", Mips(like));
        }

        static byte[] Scaled(Image image, Size size)
        {
            using (var b = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;   // the alpha as it is
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    g.DrawImage(image, new Rectangle(0, 0, size.Width, size.Height));
                }
                return Bgra(b);
            }
        }

        static byte[] Bgra(Bitmap b)
        {
            var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var px = new byte[b.Width * b.Height * 4];
            for (int y = 0; y < b.Height; y++) Marshal.Copy(data.Scan0 + y * data.Stride, px, y * b.Width * 4, b.Width * 4);
            b.UnlockBits(data);
            return px;
        }

        public static Bitmap Pixels(byte[] bgra, int w, int h, bool opaque = false)
        {
            var b = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            byte[] px = bgra;
            if (opaque) { px = (byte[])bgra.Clone(); for (int i = 3; i < px.Length; i += 4) px[i] = 255; }
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w * 4, data.Scan0 + y * data.Stride, w * 4);
            b.UnlockBits(data);
            return b;
        }

        /// <summary>A texture's top level as a picture (its alpha as it is, or left out: `opaque`), or null.</summary>
        public static Bitmap Picture(byte[] dds, bool opaque)
        {
            int w = 0, h = 0;
            byte[] px = dds != null ? GameArt.DecodePixels(dds, out w, out h) : null;
            return px == null ? null : Pixels(px, w, h, opaque);
        }

        // ---------- writing a DDS ----------

        /// <summary>B, G, R, A pixels as a DDS of `format` ("DXT1", "DXT3", "DXT5" or "ARGB") with `mips` levels (each a
        /// 2x2 box of the one above).</summary>
        public static byte[] Dds(byte[] bgra, int width, int height, string format, int mips)
        {
            bool dxt = format != "ARGB";
            int block = format == "DXT1" ? 8 : 16;
            mips = Math.Max(1, Math.Min(mips, 1 + (int)Math.Floor(Math.Log(Math.Max(width, height), 2))));
            using (var buffer = new MemoryStream())
            using (var w = new BinaryWriter(buffer))
            {
                w.Write(Encoding.ASCII.GetBytes("DDS "));
                w.Write(124);
                w.Write(0x1 | 0x2 | 0x4 | 0x1000 | (mips > 1 ? 0x20000 : 0) | (dxt ? 0x80000 : 0x8));   // caps, height, width, pixel format, mips, linear size or pitch
                w.Write(height); w.Write(width);
                w.Write(dxt ? Math.Max(1, (width + 3) / 4) * Math.Max(1, (height + 3) / 4) * block : width * 4);
                w.Write(0); w.Write(mips);
                w.Write(new byte[44]);
                w.Write(32);   // the pixel format
                if (dxt) { w.Write(0x4); w.Write(Encoding.ASCII.GetBytes(format)); w.Write(new byte[20]); }
                else { w.Write(0x41); w.Write(0); w.Write(32); w.Write(0x00FF0000); w.Write(0x0000FF00); w.Write(0x000000FF); unchecked { w.Write((int)0xFF000000); } }
                w.Write(0x1000 | (mips > 1 ? 0x400008 : 0));   // texture, mip map, complex
                w.Write(new byte[16]);
                byte[] level = bgra;
                int lw = width, lh = height;
                for (int m = 0; m < mips; m++)
                {
                    if (m > 0) { level = Half(level, lw, lh); lw = Math.Max(1, lw / 2); lh = Math.Max(1, lh / 2); }
                    if (!dxt) { w.Write(level); continue; }
                    for (int by = 0; by < lh; by += 4)
                        for (int bx = 0; bx < lw; bx += 4) w.Write(Block(level, lw, lh, bx, by, format));
                }
                w.Flush();
                return buffer.ToArray();
            }
        }

        /// <summary>`dds` with its top level now `bgra` (the same size), encoded again only where `changed` (a byte a pixel,
        /// nonzero) touches a 4x4 block, at every mip level; every other block kept byte for byte (the Character Studio's
        /// edits touch a part of a texture: a whole 1024 x 1024 encode takes seconds).</summary>
        public static byte[] Patched(byte[] dds, byte[] bgra, byte[] changed)
        {
            string format = Format(dds);
            Size size = SizeOf(dds);
            int mips = Mips(dds), block = format == "DXT1" ? 8 : 16;
            bool dxt = format != null && format != "ARGB";
            int bytes = 0;
            for (int m = 0, lw = size.Width, lh = size.Height; m < mips; m++, lw = Math.Max(1, lw / 2), lh = Math.Max(1, lh / 2))
                bytes += Math.Max(1, (lw + 3) / 4) * Math.Max(1, (lh + 3) / 4) * block;
            if (!dxt || dds.Length < 128 + bytes) return Dds(bgra, size.Width, size.Height, format ?? "DXT5", mips);   // ponytail: 32-bit ones whole
            var o = (byte[])dds.Clone();
            byte[] level = bgra, mask = changed;
            int at = 128, w = size.Width, h = size.Height;
            for (int m = 0; m < mips; m++)
            {
                if (m > 0)
                {
                    level = Half(level, w, h);
                    int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
                    var half = new byte[nw * nh];
                    for (int y = 0; y < nh; y++)
                        for (int x = 0; x < nw; x++)
                            for (int k = 0; k < 4 && half[y * nw + x] == 0; k++) half[y * nw + x] = mask[Math.Min(2 * y + k / 2, h - 1) * w + Math.Min(2 * x + k % 2, w - 1)];
                    mask = half; w = nw; h = nh;
                }
                for (int by = 0; by < h; by += 4)
                    for (int bx = 0; bx < w; bx += 4, at += block)
                    {
                        bool touched = false;
                        for (int y = by; y < Math.Min(by + 4, h) && !touched; y++)
                            for (int x = bx; x < Math.Min(bx + 4, w) && !touched; x++) touched = mask[y * w + x] != 0;
                        if (touched) Buffer.BlockCopy(Block(level, w, h, bx, by, format), 0, o, at, block);
                    }
            }
            return o;
        }

        static byte[] Half(byte[] px, int w, int h)
        {
            int nw = Math.Max(1, w / 2), nh = Math.Max(1, h / 2);
            var o = new byte[nw * nh * 4];
            for (int y = 0; y < nh; y++)
                for (int x = 0; x < nw; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int x0 = Math.Min(2 * x, w - 1), x1 = Math.Min(2 * x + 1, w - 1), y0 = Math.Min(2 * y, h - 1), y1 = Math.Min(2 * y + 1, h - 1);
                        o[(y * nw + x) * 4 + c] = (byte)((px[(y0 * w + x0) * 4 + c] + px[(y0 * w + x1) * 4 + c] + px[(y1 * w + x0) * 4 + c] + px[(y1 * w + x1) * 4 + c] + 2) / 4);
                    }
            return o;
        }

        // One 4x4 block: the colors' endpoints at the ends of their main direction (the most spread), each pixel the closest
        // of the four (DXT1 with see-through pixels: three, index 3 see-through); the alpha as DXT3's 4 bits or DXT5's ramp.
        static byte[] Block(byte[] px, int w, int h, int bx, int by, string format)
        {
            var rgb = new double[16, 3];
            var a = new int[16];
            for (int i = 0; i < 16; i++)
            {
                int x = Math.Min(bx + i % 4, w - 1), y = Math.Min(by + i / 4, h - 1), p = (y * w + x) * 4;
                rgb[i, 0] = px[p + 2]; rgb[i, 1] = px[p + 1]; rgb[i, 2] = px[p]; a[i] = px[p + 3];
            }
            bool clear = format == "DXT1" && a.Any(v => v < 128);
            var mean = new double[3];
            int n = 0;
            for (int i = 0; i < 16; i++) { if (clear && a[i] < 128) continue; for (int c = 0; c < 3; c++) mean[c] += rgb[i, c]; n++; }
            if (n == 0) n = 1;
            for (int c = 0; c < 3; c++) mean[c] /= n;
            var cov = new double[3, 3];
            for (int i = 0; i < 16; i++)
            {
                if (clear && a[i] < 128) continue;
                for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) cov[r, c] += (rgb[i, r] - mean[r]) * (rgb[i, c] - mean[c]);
            }
            double[] axis = { 1, 1, 1 };
            for (int k = 0; k < 8; k++)
            {
                var next = new double[3];
                for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) next[r] += cov[r, c] * axis[c];
                double len = Math.Sqrt(next.Sum(v => v * v));
                if (len < 1e-9) break;
                for (int c = 0; c < 3; c++) axis[c] = next[c] / len;
            }
            double lo = double.MaxValue, hi = double.MinValue;
            for (int i = 0; i < 16; i++)
            {
                if (clear && a[i] < 128) continue;
                double t = 0;
                for (int c = 0; c < 3; c++) t += (rgb[i, c] - mean[c]) * axis[c];
                lo = Math.Min(lo, t); hi = Math.Max(hi, t);
            }
            if (lo > hi) lo = hi = 0;
            int c0 = Pack(mean, axis, hi), c1 = Pack(mean, axis, lo);
            bool four = !clear;
            if (four) { if (c0 < c1) { int t = c0; c0 = c1; c1 = t; } }
            else if (c0 > c1) { int t = c0; c0 = c1; c1 = t; }
            var palette = new double[4, 3];
            Unpack(c0, palette, 0); Unpack(c1, palette, 1);
            for (int c = 0; c < 3; c++)
            {
                if (four && c0 != c1) { palette[2, c] = (2 * palette[0, c] + palette[1, c]) / 3; palette[3, c] = (palette[0, c] + 2 * palette[1, c]) / 3; }
                else { palette[2, c] = (palette[0, c] + palette[1, c]) / 2; palette[3, c] = 0; }
            }
            uint indices = 0;
            for (int i = 0; i < 16; i++)
            {
                int best = 0;
                if (clear && a[i] < 128) best = 3;
                else if (c0 != c1 || !four)
                {
                    double bestD = double.MaxValue;
                    for (int k = 0; k < (four ? 4 : 3); k++)
                    {
                        double d = 0;
                        for (int c = 0; c < 3; c++) d += (rgb[i, c] - palette[k, c]) * (rgb[i, c] - palette[k, c]);
                        if (d < bestD) { bestD = d; best = k; }
                    }
                }
                indices |= (uint)best << (2 * i);
            }
            var o = new List<byte>();
            if (format == "DXT3")
                for (int i = 0; i < 16; i += 2) o.Add((byte)((a[i] * 15 + 127) / 255 | ((a[i + 1] * 15 + 127) / 255) << 4));
            else if (format == "DXT5")
            {
                int a0 = a.Max(), a1 = a.Min();
                o.Add((byte)a0); o.Add((byte)a1);
                ulong bits = 0;
                for (int i = 0; i < 16; i++)
                {
                    int best = 0;
                    if (a0 > a1)
                    {
                        int bestD = int.MaxValue;
                        for (int k = 0; k < 8; k++)
                        {
                            int v = k == 0 ? a0 : k == 1 ? a1 : ((8 - k) * a0 + (k - 1) * a1) / 7, d = Math.Abs(v - a[i]);
                            if (d < bestD) { bestD = d; best = k; }
                        }
                    }
                    bits |= (ulong)best << (3 * i);
                }
                for (int i = 0; i < 6; i++) o.Add((byte)(bits >> (8 * i)));
            }
            o.AddRange(BitConverter.GetBytes((ushort)c0));
            o.AddRange(BitConverter.GetBytes((ushort)c1));
            o.AddRange(BitConverter.GetBytes(indices));
            return o.ToArray();
        }

        static int Pack(double[] mean, double[] axis, double t)
        {
            int r = Clamp(mean[0] + axis[0] * t), g = Clamp(mean[1] + axis[1] * t), b = Clamp(mean[2] + axis[2] * t);
            return ((r * 31 + 127) / 255) << 11 | ((g * 63 + 127) / 255) << 5 | (b * 31 + 127) / 255;
        }

        static int Clamp(double v) { return (int)Math.Max(0, Math.Min(255, Math.Round(v))); }

        static void Unpack(int c, double[,] palette, int k)
        {
            palette[k, 0] = ((c >> 11) & 31) * 255 / 31; palette[k, 1] = ((c >> 5) & 63) * 255 / 63; palette[k, 2] = (c & 31) * 255 / 31;
        }

        public static string Number(double v, bool integer)
        {
            return integer ? ((long)v).ToString(CultureInfo.InvariantCulture) : v.ToString("0.####", CultureInfo.InvariantCulture);
        }
    }
}
