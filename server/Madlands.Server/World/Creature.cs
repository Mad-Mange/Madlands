using Madlands.Content;
using Madlands.Server.AI;
using Madlands.Server.Combat;
using Madlands.Server.Companions;
using Madlands.Server.Items;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Movement;

namespace Madlands.Server.World;

/// <summary>A server-controlled unit spawned from a <see cref="CreatureDefinition"/>.</summary>
public sealed class Creature : Unit, ILootSource
{
    private readonly AuraModifiers _mods = new();

    public Creature(EntityGuid guid, CreatureDefinition template, SpawnDefinition? spawn, Vec3 home, float homeYaw, byte level)
        : base(guid, template.Name, template.DisplayId)
    {
        Template = template;
        Spawn = spawn;
        Home = home;
        HomeYaw = homeYaw;
        Level = level;
        Faction = (ushort)template.Faction;
        PowerType = template.Mana > 0 ? PowerType.Mana : PowerType.None;
        Movement = MovementState.Idle(home, homeYaw);
        Mover = new CreatureMover(this);
        Ai = new CreatureAI(this);
        RecalculateStats();
        Health = MaxHealth;
        Power = MaxPower;
    }

    public override bool IsPlayer => false;

    public CreatureDefinition Template { get; }
    /// <summary>The spawn it came from; null for temporary (GM-spawned) creatures, which never respawn.</summary>
    public SpawnDefinition? Spawn { get; }
    /// <summary>Where it stands when idle, and returns to after a fight.</summary>
    public Vec3 Home { get; }
    public float HomeYaw { get; }

    public ThreatList Threat { get; } = new();
    public CreatureMover Mover { get; }
    public CreatureAI Ai { get; }
    /// <summary>The first player to damage it; gets the kill credit and the loot.</summary>
    public EntityGuid Tapper;
    /// <summary>When the corpse disappears (dead creatures only).</summary>
    public long DespawnAtMs;
    public long DiedAtMs;
    /// <summary>What the corpse still holds for <see cref="Tapper"/>; null = nothing (or not dead).</summary>
    public Loot? Loot { get; set; }
    /// <summary>The player with this corpse's loot window open.</summary>
    public Player? Looter { get; set; }

    public bool IsDummy => Template.Ai == CreatureAi.Dummy;
    /// <summary>Set while it is a player's companion (docs/Warlock); its behaviour then comes from there.</summary>
    public Companion? Companion { get; set; }

    public override void RecalculateStats()
    {
        _mods.Collect(Auras);
        StatFormulas.ComputeCreature(Stats, Template, Level, _mods);
        MaxHealth = StatFormulas.CreatureMaxHealth(Template, Level);
        MaxPower = StatFormulas.CreatureMaxMana(Template, Level);
        ApplyAuraModifiers(_mods);
    }
}
