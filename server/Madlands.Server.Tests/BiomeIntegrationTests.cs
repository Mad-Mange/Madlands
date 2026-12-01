using Madlands.ClientCore;
using Madlands.Content;
using Madlands.Server.Persistence;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Movement;
using Madlands.Shared.Net;
using Madlands.Shared.Terrain;

namespace Madlands.Server.Tests;

/// <summary>
/// Biomes and travel between maps (docs/Biomes) end to end: two flat maps with the repository's content, joined by travel
/// links both ways, and a real client walking through them.
/// </summary>
public class BiomeIntegrationTests
{
    private const int DiscoveryXp = 300;

    /// <summary>The valley (map 1, spawn at the origin) and the marsh (map 2, spawn at (0, 0) too), joined both ways.</summary>
    private static ContentDatabase TwoMaps()
    {
        LoadedMap Flat(int id, string name) =>
            new(new MapDefinition { Id = id, Name = name, Spawn = new SpawnPoint { X = 0, Z = 0 } }, HeightMap.CreateFlat(-300, -300, 4, 151, 151, 10f));
        var biomes = new[]
        {
            new BiomeDefinition
            {
                Id = "valley", Name = "Valley", MinLevel = 1, MaxLevel = 10, Status = BiomeStatus.Live, Maps = { 1 }, Next = "marsh",
                Links = { new TravelLinkDefinition { Id = "valley_east", Name = "East Road", Map = 1, X = 20, Z = 0, Radius = 4, ToBiome = "marsh", ToMap = 2, ToX = -200, ToZ = 0, ToYawDegrees = 90 } },
            },
            new BiomeDefinition
            {
                Id = "marsh", Name = "Marsh", MinLevel = 10, MaxLevel = 20, Status = BiomeStatus.Live, Maps = { 2 }, DiscoveryXp = DiscoveryXp,
                Links =
                {
                    new TravelLinkDefinition { Id = "marsh_west", Name = "West Road", Map = 2, X = -230, Z = 0, Radius = 4, ToBiome = "valley", ToMap = 1, ToX = 10, ToZ = 0, ToYawDegrees = 270 },
                    new TravelLinkDefinition { Id = "marsh_north", Name = "North Road", Map = 2, X = 0, Z = 100, Radius = 4, ToBiome = "peaks" },
                },
            },
            new BiomeDefinition { Id = "peaks", Name = "Peaks", MinLevel = 90, MaxLevel = 100, Status = BiomeStatus.Planned },
        };
        return TestRealm.CombatContent().WithMaps(new[] { Flat(1, "Valley"), Flat(2, "Marsh") }, biomes);
    }

    private sealed class Traveller : IDisposable
    {
        public Traveller(TestRealm realm, GameClient client)
        {
            Realm = realm;
            Client = client;
            Warlock = new WarlockSession(realm, client);
            client.ExperienceReceived += (amount, _, _) => Xp += amount;
            client.DiscoveriesChanged += id => { if (id.Length > 0) NewBiomes.Add(id); };
            client.EnteredWorld += _ => Arrivals++;
        }

        public TestRealm Realm { get; }
        public GameClient Client { get; }
        public WarlockSession Warlock { get; }
        public int Xp;
        public int Arrivals;
        public List<string> NewBiomes { get; } = new();

        public void Pump(Func<bool> until, int timeoutMs = 15000) => Realm.Pump(new[] { Client }, until, timeoutMs);

        /// <summary>Walks at 5 m/s (steps of 1 m) toward (x, z) until there or until the map changes.</summary>
        public void WalkTo(float x, float z)
        {
            ushort map = Client.MapId;
            var player = Realm.Game.OnlinePlayers.Single();
            for (int i = 0; i < 200 && Client.MapId == map; i++)
            {
                var from = player.Position;
                float dx = x - from.X, dz = z - from.Z, d = MathF.Sqrt(dx * dx + dz * dz);
                if (d < 0.5f) return;
                float step = Math.Min(1f, d);
                var next = new Vec3(from.X + dx / d * step, 10f, from.Z + dz / d * step);
                Client.SendMovement(MovementState.Idle(next, MathUtil.DirectionToYaw(dx, dz)));
                Realm.PumpFor(new[] { Client }, 200);
            }
        }

        public void Dispose() => Client.Dispose();
    }

