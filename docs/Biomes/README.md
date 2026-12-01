# Biomes

The world's ten regions from level 1 to 100 (the design pack in `MadLands_BiomePack/`): Greenwood Valley (Hollowmere,
1-10), Rotwood Marsh (10-20), the Amberfall Highlands (20-30), then Sunscar Desert, Moonshard Forest, Frostbound Peaks, Verdant
Ruins, Ashen Wastes, the Hollow Kingdom and the Shattered Realm, ten levels each. Three are live; the rest are planned:
shown greyed out on the world map, never enterable. Findings and decisions: [DISCOVERY.md](DISCOVERY.md); progress:
[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md); the zones: [Hollowmere](../zones/hollowmere.md),
[Rotwood Marsh](../zones/rotwood.md), [the Amberfall Highlands](../zones/amberfall.md).

## How it works

| Part | Where |
|---|---|
| Data | `content/biomes.json` (+ schema): id (stable, stored on characters), name, description, level range, status `live` or `planned`, the maps it is made of, hubs, travel links, the next biome, discovery experience. `ContentLoader.ValidateBiomes` checks ids, ranges (1-100; live ones within the level cap), that every map belongs to one live biome, links (both ends on their maps, arrivals clear of other links, planned targets only as closed roads) and that every live biome can be reached from the start and left back to it |
| Travel | A travel link is a circle on one map leading to a spot on another. `MapInstance.CheckTravelLinks` (on every accepted move) sets `Player.PendingTransfer`; `GameServer.ProcessTransfers` runs after the tick: the player leaves its map instance (companion saved), arrives on the other one, and gets a new `Welcome` and its state like at login (`SendWorld`). The home stone and the GM command `.tele <map> <x> <z>` use the same transfer. A link into a planned biome is a closed road the client explains |
| Discovery | `Player.DiscoveredBiomes` (saved: `characters.discovered_biomes`, migration 0008); the first visit gives the biome's `discoveryXp` once. `Discoveries` message (protocol 19) |
| Client | `GameData.Biomes` (`BiomeInfo`, `TravelLinkInfo`) in `ClientGameData`; a second `Welcome` swaps the map scene (`NetworkController`); `TravelLinkMarkers` draws a gate, lanterns and a teal pillar at open roads and a fence at closed ones; `RegionTracker` announces arrivals ("Discovered: ..."), warns when a region is far above your level and names the road ahead; the world map lists every region (`MapUi.RefreshRegions`) |
| Maps | The zone map (M) marks every road out of the map with an arrow pointing the way and a label (where it goes, the levels, closed or not); the road to the region's `next` is gold and also sits on the minimap's rim from anywhere. A right-click on the zone map (or scrolling out) shows the whole world: the painted map of the Madlands (`client/Assets/Madlands/Resources/WorldMap/WorldMap.png`, the owner's painting from the design pack) with a badge under every region's name (you are here, discovered, not discovered yet, not open yet) and its description on hover; a left-click (or scrolling in) goes back. Where each name is painted: `WorldMapLayout.json` beside it (fractions of the picture from its top left) |
| Building a zone | `Editor/ZoneKit.cs`: terrain from a height function and painted layers, water, props, palisades, spawn and chest markers, ground cover, light and fog, point lights, ground mist (`GroundMist`), MapInfo, save and export. A zone builder (`RotwoodBuilder`, `AmberfallBuilder`) describes its places with it. Terrain data goes to `Terrain/World_NNNN/` (an LFS rule in `.gitattributes`) |
| Danger | Every spell with a cast time that hits everyone near its caster sends a `TelegraphRadius`; the client rings the area while it is cast (`DangerTelegraph`) |
| Tests | `ContentTests` (loading and every validation error), `BiomeIntegrationTests` (walking through links both ways with a companion, discovery paid once and kept over relogging, death, home stone and GM teleports across maps, Rotwood's first quests and the road south to Fenhold on the real maps), `ContentTests.Rotwood_quests_carry_a_character_from_level_10_to_20` and `Amberfall_quests_carry_a_character_from_level_20_to_30`, `NavigationTests.Rotwood_marsh_can_be_walked_from_the_west_pass_to_every_place` and `Amberfall_can_be_walked_from_the_rainshadow_gap_to_every_place`, `PostgresTests` (both databases) |
| Playtests | Locations may name a map (`[x, z, map]`); the AICritic scenario `rotwood` travels over the East Pass, walks the causeway and the whole of "Something in the Water" on foot (waypoints are corners of the server's navmesh path, through the middle of Reedwatch's gates), then fights a leech and a spider; `fenhold` and `amberfall` play the later acts. Playtest actions for it: `quest` (accept or turn in) and `equip`; `setup_actions` put on the scenario's gear in every mode |

## Adding a biome

1. Set it `live` in `content/biomes.json` only when its map exists; list its map(s) and hubs, a link out of the
   previous biome into it and one back, and raise `levels.json`'s cap if its range needs it.
2. A zone builder in `client/Assets/Madlands/Editor/` with `ZoneKit` (start from `RotwoodBuilder`): its places as
   constants, the height function, the ground layers, props, spawns, chests, areas and the light. Run it
   (`-executeMethod Madlands.Client.Editor.<Name>Builder.BuildFromCommandLine`): it writes `World_NNNN` and
   `content/maps/NNNN/`.
3. Creatures, NPCs, spells, items, loot and quests in `content/` with new ids, and their looks in `EntityVisuals`.
4. Its place on the world picture in `client/Assets/Madlands/Resources/WorldMap/WorldMapLayout.json` (the client warns
   about a region without one). A navigation test like Rotwood's, a quest test on the real maps, `docs/zones/<zone>.md`, AICritic locations and a
   scenario; then an AICritic review before the next biome.
