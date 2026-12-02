using Madlands.ClientCore;
using Madlands.Content;
using Madlands.Server.Persistence;
using Madlands.Server.World;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.Server.Tests;

/// <summary>
/// Items, loot, vendors and quests end to end: a real realm with the repository's content on a flat
/// map, the Mirewatch Post NPCs placed next to the spawn (0, 0), and real clients over UDP.
/// </summary>
public class ItemIntegrationTests
{
    private const int MireCroaker = 1, TrainingDummy = 5, CaptainEdda = 10, OldTamsin = 11, QuartermasterHolt = 12;
    private const uint WornShortsword = 1001, RecruitsTunic = 1101, ReedwalkerBoots = 1202, SlimyLegWraps = 2001, BoneCharm = 3001;
    private const uint Hearthbread = 4001, MinorHealingDraught = 4003, SmallLinenPouch = 5001;
    private const uint CroakerQuest = 1, BoneCharmQuest = 2, TalkQuest = 5, ScoutQuest = 6;
    private const uint PitPonyItem = 6002, PitPonySpell = 514, AttackSpell = 1;
    private const int SmithDagna = 83;
    private const uint CopperOre = 7001, CopperBar = 7002, SmeltCopper = 520, CoppersmithsHammer = 522;
    private const byte Warrior = 1;

    private sealed class Session : IDisposable
    {
        public Session(TestRealm realm, GameClient client)
        {
            Realm = realm;
            Client = client;
            client.ChatReceived += c => Chat.Add(c.Text);
            client.ActionFailed += (e, _) => Errors.Add(e);
            client.SpellFailed += f => CastErrors.Add(f.Result);
            client.ItemReceived += i => Received.Add((i.ItemId, i.Count, i.Source));
            client.QuestProgressed += (q, o, n) => Progress.Add((q, o, n));
            client.QuestCompleted += q => Completed.Add(q.QuestId);
            client.GossipOpened += g => Gossips++;
            client.VendorOpened += v => Vendors++;
        }

        public TestRealm Realm { get; }
        public GameClient Client { get; }
        public List<string> Chat { get; } = new();
        public List<ActionError> Errors { get; } = new();
        public List<CastResult> CastErrors { get; } = new();
        public List<(uint Item, int Count, ReceiveSource Source)> Received { get; } = new();
        public List<(uint Quest, int Objective, int Count)> Progress { get; } = new();
        public List<uint> Completed { get; } = new();
        public int Gossips;
        public int Vendors;

        public void Pump(Func<bool> until, int timeoutMs = 15000) => Realm.Pump(new[] { Client }, until, timeoutMs);

        public RemoteEntity Find(string name)
        {
            RemoteEntity? found = null;
            Pump(() => (found = Client.World.Entities.FirstOrDefault(e => e.Name == name && e.Unit is { Values.IsDead: false })) is not null);
            return found!;
        }

        public void Command(string text)
        {
            int before = Chat.Count;
            Client.SendChat(text);
            Pump(() => Chat.Count > before);
        }

        /// <summary>Spawns one creature 6 m in front of the player and kills it (the player gets the tap).</summary>
        public RemoteEntity SpawnAndKill(int creatureId, string name)
        {
            var before = Client.World.Entities.Where(e => e.Name == name).Select(e => e.Guid).ToHashSet();
            Command($".spawn {creatureId}");
            RemoteEntity? spawned = null;
            Pump(() => (spawned = Client.World.Entities.FirstOrDefault(e => e.Name == name && !before.Contains(e.Guid))) is not null);
            Client.SetTarget(spawned!.Guid);
            Command(".damage 9999");
            Pump(() => spawned.Unit!.Values.IsDead);
            return spawned;
        }

        /// <summary>Waits for the next error of a request.</summary>
        public void ExpectError(ActionError error, Action request)
        {
            int before = Errors.Count;
            request();
            Pump(() => Errors.Count > before);
            Assert.Equal(error, Errors[^1]);
        }

        public int Count(uint itemId) => Client.Inventory.Count(itemId);

        public ItemPos Find(uint itemId) => Client.Inventory.All.First(e => e.Value.ItemId == itemId).Key;

        public void Dispose() => Client.Dispose();
    }

    private static SpawnDefinition At(int creature, float x, float z, float yaw = 180) => new() { Creature = creature, X = x, Z = z, YawDegrees = yaw };

    /// <summary>The post's NPCs within talking range of the spawn.</summary>
    private static readonly SpawnDefinition[] Post =
    {
        At(CaptainEdda, 0, 4), At(OldTamsin, 3, 2), At(QuartermasterHolt, -3, 2),
    };

