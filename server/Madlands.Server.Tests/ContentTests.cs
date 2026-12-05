using Madlands.Content;
using Madlands.Server.Combat;
using Madlands.Server.Quests;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Terrain;

namespace Madlands.Server.Tests;

public class ContentLoaderTests
{
    /// <summary>A small but complete content folder; tests then break one thing at a time.</summary>
    private static DirectoryInfo WriteMinimalContent()
    {
        var root = Directory.CreateTempSubdirectory("madlands-content-");
        var map = Directory.CreateDirectory(Path.Combine(root.FullName, "maps", "0001"));
        File.WriteAllText(Path.Combine(map.FullName, "map.json"),
            """{ "id": 1, "name": "Good", "spawns": "spawns.json", "spawn": { "x": 5, "z": 5 } }""");
        HeightMap.CreateFlat(0, 0, 1, 11, 11, 3f).Save(Path.Combine(map.FullName, "height.bin"));
        File.WriteAllText(Path.Combine(map.FullName, "spawns.json"), """{ "spawns": [ { "creature": 1, "x": 2, "z": 2, "wanderRadius": 3 } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "races.json"), """{ "races": [ { "id": 1, "name": "Human", "startMap": 1, "faction": 1 } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "classes.json"),
            """{ "classes": [ { "id": 1, "name": "Warrior", "powerType": "rage", "baseStats": { "stamina": 20 }, "spells": [ { "spell": 1, "level": 1 } ] } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "factions.json"),
            """{ "factions": [ { "id": 1, "name": "Players", "hostile": [2] }, { "id": 2, "name": "Monsters" } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "spells.json"),
            """{ "spells": [ { "id": 1, "name": "Attack", "flags": ["autoAttack"], "gcdMs": 0 } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "creatures.json"),
            """{ "creatures": [ { "id": 1, "name": "Wolf", "displayId": 102, "faction": 2, "aggroRadius": 10, "loot": 1 } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "levels.json"), """{ "maxLevel": 3, "xpToNextLevel": [100, 200] }""");
        File.WriteAllText(Path.Combine(root.FullName, "items.json"),
            """{ "items": [ { "id": 1, "name": "Pelt", "class": "junk", "sellPrice": 1, "stackSize": 5 } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "loot.json"),
            """{ "lootTables": [ { "id": 1, "name": "Wolf", "money": { "min": 1, "max": 3 }, "items": [ { "item": 1, "chance": 0.5 } ] } ] }""");
        File.WriteAllText(Path.Combine(root.FullName, "quests.json"), """
            { "quests": [ { "id": 1, "title": "Hunt", "giver": 1, "ender": 1, "details": "d", "summary": "s", "completion": "c",
                            "objectives": [ { "type": "kill", "creature": 1, "count": 2 } ], "rewards": { "xp": 10, "items": [ { "item": 1 } ] } } ] }
            """);
        return root;
    }

    [Fact]
    public void Loads_complete_content()
    {
        var root = WriteMinimalContent();
        try
        {
            var db = ContentLoader.Load(root.FullName);
            Assert.Equal(new Vec3(5, 3, 5), db.Maps[1].SpawnPosition);
            Assert.Equal("Human", db.Races[1].Name);
            Assert.Equal(PowerType.Rage, db.Classes[1].PowerType);
            Assert.True(db.Spells[1].Has(SpellFlags.AutoAttack));
            Assert.Equal(1, db.Maps[1].Spawns.Single().Creature);
            Assert.Equal(Reaction.Hostile, db.FactionTable.GetReaction(1, 2));
            Assert.Equal(Reaction.Hostile, db.FactionTable.GetReaction(2, 1));
            Assert.Equal(200, db.Levels.XpToNext(2));
            Assert.Equal(0, db.Levels.XpToNext(3));
            Assert.Equal(0, db.Maps[1].Collision.TriangleCount);
            Assert.Equal("Pelt", db.Items[1].Name);
            Assert.Equal(1u, db.LootTables[1].Items.Single().Item);
            Assert.Equal(db.Quests[1], db.QuestsGivenBy(1).Single());
            Assert.Equal(db.Quests[1], db.QuestsEndedBy(1).Single());
            Assert.Equal(NpcFlags.QuestGiver, db.NpcFlagsOf(db.Creatures[1]));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    /// <summary>Adds map 2 to the minimal content and two live biomes joined both ways, plus a planned one.</summary>
    private static void WriteBiomes(DirectoryInfo root, string? biomes = null)
    {
        var map = Directory.CreateDirectory(Path.Combine(root.FullName, "maps", "0002"));
        File.WriteAllText(Path.Combine(map.FullName, "map.json"), """{ "id": 2, "name": "Marsh", "spawn": { "x": 5, "z": 5 } }""");
        HeightMap.CreateFlat(0, 0, 1, 41, 41, 3f).Save(Path.Combine(map.FullName, "height.bin"));
        File.WriteAllText(Path.Combine(root.FullName, "levels.json"), """{ "maxLevel": 20, "xpToNextLevel": [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1] }""");
        File.WriteAllText(Path.Combine(root.FullName, "biomes.json"), biomes ?? """
            { "biomes": [
              { "id": "valley", "name": "Valley", "minLevel": 1, "maxLevel": 10, "status": "live", "maps": [1], "next": "marsh",
                "hubs": [ { "name": "Village", "map": 1, "x": 5, "z": 5 } ],
                "links": [ { "id": "valley_east", "name": "East Road", "map": 1, "x": 9, "z": 5, "radius": 1, "toBiome": "marsh", "toMap": 2, "toX": 5, "toZ": 20 } ] },
              { "id": "marsh", "name": "Marsh", "minLevel": 10, "maxLevel": 20, "status": "live", "maps": [2], "next": "peaks", "discoveryXp": 250,
                "links": [ { "id": "marsh_west", "name": "West Road", "map": 2, "x": 1, "z": 20, "radius": 1, "toBiome": "valley", "toMap": 1, "toX": 4, "toZ": 5 },
                           { "id": "marsh_north", "name": "North Road", "map": 2, "x": 20, "z": 39, "radius": 1, "toBiome": "peaks" } ] },
              { "id": "peaks", "name": "Peaks", "minLevel": 90, "maxLevel": 100, "status": "planned" }
            ] }
            """);
    }

    [Fact]
    public void Loads_biomes_and_their_travel_links()
    {
        var root = WriteMinimalContent();
        try
        {
            WriteBiomes(root);
            var db = ContentLoader.Load(root.FullName);
            Assert.Equal(new[] { "valley", "marsh", "peaks" }, db.Biomes.Select(b => b.Id));
            Assert.Equal("marsh", db.BiomeOfMap(2)!.Id);
            Assert.Null(db.BiomeOfMap(3));
            var east = Assert.Single(db.LinksOnMap(1));
            Assert.Equal((2, 5f, 20f), (east.ToMap, east.ToX, east.ToZ));
            Assert.Equal(2, db.LinksOnMap(2).Count);
            Assert.False(db.FindBiome("peaks")!.IsLive);
            Assert.Equal(250, db.FindBiome("marsh")!.DiscoveryXp);
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Reports_biome_errors()
    {
        var root = WriteMinimalContent();
        try
        {
            WriteBiomes(root, """
                { "biomes": [
                  { "id": "valley", "name": "Valley", "minLevel": 1, "maxLevel": 10, "status": "live", "maps": [1], "next": "nowhere",
                    "links": [ { "id": "valley_east", "name": "East Road", "map": 1, "x": 9, "z": 5, "radius": 1, "toBiome": "marsh", "toMap": 2, "toX": 1.5, "toZ": 20 },
                               { "id": "valley_east", "name": "Twin", "map": 1, "x": 50, "z": 5, "toBiome": "ghost" } ] },
                  { "id": "marsh", "name": "Marsh", "minLevel": 10, "maxLevel": 25, "status": "live", "maps": [2, 1, 7],
                    "links": [ { "id": "marsh_north", "name": "North Road", "map": 2, "x": 1, "z": 20, "radius": 1, "toBiome": "peaks", "toMap": 2 } ] },
                  { "id": "Bad Id", "name": "", "minLevel": 50, "maxLevel": 40, "status": "planned", "maps": [3] },
                  { "id": "peaks", "name": "Peaks", "minLevel": 90, "maxLevel": 101, "status": "planned" },
                  { "id": "peaks", "name": "Again", "minLevel": 1, "maxLevel": 1, "status": "planned" }
                ] }
                """);
            var ex = Assert.Throws<ContentException>(() => ContentLoader.Load(root.FullName));
            Assert.Contains(ex.Errors, e => e.Contains("biome id 'Bad Id'"));
            Assert.Contains(ex.Errors, e => e.Contains("'peaks' is listed twice"));
            Assert.Contains(ex.Errors, e => e.Contains("levels 50-40"));
            Assert.Contains(ex.Errors, e => e.Contains("levels 90-101"));
            Assert.Contains(ex.Errors, e => e.Contains("past the level cap 20"));
            Assert.Contains(ex.Errors, e => e.Contains("map 1 already belongs to biome 'valley'"));
            Assert.Contains(ex.Errors, e => e.Contains("map 7 does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("is planned: it may not list maps"));
            Assert.Contains(ex.Errors, e => e.Contains("leads on to unknown biome 'nowhere'"));
            Assert.Contains(ex.Errors, e => e.Contains("'valley_east' of biome 'valley': the id is used twice"));
            Assert.Contains(ex.Errors, e => e.Contains("leads to unknown biome 'ghost'"));
            Assert.Contains(ex.Errors, e => e.Contains("starts off the biome's maps"));
            Assert.Contains(ex.Errors, e => e.Contains("arrives inside link 'marsh_north'"));
            Assert.Contains(ex.Errors, e => e.Contains("a closed road), so it may not name a map"));
            Assert.Contains(ex.Errors, e => e.Contains("live biome 'marsh' has no way back to 'valley'"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Reports_all_errors_at_once()
    {
        var root = WriteMinimalContent();
        try
        {
            var bad = Directory.CreateDirectory(Path.Combine(root.FullName, "maps", "0002"));
            File.WriteAllText(Path.Combine(bad.FullName, "map.json"), """{ "id": 1, "name": "", "spawn": { "x": 0, "z": 0 } }""");
            File.WriteAllText(Path.Combine(root.FullName, "races.json"), """{ "races": [ { "id": 1, "name": "Human", "startMap": 9 }, { "id": 1, "name": "Dupe", "startMap": 1, "faction": 7, "displayId": 0 } ] }""");
            File.Delete(Path.Combine(root.FullName, "classes.json"));
            File.WriteAllText(Path.Combine(root.FullName, "spells.json"), """
                { "spells": [
                  { "id": 1, "name": "Attack", "target": "self", "flags": ["autoAttack"] },
                  { "id": 2, "name": "Broken", "effects": [ { "type": "applyAura" } ] },
                  { "id": 3, "name": "Costly", "cost": 10, "effects": [ { "type": "schoolDamage", "min": 5, "max": 1 } ] },
                  { "id": 4, "name": "Battle Pony", "target": "self", "effects": [ { "type": "applyAura" } ],
                    "aura": { "durationMs": 0, "displayId": 193, "effects": [ { "type": "mount" } ] } },
                  { "id": 5, "name": "Endless", "target": "self", "effects": [ { "type": "applyAura" } ],
                    "aura": { "durationMs": 0, "effects": [ { "type": "modSpeed", "amount": 10 } ] } },
                  { "id": 6, "name": "Make Nothing", "target": "self", "effects": [ { "type": "createItem", "item": 999 } ],
                    "reagents": [ { "item": 998, "count": 0 } ] },
                  { "id": 7, "name": "Pockets", "target": "self", "reagents": [ { "item": 998 } ], "effects": [ { "type": "heal", "min": 1, "max": 2 } ] }
                ] }
                """);
            File.WriteAllText(Path.Combine(root.FullName, "creatures.json"),
                """{ "creatures": [ { "id": 1, "name": "Wolf", "displayId": 102, "faction": 99, "spells": [ { "spell": 404 } ], "crafts": [3] } ] }""");
            File.WriteAllText(Path.Combine(root.FullName, "maps", "0001", "spawns.json"), """{ "spawns": [ { "creature": 5, "x": 2, "z": 2 } ] }""");
            File.WriteAllText(Path.Combine(root.FullName, "levels.json"), """{ "maxLevel": 3, "xpToNextLevel": [100] }""");

            var ex = Assert.Throws<ContentException>(() => ContentLoader.Load(root.FullName));
            Assert.Contains(ex.Errors, e => e.Contains("already used"));
            Assert.Contains(ex.Errors, e => e.Contains("name is required"));
            Assert.Contains(ex.Errors, e => e.Contains("height map"));
            Assert.Contains(ex.Errors, e => e.Contains("map 9, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("id 1 is used twice"));
            Assert.Contains(ex.Errors, e => e.Contains("faction 7, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("needs a displayId"));
            Assert.Contains(ex.Errors, e => e.Contains("classes.json"));
            Assert.Contains(ex.Errors, e => e.Contains("autoAttack spell targets an enemy"));
            Assert.Contains(ex.Errors, e => e.Contains("applyAura needs an aura"));
            Assert.Contains(ex.Errors, e => e.Contains("spell 4 'Battle Pony'") && e.Contains("a mount aura has durationMs 0 and breakOnCombat"));
            Assert.Contains(ex.Errors, e => e.Contains("spell 5 'Endless'") && e.Contains("aura durationMs must be positive"));
            Assert.Contains(ex.Errors, e => e.Contains("spell 6 'Make Nothing' makes item 999, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("spell 6 'Make Nothing' uses reagent item 998, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("spell 6 'Make Nothing': reagent counts are 1..1000"));
            Assert.Contains(ex.Errors, e => e.Contains("spell 7 'Pockets': only recipes (createItem) use reagents"));
            Assert.Contains(ex.Errors, e => e.Contains("crafts spell 3, which is not a recipe"));
            Assert.Contains(ex.Errors, e => e.Contains("a cost needs a powerType"));
            Assert.Contains(ex.Errors, e => e.Contains("0 <= min <= max"));
            Assert.Contains(ex.Errors, e => e.Contains("faction 99, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("spell 404, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("creature 5, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("xpToNextLevel needs 2 entries"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Reports_item_loot_and_quest_errors()
    {
        var root = WriteMinimalContent();
        try
        {
            File.WriteAllText(Path.Combine(root.FullName, "items.json"), """
                { "items": [
                  { "id": 1, "name": "Pelt", "class": "junk", "stackSize": 5 },
                  { "id": 2, "name": "Sword", "class": "weapon", "slot": "mainHand", "stackSize": 3 },
                  { "id": 3, "name": "Shield", "class": "armor", "slot": "offHand", "kind": "sword", "weapon": { "minDamage": 1, "maxDamage": 2 } },
                  { "id": 4, "name": "Sack", "class": "container", "slot": "bag", "bagSlots": 99 },
                  { "id": 5, "name": "Relic", "class": "quest", "sellPrice": 10 },
                  { "id": 6, "name": "Potion", "class": "consumable", "useSpell": 77 },
                  { "id": 7, "name": "Door", "class": "armor", "slot": "chest", "kind": "shield" },
                  { "id": 8, "name": "Wooden Horse", "class": "mount", "stackSize": 2 }
                ] }
                """);
            File.WriteAllText(Path.Combine(root.FullName, "loot.json"), """
                { "lootTables": [ { "id": 1, "name": "Wolf", "money": { "min": 5, "max": 1 },
                                    "items": [ { "item": 9, "chance": 0.5 }, { "item": 1, "chance": 2, "max": 9 } ],
                                    "groups": [ { "chance": 0.1, "items": [5] } ] },
                                  { "id": 2, "name": "Strongbox", "items": [ { "item": 5, "chance": 1 } ] } ] }
                """);
            File.WriteAllText(Path.Combine(root.FullName, "objects.json"), """
                { "objects": [
                  { "id": 1, "name": "Chest", "displayId": 2, "loot": 7 },
                  { "id": 2, "name": "Strongbox", "displayId": 3, "loot": 2, "item": 1 }
                ] }
                """);
            File.WriteAllText(Path.Combine(root.FullName, "creatures.json"),
                """{ "creatures": [ { "id": 1, "name": "Wolf", "displayId": 102, "faction": 2, "loot": 4, "vendor": [1, 404], "equipment": { "mainHand": 3 } } ] }""");
            File.WriteAllText(Path.Combine(root.FullName, "quests.json"), """
                { "quests": [
                  { "id": 1, "title": "Loop A", "giver": 1, "ender": 1, "requires": [2], "details": "d", "summary": "s", "completion": "c",
                    "objectives": [ { "type": "collect", "item": 2, "count": 1 }, { "type": "explore", "map": 1, "x": 500, "z": 0, "radius": 5 } ] },
                  { "id": 2, "title": "Loop B", "giver": 8, "ender": 1, "requires": [1], "level": 2, "minLevel": 3, "details": "d", "summary": "s",
                    "objectives": [ { "type": "talk", "creature": 1, "count": 2 } ], "rewards": { "items": [ { "item": 1, "count": 50 } ] } }
                ] }
                """);

            var ex = Assert.Throws<ContentException>(() => ContentLoader.Load(root.FullName));
            Assert.Contains(ex.Errors, e => e.Contains("equippable items do not stack"));
            Assert.Contains(ex.Errors, e => e.Contains("only mainHand and twoHand items have a weapon section"));
            Assert.Contains(ex.Errors, e => e.Contains("item 2 'Sword': mainHand and twoHand items, and only they, need a weapon kind"));
            Assert.Contains(ex.Errors, e => e.Contains("item 3 'Shield': mainHand and twoHand items, and only they, need a weapon kind"));
            Assert.Contains(ex.Errors, e => e.Contains("only offHand items can be shields"));
            Assert.Contains(ex.Errors, e => e.Contains("item 8 'Wooden Horse': a mount item has a use spell, does not stack and is not worn"));
            Assert.Contains(ex.Errors, e => e.Contains("bags need bagSlots"));
            Assert.Contains(ex.Errors, e => e.Contains("quest items cannot be sold"));
            Assert.Contains(ex.Errors, e => e.Contains("uses spell 77, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("money needs 0 <= min <= max"));
            Assert.Contains(ex.Errors, e => e.Contains("drops item 9, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("chance must be in (0, 1]"));
            Assert.Contains(ex.Errors, e => e.Contains("quest item 5 cannot be in a group"));
            Assert.Contains(ex.Errors, e => e.Contains("loot table 4, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("sells item 1, which has no buyPrice"));
            Assert.Contains(ex.Errors, e => e.Contains("sells item 404, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("holds item 3 in the wrong hand"));
            Assert.Contains(ex.Errors, e => e.Contains("item 2 drops nowhere"));
            Assert.Contains(ex.Errors, e => e.Contains("outside map 1"));
            Assert.Contains(ex.Errors, e => e.Contains("explore objectives need a text"));
            Assert.Contains(ex.Errors, e => e.Contains("giver 8 does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("needs 1 <= minLevel <= level"));
            Assert.Contains(ex.Errors, e => e.Contains("talk objectives have count 1"));
            Assert.Contains(ex.Errors, e => e.Contains("count must be in 1..5"));
            Assert.Contains(ex.Errors, e => e.Contains("requires itself through a chain"));
            Assert.Contains(ex.Errors, e => e.Contains("needs details, summary and completion"));
            Assert.Contains(ex.Errors, e => e.Contains("is filled from loot table 7, which does not exist"));
            Assert.Contains(ex.Errors, e => e.Contains("a chest has a loot table, not an item"));
            Assert.Contains(ex.Errors, e => e.Contains("must always give money"));
            Assert.Contains(ex.Errors, e => e.Contains("drops quest items, which a chest cannot hold"));
        }
        finally
        {
            root.Delete(recursive: true);
        }
    }

    [Fact]
    public void Cinder_quake_warning_matches_authoritative_damage_radius()
    {
        var root = ContentPaths.FindContentRoot(AppContext.BaseDirectory);
        Assert.NotNull(root);
        var spell = ContentLoader.Load(root!).Spells[TelegraphHints.CinderQuake];
        var damage = Assert.Single(spell.Effects, e => e.Type == SpellEffectType.SchoolDamage);
        Assert.Equal(EffectTargets.EnemiesNearCaster, damage.Targets);
        Assert.Equal(TelegraphHints.CinderQuakeRadius, damage.Radius);
        Assert.True(spell.CastTimeMs > 0, "A warning needs a cast time to be visible.");
    }

    [Fact]
    public void Repository_content_is_valid()
    {
        var root = ContentPaths.FindContentRoot(AppContext.BaseDirectory);
        Assert.NotNull(root);
        var db = ContentLoader.Load(root!);
        Assert.True(db.Maps.ContainsKey(1));
        Assert.NotEmpty(db.Races);
        // Ten regions from level 1 to 100 (docs/Biomes); Hollowmere is Greenwood Valley, and every map has its biome.
        Assert.Equal(10, db.Biomes.Count);
        Assert.Equal((1, 100), (db.Biomes.Min(b => b.MinLevel), db.Biomes.Max(b => b.MaxLevel)));
        Assert.Equal("greenwood_valley", db.BiomeOfMap(1)!.Id);
        Assert.All(db.Maps.Keys, id => Assert.NotNull(db.BiomeOfMap(id)));
        // Every race has its own character model.
        Assert.Equal(db.Races.Count, db.Races.Values.Select(r => r.DisplayId).Distinct().Count());
        Assert.Equal(4, db.Classes.Count);
        // Every class shows its own model, apart from every race's.
        Assert.DoesNotContain(db.Classes.Values, c => c.DisplayId == 0);
        Assert.Equal(db.Classes.Count, db.Classes.Values.Select(c => c.DisplayId).Distinct().Count());
        Assert.Empty(db.Classes.Values.Select(c => c.DisplayId).Intersect(db.Races.Values.Select(r => r.DisplayId)));
        // Every class can fight from level 1: it knows the auto-attack and at least one ability.
        foreach (var cls in db.Classes.Values)
        {
            var level1 = cls.Spells.Where(s => s.Level == 1).Select(s => db.Spells[s.Spell]).ToList();
            Assert.Contains(level1, s => s.Has(SpellFlags.AutoAttack));
            Assert.Contains(level1, s => !s.Has(SpellFlags.AutoAttack));
            // ...and starts with a weapon in hand.
            Assert.Contains(cls.StartingItems, i => db.Items[i.Item].Slot is InventoryType.MainHand or InventoryType.TwoHand);
        }
        // Armor others can see has a look.
        foreach (var item in db.Items.Values.Where(i => VisibleGear.Slots.Any(slot => ItemRules.SlotsFor(i.Slot).Contains(slot))))
            Assert.True(item.DisplayId != 0, $"{item.Name} is worn where others see it but has no displayId");
        // Every vendor shows what it sells (its symbol and title).
        foreach (var vendor in db.Creatures.Values.Where(c => c.Vendor.Count > 0))
            Assert.True(vendor.Role != NpcRole.None, $"{vendor.Name} sells things but has no role");
        // Characters start in a village where they build up rested experience.
        foreach (var race in db.Races.Values)
        {
            var start = db.Maps[(ushort)race.StartMap].Definition;
            Assert.True(start.IsRestArea(start.Spawn.X, start.Spawn.Z), $"{race.Name} does not start in a rest area");
        }
        // Every quest can be found: its giver stands somewhere in the world.
        var spawned = db.Maps.Values.SelectMany(m => m.Spawns).Select(s => s.Creature).ToHashSet();
        foreach (var quest in db.Quests.Values)
        {
            Assert.Contains(quest.Giver, spawned);
            Assert.Contains(quest.Ender, spawned);
            // ...and the world map shows where to do each objective and where to turn the quest in.
            Assert.True(QuestAreas.Npc(db, quest.Ender).Count > 0, $"Quest {quest.Id}: no map place for its ender");
            foreach (var objective in quest.Objectives)
                Assert.True(QuestAreas.For(db, objective).Count > 0, $"Quest {quest.Id}: no map area for a {objective.Type} objective");
        }
    }

    /// <summary>
    /// Every class learns a new ability at every even level up to the cap (docs/classes.md), and every ability a class
    /// learns has its own illustrated icon in the client (art/blender/icons.py), not just initials.
    /// </summary>
    [Fact]
    public void Every_class_learns_an_ability_every_other_level_and_each_has_an_icon()
    {
        var contentRoot = ContentPaths.FindContentRoot(AppContext.BaseDirectory)!;
        var db = ContentLoader.Load(contentRoot);
        var icons = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(contentRoot).TrimEnd(Path.DirectorySeparatorChar))!,
            "client", "Assets", "Madlands", "Art", "Icons");
        foreach (var cls in db.Classes.Values)
        {
            var levels = cls.Spells.Select(s => s.Level).ToHashSet();
            for (int level = 2; level <= db.Levels.MaxLevel; level += 2)
                Assert.True(levels.Contains(level), $"{cls.Name} learns nothing at level {level}");
            foreach (var learned in cls.Spells)
            {
                var spell = db.Spells[learned.Spell];
                Assert.True(File.Exists(Path.Combine(icons, $"SpellIcon{spell.Icon}.png")), $"{cls.Name}'s {spell.Name} has no icon SpellIcon{spell.Icon}.png");
            }
        }
    }

    /// <summary>
    /// Rotwood Marsh is the zone for levels 10 to 20 (docs/zones/rotwood.md): its quests, with the creatures their kill and
    /// collect objectives need, give four fifths of the experience from 10 to 20; the rest comes from what players meet on the
    /// way, chests and rest. Every level from 10 to 20 has quests meant for it.
    /// </summary>
    [Fact]
    public void Rotwood_quests_carry_a_character_from_level_10_to_20()
    {
        var db = ContentLoader.Load(ContentPaths.FindContentRoot(AppContext.BaseDirectory)!);
        double xp = ZoneQuestXp(db, 2, "rotwood_marsh", out var quests);
        int needed = Enumerable.Range(10, 10).Sum(level => db.Levels.XpToNext(level));
        Assert.True(xp >= needed * 0.8, $"Rotwood's quests give {xp:F0} of the {needed} experience from level 10 to 20");
        for (int level = 10; level <= 20; level++) Assert.True(quests.Any(q => q.Level == level), $"no Rotwood quest for level {level}");
    }

    /// <summary>
    /// And a player alone gets all the way: from level 10 with nothing into it, doing Rotwood's quests in order of level as
    /// their chains allow and leaving out those for a group, every kill their objectives need worth what it is worth at the
    /// level reached by then, the last quest ends at level 20 or above. (It once ended halfway to 19: the zone's first
    /// levels and its last had too few quests.) A character from Hollowmere arrives about halfway to 11, and meets more.
    /// </summary>
    [Fact]
    public void A_player_alone_reaches_level_20_on_Rotwood_quests()
    {
        var db = ContentLoader.Load(ContentPaths.FindContentRoot(AppContext.BaseDirectory)!);
        var onMap = db.Maps[(ushort)2].Spawns.Select(s => s.Creature).ToHashSet();
        var pending = db.Quests.Values
            .Where(q => onMap.Contains(q.Ender) && !q.Objectives.Any(o => o.Type == ObjectiveType.Kill && db.Creatures[o.Creature].Health >= 7f))
            .ToList();
        var inZone = pending.Select(q => q.Id).ToHashSet();
        var done = new HashSet<uint>();
        int level = 10;
        double xp = db.FindBiome("rotwood_marsh")!.DiscoveryXp;
        void Gain(double amount)
        {
            xp += amount;
            while (level < db.Levels.MaxLevel && xp >= db.Levels.XpToNext(level))
            {
                xp -= db.Levels.XpToNext(level);
                level++;
            }
        }
        void Kill(CreatureDefinition creature, double count)
        {
            for (int i = 0; i < (int)Math.Round(count); i++) Gain(Experience.ForKill(level, (creature.MinLevel + creature.MaxLevel) / 2, creature.Xp));
        }
        while (pending.Count > 0)
        {
            var quest = pending.Where(q => q.Requires.All(r => done.Contains(r) || !inZone.Contains(r)))
                .OrderBy(q => q.Level).ThenBy(q => q.Id).FirstOrDefault();
            Assert.True(quest != null, $"Rotwood's quests {string.Join(", ", pending.Select(q => q.Id))} wait on each other");
            pending.Remove(quest!);
            foreach (var objective in quest!.Objectives)
            {
                if (objective.Type == ObjectiveType.Kill) Kill(db.Creatures[objective.Creature], objective.Count);
                if (objective.Type != ObjectiveType.Collect) continue;
                var dropper = db.Creatures.Values.FirstOrDefault(c => onMap.Contains(c.Id) && db.LootTables.TryGetValue(c.Loot, out var t)
                                                                      && t.Items.Any(i => i.Item == objective.Item));
                if (dropper is null) continue;
                Kill(dropper, objective.Count / db.LootTables[dropper.Loot].Items.First(i => i.Item == objective.Item).Chance);
            }
            Gain(Experience.ForQuest(level, quest.Level, quest.Rewards.Xp));
            done.Add(quest.Id);
        }
        Assert.True(level >= 20, $"a player alone ends Rotwood's quests at level {level}, {xp:F0} of {db.Levels.XpToNext(level)} into it");
    }

    /// <summary>
    /// The Amberfall Highlands carry a character from 20 to the cap at 30 (docs/zones/amberfall.md) the same way: four fifths
    /// of the experience from the quests and what their objectives need, and quests for every level from 20 to 30.
    /// </summary>
    [Fact]
    public void Amberfall_quests_carry_a_character_from_level_20_to_30()
    {
        var db = ContentLoader.Load(ContentPaths.FindContentRoot(AppContext.BaseDirectory)!);
        Assert.Equal(30, db.Levels.MaxLevel);
        double xp = ZoneQuestXp(db, 3, "amberfall_highlands", out var quests);
        int needed = Enumerable.Range(20, 10).Sum(level => db.Levels.XpToNext(level));
        Assert.True(xp >= needed * 0.8, $"Amberfall's quests give {xp:F0} of the {needed} experience from level 20 to 30");
        for (int level = 20; level <= 30; level++) Assert.True(quests.Any(q => q.Level == level), $"no Amberfall quest for level {level}");
    }

    /// <summary>
    /// Groups are optional: a quest whose foe needs a group (an elite or a boss, seven times a creature's health or more) may
    /// only be followed by an epilogue, a quest with nothing to do that no other quest needs. Anything else would cut a player
    /// alone off from the rest of the chain (Rotwood's road to Amberfall, and the pony after it, once waited on Mother Rotmaw).
    /// </summary>
    [Fact]
    public void No_quest_chain_waits_on_a_group()
    {
        var db = ContentLoader.Load(ContentPaths.FindContentRoot(AppContext.BaseDirectory)!);
        var group = db.Quests.Values
            .Where(q => q.Objectives.Any(o => o.Type == ObjectiveType.Kill && db.Creatures[o.Creature].Health >= 7f))
            .Select(q => q.Id).ToHashSet();
        Assert.Contains(38u, group);
        var needed = db.Quests.Values.SelectMany(q => q.Requires).ToHashSet();
        foreach (var quest in db.Quests.Values)
        foreach (var required in quest.Requires.Where(group.Contains))
            Assert.True(quest.Objectives.Count == 0 && !needed.Contains(quest.Id), $"Quest {quest.Id} waits on the group quest {required}");
    }

    /// <summary>
    /// The experience a zone's quests give (those turned in on its map), with the creatures their kill objectives need and
    /// those killed until a collect objective's drops are in (gathered items give nothing), and the zone's discovery.
    /// </summary>
    private static double ZoneQuestXp(ContentDatabase db, int mapId, string biome, out List<QuestDefinition> quests)
    {
        var onMap = db.Maps[(ushort)mapId].Spawns.Select(s => s.Creature).ToHashSet();
        quests = db.Quests.Values.Where(q => onMap.Contains(q.Ender)).ToList();
        static double KillXp(int playerLevel, CreatureDefinition c) => Experience.ForKill(playerLevel, (c.MinLevel + c.MaxLevel) / 2, c.Xp);
        double xp = db.FindBiome(biome)!.DiscoveryXp;
        foreach (var quest in quests)
        {
            xp += quest.Rewards.Xp;
            foreach (var objective in quest.Objectives)
            {
                if (objective.Type == ObjectiveType.Kill) xp += objective.Count * KillXp(quest.Level, db.Creatures[objective.Creature]);
                if (objective.Type != ObjectiveType.Collect) continue;
                var dropper = db.Creatures.Values.FirstOrDefault(c => onMap.Contains(c.Id) && db.LootTables.TryGetValue(c.Loot, out var t)
                                                                      && t.Items.Any(i => i.Item == objective.Item));
                if (dropper is null) continue;
                float chance = db.LootTables[dropper.Loot].Items.First(i => i.Item == objective.Item).Chance;
                xp += objective.Count / chance * KillXp(quest.Level, dropper);
            }
        }
        return xp;
    }

    [Fact]
    public void Quest_areas_circle_where_the_creatures_live()
    {
        var map = new MapDefinition { Id = 1, Name = "Areas" };
        var spawns = new List<SpawnDefinition>
        {
            // Two packs of wolves 200 m apart, and one item-dropping boar.
            new() { Creature = 1, X = 0, Z = 0, WanderRadius = 5 },
            new() { Creature = 1, X = 20, Z = 0, WanderRadius = 5 },
            new() { Creature = 1, X = 10, Z = 10 },
            new() { Creature = 1, X = 200, Z = 0 },
            new() { Creature = 2, X = -100, Z = 50, WanderRadius = 10 },
            // A far roaming bear reaches its neighbor's spawn: one circle for both.
            new() { Creature = 3, X = -250, Z = -250, WanderRadius = 75 },
            new() { Creature = 3, X = -170, Z = -250 },
        };
        var content = new ContentDatabase(
            new[] { new LoadedMap(map, HeightMap.CreateFlat(-300, -300, 10, 61, 61, 0f), spawns: spawns) },
            creatures: [new CreatureDefinition { Id = 1, Name = "Wolf" }, new CreatureDefinition { Id = 2, Name = "Boar", Loot = 7 }],
            lootTables: [new LootTableDefinition { Id = 7, Groups = { new LootGroupDefinition { Chance = 0.5f, Items = { 3001 } } } }]);

        var wolves = QuestAreas.For(content, new QuestObjectiveDefinition { Type = ObjectiveType.Kill, Creature = 1, Count = 4 });
        Assert.Equal(2, wolves.Count);
        // The pack first (three spawns), centered between them and reaching past the farthest one's wander radius.
        Assert.Equal(10f, wolves[0].X, 3);
        Assert.Equal(10f / 3f, wolves[0].Z, 3);
        Assert.True(wolves[0].Radius >= MathF.Sqrt(100f + 100f / 9f) + 5f);
        Assert.Equal(200f, wolves[1].X);
        Assert.Equal(QuestAreas.MinRadius, wolves[1].Radius);
        // Each circle names what to kill there (the world map's tooltip).
        Assert.Equal(("Wolf", "", QuestAreaSource.Spawns), (wolves[0].Creatures, wolves[0].Objects, wolves[0].Source));

        var meat = QuestAreas.For(content, new QuestObjectiveDefinition { Type = ObjectiveType.Collect, Item = 3001, Count = 3 });
        Assert.Equal((ushort)1, Assert.Single(meat).Map);
        Assert.Equal(-100f, meat[0].X);
        Assert.Equal(10f + QuestAreas.Margin, meat[0].Radius);
        Assert.Equal("Boar", meat[0].Creatures);

        var place = Assert.Single(QuestAreas.For(content, new QuestObjectiveDefinition { Type = ObjectiveType.Explore, Map = 1, X = 5, Z = 6, Radius = 30 }));
        Assert.Equal(30f, place.Radius);
        var bears = Assert.Single(QuestAreas.For(content, new QuestObjectiveDefinition { Type = ObjectiveType.Kill, Creature = 3 }));
        Assert.Equal((-210f, 40f + 75f + QuestAreas.Margin), (bears.X, bears.Radius));
        Assert.Empty(QuestAreas.For(content, new QuestObjectiveDefinition { Type = ObjectiveType.Kill, Creature = 4 }));
        // An NPC (a quest ender) stands where it spawns.
        var boar = Assert.Single(QuestAreas.Npc(content, 2));
        Assert.Equal((-100f, 50f, (ushort)1), (boar.X, boar.Z, boar.Map));
    }

    [Fact]
    public void Quest_areas_name_the_droppers_and_the_objects_of_an_item_in_each_circle()
    {
        var map = new MapDefinition { Id = 1, Name = "Mine" };
        var spawns = new List<SpawnDefinition>
        {
            new() { Creature = 1, X = 0, Z = 0 },
            new() { Creature = 1, X = 10, Z = 0 },
            new() { Creature = 2, X = 0, Z = 10 },
            // Kept out: it drops nothing.
            new() { Creature = 3, X = 5, Z = 5 },
        };
        var objects = new List<ObjectSpawnDefinition> { new() { Object = 11, X = 5, Z = -5 }, new() { Object = 11, X = 15, Z = -5 } };
        var content = new ContentDatabase(
            new[] { new LoadedMap(map, HeightMap.CreateFlat(-100, -100, 10, 21, 21, 0f), spawns: spawns, objects: objects) },
            creatures:
            [
                new CreatureDefinition { Id = 1, Name = "Copper Crawler", Loot = 7 },
                new CreatureDefinition { Id = 2, Name = "Slatebound Miner", Loot = 7 },
                new CreatureDefinition { Id = 3, Name = "Rock Hare" },
            ],
            lootTables: [new LootTableDefinition { Id = 7, Items = { new LootItemDefinition { Item = 7001, Chance = 0.4f } } }],
            objects: [new GameObjectDefinition { Id = 11, Name = "Copper Deposit", Item = 7001 }]);

        var ore = Assert.Single(QuestAreas.For(content, new QuestObjectiveDefinition { Type = ObjectiveType.Collect, Item = 7001, Count = 8 }));
        // The most common first.
        Assert.Equal(("Copper Crawler, Slatebound Miner", "Copper Deposit"), (ore.Creatures, ore.Objects));
        Assert.Empty(Assert.Single(QuestAreas.For(content, new QuestObjectiveDefinition { Type = ObjectiveType.Explore, Map = 1, Radius = 20 })).Creatures ?? "");

        // As many names as fit, each whole.
        var names = QuestAreas.Names(Enumerable.Range(0, 20).Select(i => "A Very Long Creature Name " + i));
        Assert.True(System.Text.Encoding.UTF8.GetByteCount(names) <= QuestArea.MaxNamesBytes);
        Assert.EndsWith("Name 3", names);
    }
}

public class FactionTableTests
{
    [Fact]
    public void Reactions_follow_the_lists_in_both_directions()
    {
        var table = new FactionTable(new[]
        {
            new FactionInfo { Id = 1, Name = "Players", Hostile = new ushort[] { 2 } },
            new FactionInfo { Id = 2, Name = "Monsters" },
            new FactionInfo { Id = 3, Name = "Wildlife" },
            new FactionInfo { Id = 4, Name = "Guards", Friendly = new ushort[] { 1 } },
        });
        Assert.Equal(Reaction.Friendly, table.GetReaction(1, 1));
        Assert.Equal(Reaction.Hostile, table.GetReaction(1, 2));
        Assert.Equal(Reaction.Hostile, table.GetReaction(2, 1));
        Assert.Equal(Reaction.Neutral, table.GetReaction(1, 3));
        Assert.Equal(Reaction.Friendly, table.GetReaction(1, 4));
        Assert.Equal(Reaction.Friendly, table.GetReaction(4, 1));
        Assert.Equal(Reaction.Neutral, table.GetReaction(2, 99));
    }
}
