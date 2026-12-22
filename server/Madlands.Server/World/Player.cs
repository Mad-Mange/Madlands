using Madlands.Content;
using Madlands.Server.Combat;
using Madlands.Server.Items;
using Madlands.Server.Net;
using Madlands.Server.Quests;
using Madlands.Shared;
using Madlands.Shared.Game;

namespace Madlands.Server.World;

public sealed class Player : Unit
{
    private readonly AuraModifiers _mods = new();

    public Player(long characterId, string name, ClientSession session, MovementValidator validator, ClassDefinition cls, RaceDefinition race)
        : base(EntityGuid.Create(EntityType.Player, (ulong)characterId), name, cls.DisplayId != 0 ? cls.DisplayId : race.DisplayId)
    {
        CharacterId = characterId;
        Session = session;
        Validator = validator;
        Class = cls;
        Race = race;
        ClassId = (byte)cls.Id;
        Faction = (ushort)race.Faction;
        PowerType = cls.PowerType;
    }

    public override bool IsPlayer => true;

    /// <summary>Database id; also the counter of the persistent <see cref="Entity.Guid"/>.</summary>
    public long CharacterId { get; }
    public ClientSession Session { get; }
    /// <summary>Checks this player's moves against the current map (replaced when the player changes maps).</summary>
    public MovementValidator Validator { get; set; }
    public ClassDefinition Class { get; }
    public RaceDefinition Race { get; }
    public int Xp;
    /// <summary>Rested experience left (<see cref="Combat.Experience.RestedBonus"/>); whole points are saved and shown.</summary>
    public double RestedXp;
    /// <summary>In a rest area (a village), building up rested experience.</summary>
    public bool Resting;
    /// <summary>When rest was last checked; -1 = not yet.</summary>
    public long RestCheckedAtMs = -1;
    public ushort CorrectionId;
    public long NextSaveAtMs;

    /// <summary>Equipment, bags and money.</summary>
    public Inventory Inventory { get; } = new();
    public QuestLog Quests { get; } = new();
    /// <summary>The corpse or chest whose loot window is open, if any.</summary>
    public ILootSource? Looting;
    /// <summary>The class's starting items were handed out (first login).</summary>
    public bool StarterKitGiven;
    /// <summary>Home destination; zero map means the default starting location.</summary>
    public ushort HomeMapId;
    public Vec3 HomePosition;
    public float HomeYaw;
    /// <summary>UTC Unix milliseconds when the home stone can next be used.</summary>
    public long HomeReadyAtMs;
    public long NextExploreCheckMs;

    /// <summary>Entities this player's client currently has spawned (its area of interest).</summary>
    public Dictionary<EntityGuid, Entity> Known { get; } = new();

    /// <summary>Spells learned from the class at the current level.</summary>
    public HashSet<uint> KnownSpells { get; } = new();
    /// <summary>The private <see cref="Madlands.Shared.Net.PlayerStats"/> must be resent.</summary>
    public bool StatsDirty = true;
    /// <summary>Creatures that have this player on their threat list (keeps the player in combat).</summary>
    public HashSet<Creature> ThreatenedBy { get; } = new();
    /// <summary>The summoned companion, if any (docs/Warlock); one at a time.</summary>
    public Creature? Pet { get; set; }
    /// <summary>A move to another map waiting for the end of the tick (a travel link, the home stone, a GM teleport).</summary>
    public MapTransfer? PendingTransfer { get; set; }
    /// <summary>Biomes this character has set foot in (stable ids, docs/Biomes).</summary>
    public HashSet<string> DiscoveredBiomes { get; } = new(StringComparer.Ordinal);
    /// <summary>The player's group (docs/Social), if any; kept by <see cref="Social.GroupSystem"/>.</summary>
    public Social.Group? Group { get; set; }
    /// <summary>Throttles repeated auto-attack error messages.</summary>
    public long NextAttackErrorMs;

    public int GmLevel;
    /// <summary>GM: takes no damage and pays no costs.</summary>
    public bool GodMode;
    /// <summary>GM: extra movement speed factor (1 = normal).</summary>
    public float GmSpeed = 1f;
    /// <summary>GM: spells start no cooldowns (the global cooldown still applies). Never saved.</summary>
    public bool GmNoCooldowns;
    /// <summary>GM: the player's own damage in percent (100 = normal). Never saved.</summary>
    public int GmDamagePercent = 100;
    /// <summary>GM: creatures this player spawned with the developer menu (removed when the player leaves).</summary>
    public List<EntityGuid> GmDebugSpawns { get; } = new();

    public bool IsGm => GmLevel > 0;

    public override void RecalculateStats()
    {
        _mods.Collect(Auras);
        StatFormulas.ComputePlayer(Stats, Class, Race, Level, _mods, Inventory);
        MaxHealth = StatFormulas.PlayerMaxHealth(Class, Level, Stats);
        MaxPower = StatFormulas.PlayerMaxPower(Class, Level, Stats);
        ApplyAuraModifiers(_mods);
        MainHandDisplay = Inventory.Equipped(EquipSlot.MainHand)?.Item.DisplayId ?? 0;
        OffHandDisplay = Inventory.Equipped(EquipSlot.OffHand)?.Item.DisplayId ?? 0;
        for (int i = 0; i < VisibleGear.Count; i++)
            SetGear(i, Inventory.Equipped(VisibleGear.Slots[i])?.Item.DisplayId ?? 0);
        if (GmSpeed != 1f) SpeedPercent = (ushort)Math.Clamp(SpeedPercent * GmSpeed, 10, 1000);
        StatsDirty = true;
    }

    /// <summary>Refreshes <see cref="KnownSpells"/> for the current level; true if the set changed.</summary>
    public bool UpdateKnownSpells()
    {
        var wanted = Class.Spells.Where(cs => cs.Level <= Level).Select(cs => cs.Spell).ToHashSet();
        if (wanted.SetEquals(KnownSpells)) return false;
        KnownSpells.Clear();
        KnownSpells.UnionWith(wanted);
        return true;
    }
}

/// <summary>Where a player is going when changing maps.</summary>
public readonly record struct MapTransfer(ushort MapId, Vec3 Position, float Yaw);
