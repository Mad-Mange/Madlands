using System.Collections.Generic;
using Madlands.Shared.Game;

namespace Madlands.Shared.Net
{
    // Companions (docs/Warlock): pet bar orders and the companion's state for its owner.
    // Every message has a roundtrip test in Madlands.Server.Tests/ProtocolTests.cs.

    /// <summary>Client -> server: a pet bar button. The server checks that the companion exists and may do it.</summary>
    public sealed class PetCommand : IMessage
    {
        public PetAction Action;
        /// <summary>Attack and Cast: the unit to act on.</summary>
        public EntityGuid Target;
        /// <summary>Cast and ToggleAutocast: the ability.</summary>
        public uint SpellId;

        public Opcode Opcode => Opcode.PetCommand;

        public void Write(PacketWriter w)
        {
            w.WriteByte((byte)Action);
            w.WriteGuid(Target);
            w.WriteUInt(SpellId);
        }

        public void Read(ref PacketReader r)
        {
            byte action = r.ReadByte();
            if (action > (byte)PetAction.ToggleAutocast) throw new PacketException("Unknown pet action " + action + ".");
            Action = (PetAction)action;
            Target = r.ReadGuid();
            SpellId = r.ReadUInt();
        }
    }

    /// <summary>One companion ability on the pet bar.</summary>
    public sealed class PetAbilityState
    {
        public uint SpellId;
        public bool Autocast;
        /// <summary>Time left on its cooldown when the state was sent (0 = ready).</summary>
        public int CooldownMs;
    }

    /// <summary>Server -> owner: the companion and its orders; an empty <see cref="Pet"/> means none (dismissed or dead).</summary>
    public sealed class PetState : IMessage
    {
        public const int MaxAbilities = 8;

        public EntityGuid Pet;
        /// <summary>Its creature template (content/creatures.json).</summary>
        public int CreatureId;
        /// <summary>The spell that summoned it (the pet bar shows its icon as the portrait).</summary>
        public uint SummonSpellId;
        public PetOrder Order;
        public PetReaction Reaction;
        public readonly List<PetAbilityState> Abilities = new List<PetAbilityState>();

        public bool HasPet => !Pet.IsEmpty;
        public Opcode Opcode => Opcode.PetState;

        public void CopyFrom(PetState other)
        {
            Pet = other.Pet;
            CreatureId = other.CreatureId;
            SummonSpellId = other.SummonSpellId;
            Order = other.Order;
            Reaction = other.Reaction;
            Abilities.Clear();
            foreach (var a in other.Abilities)
                Abilities.Add(new PetAbilityState { SpellId = a.SpellId, Autocast = a.Autocast, CooldownMs = a.CooldownMs });
        }

        public void Write(PacketWriter w)
        {
            w.WriteGuid(Pet);
            w.WriteInt(CreatureId);
            w.WriteUInt(SummonSpellId);
            w.WriteByte((byte)Order);
            w.WriteByte((byte)Reaction);
            w.WriteByte((byte)Abilities.Count);
            foreach (var a in Abilities)
            {
                w.WriteUInt(a.SpellId);
                w.WriteBool(a.Autocast);
                w.WriteInt(a.CooldownMs);
            }
        }

        public void Read(ref PacketReader r)
        {
            Abilities.Clear();
            Pet = r.ReadGuid();
            CreatureId = r.ReadInt();
            SummonSpellId = r.ReadUInt();
            Order = (PetOrder)r.ReadByte();
            Reaction = (PetReaction)r.ReadByte();
            int count = r.ReadByte();
            if (count > MaxAbilities) throw new PacketException("Too many pet abilities: " + count + ".");
            for (int i = 0; i < count; i++)
                Abilities.Add(new PetAbilityState { SpellId = r.ReadUInt(), Autocast = r.ReadBool(), CooldownMs = r.ReadInt() });
        }
    }
}
