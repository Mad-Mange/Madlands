using Madlands.Server.World;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.Server.Items;

/// <summary>
/// Loot of corpses and chests for one map instance (ADR 0010). A creature's loot is rolled when it dies, for the
/// players the kill rewarded: the tapper, or its group's members near the kill (docs/Social; see <see cref="Loot"/>
/// for who gets what). Each sees the corpse sparkle while it holds something for them, opens it in range (one player
/// at a time) and takes the money and items one by one or all at once. A chest is first come, first served: its loot is rolled when
/// someone first opens it, anyone may take what is left (one player at a time), and once it is empty it
/// disappears and comes back later, at another place of its pool.
/// </summary>
public sealed class LootSystem
{
    /// <summary>A corpse with loot stays at least this long.</summary>
    public const long LootCorpseMs = 90_000;
    /// <summary>A looted corpse disappears this soon (unless its normal time is later).</summary>
    public const long EmptiedCorpseMs = 3_000;
    /// <summary>A chest that was opened but not emptied disappears this long after it was first opened.</summary>
    public const long OpenedChestMs = 120_000;

    private readonly MapInstance _map;
    private readonly LootWindow _windowMsg = new();
    private readonly LootableUpdate _lootableMsg = new();
    private readonly List<Player> _closeScratch = new();
    private readonly List<Player> _shareScratch = new();
    /// <summary>Chests that were opened and still hold something.</summary>
    private readonly List<WorldObject> _openedChests = new();

    public LootSystem(MapInstance map)
    {
        _map = map;
    }

    /// <summary>
    /// Rolls the creature's loot for the players the kill rewarded (<paramref name="winners"/>: the tapper, or its group's
    /// members near the kill), the items for the one whose turn it is, and tells each who gets something.
    /// </summary>
    public void OnCreatureKilled(Creature creature, IReadOnlyList<Player> winners, long now)
    {
        creature.Loot = null;
        if (winners.Count == 0 || creature.Template.Loot == 0 || !_map.Content.LootTables.TryGetValue(creature.Template.Loot, out var table)) return;
        var looter = winners.Count == 1 || winners[0].Group is not { } group ? winners[0] : group.NextLooter(winners);
        var members = new EntityGuid[winners.Count];
        for (int i = 0; i < winners.Count; i++) members[i] = winners[i].Guid;
        var loot = Loot.Roll(table, _map.Content.Items, _map.Random, members, looter.Guid, (member, item) =>
            _map.Find(member) is Player p && _map.Quests.NeedsItem(p, item.Id));
        if (loot.IsEmpty) return;
        creature.Loot = loot;
        creature.DespawnAtMs = Math.Max(creature.DespawnAtMs, now + LootCorpseMs);
        foreach (var winner in winners)
            if (loot.HasAnythingFor(winner.Guid)) SendLootable(winner, creature, true);
    }

    /// <summary>A corpse came into a player's view: show the sparkle again if it holds something for them.</summary>
    public void OnCorpseSeen(Player observer, Creature creature)
    {
        if (creature.Loot is { } loot && loot.HasAnythingFor(observer.Guid)) SendLootable(observer, creature, true);
    }

    /// <summary>The corpse or chest is leaving the map: close its loot window.</summary>
    public void OnSourceRemoved(ILootSource source)
    {
        if (source.Looter is { } looter) Close(looter, notify: true);
        source.Loot = null;
        if (source is WorldObject chest) _openedChests.Remove(chest);
    }

    /// <summary>The player asks to open a corpse (or a chest) by its guid.</summary>
    public void Open(Player player, EntityGuid guid)
    {
        if (_map.Find(guid) is WorldObject chest)
        {
            OpenChest(player, chest);
            return;
        }
        if (player.Looting is not null) Close(player, notify: false);
        var creature = _map.FindInteractable(player, guid, out var error, corpse: true);
        if (creature is null)
        {
            _map.Items.Fail(player, error);
            return;
        }
        if (creature.Loot is not { } loot || !loot.HasAnythingFor(player.Guid))
        {
            _map.Items.Fail(player, ActionError.LootNotYours);
            return;
        }
        // Group members take turns at a shared corpse (a second window would show the same money twice).
        if (creature.Looter is { } other && other != player)
        {
            _map.Items.Fail(player, ActionError.LootBusy);
            return;
        }
        Show(player, creature, loot);
    }

    /// <summary>Right-click on a chest: the first opener rolls its loot; later ones see what is left.</summary>
    public void OpenChest(Player player, WorldObject chest)
    {
        if (player.Looting is not null) Close(player, notify: false);
        if (!chest.Template.IsChest || chest.Map != _map || player.IsDead)
        {
            _map.Items.Fail(player, ActionError.CantInteract);
            return;
        }
        if (Vec3.Distance(player.Position, chest.Position) > GameConstants.InteractRange + MapInstance.InteractLeeway)
        {
            _map.Items.Fail(player, ActionError.TooFarAway);
            return;
        }
        if (chest.Looter is { } other && other != player)
        {
            _map.Items.Fail(player, ActionError.LootBusy);
            return;
        }
        var loot = chest.Loot;
        if (loot is null)
        {
            if (!_map.Content.LootTables.TryGetValue(chest.Template.Loot, out var table))
            {
                _map.Items.Fail(player, ActionError.CantInteract);
                return;
            }
            // Chest tables hold no quest items (content validation), so nothing depends on who opens it first.
            loot = chest.Loot = Loot.Roll(table, _map.Content.Items, _map.Random, Array.Empty<EntityGuid>(), EntityGuid.Empty, (_, _) => false);
            chest.OpenedAtMs = _map.NowMs;
            _openedChests.Add(chest);
        }
        if (loot.IsEmpty)
        {
            _map.Gathered(chest, _map.NowMs);
            return;
        }
        Show(player, chest, loot);
    }