    [Fact]
    public async Task Walking_through_a_link_changes_maps_both_ways_and_discovery_pays_once()
    {
        var database = new InMemoryGameDatabase();
        await using var realm = await TestRealm.StartAsync(database, TwoMaps(), gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("walker", "Wanderer", WarlockSession.Warlock);
        long saves;
        using (var t = new Traveller(realm, realm.Enter(account, character)))
        {
            var c = t.Client;
            t.Pump(() => c.State == ClientState.InWorld && c.KnownSpells.Count > 0 && c.DiscoveredBiomes.Contains("valley"));
            Assert.Equal("valley", c.CurrentBiome!.Id);
            Assert.Equal(3, c.Data.Biomes.Count);
            Assert.False(c.Data.GetBiome("peaks")!.Live);
            var imp = t.Warlock.SummonImp();

            // East: through the link onto map 2, with the imp; the first visit pays.
            t.WalkTo(25, 0);
            t.Pump(() => c.MapId == 2 && c.State == ClientState.InWorld && t.Warlock.Pet is not null, 10000);
            Assert.True(Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(-200, 0, 0)) < 1f);
            Assert.Equal("marsh", c.CurrentBiome!.Id);
            Assert.Equal(new[] { "valley", "marsh" }, t.NewBiomes); // the valley on entering the world (worth nothing)
            Assert.Equal(DiscoveryXp, t.Xp);
            Assert.Contains("valley", c.DiscoveredBiomes);
            Assert.NotEqual(imp.Guid, t.Warlock.Pet!.Guid); // a new creature on the new map, but the same companion
            t.Pump(() => t.Warlock.PetDistance() < 6f);
            Assert.Equal(1, realm.Game.World.GetInstance(2, 1)!.PlayerCount);
            Assert.Equal(0, realm.Game.World.GetInstance(1, 1)!.Creatures.Count(cr => cr.Companion is not null));

            // The closed road north tells nothing to the server: nothing happens.
            t.Warlock.Command(".tele 0 90");
            t.WalkTo(0, 100);
            t.Realm.PumpFor(new[] { c }, 500);
            Assert.Equal(2, c.MapId);

            // West: back to map 1; east again: no second reward.
            t.Warlock.Command(".tele -220 0");
            t.WalkTo(-232, 0);
            t.Pump(() => c.MapId == 1 && c.State == ClientState.InWorld, 10000);
            Assert.True(Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(10, 0, 0)) < 1f);
            t.WalkTo(25, 0);
            t.Pump(() => c.MapId == 2 && c.State == ClientState.InWorld, 10000);
            Assert.Equal(DiscoveryXp, t.Xp);
            Assert.Equal(2, t.NewBiomes.Count);

            // Travelling saved too: wait for the save of logging out itself.
            saves = realm.Host.Saver.SavedCount;
            c.Disconnect();
            realm.Pump(Array.Empty<GameClient>(), () => realm.Game.World.PlayerCount == 0);
        }
        await WorldIntegrationTests.WaitUntilAsync(() => realm.Host.Saver.SavedCount > saves);
        var record = (await database.FindAccountAsync("walker"))!;
        var saved = (await database.LoadCharacterAsync(record.Id, (long)character.Id))!;
        Assert.Equal((ushort)2, saved.MapId);
        Assert.Equal(new[] { "marsh", "valley" }, saved.Discovered.OrderBy(id => id));

