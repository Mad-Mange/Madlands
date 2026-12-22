using Madlands.Content;
using Madlands.Server.World;
using Madlands.Shared;
using Madlands.Shared.Game;

namespace Madlands.Server.Items;

public sealed class LootItem
{
    public LootItem(byte slot, ItemDefinition item, int count, EntityGuid forPlayer)
    {
        Slot = slot;
        Item = item;
        Count = count;
        For = forPlayer;
    }

    /// <summary>Stable position in the loot window while it is open.</summary>
    public byte Slot { get; }
    public ItemDefinition Item { get; }
    public int Count { get; }
    /// <summary>The only player who sees and takes it; empty = any of the loot's members (a chest: anyone).</summary>
    public EntityGuid For { get; }
}

/// <summary>Something with a loot window: a creature's corpse or a chest.</summary>
public interface ILootSource
{
    EntityGuid Guid { get; }
    Vec3 Position { get; }
    MapInstance? Map { get; }
    /// <summary>What is left in it; null = nothing (a living creature, a chest nobody opened yet).</summary>
    Loot? Loot { get; set; }
    /// <summary>The player with its loot window open.</summary>
    Player? Looter { get; set; }
}

/// <summary>
/// What a corpse or a chest holds. A kill's loot is shared by the players it rewarded (docs/Social): the items belong to
/// the one whose turn it was (round robin; alone, the tapper), quest items to each member who needs them, and the money
/// is split among them when it is taken. A chest's loot is anyone's.
/// </summary>
public sealed class Loot
{
    private static readonly EntityGuid[] Anyone = Array.Empty<EntityGuid>();

    public Loot(IReadOnlyList<EntityGuid>? members = null)
    {
        Members = members ?? Anyone;
    }

    /// <summary>The players who share it; empty = anyone (a chest).</summary>
    public IReadOnlyList<EntityGuid> Members { get; }
    /// <summary>Copper, for the members to share.</summary>
    public long Money;
    public List<LootItem> Items { get; } = new();
    public bool IsEmpty => Money <= 0 && Items.Count == 0;

    public bool IsMember(EntityGuid player) => Members.Count == 0 || Members.Contains(player);

    public bool CanTake(EntityGuid player, LootItem item) => item.For.IsEmpty ? IsMember(player) : item.For == player;

    /// <summary>Anything left that this player may take.</summary>
    public bool HasAnythingFor(EntityGuid player)
    {
        if (Money > 0 && IsMember(player)) return true;
        foreach (var item in Items)
            if (CanTake(player, item)) return true;
        return false;
    }

    /// <summary>
    /// Rolls a loot table for <paramref name="members"/>: money, each item by its chance for <paramref name="looter"/>
    /// (quest items once for every member <paramref name="wantsQuestItem"/> says still needs them), and one item per
    /// group. No members and an empty looter: anyone's (a chest).
    /// </summary>
    public static Loot Roll(LootTableDefinition table, IReadOnlyDictionary<uint, ItemDefinition> items, Random random,
        IReadOnlyList<EntityGuid> members, EntityGuid looter, Func<EntityGuid, ItemDefinition, bool> wantsQuestItem)
    {
        var loot = new Loot(members);
        if (table.Money is { } money) loot.Money = random.Next(money.Min, money.Max + 1);
        foreach (var entry in table.Items)
        {
            if (!items.TryGetValue(entry.Item, out var item)) continue;
            if (item.Class == ItemClass.Quest)
            {
                foreach (var member in members)
                {
                    if (!wantsQuestItem(member, item) || random.NextSingle() >= entry.Chance) continue;
                    loot.Add(item, random.Next(entry.Min, entry.Max + 1), member);
                }
                continue;
            }
            if (random.NextSingle() >= entry.Chance) continue;
            loot.Add(item, random.Next(entry.Min, entry.Max + 1), looter);
        }
        foreach (var group in table.Groups)
        {
            if (random.NextSingle() >= group.Chance || group.Items.Count == 0) continue;
            if (items.TryGetValue(group.Items[random.Next(group.Items.Count)], out var item)) loot.Add(item, 1, looter);
        }
        return loot;
    }

    private void Add(ItemDefinition item, int count, EntityGuid forPlayer)
    {
        if (Items.Count >= Shared.Net.LootWindow.MaxEntries) return;
        Items.Add(new LootItem((byte)Items.Count, item, count, forPlayer));
    }
}
