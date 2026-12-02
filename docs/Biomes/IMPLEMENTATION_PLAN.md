# Biomes: implementation checklist

Ten regions from level 1 to 100 (`MadLands_BiomePack/`), built one at a time. This round: the shared biome framework
and Rotwood Marsh as its first new biome. Findings and decisions: [DISCOVERY.md](DISCOVERY.md). Each step is tested
before the next; nothing past Rotwood is built until AICritic has reviewed it.

## Phase 0: discovery

- [x] Repository audit, decisions, baseline (DISCOVERY.md)

## Phase 1: framework

- [x] `content/biomes.json` + schema: ten biomes (id, name, level range, status live/planned, maps, hubs, travel
      links, next biome, short description). Loader checks: unique ids, ranges inside 1-100, live biomes inside the
      level cap, every map in exactly one biome, live biomes have maps, links between live biomes on existing maps
      with both ends on the height map, the live travel graph connected, `next` referring to known biomes
- [x] Cross-map transfer on the server: walking into a link moves the character (and its companion) to the other map
      instance and re-sends the world to the client; the home stone and GM teleports may cross maps
- [x] Client: a second `Welcome` while in the world unloads the old map and loads the new one
- [x] Biomes in `GameData` (protocol 19): the client knows names, ranges, status and links; a marker at every link;
      "Entering Rotwood Marsh (10-20)" with a warning when the player is far below the range
