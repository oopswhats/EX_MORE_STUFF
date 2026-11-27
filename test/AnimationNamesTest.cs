// A stage under a new code keeps its animations (Tom 2026-11-26: JPX's signboards and AFR's plane and crowd stood still
// under an EX More Stuff code). The scripts ask for an animation by its name, and the names carry the code, so the
// names inside the animation files change with the scripts: checked on the game's own stages.
// Usage: AnimationNamesTest <real game folder> [<CODE> ...]   (built with all of src\ except Program's Main)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace ExMoreStuff
{
    static class AnimationNamesTest
    {
        static int failures;

        static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

        // An animation file's animation names, read as the game's format says (see StagePack.RenameAnimations).
        static List<string> Animations(byte[] d)
        {
            var names = new List<string>();
            if (d.Length < 32 || Encoding.ASCII.GetString(d, 0, 4) != "#EMA") return names;
            int count = BitConverter.ToUInt16(d, 16);
            for (int a = 0; a < count; a++)
            {
                int animation = BitConverter.ToInt32(d, 32 + 4 * a);
                int block = animation + BitConverter.ToInt32(d, animation + 12);
                names.Add(Encoding.ASCII.GetString(d, block + 11, d[block + 10]));
            }
            return names;
        }

        // The names starting with the code that the stage's scripts hold.
        static HashSet<string> Asked(List<KeyValuePair<string, byte[]>> entries, string code)
        {
            var asked = new HashSet<string>();
            var name = new Regex("(?<![A-Za-z0-9])" + code + "_[A-Za-z0-9_.]*");
            foreach (var e in entries.Where(e => e.Key.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)))
                foreach (Match m in name.Matches(Encoding.GetEncoding(28591).GetString(e.Value))) asked.Add(m.Value);
            return asked;
        }

        static void Main(string[] args)
        {
            string real = args[0];
            foreach (string code in args.Length > 1 ? args.Skip(1) : new[] { "AFR", "JPX", "RVR" })
            {
                Console.WriteLine(code + " as U12");
                byte[] file = File.ReadAllBytes(Path.Combine(real, "resource", "battle", "stage", "STG_" + code + ".emz"));
                var before = GameArt.ReadContainer(GameArt.Unpack(file));
                byte[] recoded = StagePack.Recode(file, code, "U12");
                var after = GameArt.ReadContainer(GameArt.Unpack(recoded));

                var was = new HashSet<string>(before.SelectMany(e => Animations(e.Value)));
                var now = new HashSet<string>(after.SelectMany(e => Animations(e.Value)));
                var askedBefore = Asked(before, code);
                var askedNow = Asked(after, "U12");
                int played = askedBefore.Count(was.Contains);
                Check(played > 0, played + " of the scripts' names are animations in the game's own files");
                Check(askedNow.Count(now.Contains) == played, "under U12 the scripts find all " + played + " (" + askedNow.Count(now.Contains) + ")");
                Check(!now.Any(n => n.StartsWith(code + "_")) && now.Count == was.Count, "no animation keeps the old code; " + now.Count + " animations as before");
                Check(was.Where(n => !n.StartsWith(code + "_")).All(now.Contains), "animations without the code keep their names");

                // only the names changed: the same size, and every changed byte lies in a name that now starts with U12
                bool sameSize = true; int changed = 0;
                for (int i = 0; i < before.Count; i++)
                {
                    if (before[i].Key.EndsWith(".lua", StringComparison.OrdinalIgnoreCase)) continue;
                    byte[] a = before[i].Value, b = after[i].Value;
                    if (a.Length != b.Length) { sameSize = false; continue; }
                    for (int k = 0; k < a.Length; k++) if (a[k] != b[k]) changed++;
                }
                int expected = was.Count(n => n.StartsWith(code + "_")) * code.Zip("U12", (x, y) => x != y ? 1 : 0).Sum();
                Check(sameSize && changed <= expected && changed > 0, "models and animations are the same size; " + changed + " bytes differ, all in animation names (at most " + expected + ")");

                byte[] back = StagePack.Recode(recoded, "U12", code);
                var again = GameArt.ReadContainer(GameArt.Unpack(back));
                Check(again.Count == before.Count && Enumerable.Range(0, before.Count).All(i => again[i].Key == before[i].Key && again[i].Value.SequenceEqual(before[i].Value)),
                      "back to " + code + ": every entry is the game's own again");
            }

            Console.WriteLine("Odd files");
            byte[] codeBytes = Encoding.ASCII.GetBytes("AFR");
            var odd = new List<KeyValuePair<string, byte[]>>();
            byte[] cut = new byte[40]; Encoding.ASCII.GetBytes("#EMA").CopyTo(cut, 0); cut[16] = 200;                       // says 200 animations, holds none
            byte[] wild = new byte[64]; Encoding.ASCII.GetBytes("#EMA").CopyTo(wild, 0); wild[16] = 1; BitConverter.GetBytes(0x7fffff00).CopyTo(wild, 32);   // an offset far outside
            bool threw = false;
            try
            {
                var method = typeof(StagePack).GetMethod("RenameAnimations", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                foreach (byte[] d in new[] { cut, wild, new byte[3], new byte[0] })
                    if (!((byte[])method.Invoke(null, new object[] { d, codeBytes, Encoding.ASCII.GetBytes("U12") })).SequenceEqual(d)) threw = true;
            }
            catch (Exception) { threw = true; }
            Check(!threw, "a cut-off or damaged animation file is left as it is");

            Console.WriteLine(failures == 0 ? "All passed" : failures + " failed");
            Environment.Exit(failures == 0 ? 0 : 1);
        }
    }
}
