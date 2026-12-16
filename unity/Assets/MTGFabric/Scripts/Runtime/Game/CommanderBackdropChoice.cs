using System;

namespace MTGFabric.Game
{
    /// <summary>Local profile default. Store only a built-in ID, never an asset name or a path.</summary>
    public sealed class CommanderBackdropChoice
    {
        public const string Stone = "stone", Astral = "astral";
        public string Selected { get; private set; }
        readonly Action<string> save;

        public CommanderBackdropChoice(string stored, Action<string> save)
        {
            Selected = stored == Astral ? Astral : Stone;
            this.save = save ?? throw new ArgumentNullException(nameof(save));
        }

        public bool Equip(string id)
        {
            if ((id != Stone && id != Astral) || id == Selected) return false;
            save(id);
            Selected = id;
            return true;
        }

        // Without the stock Stone path, keep the existing custom or generated table intact.
        public static string Effective(string id, bool hasStone, bool hasAstral) =>
            !hasStone ? null : id == Astral && hasAstral ? Astral : Stone;
    }
}
