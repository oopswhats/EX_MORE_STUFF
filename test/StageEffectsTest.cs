// A stage's effects files (<CODE>.vfx.emz, .vfx.ptex.emz, .vfx.ttex.emz, .vfx.bvs: water splashes ..., Tom 2026-11-20)
// go everywhere its STG_ files go: found in a mod beside them, renamed into its package (the game stage's when the mod
// brings none), installed, moved with a new code, into a game stage's place when it plays there, into an override's zip,
// and out again. In a made-up game folder (copies of the real Overpass and Training Stage in resource).
// Usage: StageEffectsTest <real game folder> <scratch folder>   (built with all of src\ except Program's Main)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace ExMoreStuff
{
    static class StageEffectsTest
    {
        static int failures;

        static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

        static byte[] Entry(string zip, string name)
        {
            using (ZipArchive archive = ZipFile.OpenRead(zip))
            {
                var e = archive.Entries.FirstOrDefault(x => x.Name == name);
                if (e == null) return null;
                using (Stream s = e.Open()) using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
            }
        }

        static bool Same(byte[] a, byte[] b) { return a != null && b != null && a.SequenceEqual(b); }

        static void Main(string[] args)
        {
            string real = args[0], work = args[1];
            if (Directory.Exists(work)) Directory.Delete(work, true);
            string game = Path.Combine(work, "game");
            AppFolders.Root = Path.Combine(work, "program");
            string resource = Path.Combine(game, "resource", "battle", "stage"), stage = Path.Combine(game, "patch_ae2_tu3", "battle", "stage");
            Directory.CreateDirectory(resource);
            Directory.CreateDirectory(stage);
            File.WriteAllText(Path.Combine(game, "SSFIV.exe"), "a stand-in: the lists read only a game folder's");
            foreach (string code in new[] { "RVR", "TRN" })
            {
                foreach (string suffix in StagePack.Suffixes) File.Copy(Path.Combine(real, "resource", "battle", "stage", "STG_" + code + suffix), Path.Combine(resource, "STG_" + code + suffix));
                foreach (string suffix in StagePack.EffectSuffixes)
                {
                    string from = Path.Combine(real, "resource", "battle", "stage", code + suffix);
                    if (File.Exists(from)) File.Copy(from, Path.Combine(resource, code + suffix));
                }
            }
            Func<string, byte[]> rvr = suffix => File.ReadAllBytes(Path.Combine(resource, "RVR" + suffix));
            byte[] ownEffect = Encoding.ASCII.GetBytes("Infinite Azure's own splash"), ownTextures = Encoding.ASCII.GetBytes("its splash textures"), ownBvs = Encoding.ASCII.GetBytes("its bvs");

            Console.WriteLine("Names");
            string code_, suffix_;
            Check(StagePack.IsEffectFile("RVR.vfx.ptex.emz", out code_, out suffix_) && code_ == "RVR" && suffix_ == ".vfx.ptex.emz", "RVR.vfx.ptex.emz is a stage's effects file");
            Check(StagePack.IsEffectFile("u12.VFX.bvs", out code_, out suffix_) && code_ == "U12" && suffix_ == ".vfx.bvs", "u12.VFX.bvs too (code in caps, suffix in small letters)");
            Check(!StagePack.IsEffectFile("RYU.vfx.emz") && Effects.IsFile("RYU.vfx.emz"), "RYU.vfx.emz is a fighter's (Effects), not a stage's");
            Check(!StagePack.IsEffectFile("STG_RVR.emz") && !StagePack.IsEffectFile("RVR.vfx.png"), "STG_RVR.emz and RVR.vfx.png aren't");

            Console.WriteLine("A mod with its own effects (made on Overpass)");
            var mod = new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>("Infinite Azure/STG_RVR.emz", File.ReadAllBytes(Path.Combine(resource, "STG_RVR.emz"))),
                new KeyValuePair<string, byte[]>("Infinite Azure/STG_RVR.tex.emz", File.ReadAllBytes(Path.Combine(resource, "STG_RVR.tex.emz"))),
                new KeyValuePair<string, byte[]>("Infinite Azure/RVR.vfx.emz", ownEffect),
                new KeyValuePair<string, byte[]>("Infinite Azure/RVR.vfx.ptex.emz", ownTextures),
                new KeyValuePair<string, byte[]>("Infinite Azure/RVR.vfx.bvs", ownBvs),
                new KeyValuePair<string, byte[]>("Ryu effects/RYU.vfx.emz", Encoding.ASCII.GetBytes("a fighter's")),
            };
            var found = ModFile.FindStages(mod);
            Check(found.Count == 1 && found[0].Effects.Count == 3, "one stage, its 3 effects files with it (" + string.Join(", ", found.SelectMany(s => s.Effects.Keys)) + ")");
            string zip = Path.Combine(work, "Infinite Azure - U12.zip");
            ModFile.BuildStage(game, found[0], "U12", null, zip);
            Check(Same(Entry(zip, "U12.vfx.emz"), ownEffect) && Same(Entry(zip, "U12.vfx.ptex.emz"), ownTextures) && Same(Entry(zip, "U12.vfx.bvs"), ownBvs), "its package holds them as U12.vfx.*");
            Check(Entry(zip, "RVR.vfx.emz") == null && Entry(zip, "U12.vfx.ttex.emz") == null && Entry(zip, "RYU.vfx.emz") == null, "nothing under RVR, no .ttex it didn't have, not the fighter's");

            Console.WriteLine("A mod without effects (Overpass's files only)");
            string plain = Path.Combine(work, "Plain - U13.zip");
            ModFile.BuildStage(game, ModFile.FindStages(mod.Take(2).ToList())[0], "U13", null, plain);
            Check(StagePack.EffectSuffixes.Where(s => File.Exists(Path.Combine(resource, "RVR" + s))).All(s => Same(Entry(plain, "U13" + s), rvr(s))),
                  "Overpass's own effects come along as U13.vfx.* (it played with them)");

            Console.WriteLine("Installed");
            Item item = Installer.Package(zip);
            Check(item != null && item.IsStage && item.Code == "U12", "the package reads as stage U12");
            Installer.InstallPackage(game, item, zip, "file");
            Check(Same(File.ReadAllBytes(Path.Combine(stage, "U12.vfx.emz")), ownEffect) && File.Exists(Path.Combine(stage, "U12.vfx.bvs")), "U12.vfx.* in battle\\stage");
            Installed record = Installer.Load(game).Single(r => r.Item.Key == item.Key);
            Check(record.Files.Count(f => f.Contains(".vfx.")) == 3, "recorded as its files");

            Console.WriteLine("Overpass plays as it (a stage with effects of its own)");
            Check(Replacements.Problem(game, "RVR", "U12", Stages.Name) == null, "allowed");
            Replacements.Replace(game, "RVR", "U12");
            Check(Same(File.ReadAllBytes(Path.Combine(stage, "RVR.vfx.emz")), ownEffect) && Same(File.ReadAllBytes(Path.Combine(stage, "RVR.vfx.ptex.emz")), ownTextures),
                  "RVR.vfx.* are U12's");
            Check(Replacements.Restore(game, "RVR") == null && !Directory.GetFiles(stage, "RVR.*").Any(), "restored: no RVR files left in the patch folder");

            Console.WriteLine("Training Stage plays as it (its effects are shared with 12 other stages)");
            Replacements.Replace(game, "TRN", "U12");
            Check(File.Exists(Path.Combine(stage, "STG_TRN.emz")) && !Directory.GetFiles(stage, "TRN.vfx.*").Any(), "its stage files, but no TRN.vfx.* (they'd change the other 12 too)");
            Check(Replacements.Restore(game, "TRN") == null && !Directory.GetFiles(stage, "*TRN*").Any(), "restored");

            Console.WriteLine("A new code");
            Check(CodeChange.Problem(game, record, "U14", 0) == null, "U14 allowed");
            CodeChange.Apply(game, record, "U14", 0);
            Check(File.Exists(Path.Combine(stage, "U14.vfx.emz")) && !File.Exists(Path.Combine(stage, "U12.vfx.emz")), "U12.vfx.* moved to U14.vfx.*");
            Check(Same(Entry(zip, "U14.vfx.ptex.emz"), ownTextures) && Entry(zip, "U12.vfx.ptex.emz") == null, "renamed in its zip too");

            Console.WriteLine("Uninstalled");
            Installer.Purge(game, Installer.Load(game).Single(r => r.Item.Code == "U14").Item.Key);
            Check(!Directory.GetFiles(stage, "U14.*").Any(), "its effects went with it");

            Console.WriteLine("An override of Overpass made on Training Stage, without effects of its own");
            Func<string, byte[]> trn = suffix => File.ReadAllBytes(Path.Combine(resource, "TRN" + suffix));
            var over = new List<KeyValuePair<string, byte[]>>
            {
                new KeyValuePair<string, byte[]>("STG_TRN.emz", File.ReadAllBytes(Path.Combine(resource, "STG_TRN.emz"))),
                new KeyValuePair<string, byte[]>("STG_TRN.tex.emz", File.ReadAllBytes(Path.Combine(resource, "STG_TRN.tex.emz"))),
                new KeyValuePair<string, byte[]>("override_RVR.txt", new byte[0]),
            };
            Check(Overrides.Install(game, over, "test:over", "Over", "me", "1", null) == "RVR", "in, in Overpass's place");
            string overZip = Overrides.Load(game).Single().Package;
            Check(StagePack.EffectSuffixes.Where(s => File.Exists(Path.Combine(resource, "TRN" + s))).All(s => Same(Entry(overZip, "RVR" + s), trn(s))), "its zip holds Training Stage's effects as RVR.vfx.*");
            Check(Same(File.ReadAllBytes(Path.Combine(stage, "RVR.vfx.ptex.emz")), trn(".vfx.ptex.emz")), "and they play in Overpass's place");
            Overrides.Uninstall(game, "test:over");
            Check(!Directory.GetFiles(stage, "RVR.*").Any(), "out: Overpass's own again");

            Console.WriteLine(failures == 0 ? "All passed" : failures + " failed");
            Environment.Exit(failures == 0 ? 0 : 1);
        }
    }
}