    private static async Task<(TestRealm Realm, Session Session)> StartAsync(IGameDatabase? database = null, params SpawnDefinition[] extra)
    {
        var realm = await TestRealm.StartAsync(database, TestRealm.CombatContent(Post.Concat(extra).ToArray()), gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("hero", "Hero", Warrior);
        var session = new Session(realm, realm.Enter(account, character));
        session.Pump(() => session.Client.State == ClientState.InWorld && session.Client.Inventory.All.Any());
        return (realm, session);
    }

    [Fact]
    public async Task A_pit_pony_is_ridden_after_its_cast_and_comes_off_for_a_second_use_an_attack_and_combat()
    {
        var (realm, s) = await StartAsync(null, At(TrainingDummy, 0, 2));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 20");
        s.Command($".additem {PitPonyItem}");
        s.Pump(() => s.Count(PitPonyItem) == 1);

        // A cast, then riding until dismissed: 60% faster, and the whistle is never used up.
        c.UseItem(s.Find(PitPonyItem), c.LocalGuid);
        s.Pump(() => c.Self.HasAura(PitPonySpell) && c.Self.Values.SpeedPercent == 160);
        Assert.True(c.Self.Auras.First(a => a.SpellId == PitPonySpell).IsPermanent);
        Assert.Equal(1, s.Count(PitPonyItem));
        c.UseItem(s.Find(PitPonyItem), c.LocalGuid);
        s.Pump(() => !c.Self.HasAura(PitPonySpell) && c.Self.Values.SpeedPercent == 100);

        // Attacking gets you off, and a fight keeps you off.
        c.UseItem(s.Find(PitPonyItem), c.LocalGuid);
        s.Pump(() => c.Self.HasAura(PitPonySpell));
        var dummy = s.Find("Training Dummy");
        c.SetTarget(dummy.Guid);
        c.CastSpell(AttackSpell, dummy.Guid);
        s.Pump(() => !c.Self.HasAura(PitPonySpell) && c.Self.Values.SpeedPercent == 100);
        s.Pump(() => c.Self.Values.Has(UnitFlags.InCombat));
        int errors = s.CastErrors.Count;
        c.UseItem(s.Find(PitPonyItem), c.LocalGuid);
        s.Pump(() => s.CastErrors.Count > errors);
        Assert.Equal(CastResult.InCombat, s.CastErrors[^1]);
    }

    [Fact]
    public async Task A_smith_s_forge_smelts_ore_into_bars_only_at_the_forge_and_with_the_materials()
    {
        var (realm, s) = await StartAsync(null, At(SmithDagna, 2, 1));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        CraftingStation? station = null;
        c.CraftingOpened += st => station = st;
        s.Command(".level 22");
        s.Command($".additem {CopperOre} 5");
        s.Pump(() => s.Count(CopperOre) == 5);

        var dagna = s.Find("Smith Dagna Copperhand");
        c.Interact(dagna.Guid);
        s.Pump(() => s.Gossips > 0);
        Assert.True((c.Gossip.Flags & NpcFlags.Crafter) != 0);
        c.Interact(dagna.Guid, InteractOption.Craft);
        s.Pump(() => station is not null);
        Assert.Contains(SmeltCopper, station!.SpellIds);
        Assert.True(c.Data.TryGetSpell(SmeltCopper, out var smelt) && smelt.IsRecipe && smelt.CreatesItem == CopperBar);
        Assert.Equal(CopperOre, smelt.Reagents.Single().Item);

        // At the forge: two ore make a bar.
        c.CastSpell(SmeltCopper, dagna.Guid);
        s.Pump(() => s.Count(CopperBar) == 1 && s.Count(CopperOre) == 3);
        Assert.Contains(s.Received, r => r.Item == CopperBar && r.Source == ReceiveSource.Created);

        // Not enough bars for a hammer; no recipe without the forge.
        int errors = s.CastErrors.Count;
        c.CastSpell(CoppersmithsHammer, dagna.Guid);
        s.Pump(() => s.CastErrors.Count > errors);
        Assert.Equal(CastResult.MissingReagents, s.CastErrors[^1]);
        errors = s.CastErrors.Count;
        c.CastSpell(SmeltCopper, EntityGuid.Empty);
        s.Pump(() => s.CastErrors.Count > errors);
        Assert.Equal(CastResult.NotKnown, s.CastErrors[^1]);
        s.Command(".tele 25 25");
        s.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(25, 0, 25)) < 1);
        errors = s.CastErrors.Count;
        c.CastSpell(SmeltCopper, dagna.Guid);
        s.Pump(() => s.CastErrors.Count > errors);
        Assert.Equal(CastResult.NotKnown, s.CastErrors[^1]);
        Assert.Equal(3, s.Count(CopperOre));
    }

    [Fact]
    public async Task Home_stone_binds_at_an_inn_returns_without_consumption_and_stays_on_cooldown_after_relogin()
    {
        var database = new InMemoryGameDatabase();
        await using var realm = await TestRealm.StartAsync(database, TestRealm.CombatContent(Post.Concat(new[] { At(13, 2, 1) }).ToArray()), gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("homeward", "Homeward", Warrior);
        using (var s = new Session(realm, realm.Enter(account, character)))
        {
            var c = s.Client;
            s.Pump(() => c.State == ClientState.InWorld && s.Count(HomeStone.ItemId) == 1);
            var inn = s.Find("Marla Fenn");
            var edda = s.Find("Captain Edda Brand");
            s.ExpectError(ActionError.CantInteract, () => c.Interact(edda.Guid, InteractOption.SetHome));
            c.Interact(inn.Guid);
            s.Pump(() => s.Gossips > 0);
            Assert.True((c.Gossip.Flags & NpcFlags.Innkeeper) != 0);
            c.Interact(inn.Guid, InteractOption.SetHome);
            s.Pump(() => s.Chat.Any(line => line.Contains("now your home")));
            var home = c.LocalMovement.Position;
            s.Command(".tele 25 25");
            s.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, home) > 10);
            s.ExpectError(ActionError.TooFarAway, () => c.Interact(inn.Guid, InteractOption.SetHome));
            c.UseItem(s.Find(HomeStone.ItemId), c.LocalGuid);
            s.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, home) < 0.2f && c.TryGetCooldown(HomeStone.SpellId, out _, out _));
            Assert.Equal(1, s.Count(HomeStone.ItemId));
            s.Command(".tele 25 25");
            int errors = s.CastErrors.Count;
            c.UseItem(s.Find(HomeStone.ItemId), c.LocalGuid);
            s.Pump(() => s.CastErrors.Count > errors);
            Assert.Equal(CastResult.OnCooldown, s.CastErrors[^1]);
            Assert.True(Vec3.HorizontalDistance(c.LocalMovement.Position, home) > 10);
            c.Disconnect();
            realm.Pump(Array.Empty<GameClient>(), () => realm.Game.World.PlayerCount == 0);
        }
        await WorldIntegrationTests.WaitUntilAsync(() => realm.Host.Saver.SavedCount >= 1);
        using var again = new Session(realm, realm.Enter(account, character));
        again.Pump(() => again.Client.State == ClientState.InWorld && again.Count(HomeStone.ItemId) == 1 &&
            again.Client.TryGetCooldown(HomeStone.SpellId, out _, out _));
        int before = again.CastErrors.Count;
        again.Client.UseItem(again.Find(HomeStone.ItemId), again.Client.LocalGuid);
        again.Pump(() => again.CastErrors.Count > before);
        Assert.Equal(CastResult.OnCooldown, again.CastErrors[^1]);
        Assert.True(Vec3.HorizontalDistance(again.Client.LocalMovement.Position, new Vec3(25, 0, 25)) < 1);
    }

    [Fact]
    public async Task Another_inn_can_replace_the_home_and_replace_a_lost_stone()
    {
        var (realm, s) = await StartAsync(null, At(13, 2, 1), At(13, 25, 25));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var first = s.Find("Marla Fenn");
        c.Interact(first.Guid, InteractOption.SetHome);
        s.Pump(() => s.Chat.Count(line => line.Contains("now your home")) == 1);
        c.DestroyItem(s.Find(HomeStone.ItemId));
        s.Pump(() => s.Count(HomeStone.ItemId) == 0);
        s.Command(".tele 24 24");
        s.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(24, 0, 24)) < 1);
        RemoteEntity? second = null;
        s.Pump(() => (second = c.World.Entities.FirstOrDefault(e => e.Name == "Marla Fenn" &&
            Vec3.HorizontalDistance(e.Movement.Newest.Position, new Vec3(25, 0, 25)) < 1)) is not null);
        c.Interact(second!.Guid, InteractOption.SetHome);
        s.Pump(() => s.Count(HomeStone.ItemId) == 1 && s.Chat.Count(line => line.Contains("now your home")) == 2);
        var newHome = c.LocalMovement.Position;
        s.Command(".tele -25 -25");
        s.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, newHome) > 10);
        c.UseItem(s.Find(HomeStone.ItemId), c.LocalGuid);
        s.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, newHome) < 0.2f);
    }

    [Fact]
    public async Task Home_stone_cannot_be_used_in_combat_and_does_not_start_its_cooldown()
    {
        var (realm, s) = await StartAsync(null, At(TrainingDummy, 0, 4));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var dummy = s.Find("Training Dummy");
        c.CastSpell(1, dummy.Guid);
        s.Pump(() => c.Self.Values.Has(UnitFlags.InCombat));
        int errors = s.CastErrors.Count;
        c.UseItem(s.Find(HomeStone.ItemId), c.LocalGuid);
        s.Pump(() => s.CastErrors.Count > errors);
        Assert.Equal(CastResult.InCombat, s.CastErrors[^1]);
        Assert.False(c.TryGetCooldown(HomeStone.SpellId, out var remaining, out var duration));
        Assert.Equal(1, s.Count(HomeStone.ItemId));
    }

    [Fact]
    public async Task Glowcaps_are_gathered_only_for_the_quest_and_grow_back()
    {
        const uint GlowcapQuest = 30, Glowcap = 3009;
        // The test arena with Old Tamsin and one patch of glowcaps right in front of the spawn.
        var content = TestRealm.CombatContent(Post);
        var arena = content.Maps[1];
        content = content.WithMaps(new[]
        {
            new LoadedMap(arena.Definition, arena.HeightMap, null, arena.Spawns, new[] { new ObjectSpawnDefinition { Object = 1, X = 0, Z = 2 } }),
        });
        await using var realm = await TestRealm.StartAsync(content: content, gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("picker", "Picker", Warrior);
        using var s = new Session(realm, realm.Enter(account, character));
        var c = s.Client;
        s.Pump(() => c.State == ClientState.InWorld && c.Inventory.All.Any());
        RemoteEntity? patch = null;
        s.Pump(() => (patch = c.World.Entities.FirstOrDefault(e => e.IsObject)) is not null);
        Assert.Equal(("Glowcap Mushrooms", Glowcap), (patch!.Name, patch.ObjectItem));
        Assert.False(c.NeedsItem(Glowcap));

        // Nobody needs them yet.
        s.ExpectError(ActionError.NotNeeded, () => c.Interact(patch.Guid));

        s.Command(".quest add " + GlowcapQuest);
        s.Pump(() => c.NeedsItem(Glowcap));
        c.Interact(patch.Guid);
        s.Pump(() => s.Count(Glowcap) == 1 && s.Progress.Contains((GlowcapQuest, 0, 1)));
        // Picked: gone for everyone until it grows back.
        s.Pump(() => c.World.Entities.All(e => !e.IsObject));
    }

    [Fact]
    public async Task Chests_are_first_come_first_served_and_come_back_elsewhere_in_their_pool()
    {
        // A chest that always holds 7 copper and a loaf, with two places in one pool, both in reach of the spawn.
        var repo = TestRealm.CombatContent();
        var table = new LootTableDefinition
        {
            Id = 900, Name = "Test Chest", Money = new LootMoney { Min = 7, Max = 7 },
            Items = { new LootItemDefinition { Item = Hearthbread } },
        };
        var chestObject = new GameObjectDefinition { Id = 900, Name = "Test Chest", DisplayId = 2, Loot = table.Id, RespawnSeconds = 300 };
        var places = new[]
        {
            new ObjectSpawnDefinition { Object = chestObject.Id, X = -2, Z = 3, Pool = 1 },
            new ObjectSpawnDefinition { Object = chestObject.Id, X = 2, Z = 3, Pool = 1 },
        };
        var arena = repo.Maps[1];
        var content = new ContentDatabase(new[] { new LoadedMap(arena.Definition, arena.HeightMap, null, arena.Spawns, places) },
            repo.Races.Values, repo.Classes.Values, repo.Factions.Values, repo.Spells.Values, repo.Creatures.Values, repo.Levels,
            repo.Items.Values, repo.LootTables.Values.Append(table), repo.Quests.Values, repo.Objects.Values.Append(chestObject));
        await using var realm = await TestRealm.StartAsync(content: content, gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("finder", "Finder", Warrior);
        var (rivalAccount, rivalCharacter) = await realm.NewPlayerAsync("rival", "Rival", Warrior);
        using var s = new Session(realm, realm.Enter(account, character));
        using var r = new Session(realm, realm.Enter(rivalAccount, rivalCharacter));
        var c = s.Client;
        s.Pump(() => c.State == ClientState.InWorld && c.Inventory.All.Any());
        r.Pump(() => r.Client.State == ClientState.InWorld && r.Client.Inventory.All.Any());

        // One place of the pool has the chest.
        RemoteEntity? chest = null;
        s.Pump(() => (chest = c.World.Entities.FirstOrDefault(e => e.IsObject)) is not null);
        r.Pump(() => r.Client.World.Entities.Any(e => e.Guid == chest!.Guid));
        Assert.Equal(("Test Chest", 0u), (chest!.Name, chest.ObjectItem));
        Assert.Single(c.World.Entities, e => e.IsObject);
        var firstPlace = chest.Movement.Newest.Position;

        // The first to open it rolls what is in it; nobody else can look in while it is open.
        c.Interact(chest.Guid);
        s.Pump(() => c.Loot.Corpse == chest.Guid);
        Assert.Equal(7, c.Loot.Money);
        Assert.Equal(Hearthbread, Assert.Single(c.Loot.Items).ItemId);
        r.ExpectError(ActionError.LootBusy, () => r.Client.Interact(chest.Guid));

        // The finder takes the money and leaves the loaf: it is for whoever comes next.
        c.TakeLoot(LootTake.MoneySlot);
        s.Pump(() => c.Inventory.Money == 7 && c.Loot.Money == 0);
        c.CloseLoot();
        realm.PumpFor(new[] { c, r.Client }, 300);
        r.Client.Interact(chest.Guid);
        r.Pump(() => r.Client.Loot.Corpse == chest.Guid);
        Assert.Equal(0, r.Client.Loot.Money);
        int loaves = r.Count(Hearthbread);
        r.Client.TakeLoot(LootTake.AllSlots);
        r.Pump(() => r.Count(Hearthbread) == loaves + 1 && !r.Client.Loot.IsOpen);

        // Emptied, it is gone for everyone, and comes back (a GM respawn instead of five minutes) at the pool's other place.
        r.Pump(() => r.Client.World.Entities.All(e => !e.IsObject));
        s.Pump(() => c.World.Entities.All(e => !e.IsObject));
        s.Command(".respawn");
        RemoteEntity? back = null;
        s.Pump(() => (back = c.World.Entities.FirstOrDefault(e => e.IsObject)) is not null);
        Assert.NotEqual(firstPlace.X, back!.Movement.Newest.Position.X);
    }

    [Fact]
    public async Task New_characters_start_equipped_and_gear_changes_stats_and_looks()
    {
        var (realm, s) = await StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;

        Assert.Equal(WornShortsword, c.Inventory.Equipped(EquipSlot.MainHand).ItemId);
        Assert.Equal(RecruitsTunic, c.Inventory.Equipped(EquipSlot.Chest).ItemId);
        Assert.Equal(4, s.Count(Hearthbread));
        Assert.Equal(c.Data.GetItem(WornShortsword).DisplayId, c.Self.Values.MainHandDisplay);
        s.Pump(() => c.Stats.Stats[(int)StatType.Armor] > 0);
        int armor = c.Stats.Stats[(int)StatType.Armor];
        int maxDamage = c.Stats.MeleeMaxDamage;

        // The tunic is visible to others (the chest is the fourth visible gear slot).
        int chest = System.Array.IndexOf(VisibleGear.Slots, EquipSlot.Chest);
        Assert.Equal(c.Data.GetItem(RecruitsTunic).DisplayId, c.Self.Values.Gear[chest]);
        Assert.NotEqual(0u, c.Self.Values.Gear[chest]);

        // Right-click the tunic: off it goes, into the backpack, and the armor and the look with it.
        c.AutoEquip(ItemPos.Equip(EquipSlot.Chest));
        s.Pump(() => c.Inventory.Equipped(EquipSlot.Chest).IsEmpty && c.Stats.Stats[(int)StatType.Armor] == armor - 10);
        s.Pump(() => c.Self.Values.Gear[chest] == 0);
        Assert.Equal(1, s.Count(RecruitsTunic));

        // Drag the sword into the bags: fists again, and nothing in hand for others to see.
        c.MoveItem(ItemPos.Equip(EquipSlot.MainHand), new ItemPos(ItemPos.Backpack, 10));
        s.Pump(() => c.Self.Values.MainHandDisplay == 0 && c.Stats.MeleeMaxDamage < maxDamage);
        c.AutoEquip(new ItemPos(ItemPos.Backpack, 10));
        s.Pump(() => c.Inventory.Equipped(EquipSlot.MainHand).ItemId == WornShortsword && c.Stats.MeleeMaxDamage == maxDamage);

        // A bag adds room.
        s.Command(".additem " + SmallLinenPouch);
        c.AutoEquip(s.Find(SmallLinenPouch));
        s.Pump(() => c.Inventory.ContainerSize(ItemPos.FirstBag) == 6);
        s.ExpectError(ActionError.CantEquipThere, () => c.AutoEquip(s.Find(Hearthbread)));
    }

    [Fact]
    public async Task Killing_a_creature_lets_its_tapper_loot_money_and_items()
    {
        var (realm, s) = await StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;

        var croaker = s.SpawnAndKill(MireCroaker, "Mire Croaker");
        s.Pump(() => c.IsLootable(croaker.Guid));
        c.OpenLoot(croaker.Guid);
        s.Pump(() => c.Loot.Corpse == croaker.Guid);
        Assert.InRange(c.Loot.Money, 1, 4);
        Assert.DoesNotContain(c.Loot.Items, i => i.ItemId == BoneCharm); // only for players on the quest
        long money = c.Loot.Money;
        int items = c.Loot.Items.Count;

        c.TakeLoot(LootTake.AllSlots);
        s.Pump(() => !c.Loot.IsOpen && !c.IsLootable(croaker.Guid));
        Assert.Equal(money, c.Inventory.Money);
        Assert.Equal(items, s.Received.Count(r => r.Source == ReceiveSource.Loot));

        // Nothing left on the corpse, and the living have no loot.
        s.ExpectError(ActionError.LootNotYours, () => c.OpenLoot(croaker.Guid));
        s.ExpectError(ActionError.CantInteract, () => c.OpenLoot(s.Find("Quartermaster Holt").Guid));
    }

    [Fact]
    public async Task Quest_items_drop_only_while_a_quest_needs_them()
    {
        var (realm, s) = await StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var tamsin = s.Find("Old Tamsin");

        c.Interact(tamsin.Guid);
        s.Pump(() => s.Gossips == 1);
        Assert.Contains(c.Gossip.Quests, q => q.QuestId == BoneCharmQuest && q.Status == QuestGiverStatus.Available);
        c.AcceptQuest(tamsin.Guid, BoneCharmQuest);
        s.Pump(() => c.Quests.Find(BoneCharmQuest) is not null);

        for (int kill = 0; kill < 40 && s.Count(BoneCharm) < 5; kill++)
        {
            var croaker = s.SpawnAndKill(MireCroaker, "Mire Croaker");
            s.Pump(() => c.IsLootable(croaker.Guid));
            c.OpenLoot(croaker.Guid);
            s.Pump(() => c.Loot.Corpse == croaker.Guid);
            c.TakeLoot(LootTake.AllSlots);
            s.Pump(() => !c.Loot.IsOpen);
        }
        Assert.Equal(5, s.Count(BoneCharm));
        s.Pump(() => c.Quests.Find(BoneCharmQuest)!.IsComplete);
        Assert.Contains(s.Progress, p => p.Quest == BoneCharmQuest && p.Count == 5);
        s.Pump(() => c.GetQuestGiverStatus(tamsin.Guid) == QuestGiverStatus.Reward);

        // Enough legs: no more drop.
        var last = s.SpawnAndKill(MireCroaker, "Mire Croaker");
        var corpse = (Creature)realm.Game.World.Instances.Single().Find(last.Guid)!;
        Assert.DoesNotContain(corpse.Loot?.Items ?? new(), i => i.Item.Id == BoneCharm);

        c.TurnInQuest(tamsin.Guid, BoneCharmQuest);
        s.Pump(() => s.Completed.Contains(BoneCharmQuest) && s.Count(Hearthbread) == 4 + 5);
        Assert.Equal(0, s.Count(BoneCharm)); // handed in
        Assert.True(c.Quests.IsCompleted(BoneCharmQuest));
    }

    [Fact]
    public async Task Kill_quest_with_a_reward_choice()
    {
        var (realm, s) = await StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var tamsin = s.Find("Old Tamsin");
        s.Pump(() => c.GetQuestGiverStatus(tamsin.Guid) == QuestGiverStatus.Available);

        c.AcceptQuest(tamsin.Guid, CroakerQuest);
        s.Pump(() => c.Quests.Find(CroakerQuest) is { State: QuestLogState.Active });
        s.ExpectError(ActionError.QuestNotAvailable, () => c.AcceptQuest(tamsin.Guid, CroakerQuest));
        s.ExpectError(ActionError.QuestNotComplete, () => c.TurnInQuest(tamsin.Guid, CroakerQuest, 0));

        for (int i = 0; i < 6; i++) s.SpawnAndKill(MireCroaker, "Mire Croaker");
        s.Pump(() => c.Quests.Find(CroakerQuest)!.IsComplete);
        Assert.Equal(Enumerable.Range(1, 6), s.Progress.Where(p => p.Quest == CroakerQuest).Select(p => p.Count));
        s.Pump(() => c.GetQuestGiverStatus(tamsin.Guid) == QuestGiverStatus.Reward);

        s.ExpectError(ActionError.ChooseReward, () => c.TurnInQuest(tamsin.Guid, CroakerQuest));
        int xpBefore = c.Stats.Xp;
        c.TurnInQuest(tamsin.Guid, CroakerQuest, 1);
        s.Pump(() => s.Completed.Contains(CroakerQuest) && s.Count(ReedwalkerBoots) == 1 && c.Inventory.Money == 25);
        Assert.Null(c.Quests.Find(CroakerQuest));
        s.Pump(() => c.Stats.Xp > xpBefore || c.Self.Values.Level > 1);

        c.Interact(tamsin.Guid);
        s.Pump(() => s.Gossips == 1);
        Assert.DoesNotContain(c.Gossip.Quests, q => q.QuestId == CroakerQuest);
    }

    [Fact]
    public async Task Vendors_buy_and_sell()
    {
        var (realm, s) = await StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var holt = s.Find("Quartermaster Holt");

        c.Interact(holt.Guid);
        s.Pump(() => s.Vendors == 1); // nothing to say: straight to his wares
        Assert.Equal(holt.Guid, c.Vendor.Vendor);
        Assert.Contains(Hearthbread, c.Vendor.ItemIds);
        Assert.Equal(0, s.Gossips);

        s.ExpectError(ActionError.NotEnoughMoney, () => c.BuyItem(holt.Guid, Hearthbread, 5));
        s.Command(".money 1000");
        c.BuyItem(holt.Guid, Hearthbread, 5);
        s.Pump(() => s.Count(Hearthbread) == 9 && c.Inventory.Money == 1000 - 5 * 25);
        s.ExpectError(ActionError.ItemNotFound, () => c.BuyItem(holt.Guid, WornShortsword)); // he does not sell it

        s.Command($".additem {SlimyLegWraps} 3");
        c.SellItem(holt.Guid, s.Find(SlimyLegWraps));
        s.Pump(() => s.Count(SlimyLegWraps) == 0 && c.Inventory.Money == 875 + 3 * 4);
        s.Command($".additem {BoneCharm} 1");
        s.ExpectError(ActionError.CantSellItem, () => c.SellItem(holt.Guid, s.Find(BoneCharm)));
        s.ExpectError(ActionError.ItemNotFound, () => c.SellItem(holt.Guid, ItemPos.Equip(EquipSlot.MainHand)));

        s.Command(".tele 40 40");
        s.ExpectError(ActionError.TooFarAway, () => c.BuyItem(holt.Guid, Hearthbread));
    }

    [Fact]
    public async Task Talk_and_explore_objectives()
    {
        var (realm, s) = await StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var edda = s.Find("Captain Edda Brand");
        var holt = s.Find("Quartermaster Holt");

        c.Interact(edda.Guid);
        s.Pump(() => s.Gossips == 1);
        Assert.Contains("Mirewatch", c.Gossip.Text);
        Assert.DoesNotContain(c.Gossip.Quests, q => q.QuestId == ScoutQuest); // needs "Wolves at Dusk" first
        c.AcceptQuest(edda.Guid, TalkQuest);
        s.Pump(() => c.Quests.Find(TalkQuest) is not null);
        c.Interact(holt.Guid);
        s.Pump(() => c.Quests.Find(TalkQuest)!.IsComplete);
        c.TurnInQuest(edda.Guid, TalkQuest);
        s.Pump(() => s.Count(MinorHealingDraught) == 2);

        // Explore: walk (teleport) into the bandit camp.
        s.Command(".quest add " + ScoutQuest);
        s.Pump(() => c.Quests.Find(ScoutQuest) is not null);
        s.Command(".tele 225 215");
        s.Pump(() => c.Quests.Find(ScoutQuest)!.IsComplete);
        s.Command(".tele 0 1");
        c.TurnInQuest(edda.Guid, ScoutQuest);
        s.Pump(() => s.Completed.Contains(ScoutQuest));
        Assert.False(c.TakeAbandoned(ScoutQuest)); // a turned-in quest leaves the log too, but was not abandoned

        // Abandoning gives the quest back to its giver.
        s.Command(".level 3");
        c.Interact(edda.Guid);
        s.Pump(() => s.Gossips == 2);
        uint any = c.Gossip.Quests.First(q => q.Status == QuestGiverStatus.Available).QuestId;
        c.AcceptQuest(edda.Guid, any);
        s.Pump(() => c.Quests.Find(any) is not null);
        c.AbandonQuest(any);
        s.Pump(() => c.Quests.Find(any) is null && !c.Quests.IsCompleted(any));
        Assert.True(c.TakeAbandoned(any));
        Assert.False(c.TakeAbandoned(any));
    }

    [Fact]
    public async Task Eating_takes_one_bread_and_is_not_allowed_in_combat()
    {
        var (realm, s) = await StartAsync(extra: At(TrainingDummy, 0, 7));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;

        c.UseItem(s.Find(Hearthbread), c.LocalGuid);
        s.Pump(() => s.Count(Hearthbread) == 3 && c.Self.HasAura(500));

        var dummy = s.Find("Training Dummy");
        c.SetTarget(dummy.Guid);
        s.Command(".damage 1");
        s.Pump(() => c.Self.Values.Has(UnitFlags.InCombat) && !c.Self.HasAura(500)); // fighting ends the meal
        s.Realm.PumpFor(new[] { c }, 1100); // the meal's global cooldown
        c.UseItem(s.Find(Hearthbread), c.LocalGuid);
        s.Pump(() => s.CastErrors.Contains(CastResult.InCombat));
        Assert.Equal(3, s.Count(Hearthbread));

        s.Command($".additem {SlimyLegWraps}");
        s.ExpectError(ActionError.NotUsable, () => c.UseItem(s.Find(SlimyLegWraps), c.LocalGuid));
        s.ExpectError(ActionError.ItemNotFound, () => c.UseItem(ItemPos.Equip(EquipSlot.MainHand), c.LocalGuid));
    }

    [Fact]
    public async Task A_tonic_does_not_keep_its_drinker_in_combat()
    {
        // Bogroot Tonic heals every 5 s for 10 min, exactly the combat timeout: its ticks must not renew the
        // drinker's own combat after a fight, or bread cannot be eaten until the tonic runs out.
        const uint BogrootTonic = 4010, BogrootTonicAura = 507, MealAura = 500;
        var (realm, s) = await StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 3");
        s.Command($".additem {BogrootTonic}");
        s.Pump(() => s.Count(BogrootTonic) == 1);
        c.UseItem(s.Find(BogrootTonic), c.LocalGuid);
        s.Pump(() => c.Self.HasAura(BogrootTonicAura));

        s.SpawnAndKill(MireCroaker, "Mire Croaker");
        s.Pump(() => c.Self.Values.Has(UnitFlags.InCombat));
        s.Pump(() => !c.Self.Values.Has(UnitFlags.InCombat), 12000);
        Assert.True(c.Self.HasAura(BogrootTonicAura));
        c.UseItem(s.Find(Hearthbread), c.LocalGuid);
        s.Pump(() => c.Self.HasAura(MealAura));
    }

    [Fact]
    public async Task Items_money_and_quests_survive_relogging()
    {
        var database = new InMemoryGameDatabase();
        var realm = await TestRealm.StartAsync(database, TestRealm.CombatContent(Post), gmAll: true);
        await using var _ = realm;
        var (account, character) = await realm.NewPlayerAsync("keeper", "Keeper", Warrior);
        using (var s = new Session(realm, realm.Enter(account, character)))
        {
            s.Pump(() => s.Client.State == ClientState.InWorld && s.Client.Inventory.All.Any());
            var tamsin = s.Find("Old Tamsin");
            s.Client.AcceptQuest(tamsin.Guid, CroakerQuest);
            s.Pump(() => s.Client.Quests.Find(CroakerQuest) is not null);
            s.SpawnAndKill(MireCroaker, "Mire Croaker");
            s.SpawnAndKill(MireCroaker, "Mire Croaker");
            s.Pump(() => s.Client.Quests.Find(CroakerQuest)!.Progress[0] == 2);
            s.Command(".money 777");
            s.Command(".additem " + SmallLinenPouch);
            s.Client.AutoEquip(s.Find(SmallLinenPouch));
            s.Pump(() => s.Client.Inventory.ContainerSize(ItemPos.FirstBag) == 6);
            s.Client.MoveItem(s.Find(Hearthbread), new ItemPos(ItemPos.FirstBag, 3));
            s.Pump(() => s.Client.Inventory.Get(new ItemPos(ItemPos.FirstBag, 3)).ItemId == Hearthbread);
            s.Client.Disconnect();
            realm.Pump(Array.Empty<GameClient>(), () => realm.Game.World.PlayerCount == 0);
        }
        await WorldIntegrationTests.WaitUntilAsync(() => realm.Host.Saver.SavedCount >= 1);

        using var again = new Session(realm, realm.Enter(account, character));
        var c = again.Client;
        again.Pump(() => c.State == ClientState.InWorld && c.Inventory.All.Any() && c.Quests.Active.Count == 1);
        Assert.Equal(777, c.Inventory.Money);
        Assert.Equal(2, c.Quests.Find(CroakerQuest)!.Progress[0]);
        Assert.Equal(6, c.Inventory.ContainerSize(ItemPos.FirstBag));
        Assert.Equal(new ClientItem { ItemId = Hearthbread, Count = 4 }, c.Inventory.Get(new ItemPos(ItemPos.FirstBag, 3)));
        Assert.Equal(4, again.Count(Hearthbread)); // the starting kit came only once
        Assert.Equal(WornShortsword, c.Inventory.Equipped(EquipSlot.MainHand).ItemId);
    }
}
