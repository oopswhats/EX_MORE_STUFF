// EX More Stuff's own folders beside the program, in a made-up game folder and a scratch "program folder": songs kept
// as TRN_3_MAIN_<song> (the song file, its loop and settings, the game file), names read back; a music mod named that
// way going in where its name says (round 2 bringing Tom's Round BGM mod); packages' zips from before the Mods folder
// coming in (EX More Stuff's own builds moved, the player's own copied); a package added from a file copied in.
// Usage: LibraryTest <real game folder> <scratch folder> <a song file (WAV/MP3)>   (build_test.bat LibraryTest)
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;

namespace ExMoreStuff
{
    static class LibraryTest
    {
        static int failures;

        static void Check(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

        static string ColorZip(string path, string prefix, byte[] col, byte[] emm)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            using (ZipArchive z = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                using (Stream s = z.CreateEntry(prefix + ".col.emb").Open()) s.Write(col, 0, col.Length);
                using (Stream s = z.CreateEntry(prefix + ".obj.emm").Open()) s.Write(emm, 0, emm.Length);
            }
            return path;
        }

        static void Main(string[] args)
        {
            string real = args[0], scratch = args[1], songFile = args[2];
            if (Directory.Exists(scratch)) Directory.Delete(scratch, true);
            string game = Path.Combine(scratch, "game"), patch = Path.Combine(game, "patch_ae2_tu3");
            Directory.CreateDirectory(patch);
            AppFolders.Root = Path.Combine(scratch, "program");
            Directory.CreateDirectory(AppFolders.Root);
            string trn = MusicBank.GameFile(real, "BGM_TRN.csb");
            Directory.CreateDirectory(Path.Combine(game, "resource", "battle", "sound", "bgm"));
            File.Copy(trn, Path.Combine(game, "resource", "battle", "sound", "bgm", "BGM_TRN.csb"));
            byte[] bank = File.ReadAllBytes(trn);

            Console.WriteLine("Songs kept in Music\\");
            var trn3 = new MusicSlot { Code = "TRN", Round = 3 };
            Check(MusicBank.LibraryName(trn3, 0, "Jackson") == "TRN_3_MAIN_Jackson", "TRN round 3, main: TRN_3_MAIN_Jackson");
            Check(MusicBank.LibraryName(new MusicSlot { Code = "JPN" }, 1, "TRN_3_MAIN_Jackson") == "JPN_1_ULTRA_Jackson", "a kept song put elsewhere keeps only its own name");
            Check(MusicBank.LibraryName(new MusicSlot { Code = "RYU", Fighter = true }, 0, "a:b?c") == "RYU_1_MAIN_a_b_c", "a fighter's theme, and characters a file name can't have");
            string name = MusicBank.Keep(trn3, 2, "Jackson", bank, songFile, 1000, 50000, "{\"volumeDb\":-2}");
            string stem = Path.Combine(AppFolders.Music, "TRN_3_LOWHP_Jackson"), ext = Path.GetExtension(songFile).ToLowerInvariant();
            Check(name == "TRN_3_LOWHP_Jackson" && File.ReadAllBytes(stem + ".csb").SequenceEqual(bank) &&
                  File.ReadAllBytes(stem + ext).SequenceEqual(File.ReadAllBytes(songFile)) && File.Exists(stem + ".json"), "the game file, the song as it was, its loop and settings");
            int ls, le; string settings;
            Check(MusicBank.ReadKept(stem + ext, out ls, out le, out settings) && ls == 1000 && le == 50000 && settings == "{\"volumeDb\":-2}", "its loop and settings read back");
            MusicBank.Keep(trn3, 2, "Jackson", new byte[] { 1, 2, 3 }, songFile, 2000, 60000, null);
            Check(File.ReadAllBytes(stem + ".csb").Length == 3 && MusicBank.ReadKept(stem + ext, out ls, out le, out settings) && ls == 2000, "kept again: overwritten");
            MusicBank.Keep(new MusicSlot { Code = "RVR" }, 0, "From the game", bank, null, 0, 10, null);
            Check(File.Exists(Path.Combine(AppFolders.Music, "RVR_1_MAIN_From the game.csb")) && !File.Exists(Path.Combine(AppFolders.Music, "RVR_1_MAIN_From the game.json")),
                  "a game file opened as the song: only the game file it made");

            Console.WriteLine("Names read back");
            int layer; string song;
            MusicSlot slot = MusicBank.TaggedSlot("TRN_3_MAIN_Jackson.csb", out layer, out song);
            Check(slot != null && !slot.Fighter && slot.Code == "TRN" && slot.Round == 3 && layer == 0 && song == "Jackson" && slot.File == "BGM_TRN3.csb", "TRN_3_MAIN_Jackson.csb: BGM_TRN3.csb");
            slot = MusicBank.TaggedSlot("ryu_1_main_x.csb", out layer, out song);
            Check(slot != null && slot.Fighter && slot.File == "BGM_RYU_2CH.csb", "ryu_1_main_x.csb: Ryu's theme");
            Check(MusicBank.TaggedSlot("RYU_2_MAIN_x.csb", out layer, out song) == null && MusicBank.TaggedSlot("notes.csb", out layer, out song) == null &&
                  MusicBank.TaggedSlot("TRN_4_MAIN_x.csb", out layer, out song) == null, "not one: a fighter's round 2, other names, round 4");
            slot = MusicBank.TaggedSlot("C71_2_ULTRA_y.csb", out layer, out song);
            Check(slot != null && slot.Code == "C71" && slot.Round == 2 && layer == 1, "a custom stage's: C71 round 2");

            Console.WriteLine("A music mod named that way");
            var files = new List<KeyValuePair<string, byte[]>> { new KeyValuePair<string, byte[]>("my music/TRN_2_MAIN_Jackson.csb", bank) };
            var result = ModFile.InstallFiles(game, files, "file:music", "My music", "me", "", null, s => { });
            string bgm = Path.Combine(patch, "battle", "sound", "bgm", "BGM_TRN2.csb");
            Check(result.Problems.Count == 0 && result.Into.Count == 1 && File.Exists(bgm) && File.ReadAllBytes(bgm).SequenceEqual(bank),
                  "in as BGM_TRN2.csb (" + string.Join("; ", result.Problems.Concat(result.Into)) + ")");
            InstalledSong kept;
            Check(MusicBank.Load(game).TryGetValue("BGM_TRN2.csb", out kept) && kept.Song == "Jackson", "on the Music page's list, so it can be given back");
            Check(File.Exists(Path.Combine(game, "dinput8.dll")), "round 2: Tom's Round BGM mod put in");

            Console.WriteLine("Packages' zips come into Mods\\");
            byte[] col = File.ReadAllBytes(Path.Combine(real, "resource", "battle", "chara", "RYU", "RYU_01_02.col.emb"));
            byte[] emm = File.ReadAllBytes(Path.Combine(real, "resource", "battle", "chara", "RYU", "RYU_01_02.obj.emm"));
            string built = ColorZip(Path.Combine(patch, "ex_more_stuff_mods", "Built.zip"), "RYU_01_30", col, emm);
            string mine = ColorZip(Path.Combine(scratch, "my zips", "Mine.zip"), "RYU_01_31", col, emm);
            Installer.InstallPackage(game, Installer.Package(built), built, "file");
            Installer.InstallPackage(game, Installer.Package(mine), mine, "file");
            Check(Installer.AdoptPackages(game) == 2, "two came");
            var records = Installer.Load(game);
            string ryu = Path.Combine(AppFolders.Mods, "Characters", "Ryu");
            Check(records.All(r => r.Package == null || Path.GetDirectoryName(r.Package) == ryu) && records.Where(r => r.Package != null).All(r => File.Exists(r.Package)),
                  "both packages now point into Mods\\Characters\\Ryu");
            Check(!File.Exists(built) && !Directory.Exists(Path.Combine(patch, "ex_more_stuff_mods")) && File.Exists(mine),
                  "EX More Stuff's own build moved (its old folder gone); the player's own zip copied, still where it was");
            Check(Installer.AdoptPackages(game) == 0, "a second start: nothing to do");
            string again = AppFolders.KeepPackage(mine, Installer.Package(mine));
            Check(Path.GetDirectoryName(again) == ryu && Path.GetFileName(again) == "Mine.zip", "a package added from a file: the copy already in Mods\\ is used");
            string other = ColorZip(Path.Combine(scratch, "elsewhere", "Mine.zip"), "RYU_01_32", col, emm);
            Check(Path.GetFileName(AppFolders.KeepPackage(other, Installer.Package(other))) == "Mine (2).zip", "another zip with the same name: Mine (2).zip");
            string loose = ColorZip(Path.Combine(AppFolders.Mods, "Loose.zip"), "SKR_01_30", col, emm);
            Installer.InstallPackage(game, Installer.Package(loose), AppFolders.KeepPackage(loose, Installer.Package(loose)), "file");
            Check(Installer.AdoptPackages(game) == 1 && !File.Exists(loose) && File.Exists(Path.Combine(AppFolders.Mods, "Characters", "Sakura", "Loose.zip")) &&
                  Installer.Load(game).Any(r => r.Package == Path.Combine(AppFolders.Mods, "Characters", "Sakura", "Loose.zip")),
                  "a zip lying in Mods\\ itself: moved to Characters\\Sakura, its package pointing there");

            Console.WriteLine("Adding the same file again");
            string renamed = Path.Combine(scratch, "elsewhere", "Mine renamed.zip");
            File.Copy(mine, renamed);
            Check(Installer.AddedBefore(game, mine) != null && Installer.AddedBefore(game, renamed) != null, "Mine.zip, and a copy under another name: added before");
            Check(Installer.AddedBefore(game, other) == null, "another zip (not added): not a duplicate");

            Console.WriteLine("A zip deleted from Mods\\ by hand");
            Check(Installer.MissingPackages(game).Count == 0, "none missing yet");
            string sakuraZip = Path.Combine(AppFolders.Mods, "Characters", "Sakura", "Loose.zip");
            File.Delete(sakuraZip);
            var missing = Installer.MissingPackages(game);
            Check(missing.Count == 1 && missing[0].Item.Key == "color:SKR:1:30", "Sakura's color 30 found missing its zip");
            Settings.GameFolder = game;
            Settings.KeptWithoutZip = new List<string> { "color:SKR:1:30" };
            Check(Settings.GameFolder == game && Settings.KeptWithoutZip.SequenceEqual(new[] { "color:SKR:1:30" }), "\"No\" remembered in settings.json beside the game folder");
            string sakuraCol = Path.Combine(patch, "battle", "chara", "SKR", "SKR_01_30.col.emb");
            Check(File.Exists(sakuraCol), "its files still in the game");
            PackagesPanel.PurgeForGood(game, missing[0]);
            Check(!File.Exists(sakuraCol) && Installer.MissingPackages(game).Count == 0 && !Installer.Load(game).Any(r => r.Item.Key == "color:SKR:1:30"),
                  "\"Yes\": out of the game and off the list, as with the trash can");

            Console.WriteLine("Seats kept for players' own mods");
            Check(Seats.Costume("JHA", 82).Kind == Seats.Kind.Personal && Seats.Costume("JHA", 79).Kind == Seats.Kind.Free && Seats.Costume("JHA", 85).Kind == Seats.Kind.NotFree,
                  "Abel 80-84 personal, 79 shared, 85 not free");
            Check(Seats.Stage("U12").Kind == Seats.Kind.Personal && Seats.Stage("1U2").Kind == Seats.Kind.Personal && Seats.Stage("12U").Kind == Seats.Kind.Personal &&
                  Seats.Stage("UU1").Kind == Seats.Kind.Free, "stage codes U12, 1U2, 12U personal; UU1 free");
            var notVacant = new Item { Type = "stage", Code = "1T2" };
            Check(Seats.Warning(notVacant) == "Stage 1T2 isn't vacant" && Seats.Warning(notVacant, true) == null && Seats.Warning(new Item { Type = "costume", Fighter = "JHA", Slot = 90 }, true) == null,
                  "a code that isn't vacant warns when picked, not when a finished mod goes in");
            Check(Seats.DockedNote(notVacant) == "Stage 1T2 isn't vacant" && Seats.DockedNote(new Item { Type = "costume", Fighter = "JHA", Slot = 90 }) == "Abel 90 isn't vacant" &&
                  Seats.DockedNote(new Item { Type = "costume", Fighter = "JHA", Slot = 84 }) == null && Seats.DockedNote(new Item { Type = "stage", Code = "U05" }) == null && Seats.DockedNote(new Item { Type = "stage", Code = "UU1" }) == null,
                  "a docked file's card says its code isn't vacant; nothing about your own seats or a vacant one");
            Check(Seats.Warning(new Item { Type = "costume", Fighter = "JHA", Slot = 82 }) == null && Seats.Warning(new Item { Type = "stage", Code = "U05" }) == null,
                  "no warning for adding your own mod to a personal seat");
            Check(SkinImport.FreeSlot(game, "SKR") == 84 && ModFile.FreeStageCode(game) == "U01", "a mod added from a file: Sakura 84 (personal seats first), stage U01");

            Console.WriteLine("Codes kept for good (mods deleted from GameBanana)");
            CodeHistory.Use("{\"format\":1,\"codes\":[{\"code\":\"BLK 23\",\"mod\":999,\"name\":\"Old\",\"author\":\"a\",\"added\":100}," +
                            "{\"code\":\"stage XYZ\",\"mod\":998,\"name\":\"Old stage\",\"author\":\"b\",\"added\":100}]}");
            var newer = new GameBanana.Mod { Id = 1000, Added = 200, Name = "New", Category = "Skins",
                Files = new List<GameBanana.ModFile> { new GameBanana.ModFile { Clean = true, Contents = new List<string> { "BLK_23.obj.emo", "STG_XYZ.emz" } } } };
            var holders = SharedCodes.Holders(new[] { newer });
            Check(SharedCodes.HeldBy["BLK 23"].Id == 999 && SharedCodes.HeldBy["BLK 23"].Name.Contains("deleted from GameBanana") && SharedCodes.HeldBy["stage XYZ"].Id == 998,
                  "a deleted mod's codes stay taken (BLK 23, stage XYZ)");
            Check(SharedCodes.Slot(newer, "BLK", 23, holders) == 0 && SharedCodes.StageCode(newer, "XYZ") == null, "a newer upload in them doesn't get them");
            Check((Seats.DockedNote(new Item { Type = "costume", Fighter = "BLK", Slot = 23 }) ?? "").Contains("taken on GameBanana"), "a docked file's card says its slot is taken on GameBanana");
            Check(Seats.Costume("BLK", 23).Kind == Seats.Kind.Held && Seats.Costume("BLK", 23).Text.Contains("deleted"), "Free codes: taken, by a deleted mod");
            var listedAgain = new GameBanana.Mod { Id = 999, Added = 100, Name = "Old", Category = "Skins",
                Files = new List<GameBanana.ModFile> { new GameBanana.ModFile { Clean = true, Contents = new List<string> { "BLK_23.obj.emo" } } } };
            SharedCodes.Holders(new[] { listedAgain, newer });
            Check(SharedCodes.HeldBy["BLK 23"].Id == 999 && !SharedCodes.HeldBy["BLK 23"].Name.Contains("deleted"), "a mod still listed holds its code as itself");
            var notFree = new GameBanana.Mod { Id = 1001, Added = 300, Name = "Antarctica", Category = "Stages",
                Files = new List<GameBanana.ModFile> { new GameBanana.ModFile { Clean = true, Contents = new List<string> { "STG_A07.emz", "STG_A07.tex.emz" } } } };
            var personalOne = new GameBanana.Mod { Id = 1002, Added = 300, Name = "Mine", Category = "Stages",
                Files = new List<GameBanana.ModFile> { new GameBanana.ModFile { Clean = true, Contents = new List<string> { "STG_U33.emz", "STG_U33.tex.emz" } } } };
            SharedCodes.Holders(new[] { listedAgain, newer, notFree, personalOne });
            Check(SharedCodes.StageCode(notFree, "A07") == "A07" && SharedCodes.StageCode(personalOne, "U33") == null,
                  "a GameBanana stage keeps a not-free code it holds (A07; user 2026-10-15), a personal one (U33) doesn't");

            Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            Environment.Exit(failures == 0 ? 0 : 1);
        }
    }
}
