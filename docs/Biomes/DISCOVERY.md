# Biomes: repository discovery and decisions

Phase 0 of the biome expansion ([IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md)). Input: the owner's design pack in
`MadLands_BiomePack/` (ten biomes, a level cap of 100, the Rotwood Marsh vertical slice). The pack's names, budgets and
geometry are proposals; where they conflict with what the game already has, the existing data wins and the decision is
written down here.

## What exists (November 2026)

| Area | Where | Finding |
|---|---|---|
| Engine | Unity 6000.6.5f1 (URP), .NET 10 server, shared C# | One authoritative realm process, 20 Hz, LiteNetLib UDP |
| World | `content/maps/<id>/` (height.bin, collision.bin, spawns.json, objects.json, map.json) | One map: **1 Hollowmere**, 1024 x 1024 m (origin -512, 1 m cells), closed in by mountains on every side. No streaming or chunks: one scene per map |
| World building | `client/Assets/Madlands/Editor/HollowmereBuilder.cs` (1400 lines) | The whole map, terrain shape, ground layers, water, props, spawn and chest markers, lighting and named areas are generated from code into `World_0001.unity`; `MapExporter` writes the server files and renders the map picture |
| Map loading | `NetworkController.LoadMapAndSpawn` | Loads `World_NNNN` additively by the map id in `Welcome`, unloading another one first: the client can already change maps; nothing on the server asks it to |
| Server maps | `WorldManager` (one open-world `MapInstance` per content map), navmesh per map | Map instances share no state. **No transfer between maps**: `ItemSystem.UseHomeStone` refuses a home on another map ("Cross-map transfers are not implemented yet") |
| Areas | `MapInfo.areas` in the scene (client only): name, circle, music, ambience, rest | Area names show on entering; rest areas are exported to `map.json` for the server |
| Progression | `content/levels.json` | **Cap 10**, 9 steps from 400 to 6500 XP (27 600 in all). Hollowmere's 30 quests give 19 780 XP (72%), kills the rest (`Experience.ForKill`: 5 x level + 45) |
| Content ids | creatures 1-26 and 40 (Ember Imp), quests 1-30, objects 1-3, loot tables 1-18, display ids 101-131 | Ids are stable and never reused |
| Persistence | Postgres (DbUp migrations 0001-0007) and an in-memory twin | The character row keeps map id and position; saves are write-behind (`CharacterSaver`) |
| Art | `art/blender/*.py` (low-poly from code, ADR 0012), Tripo humanoids (ADR 0014), `ArtCatalog` | Creatures: wolf, boar, bear, crocodile, spider, shardling, Gloomjaw; props include dead trees, reeds, lily pads, docks, bridges, palisades, huts, a cauldron, ruin walls |
| Tests | xUnit (219, real UDP realms, both databases), AICritic (Codex review and playtests) | Save and reload are covered for items, quests, buffs, rest, companions |

## Decisions

1. **One biome is one or more maps.** A biome lists the maps it is made of. Greenwood Valley is the existing
   Hollowmere (map 1): its ids, names, quests and saves stay as they are; "Greenwood Valley" names the region on the
   world map, "Hollowmere" stays the zone's name. (The pack's hubs "Oakwatch" and "Riverbend" do not exist; Mirewatch
   is the hub.)
2. **Rotwood Marsh is a new map (2, `World_0002`), not an enlarged Hollowmere.** Hollowmere's terrain fills its height
   map and is generated from code; growing it would regenerate the starter zone. A new map extends the mechanism the
   game already has (one scene per map) instead of adding streaming.
3. **Travel links are data** (`content/biomes.json`): a circle on one map leads to a spot on another. Walking into it
   moves the character between map instances (the server's first cross-map transfer) with the client's usual map
   loading. The link from Hollowmere sits at the foot of the eastern mountains past Reedfen, where the ground is still
   walkable (about (415, -45)): no change to Hollowmere's terrain, scene or exported files. The client draws a marker at
   every link from the data.
4. **Level cap 20 now, 100 planned.** The live cap follows the content that exists: Rotwood is 10-20. The XP steps
   continue Hollowmere's curve (each step 100 more than the last: 7700 ... 23 000) and are provisional until playtests
   measure Rotwood's quest and kill XP. Biome ranges up to 100 are validated, but only live biomes must fit the cap.
   Classes learn nothing new after level 10 yet: a known gap for the class roadmap, not part of the slice.
5. **Enemy levels are fixed per creature** (as today); no scaling. Level ranges are recommendations: no gates, a
   warning when entering a biome far above your level.
6. **Discovery is stored by biome id** (a stable string, never an index) per character; the first visit gives a little
   experience once.
7. **Planned biomes are metadata only**: listed on the world map greyed out, with their level ranges, never
   enterable. Rotwood's east exit toward Amberfall is a closed gate.
8. **Environment per biome comes from its map's scene** (fog, light, sky, music, ambience per area), built by its
   builder from a shared kit (`ZoneKit`), so the next biomes reuse the terrain, water, prop, spawn and marker code.
   HollowmereBuilder is left untouched.
9. **The dungeon is a prototype**: the Sunken Coven's entrance with its boss, outdoors; there are no instances yet.
10. **Rotwood's slice budget**: one hub (Reedwatch) and a small outpost (Mirecross), 8 quests, three enemy families
    (bog spiders, leeches, the bogbound dead) plus witch acolytes around the coven, one elite, one rare, one boss.
    Leeches get a new model; the others reuse existing models with their own colors and sizes until the art kit grows.

## Baseline

Recorded before the first framework change: the full test suite (218 of 219 passing; the one failure is the
intermittent "Could not start the network socket" of a test client under parallel load, a different test each run, and
passes alone), the content validator, and screenshots of Mirewatch, Reedfen and the east pass. Frame times from the
debug overlay (F3) of the same `-screenshot` runs (1920 x 1080, windowed, the development machine):

| Place | Before | Rotwood slice |
|---|---|---|
| Mirewatch | 177 fps (5.6 ms) | |
| Reedfen | 205 fps (4.9 ms) | |
| The east pass | 237 fps (4.2 ms) | |
| Rotwood: the Leech Pools | | 239 fps (4.2 ms) |

One sample each, not a profile: enough to show the marsh is in the same range as Hollowmere, not a budget.
