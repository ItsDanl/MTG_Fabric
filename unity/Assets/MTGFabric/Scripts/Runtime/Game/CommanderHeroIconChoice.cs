using System;

namespace MTGFabric.Game
{
    /// <summary>Two built-in options. No user, card, file or network identifiers.</summary>
    public sealed class CommanderHeroIconChoice
    {
        public const string Plain = "plain", Owl = "owl";
        readonly Func<string, bool> save;
        public string Selected { get; private set; }

        public CommanderHeroIconChoice(string stored, Func<string, bool> save)
        {
            Selected = stored == Owl ? Owl : Plain;
            this.save = save ?? throw new ArgumentNullException(nameof(save));
        }

        public bool TryEquip(string id)
        {
            if (id != Plain && id != Owl) return false;
            if (id == Selected) return true;
            if (!save(id)) return false;
            Selected = id;
            return true;
        }
    }
}
