namespace Madlands.Shared.Game
{
    // Companions (docs/Warlock): one per player, ordered from the pet bar. Wire values: append, never renumber.

    /// <summary>Where a companion goes when it is not attacking.</summary>
    public enum PetOrder : byte
    {
        /// <summary>Stays near the owner.</summary>
        Follow = 0,
        /// <summary>Holds its spot; fights from there and comes back to it.</summary>
        Stay = 1,
        /// <summary>Attacks what is attacking the owner, then follows again.</summary>
        Defend = 2,
    }

    /// <summary>When a companion starts a fight on its own.</summary>
    public enum PetReaction : byte
    {
        /// <summary>Only on an explicit Attack order.</summary>
        Passive = 0,
        /// <summary>Also against whatever attacks the owner or the companion (the default).</summary>
        Defensive = 1,
        /// <summary>Also against hostile creatures within its aggro radius.</summary>
        Aggressive = 2,
    }

    /// <summary>A pet bar button (<see cref="Net.PetCommand"/>).</summary>
    public enum PetAction : byte
    {
        /// <summary>Attack the command's target.</summary>
        Attack = 0,
        /// <summary>Stop attacking and follow the owner.</summary>
        Follow = 1,
        Stay = 2,
        Defend = 3,
        Passive = 4,
        Defensive = 5,
        Aggressive = 6,
        Dismiss = 7,
        /// <summary>Use the ability <see cref="Net.PetCommand.SpellId"/> on the command's target.</summary>
        Cast = 8,
        /// <summary>Turn the automatic use of the ability <see cref="Net.PetCommand.SpellId"/> on or off.</summary>
        ToggleAutocast = 9,
    }
}