- [x] Discovery per character by biome id (migration 0008), a little experience the first time only
- [x] World map: a regions list with discovered, undiscovered and planned biomes and their level ranges
- [x] Roads out on the zone map and the minimap (gold to the next region, on the minimap's rim from anywhere); a
      right-click on the zone map shows the whole world (the painted map from the design pack, a state badge under
      every region, its description on hover), a left-click goes back. Checked with real mouse clicks in the `ui`
      playtest (`click_map right = true`)
- [x] Level cap 20 (`levels.json`), checked against tests that assumed 10
- [x] Tests: validation errors, transfer there and back, save and reload on map 2, death and release on map 2,
      companion across, home stone across, discovery once

## Phase 2: Rotwood Marsh slice (map 2)

- [x] `ZoneKit` (shared builder helpers) and `RotwoodBuilder` -> `World_0002` + `content/maps/0002/`: a raised
      causeway from the west gate to Reedwatch, flooded woodland and pools, the Leech Pools, Spider Hollow, the Drowned
      Grove, Mirecross, the troll bridge, the Sunken Coven's entrance, the closed east gate toward Amberfall
- [x] Atmosphere: olive and teal fog, warm light in Reedwatch, marsh music and ambience
- [x] Creatures: Rotwood Leech (new model), Bog Spider, Bogbound Dead, Coven Acolyte, Sister Morrow (named), Gutrot
      the Bridgewarden (elite), Old Bloatback (rare), Mother Rotmaw (boss); NPCs of Reedwatch and Mirecross
- [x] Quests 31-39: the road from Mirewatch, the contaminated pools, leeches, spider venom, the Drowned Grove, the
      coven's sigil (Mirecross), Gutrot's toll, Mother Rotmaw, the closed road to Amberfall; items and loot for 10-16
- [x] Navigation check (no spawns in deep water or the hub), spawn markers, chests
- [x] Screenshots, frame times against the baseline, content validation, full tests
- [x] Warning rings for every dodgeable area wind-up (`SpellInfo.TelegraphRadius`), not just Cinder Quake

## Phase 3: review

- [x] AICritic: a `rotwood` playtest scenario and locations on other maps
- [x] AICritic explore and review of the slice (`rotwood`, scripted and AI). Fixed on the way: terrain data in a
      sub-folder missed its LFS rule (`.gitattributes`), the playtest `move` lost the player on a map change, `attack`
      did not walk up to a distant target, nameplates of nearby foes overlapped, a loading screen now covers the map
      change, and test sockets now retry Windows' occasional WSAENOBUFS
- [x] The quest loop and the route on foot: playtest actions `quest` (accept, turn in) and `equip`; the scenario walks
      the causeway and all of "Something in the Water" (waypoints from the server's navmesh, through the middle of
      Reedwatch's gates), then fights a leech and a spider
- [x] Fixes from those runs: a turned-in quest no longer also says "Quest abandoned" (`GameClient.TakeAbandoned`);
      creatures are placed far enough apart to be pulled one at a time (packs keep 21 m, spiders 28 m, one in each of
      Spider Hollow's five clearings, which have no trees, so the fight can be seen); chasing creatures stop in front of
      their target every tick instead of running under its feet (`CreatureMover` stop distance); floating combat numbers
      start above the target's nameplate, your own in lanes beside you; the loading screen of a map change stays up
      until the new map's first slow frames are over (the worst frame of the crossing went from 3 to 48 fps); the
      leech's drain is gentler; the playtest
      reports map loading apart from frame rates, hides the debug panel and waits for a death to play out; slow test
      waits get 15 s on a loaded machine
- [ ] AICritic PASS (8): the runs stay at IMPROVE 6-6.5 with every step passing (latest: 20261128-135701, 6.3,
      38/38 actions, 226 tests; bugs and stability 8, performance 8). What holds the scores down is no longer a bug in the slice: art richness (repeated
      vegetation, plain terrain and mountains), the camera inside foliage (the unmerged camera loop 20261127-072325
      addresses it) and what a short scripted run with sparse frames can show
- [x] Docs: zone design `docs/zones/rotwood.md`, `docs/Biomes/README.md`, CLAUDE.md (the README progress table and log when the slice is committed)

## Phase 4: Rotwood to level 20 (2026-12-01)

The slice carried a character to about 12-13; the cap is 20. Two more acts on the same map (docs/zones/rotwood.md):

- [x] Places in `RotwoodBuilder`: a trail up the creek to Snapjaw Creek and Pike's Landing; a track south from the east
      causeway to Fenhold (a forward camp, a rest area and an inn), the Mudgut Wallows with the Gorging Pit and Hrugg's
      seat, and Blackwater Fen with the Drowned Abbey (a dry floor inside its walls) and the Shard Pool's island
- [x] Creatures 72-80 (Snapjaw, Old Ironjaw, Mudgut Troll and Bonecaster, Warchief Hrugg, Rotshard, Blackwater Knight,
      Vessa, the Blackwater Heart) and NPCs 66-71, their looks in `EntityVisuals` (tinted crocodiles, trolls, knights,
      the shardling grown green); glowing parts take their tint as their glow. Spells 939-951 (wind-ups for Ground
      Pound, Rot Pulse and Blackwater Surge, Troll Blood heals a hurt troll, Shield Bash stuns), potions 510-511
- [x] Quests 40-61, items 1330-1366, junk, quest items and potions 4012-4013, loot 28-37, the Rotshard Growth to
      gather (object 5, `RotshardCluster` from `art/blender/props.py`) and Sunken Strongboxes (object 6)
- [x] Experience: quests 36-39 rescaled with the new ones; `ContentLoaderTests.Rotwood_quests_carry_a_character_from_level_10_to_20`
- [x] Tests: the navigation test walks to every new place; `BiomeIntegrationTests.The_road_south_to_fenhold_and_the_wallows_can_be_done`
      takes Varro's road to Vane, makes Fenhold home, explores the pit and gathers a crystal on the real map
- [x] AICritic: the `fenhold` scenario (Vane's and Halvard's quests, the track to the wallows, a troll and a bonecaster at
      the pit, a look at the Shard Pool; scripted run 20261201-015646: every step passes). `rotwood`'s walk to Stillpool
      goes round the regenerated marsh trees' stilt roots (every step passes again, run 20261201-014540)
- [x] An AICritic review (Codex) of the new acts (run 20261201-074345, AI mode: IMPROVE 5.55). Fixed from it: the explorer
      fought in the starting gear because only the script put on what the GM lines gave (scenarios now have
      `setup_actions`, run in every mode), fights outlasted the 12 s `attack` (now up to 20 s, ending when the foe dies),
      the bonecasters' Bog Bolt and the acolytes' Rot Bolt hit twice as hard as a melee foe of their level (now about
      1.6 times), the Mudgut Troll's damage, and the quest tracker letting nameplates show through (opaque now)

## Phase 5: the Amberfall Highlands, levels 20-30 (2026-12-01)

The third zone, after the pack's design (`MadLands_BiomePack/concepts/03_amberfall_highlands`), docs/zones/amberfall.md:

- [x] The cap to 30 (`levels.json`, the experience table going on as before) and class abilities for 22-30 (docs/classes.md)
- [x] Art: amber and copper-crowned trees (`TreeAmber1`, `TreeAmber2`), `CopperVein`, `MineEntrance`, `OreCart`
- [x] `AmberfallBuilder` (map 3): the Rainshadow Gap, Coppergate, the Amber Woods, Copperdeep's upper works and deep pit (a
      ramped cutting between them), the Amber Tarn and the Copperrun, Amberwatch and Splitrock Hold on their hills, the Slate
      Crags, the closed East Pass; biome live, linked both ways with Rotwood's East Pass
- [x] NPCs 81-89, creatures 90-102 (boars, crag bears, copperback crawlers, Splitrock orcs, slatebound and deepstone, three
      named, an elite and Kragg the Breaker for a group) and their looks; spells 952-967, potions 512-513; items 1370-1409,
      junk, quest items 3019-3025 with icons, potions 4014-4015; loot 38-51; objects 7-9; quests 62-87
- [x] Tests: `Amberfall_quests_carry_a_character_from_level_20_to_30`, `Amberfall_can_be_walked_from_the_rainshadow_gap_to_every_place`
- [x] AICritic: locations and the `amberfall` scenario
- [x] A Codex review of the zone (`/critic-explore amberfall`, IMPROVE 6.6: the camera beside roofs, fixed)
- [x] The pack's mount and crafting introduction: the Coppergate Pit Pony ("Feed for the Pit Ponies", ADR 0017) and Dagna's
      forge ("Hammer and Anvil", ADR 0018)
- [x] Music of its own (Suno): the highland theme "Amberfall Highlands" over the zone, "Copperdeep" in the mine (two takes each)

## Rotwood, a second look (2026-12-02)

Codex's reviews of Rotwood scored its look 6: repeated vegetation, simple terrain, flat distant mountains.

- [x] Music of its own (Suno): "Rotwood Marsh" over the zone (two takes) instead of Reedfen's theme
- [x] Trees in stands of one kind (`RotwoodBuilder.MarshTree`): a yellowing marsh tree, green and rust bald cypresses with
      knees, two willows, two snags, fallen trees, a few giants, dead trees leaning; hanging moss in thin strands
- [x] The mountains: ridged crests and stepped cliff bands, a wood of pines and dead trees on their foot, boulders below
- [x] The ground: peat patches, dry grass on the upper slopes, bog cotton and marsh marigolds; a hazy sky of its own

## Later (not this round)

Sunscar Desert and the rest in the pack's order; real dungeon instances; mounts,
reputation, world events and raids as their own decisions; an art kit of marsh trees, roots and boardwalks.