    public void Take(Player player, byte slot)
    {
        if (player.Looting is not { Loot: { } loot } source) return;
        if (Vec3.Distance(player.Position, source.Position) > GameConstants.InteractRange + MapInstance.InteractLeeway || player.IsDead)
        {
            Close(player, notify: true);
            _map.Items.Fail(player, ActionError.TooFarAway);
            return;
        }

        bool changed = false;
        if ((slot == LootTake.MoneySlot || slot == LootTake.AllSlots) && loot.Money > 0 && loot.IsMember(player.Guid))
        {
            ShareMoney(player, source, loot);
            changed = true;
        }
        for (int i = 0; i < loot.Items.Count; i++)
        {
            var entry = loot.Items[i];
            if (slot != LootTake.AllSlots && entry.Slot != slot) continue;
            if (!loot.CanTake(player.Guid, entry)) continue;
            if (player.Inventory.SpaceFor(entry.Item) < entry.Count)
            {
                _map.Items.Fail(player, ActionError.InventoryFull);
                break;
            }
            _map.Items.Give(player, entry.Item, entry.Count, ReceiveSource.Loot);
            loot.Items.RemoveAt(i--);
            changed = true;
        }
        if (!changed) return;
        _map.Items.Flush(player);

        if (!loot.IsEmpty)
        {
            if (loot.HasAnythingFor(player.Guid))
            {
                SendWindow(player, source, loot);
                return;
            }
            // The rest is for other members: this player is done with the corpse.
            Close(player, notify: true);
            if (source is Creature done) SendLootable(player, done, false);
            return;
        }
        source.Loot = null;
        Close(player, notify: true);
        if (source is Creature creature)
        {
            creature.DespawnAtMs = Math.Min(creature.DespawnAtMs,
                Math.Max(_map.NowMs + EmptiedCorpseMs, creature.DiedAtMs + creature.Template.CorpseSeconds * 1000L));
            SendLootable(player, creature, false);
        }
        else if (source is WorldObject chest)
        {
            _map.Gathered(chest, _map.NowMs);
        }
    }

    /// <summary>Closes the player's loot window; with <paramref name="notify"/> the client is told (the server closed it).</summary>
    public void Close(Player player, bool notify)
    {
        if (player.Looting is not { } source) return;
        player.Looting = null;
        if (source.Looter == player) source.Looter = null;
        if (!notify) return;
        _windowMsg.Corpse = source.Guid;
        _windowMsg.Open = false;
        _windowMsg.Money = 0;
        _windowMsg.Entries.Clear();
        _map.Send(player, _windowMsg);
    }

    /// <summary>Closes loot windows whose looter walked away or died, and takes away chests left open too long.</summary>
    public void Update()
    {
        _closeScratch.Clear();
        foreach (var player in _map.Players)
        {
            if (player.Looting is not { } source) continue;
            if (player.IsDead || source.Map != _map ||
                Vec3.Distance(player.Position, source.Position) > GameConstants.InteractRange + MapInstance.InteractLeeway)
                _closeScratch.Add(player);
        }
        foreach (var player in _closeScratch) Close(player, notify: true);

        for (int i = _openedChests.Count - 1; i >= 0; i--)
        {
            var chest = _openedChests[i];
            if (_map.NowMs - chest.OpenedAtMs < OpenedChestMs) continue;
            _openedChests.RemoveAt(i);
            if (chest.Map == _map) _map.Gathered(chest, _map.NowMs);
        }
    }

    private void Show(Player player, ILootSource source, Loot loot)
    {
        player.Looting = source;
        source.Looter = player;
        SendWindow(player, source, loot);
    }

    /// <summary>
    /// The money of a kill is split evenly among its members still on the map near the corpse (the one who takes it
    /// gets what does not divide); alone, or from a chest, it all goes to the taker.
    /// </summary>
    private void ShareMoney(Player taker, ILootSource source, Loot loot)
    {
        _shareScratch.Clear();
        foreach (var guid in loot.Members)
            if (guid != taker.Guid && _map.Find(guid) is Player member &&
                Vec3.Distance(member.Position, source.Position) <= GameConstants.GroupShareRange)
                _shareScratch.Add(member);
        long share = loot.Money / (_shareScratch.Count + 1);
        foreach (var member in _shareScratch)
        {
            if (share <= 0) break;
            _map.Items.GiveMoney(member, share, ReceiveSource.Loot);
        }
        _map.Items.GiveMoney(taker, loot.Money - share * _shareScratch.Count, ReceiveSource.Loot);
        loot.Money = 0;
    }

    private void SendWindow(Player player, ILootSource source, Loot loot)
    {
        _windowMsg.Corpse = source.Guid;
        _windowMsg.Open = true;
        _windowMsg.Money = loot.IsMember(player.Guid) ? loot.Money : 0;
        _windowMsg.Entries.Clear();
        foreach (var item in loot.Items)
            if (loot.CanTake(player.Guid, item))
                _windowMsg.Entries.Add(new LootEntry { Slot = item.Slot, ItemId = item.Item.Id, Count = (ushort)item.Count });
        _map.Send(player, _windowMsg);
    }

    private void SendLootable(Player player, Creature creature, bool lootable)
    {
        _lootableMsg.Corpse = creature.Guid;
        _lootableMsg.Lootable = lootable;
        _map.Send(player, _lootableMsg);
    }
}
