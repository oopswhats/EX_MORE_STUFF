using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace ExMoreStuff
{
    // Files written whole or not at all (user 2026-10-17: "lets say the user is moving files, and their EXMS crashes, we
    // dont move files until the final step right"): the new file goes beside the old one as <name>.exms-writing and only
    // replaces it once it's complete, so a crash, a killed program or a full disk never leaves half a file where the game
    // or EX More Stuff reads it. EX More Stuff's lists keep the one before as <name>.bak, read when the list itself won't
    // read. A zip is changed on a copy that's swapped in when it's done. Leftovers of a stopped write are cleared at start.
    static class SafeFile
    {
        public const string Writing = ".exms-writing";

        /// <summary>`data` as the file at `path`, whole or not at all; `backup` keeps the one before as <path>.bak.</summary>
        public static void WriteAllBytes(string path, byte[] data, bool backup = false)
        {
            string temp = path + Writing;
            if (File.Exists(temp)) File.Delete(temp);   // left by a write a crash stopped
            using (var f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                f.Write(data, 0, data.Length);
                f.Flush(true);
            }
            Swap(temp, path, backup);
        }

        public static void WriteAllText(string path, string text, bool backup = false)
        {
            WriteAllBytes(path, new UTF8Encoding(false).GetBytes(text), backup);
        }

        /// <summary>A finished temporary file in the place of `path` (replacing it, or put there when there's none).</summary>
        public static void Swap(string temp, string path, bool backup = false)
        {
            if (File.Exists(path)) File.Replace(temp, path, backup ? path + ".bak" : null, true);
            else File.Move(temp, path);
        }

        /// <summary>A zip entry as the file at `target`, whole or not at all.</summary>
        public static void Extract(ZipArchiveEntry entry, string target)
        {
            string temp = target + Writing;
            if (File.Exists(temp)) File.Delete(temp);
            entry.ExtractToFile(temp, true);
            Swap(temp, target);
        }

        /// <summary>A list's text: the file, or when it won't read (`reads` says no) the one before it (.bak); null when
        /// there's no file. Throws when neither reads.</summary>
        public static string ReadList(string path, Func<string, bool> reads)
        {
            if (!File.Exists(path)) return null;
            string text = File.ReadAllText(path);
            if (reads(text)) return text;
            string before = path + ".bak";
            if (File.Exists(before)) { string old = File.ReadAllText(before); if (reads(old)) return old; }
            throw new InvalidDataException(Path.GetFileName(path) + " is damaged and has no copy from before");
        }

        /// <summary>A zip changed on a copy (`change` gets it open for updating), swapped in when it's done.</summary>
        public static T EditZip<T>(string path, Func<ZipArchive, T> change)
        {
            string temp = path + Writing;
            if (File.Exists(temp)) File.Delete(temp);
            File.Copy(path, temp);
            T result;
            try { using (var zip = ZipFile.Open(temp, ZipArchiveMode.Update)) result = change(zip); }
            catch { try { File.Delete(temp); } catch (Exception) { } throw; }
            MendZip(temp);
            Swap(temp, path);
            return result;
        }

        /// <summary>A zip that says "sizes follow the data" for entries where nothing follows, put right: the flag comes
        /// off (in the entry's own header and in the list at the end; nothing else changes). .NET writes zips that way
        /// when it updates one whose maker wrote the sizes after the data (a Mac's or a streamed zip): it writes every
        /// entry again with the sizes in front, drops what followed and keeps the flag. Windows and .NET read them all the
        /// same; GameBanana's upload calls the file "corrupted or password protected" (user 2026-11-27, Real Half-Pipe).
        /// Returns how many entries were put right; 0 for a zip that's fine, a zip too odd to judge, or no zip at all.</summary>
        public static int MendZip(string path)
        {
            try
            {
                var flags = new List<long>();   // where a flag word that says so wrongly stands
                using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    int tailSize = (int)Math.Min(f.Length, 22 + 65535);
                    byte[] tail = ReadAt(f, f.Length - tailSize, tailSize);
                    int end = tailSize - 22;
                    while (end >= 0 && BitConverter.ToUInt32(tail, end) != 0x06054b50) end--;
                    if (end < 0) return 0;
                    int count = BitConverter.ToUInt16(tail, end + 10);
                    uint listSize = BitConverter.ToUInt32(tail, end + 12), listAt = BitConverter.ToUInt32(tail, end + 16);
                    if (count == 0xFFFF || listSize == 0xFFFFFFFF || listAt == 0xFFFFFFFF || (long)listAt + listSize > f.Length || listSize > 64 << 20) return 0;   // a zip64, or not sound
                    byte[] list = ReadAt(f, listAt, (int)listSize);
                    for (int at = 0, n = 0; n < count && at + 46 <= list.Length && BitConverter.ToUInt32(list, at) == 0x02014b50; n++)
                    {
                        int flag = BitConverter.ToUInt16(list, at + 8);
                        uint crc = BitConverter.ToUInt32(list, at + 16), packed = BitConverter.ToUInt32(list, at + 20), size = BitConverter.ToUInt32(list, at + 24), own = BitConverter.ToUInt32(list, at + 42);
                        int next = at + 46 + BitConverter.ToUInt16(list, at + 28) + BitConverter.ToUInt16(list, at + 30) + BitConverter.ToUInt16(list, at + 32);
                        if ((flag & 8) != 0 && packed != 0xFFFFFFFF && size != 0xFFFFFFFF && own != 0xFFFFFFFF && (long)own + 30 <= listAt)
                        {
                            byte[] head = ReadAt(f, own, 30);
                            long after = (long)own + 30 + BitConverter.ToUInt16(head, 26) + BitConverter.ToUInt16(head, 28) + packed;
                            // the sizes stand in front (as the list has them) ...
                            bool inFront = BitConverter.ToUInt32(head, 0) == 0x04034b50 && (BitConverter.ToUInt16(head, 6) & 8) != 0 &&
                                           BitConverter.ToUInt32(head, 14) == crc && BitConverter.ToUInt32(head, 18) == packed && BitConverter.ToUInt32(head, 22) == size;
                            if (inFront && after <= listAt)
                            {
                                // ... and aren't said again after the data (with or without their own mark)
                                byte[] d = ReadAt(f, after, (int)Math.Min(16, f.Length - after));
                                bool marked = d.Length >= 16 && BitConverter.ToUInt32(d, 0) == 0x08074b50 && BitConverter.ToUInt32(d, 4) == crc && BitConverter.ToUInt32(d, 8) == packed && BitConverter.ToUInt32(d, 12) == size;
                                bool bare = d.Length >= 12 && BitConverter.ToUInt32(d, 0) == crc && BitConverter.ToUInt32(d, 4) == packed && BitConverter.ToUInt32(d, 8) == size;
                                if (!marked && !bare) { flags.Add((long)own + 6); flags.Add((long)listAt + at + 8); }
                            }
                        }
                        at = next;
                    }
                }
                if (flags.Count == 0) return 0;
                using (var f = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    foreach (long at in flags)
                    {
                        byte[] low = ReadAt(f, at, 1);
                        low[0] &= 0xF7;
                        f.Position = at;
                        f.Write(low, 0, 1);
                    }
                    f.Flush(true);
                }
                return flags.Count / 2;
            }
            catch (Exception) { return 0; }   // not readable or not writable: left as it is
        }

        static byte[] ReadAt(FileStream f, long at, int count)
        {
            if (at < 0 || count < 0 || at + count > f.Length) throw new InvalidDataException();
            var data = new byte[count];
            f.Position = at;
            for (int got = 0, n; got < count; got += n)
                if ((n = f.Read(data, got, count - got)) <= 0) throw new EndOfStreamException();
            return data;
        }

        public static void EditZip(string path, Action<ZipArchive> change) { EditZip(path, zip => { change(zip); return 0; }); }

        /// <summary>Leftovers of writes a crash stopped, in `folder` and below: removed (at start; never while writing).</summary>
        public static void CleanUp(string folder)
        {
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return;
                foreach (string f in Directory.GetFiles(folder, "*" + Writing, SearchOption.AllDirectories))
                    try { File.Delete(f); } catch (Exception) { }
            }
            catch (Exception) { }
        }
    }
}
