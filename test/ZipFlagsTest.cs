// A zip EX More Stuff has touched stays one GameBanana's upload takes (user 2026-11-27: Real Half-Pipe's zip, "corrupted
// or password protected"). The zip's maker wrote each entry's sizes after its data and flagged that; .NET, updating it,
// writes the sizes in front, drops what followed and keeps the flag. Adding or docking a zip opened it for updating, so
// it was written again that way without a change to make.
// Usage: ZipFlagsTest <scratch folder>   (built with all of src\ except Program's Main)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ExMoreStuff
{
    static class ZipFlagsTest
    {
        static int failures;

        static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

        // A zip of `files` as .NET writes one, then every entry given its sizes after its data (flag 8, zeros in front).
        static void Streamed(string path, Dictionary<string, byte[]> files)
        {
            byte[] plain;
            using (var m = new MemoryStream())
            {
                using (var zip = new ZipArchive(m, ZipArchiveMode.Create, true))
                    foreach (var f in files)
                        using (Stream s = zip.CreateEntry(f.Key).Open()) s.Write(f.Value, 0, f.Value.Length);
                plain = m.ToArray();
            }
            int end = plain.Length - 22, at = BitConverter.ToInt32(plain, end + 16), count = BitConverter.ToUInt16(plain, end + 10);
            var body = new MemoryStream();
            var list = new MemoryStream();
            for (int n = 0; n < count; n++)
            {
                int nameLength = BitConverter.ToUInt16(plain, at + 28), extra = BitConverter.ToUInt16(plain, at + 30), comment = BitConverter.ToUInt16(plain, at + 32);
                int packed = BitConverter.ToInt32(plain, at + 20), own = BitConverter.ToInt32(plain, at + 42);
                int data = own + 30 + BitConverter.ToUInt16(plain, own + 26) + BitConverter.ToUInt16(plain, own + 28);
                byte[] head = new byte[30 + nameLength];
                Buffer.BlockCopy(plain, own, head, 0, 30);
                Buffer.BlockCopy(plain, at + 46, head, 30, nameLength);
                head[6] |= 8;
                Array.Clear(head, 14, 12);                                   // crc and both sizes: after the data
                BitConverter.GetBytes((ushort)0).CopyTo(head, 28);          // no extra
                long ownNow = body.Position;
                body.Write(head, 0, head.Length);
                body.Write(plain, data, packed);
                body.Write(BitConverter.GetBytes(0x08074b50), 0, 4);
                body.Write(plain, at + 16, 12);                              // crc, packed size, size
                byte[] entry = new byte[46 + nameLength];
                Buffer.BlockCopy(plain, at, entry, 0, 46);
                Buffer.BlockCopy(plain, at + 46, entry, 46, nameLength);
                entry[8] |= 8;
                BitConverter.GetBytes((ushort)0).CopyTo(entry, 30);
                BitConverter.GetBytes((ushort)0).CopyTo(entry, 32);
                BitConverter.GetBytes((uint)ownNow).CopyTo(entry, 42);
                list.Write(entry, 0, entry.Length);
                at += 46 + nameLength + extra + comment;
            }
            byte[] tail = new byte[22];
            Buffer.BlockCopy(plain, end, tail, 0, 22);
            BitConverter.GetBytes((uint)list.Length).CopyTo(tail, 12);
            BitConverter.GetBytes((uint)body.Length).CopyTo(tail, 16);
            BitConverter.GetBytes((ushort)0).CopyTo(tail, 20);
            body.Write(list.ToArray(), 0, (int)list.Length);
            body.Write(tail, 0, 22);
            File.WriteAllBytes(path, body.ToArray());
        }

        // Entries flagged "sizes follow the data" (in either header), and how many of those have nothing following.
        static void Flags(string path, out int flagged, out int wrong)
        {
            byte[] d = File.ReadAllBytes(path);
            int end = d.Length - 22, at = BitConverter.ToInt32(d, end + 16), count = BitConverter.ToUInt16(d, end + 10);
            flagged = wrong = 0;
            for (int n = 0; n < count; n++)
            {
                int own = BitConverter.ToInt32(d, at + 42), packed = BitConverter.ToInt32(d, at + 20);
                int after = own + 30 + BitConverter.ToUInt16(d, own + 26) + BitConverter.ToUInt16(d, own + 28) + packed;
                if (((d[at + 8] | d[own + 6]) & 8) != 0)
                {
                    flagged++;
                    if (BitConverter.ToUInt32(d, after) != 0x08074b50) wrong++;
                }
                at += 46 + BitConverter.ToUInt16(d, at + 28) + BitConverter.ToUInt16(d, at + 30) + BitConverter.ToUInt16(d, at + 32);
            }
        }

        static bool Holds(string path, Dictionary<string, byte[]> files)
        {
            using (ZipArchive zip = ZipFile.OpenRead(path))
            {
                if (zip.Entries.Count != files.Count) return false;
                foreach (var f in files)
                {
                    ZipArchiveEntry e = zip.GetEntry(f.Key);
                    if (e == null) return false;
                    using (Stream s = e.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); if (!m.ToArray().SequenceEqual(f.Value)) return false; }
                }
            }
            return true;
        }

        static byte[] Noise(int seed, int length) { var b = new byte[length]; new Random(seed).NextBytes(b); for (int i = 0; i < length; i += 3) b[i] = 7; return b; }

        static void Main(string[] args)
        {
            string w = args[0];
            if (Directory.Exists(w)) Directory.Delete(w, true);
            Directory.CreateDirectory(w);
            AppFolders.Root = w;
            int flagged, wrong;

            var stage = new Dictionary<string, byte[]>
            {
                { "BGM_T09.csb", Noise(1, 40000) }, { "STG_T09.emz", Noise(2, 90000) }, { "STG_T09.png", Noise(3, 5000) }, { "STG_T09.tex.emz", Noise(4, 200000) }, { "empty.txt", new byte[0] },
            };

            Console.WriteLine("A zip with its sizes after the data");
            string made = Path.Combine(w, "made.zip");
            Streamed(made, stage);
            Flags(made, out flagged, out wrong);
            Check(flagged == stage.Count && wrong == 0 && Holds(made, stage), "as its maker wrote it: " + flagged + " entries flagged, the sizes follow each, and it reads");
            byte[] asMade = File.ReadAllBytes(made);
            Check(SafeFile.MendZip(made) == 0 && File.ReadAllBytes(made).SequenceEqual(asMade), "nothing to put right in it: left as it is");

            Console.WriteLine("Written again by .NET's update (what adding or docking did)");
            string damaged = Path.Combine(w, "damaged.zip");
            File.Copy(made, damaged);
            using (ZipArchive zip = ZipFile.Open(damaged, ZipArchiveMode.Update)) { int n = zip.Entries.Count; }
            Flags(damaged, out flagged, out wrong);
            Check(wrong > 0, wrong + " of " + flagged + " flagged entries have nothing following (the zip GameBanana refuses)");
            byte[] before = File.ReadAllBytes(damaged);
            int mended = SafeFile.MendZip(damaged);
            byte[] now = File.ReadAllBytes(damaged);
            Flags(damaged, out flagged, out wrong);
            int differ = before.Length == now.Length ? Enumerable.Range(0, now.Length).Count(i => before[i] != now[i]) : -1;
            Check(mended > 0 && flagged == 0 && wrong == 0, "put right: " + mended + " entries, none flagged any more");
            Check(differ == 2 * mended && Holds(damaged, stage), "only the flags changed (" + differ + " bytes), and every file reads as before");
            Check(SafeFile.MendZip(damaged) == 0 && File.ReadAllBytes(damaged).SequenceEqual(now), "a second go changes nothing");

            Console.WriteLine("Adding or docking a stage's zip (the color numbers' look at it)");
            string added = Path.Combine(w, "added.zip");
            File.Copy(made, added);
            Check(Installer.RenumberColors(added) == null && File.ReadAllBytes(added).SequenceEqual(asMade), "nothing to move: the player's zip isn't written at all");
            File.WriteAllBytes(Path.Combine(w, "old.zip"), before);
            Check(Installer.RenumberColors(Path.Combine(w, "old.zip")) == null && File.ReadAllBytes(Path.Combine(w, "old.zip")).SequenceEqual(now), "a zip an earlier EX More Stuff wrote wrongly is put right on the way");

            Console.WriteLine("A zip EX More Stuff changes");
            string edited = Path.Combine(w, "edited.zip");
            File.Copy(made, edited);
            SafeFile.EditZip(edited, zip => { using (Stream s = zip.CreateEntry("code_T09.txt").Open()) s.WriteByte(65); });
            Flags(edited, out flagged, out wrong);
            var withCode = new Dictionary<string, byte[]>(stage) { { "code_T09.txt", new byte[] { 65 } } };
            Check(wrong == 0 && flagged == 0 && Holds(edited, withCode), "a file added to it: no entry says sizes follow, all files read");

            var pack = new Dictionary<string, byte[]>
            {
                { "RYU_01_13.col.emb", Noise(5, 3000) }, { "RYU_01_13.obj.emm", Noise(6, 800) }, { "RYU_01_14.col.emb", Noise(7, 3000) }, { "RYU_01_14.obj.emm", Noise(8, 800) },
            };
            string colors = Path.Combine(w, "colors.zip");
            Streamed(colors, pack);
            string moved = Installer.RenumberColors(colors);
            Flags(colors, out flagged, out wrong);
            var packNow = pack.ToDictionary(f => f.Key.Replace("_13.", "_30.").Replace("_14.", "_31."), f => f.Value);
            Check(moved != null && moved.StartsWith("colors 13-14 are now 30-31") && wrong == 0 && Holds(colors, packNow), "a color pack's 13-14 moved to 30-31 (" + moved + "): no wrong flag, all files read");
            Check(!File.Exists(colors + SafeFile.Writing), "no half-written copy left beside it");

            Console.WriteLine("Odd files");
            string odd = Path.Combine(w, "odd.zip");
            bool calm = true;
            foreach (byte[] d in new[] { new byte[0], new byte[21], Encoding.ASCII.GetBytes("this is no zip at all, only some text that is longer than a zip's end record"), asMade.Take(asMade.Length / 2).ToArray(), asMade.Skip(40).ToArray() })
            {
                File.WriteAllBytes(odd, d);
                try { if (SafeFile.MendZip(odd) != 0 || !File.ReadAllBytes(odd).SequenceEqual(d)) calm = false; }
                catch (Exception) { calm = false; }
            }
            Check(calm, "an empty file, text, half a zip and a zip with its start cut off are left as they are");
            Check(SafeFile.MendZip(Path.Combine(w, "not there.zip")) == 0, "a file that isn't there: nothing happens");

            Console.WriteLine(failures == 0 ? "All passed" : failures + " failed");
            Environment.Exit(failures == 0 ? 0 : 1);
        }
    }
}
