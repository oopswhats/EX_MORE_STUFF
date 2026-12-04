using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace ExMoreStuff
{
    // A mod on GameBanana that comes in versions, each a download of its own with a model of its own (tester 2026-12-04: a
    // Chun-Li costume with and without cape, with accessories ...): they're one costume, so only one model can go in its
    // slot, and before only the first one's did. The player picks which. Versions with the same model (Dark Hado Blanka's
    // four: another color each) and those without a model still all go in, as its colors. The pick is kept, so an update
    // of the mod (or a collection install) takes the same version without asking again.
    static class ModVersions
    {
        static readonly Regex Model = new Regex(@"^[A-Za-z]{3}_\d\d\.obj\.emo$", RegexOptions.IgnoreCase);

        /// <summary>The mod's downloaded files (each as "its file's Base/name", Install's) without the versions not picked:
        /// when two or more of its downloads bring a model and the models differ, `ask` gets those versions (by name) and the
        /// one picked last time (-1: none) and returns the one picked, or -1 (cancelled: null). Versions with the same model
        /// all stay (they become its colors, SkinImport.Find). With `update` the version picked before is taken again
        /// without asking.</summary>
        public static List<KeyValuePair<string, byte[]>> Pick(GameBanana.Mod mod, List<GameBanana.ModFile> files, List<KeyValuePair<string, byte[]>> everything, bool update,
                                                              Func<List<GameBanana.ModFile>, int, int> ask)
        {
            Func<GameBanana.ModFile, List<byte[]>> models = f => everything.Where(e => e.Key.StartsWith(f.Base + "/", StringComparison.OrdinalIgnoreCase) && Model.IsMatch(Path.GetFileName(e.Key)))
                                                                         .OrderBy(e => Path.GetFileName(e.Key), StringComparer.OrdinalIgnoreCase).Select(e => e.Value).ToList();
            var with = files.Select(f => new { File = f, Models = models(f) }).Where(v => v.Models.Count > 0).ToList();
            if (with.Count < 2) return everything;
            var first = with[0].Models;
            if (with.All(v => v.Models.Count == first.Count && v.Models.Zip(first, (x, y) => x.SequenceEqual(y)).All(same => same))) return everything;
            var choices = with.Select(v => v.File).OrderBy(f => f.Base, StringComparer.OrdinalIgnoreCase).ToList();
            string before = Remembered(mod.Id);
            int last = choices.FindIndex(f => string.Equals(f.Base, before, StringComparison.OrdinalIgnoreCase));
            int picked = update && last >= 0 ? last : ask(choices, last);
            if (picked < 0 || picked >= choices.Count) return null;
            Remember(mod.Id, choices[picked].Base);
            var drop = choices.Where((f, i) => i != picked).Select(f => f.Base + "/").ToList();
            return everything.Where(e => !drop.Any(d => e.Key.StartsWith(d, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        /// <summary>The player picked a version of this mod before: its card offers another.</summary>
        public static bool Picked(long mod) { return Remembered(mod) != null; }

        /// <summary>How a version is named to the player: its description on GameBanana when the versions' differ ("with
        /// cape"), else its file's name without GameBanana's number at the end ("chun_li_warrior_cape").</summary>
        public static string Label(GameBanana.ModFile file, List<GameBanana.ModFile> all)
        {
            string text = (file.Description ?? "").Trim();
            bool distinct = text.Length > 0 && all.Count(f => string.Equals((f.Description ?? "").Trim(), text, StringComparison.OrdinalIgnoreCase)) == 1;
            string name = Regex.Replace(file.Base, @"_[0-9a-f]{5}$", "", RegexOptions.IgnoreCase).Replace('_', ' ').Trim();
            return distinct ? text + "   (" + name + ")" : name;
        }

        // versions.json beside the program: a mod's GameBanana number -> the version picked (its file's name)
        static string ListPath { get { return AppFolders.DataFile("versions.json"); } }

        static Dictionary<string, object> Load()
        {
            try { return File.Exists(ListPath) ? new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ListPath)) ?? new Dictionary<string, object>() : new Dictionary<string, object>(); }
            catch (Exception) { return new Dictionary<string, object>(); }
        }

        static string Remembered(long mod)
        {
            object picked;
            return Load().TryGetValue(mod.ToString(), out picked) ? picked as string : null;
        }

        static void Remember(long mod, string version)
        {
            var list = Load();
            list[mod.ToString()] = version;
            try { SafeFile.WriteAllText(ListPath, new JavaScriptSerializer().Serialize(list), true); } catch (Exception) { }
        }
    }
}