        // Logging in again: on map 2, discoveries kept, nothing paid twice.
        using var again = new Traveller(realm, realm.Enter(account, character));
        var a = again.Client;
        again.Pump(() => a.State == ClientState.InWorld && a.DiscoveredBiomes.Count == 2);
        Assert.Equal(2, a.MapId);
        Assert.Empty(again.NewBiomes);
        Assert.Equal(0, again.Xp);
    }

    [Fact]
    public async Task Death_the_home_stone_and_gm_teleports_work_across_maps()
    {
        await using var realm = await TestRealm.StartAsync(null, TwoMaps(), gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("homer", "Homer");
        using var t = new Traveller(realm, realm.Enter(account, character));
        var c = t.Client;
        t.Pump(() => c.State == ClientState.InWorld && c.Inventory.All.Any(e => e.Value.ItemId == HomeStone.ItemId));

        // A GM teleport to another map.
        t.Warlock.Command(".tele 2 50 60");
        t.Pump(() => c.MapId == 2 && c.State == ClientState.InWorld, 10000);
        Assert.True(Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(50, 0, 60)) < 1f);

        // Dying there: released at that map's graveyard (its spawn point).
        t.Warlock.CommandOn(c.LocalGuid, ".damage 100000");
        t.Pump(() => c.Self.Values.IsDead);
        c.ReleaseSpirit();
        t.Pump(() => !c.Self.Values.IsDead);
        Assert.Equal(2, c.MapId);
        t.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(0, 0, 0)) < 1f);

        // The home stone takes the character home to map 1 (no inn chosen: the start map's spawn point).
        t.Warlock.Command(".tele 2 40 40");
        int arrivals = t.Arrivals;
        var stone = c.Inventory.All.First(e => e.Value.ItemId == HomeStone.ItemId).Key;
        c.UseItem(stone, c.LocalGuid);
        t.Pump(() => c.MapId == 1 && t.Arrivals > arrivals && c.State == ClientState.InWorld, 15000);
        t.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(0, 0, 0)) < 1f);
        Assert.DoesNotContain(t.Warlock.Errors, e => e == ActionError.CantDoThatNow);
    }

    /// <summary>
    /// Rotwood Marsh's first quests on the repository's real maps (docs/zones/rotwood.md): Captain Edda's road from
    /// Mirewatch is turned in to Warden Ysolde in Reedwatch on map 2; Herbalist Brin's three contaminated pools are
    /// explore objectives on map 2 and pay their reward; and her next quest only opens once that one is done.
    /// </summary>
    [Fact]
    public async Task The_road_to_reedwatch_and_the_contaminated_pools_can_be_done()
    {
        var content = ContentLoader.Load(ContentPaths.FindContentRoot(AppContext.BaseDirectory)!);
        await using var realm = await TestRealm.StartAsync(content: content, gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("marsh", "Marshwalker");
        using var t = new Traveller(realm, realm.Enter(account, character));
        var c = t.Client;
        t.Pump(() => c.State == ClientState.InWorld && c.Inventory.All.Any());
        // Level 11: every quest here is open by level, so only the prerequisites decide what is offered.
        t.Warlock.Command(".level 11");
        t.Pump(() => c.Self.Values.Level == 11);

        RemoteEntity Npc(string name)
        {
            RemoteEntity? found = null;
            t.Pump(() => (found = c.World.Entities.FirstOrDefault(e => e.Name == name)) is not null, 10000);
            return found!;
        }
        void Near(ushort map, RemoteEntity npc)
        {
            var p = npc.Movement.Newest.Position;
            t.Warlock.Command(FormattableString.Invariant($".tele {map} {p.X + 2f} {p.Z}"));
            t.Pump(() => Vec3.HorizontalDistance(realm.Game.OnlinePlayers.Single().Position, p) < 4f, 10000);
        }

        // The road: from Captain Edda in Mirewatch (map 1) to Warden Ysolde in Reedwatch (map 2).
        var edda = Npc("Captain Edda Brand");
        Near(1, edda);
        c.Interact(edda.Guid);
        t.Pump(() => c.Gossip.Quests.Any(q => q.QuestId == 31));
        c.AcceptQuest(edda.Guid, 31);
        t.Pump(() => c.Quests.Find(31) is not null);
        t.Warlock.Command(".tele 2 -160 -50");
        t.Pump(() => c.MapId == 2 && c.State == ClientState.InWorld, 15000);
        var ysolde = Npc("Warden Ysolde Marsh");
        Near(2, ysolde);
        c.Interact(ysolde.Guid);
        t.Pump(() => c.Gossip.Quests.Any(q => q.QuestId == 31));
        c.TurnInQuest(ysolde.Guid, 31);
        t.Pump(() => c.Quests.IsCompleted(31));

        // Something in the Water: three pools on map 2, then the satchel; Silk and Venom opens after it.
        var brin = Npc("Herbalist Brin");
        Near(2, brin);
        c.Interact(brin.Guid);
        t.Pump(() => c.Gossip.Quests.Any(q => q.QuestId == 32));
        Assert.DoesNotContain(c.Gossip.Quests, q => q.QuestId == 34);
        c.AcceptQuest(brin.Guid, 32);
        t.Pump(() => c.Quests.Find(32) is not null);
        int pool = 0;
        foreach (var (x, z) in new[] { (-62f, -112f), (-236f, 62f), (28f, -22f) })
        {
            // Explore objectives are checked about once a second: stay until this pool counts.
            t.Warlock.Command(FormattableString.Invariant($".tele {x} {z}"));
            int index = pool++;
            t.Pump(() => c.Quests.Find(32)!.Progress[index] >= 1, 10000);
        }
        Assert.True(c.Quests.Find(32)!.IsComplete);
        Near(2, brin);
        c.Interact(brin.Guid);
        t.Pump(() => c.Gossip.Quests.Any(q => q.QuestId == 32));
        c.TurnInQuest(brin.Guid, 32);
        t.Pump(() => c.Quests.IsCompleted(32) && c.Inventory.Count(1311) == 1);
        c.Interact(brin.Guid);
        t.Pump(() => c.Gossip.Quests.Any(q => q.QuestId == 34));
    }

    /// <summary>
    /// Rotwood Marsh's levels 13-20 on the real map (docs/zones/rotwood.md): Captain Varro in Mirecross sends a character to
    /// Lieutenant Vane at Fenhold, who then offers the troll quests; the Gorging Pit is an explore objective in the Mudgut
    /// Wallows, whose rotshard growths can be gathered for "Crystal in the Stew"; and Barra Tull's fire makes Fenhold a home.
    /// </summary>
    [Fact]
    public async Task The_road_south_to_fenhold_and_the_wallows_can_be_done()
    {
        const uint ForwardCamp = 46, MudgutRaiders = 47, KinOfGutrot = 49, CrystalInTheStew = 50, RotshardCrystal = 3016;
        var content = ContentLoader.Load(ContentPaths.FindContentRoot(AppContext.BaseDirectory)!);
        await using var realm = await TestRealm.StartAsync(content: content, gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("fenhold", "Fenwalker");
        using var t = new Traveller(realm, realm.Enter(account, character));
        var c = t.Client;
        t.Pump(() => c.State == ClientState.InWorld && c.Inventory.All.Any());
        // Level 16, and the wallows' trolls leave a god alone.
        t.Warlock.Command(".level 16");
        t.Pump(() => c.Self.Values.Level == 16);
        t.Warlock.Command(".god");
        var player = realm.Game.OnlinePlayers.Single();

        RemoteEntity Npc(string name)
        {
            RemoteEntity? found = null;
            t.Pump(() => (found = c.World.Entities.FirstOrDefault(e => e.Name == name)) is not null, 10000);
            return found!;
        }
        void Near(RemoteEntity npc)
        {
            var p = npc.Movement.Newest.Position;
            t.Warlock.Command(FormattableString.Invariant($".tele 2 {p.X + 2f} {p.Z}"));
            t.Pump(() => c.MapId == 2 && Vec3.HorizontalDistance(player.Position, p) < 4f, 15000);
        }
        void Offered(RemoteEntity npc, uint quest)
        {
            c.Interact(npc.Guid);
            t.Pump(() => c.Gossip.Quests.Any(q => q.QuestId == quest));
        }

        // Mirecross: Captain Varro's road to the forward camp.
        t.Warlock.Command(".tele 2 150 120");
        t.Pump(() => c.MapId == 2 && c.State == ClientState.InWorld, 15000);
        var varro = Npc("Captain Hale Varro");
        Near(varro);
        Offered(varro, ForwardCamp);
        c.AcceptQuest(varro.Guid, ForwardCamp);
        t.Pump(() => c.Quests.Find(ForwardCamp) is not null);

        // Fenhold: Vane takes it back and offers the Mudgut raiders; Barra's fire becomes home.
        t.Warlock.Command(".tele 200 -40");
        t.Pump(() => Vec3.HorizontalDistance(player.Position, new Vec3(200f, 0f, -40f)) < 4f);
        var vane = Npc("Lieutenant Corra Vane");
        Near(vane);
        Offered(vane, ForwardCamp);
        c.TurnInQuest(vane.Guid, ForwardCamp);
        t.Pump(() => c.Quests.IsCompleted(ForwardCamp));
        Offered(vane, MudgutRaiders);
        var barra = Npc("Barra Tull");
        Near(barra);
        c.Interact(barra.Guid, InteractOption.SetHome);
        t.Pump(() => player.HomeMapId == 2 && Vec3.HorizontalDistance(player.HomePosition, new Vec3(200f, 0f, -30f)) < 20f);

        // The Mudgut Wallows: the Gorging Pit counts, and its growths shine for a character who needs their crystal.
        t.Warlock.Command(".quest add " + KinOfGutrot);
        t.Warlock.Command(".quest add " + CrystalInTheStew);
        t.Pump(() => c.Quests.Find(KinOfGutrot) is not null && c.NeedsItem(RotshardCrystal));
        t.Warlock.Command(".tele 262 -160");
        t.Pump(() => c.Quests.Find(KinOfGutrot)!.IsComplete, 10000);
        RemoteEntity? growth = null;
        t.Pump(() => (growth = c.World.Entities.Where(e => e.IsObject && e.ObjectItem == RotshardCrystal)
                          .OrderBy(e => Vec3.HorizontalDistance(e.Movement.Newest.Position, player.Position)).FirstOrDefault()) is not null);
        Assert.Equal("Rotshard Growth", growth!.Name);
        Near(growth);
        c.Interact(growth.Guid);
        t.Pump(() => c.Inventory.Count(RotshardCrystal) == 1 && c.Quests.Find(CrystalInTheStew)!.Progress[0] == 1);
    }
}
