using System.Text.RegularExpressions;

namespace ExMoreStuff
{
    // The free-code checker's answers. A costume slot or stage code is free unless the game has it, a mod on GameBanana
    // holds it (as last read: SharedCodes.HeldBy), or it isn't free (Catalog.NotFree). Each answer but "free" is a
    // warning: using the code anyway is the player's call.
    static class Seats
    {
        public enum Kind { Free, Game, Held, NotFree, Personal, Invalid }

        public sealed class Answer
        {
            public Kind Kind;
            public string Text;
            public GameBanana.Mod Mod;   // the GameBanana mod holding it (Held)
        }

        static Answer Say(Kind kind, string text, GameBanana.Mod mod = null) { return new Answer { Kind = kind, Text = text, Mod = mod }; }

        static string By(GameBanana.Mod mod) { return mod.Name + (string.IsNullOrEmpty(mod.Author) ? "" : " by " + mod.Author); }

        public static Answer Costume(string fighter, int slot)
        {
            string name = Fighters.Name(fighter) + " " + slot.ToString("D2");
            if (slot >= 1 && slot < Catalog.FirstCustomCostume) return Say(Kind.Game, name + " is one of the game's own costumes");
            if (slot < 1 || slot > Catalog.LastSlot) return Say(Kind.Invalid, "A costume slot is " + Catalog.FirstCustomCostume + " to " + Catalog.LastSlot);
            GameBanana.Mod mod;
            if (SharedCodes.HeldBy.TryGetValue(SharedCodes.Code(fighter, slot), out mod)) return Say(Kind.Held, name + " is taken on GameBanana: " + By(mod), mod);
            if (Catalog.NotFree(false, null, slot)) return Say(Kind.NotFree, name + " isn't vacant");
            if (Catalog.PersonalSeat(false, null, slot)) return Say(Kind.Personal, name + " is kept for players' own mods, not for sharing");
            return Say(Kind.Free, name + " is vacant");
        }

        public static Answer Stage(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            if (!Regex.IsMatch(code, "^[A-Z0-9]{3}$")) return Say(Kind.Invalid, "A stage code is three letters or digits");
            if (!Stages.IsCustomCode(code)) return Say(Kind.Game, code + " is one of the game's own stages");
            GameBanana.Mod mod;
            if (SharedCodes.HeldBy.TryGetValue("stage " + code, out mod)) return Say(Kind.Held, "Stage " + code + " is taken on GameBanana: " + By(mod), mod);
            if (Catalog.NotFree(true, code, 0)) return Say(Kind.NotFree, "Stage " + code + " isn't vacant");
            if (Catalog.PersonalSeat(true, code, 0)) return Say(Kind.Personal, "Stage " + code + " is kept for players' own mods, not for sharing");
            return Say(Kind.Free, "Stage " + code + " is vacant");
        }

        /// <summary>The warning for putting `item` in its code (Package codes, Add Mod From File), or null: free. A code a
        /// GameBanana mod holds doesn't warn for that mod itself. `adding`: a finished mod's file going in: no warning for a
        /// not-vacant code, its maker picked it (user 2026-12-16).</summary>
        public static string Warning(Item item, bool adding = false)
        {
            if (item.IsColor) return null;   // new colors aren't shared: any free number will do
            Answer answer = item.IsStage ? Stage(item.Code) : Costume(item.Fighter, item.Slot);
            if (answer.Kind == Kind.Free || answer.Kind == Kind.Invalid || answer.Kind == Kind.Personal) return null;   // a personal seat is what your own mods are for
            if (adding && answer.Kind == Kind.NotFree) return null;
            if (answer.Kind == Kind.Held && (item.Id ?? "").StartsWith("gamebanana:" + answer.Mod.Id + ":")) return null;
            return answer.Text;
        }

        /// <summary>What a docked file's card says about its code (user 2026-12-16: the one sharing a mod sees it, not the
        /// players adding it), or null: it isn't vacant, or a GameBanana mod has it. Only a note.</summary>
        public static string DockedNote(Item item)
        {
            if (item.IsColor) return null;
            Answer answer = item.IsStage ? Stage(item.Code) : Costume(item.Fighter, item.Slot);
            return answer.Kind == Kind.NotFree || answer.Kind == Kind.Held ? answer.Text : null;
        }
    }
}
