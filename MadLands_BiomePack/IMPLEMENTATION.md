# MadLands — Biome expansion implementation plan

## Objective and constraints
Support ten distinct regions, a planned level cap of 100, and a continuous progression path. Preserve the existing playable starter zone and all existing saves. Build only the framework and Rotwood Marsh vertical slice first; do not generate nine unfinished maps or replace existing combat, quests, inventory or UI. All names, budgets and unlocks in this pack are proposals, not verified repository facts. The original-world-map.png is the primary visual reference; the other two boards are alternate art directions, not authoritative geography or technical specifications.

## Phase 0 — repository discovery
- Identify the actual engine/version, project structure, world loading, coordinate system, character progression, XP curve, quest definitions, spawn system, persistence, navigation, asset pipeline, UI and test tooling. Read existing agent instructions and check working tree; do not overwrite unrelated changes.
- Record findings and a migration plan in a biome-specific design note. Map existing starter content to Greenwood Valley without renaming persistent identifiers. Capture baseline screenshots, performance and a save/load regression test.
- Determine whether the world uses scenes, chunks, streaming levels or another mechanism. Extend that mechanism instead of introducing a second world manager.

## Phase 1 — shared biome framework
- Define a data-driven BiomeDefinition with stable ID, display name, inclusive recommended level range, bounds/region references, environment profile, spawn/loot/quest references, travel links, discoverable landmarks and loading metadata. Separate proposed lore from executable gameplay data. Use the existing engine-native asset format; config/biomes.proposed.json is an input reference, not a runtime dependency.
- Add a registry and startup validation: unique IDs, valid ranges 1–100, valid references, connected travel graph, no duplicate spawn IDs, no missing fallback spawn. Register all ten as planned metadata; only expose playable zones on the live map.
- Adapt existing zone as first implementation. On crossing a region boundary, update region UI, music, fog, lighting and discovery state. Use blended transitions and hysteresis to avoid flicker. Persist stable biome and checkpoint IDs, not scene object indices. Recover gracefully from missing content.
- Keep enemy levels authored by encounter; no global scaling. Level bands are recommendations, not hard gates. Use optional border quests and danger warnings. Allow return travel. Calibrate XP from measured existing progression rather than guessing a new curve. Ensure enough XP through main quests plus optional activities without mandatory grinding. Never grant XP twice after reload.
- Create a world-map data model and UI with discovered/undiscovered states, level ranges, travel links, player location, and disabled planned zones. Original concept is not a coordinate map: establish actual bounds from current world layout. Connect sequential zones with plausible travel paths or explicitly signposted transit links where non-adjacent.

## Phase 2 — Rotwood Marsh vertical slice
1. Greybox a playable route from the existing region into wet woodland and marsh; include a raised safe road, Reedwatch hub, Mirecross outpost, combat clearings, water obstacles, dungeon entrance, and return route. Verify navigation before art.
2. Define safe spawn, graveyard/respawn, pathing for player, pets and enemies; avoid enemies spawning in deep water or safe hubs. Test crossing with active combat, pet and quest tracking. Reuse existing movement and water systems; no new swimming requirement unless already supported.
3. Build modular asset kit: 3 tree silhouettes, roots, reeds, rocks, mushrooms, boardwalks, huts, swamp props. Prefer reusable original meshes and existing materials; art boards are references only. Add LODs, collision, navmesh settings and material instances using existing pipeline. Establish consistent scale and texel density.
4. Add atmospheric palette (olive/teal/dark timber), localized fog, warm safe-hub lighting and soundscape; preserve combat readability. Benchmark representative dense areas against Phase 0 baseline on target hardware. Profile CPU/GPU, draw calls, memory and streaming spikes; agree budgets from measured results.
5. Create three initial enemy families (bog spider, leech, drowned undead) with distinct readable telegraphs, level bands, spawn rules and loot. Reuse combat primitives; poison/cleansing optional until existing status system is verified. Include at least one elite. Add respawn cooldowns and density limits.
6. Implement a small quest arc: arrival at Reedwatch, investigate contaminated pools, collect evidence, defeat a coven lieutenant, unlock Mirecross, confront the marsh threat, and receive a breadcrumb toward Amberfall. Include side quests and a pet quest only if supported. Validate prerequisites, objective tracking, rewards and repeat/reload behavior.
7. Prototype Sunken Coven as an entrance and one encounter or use existing dungeon architecture. Do not promise full instance or multiplayer implementation if unsupported. Add one rare and one boss prototype with existing encounter mechanics.
8. Expand quest and encounter coverage only after playtesting XP from entry level 10 toward 20. Add content in small slices, test and commit separately. Optional level 9 entry/early level 20 quests can overlap; map labels remain 10–20.

## Phase 3 — content production loop
For each new biome: approve design sheet → greybox travel and hub → modular art kit → encounter set → quest chain → loot/progression → dungeon/rare/boss → performance and regression → critic review. Only then enable travel in the live build. Planned order: Amberfall, Sunscar, Moonshard, Frostbound, Verdant, Ashen, Hollow, Shattered. Use explicit transit links where the original art map does not provide direct adjacency. Keep the endgame region disabled until its prerequisites work. Introduce mounts, reputation, world events and raids as independent feature decisions, not automatic scope expansion.

## Content targets (long-term, not MVP)
Per full biome: 2–3 hubs, 3–5 camps, 30–50 quests, 8–12 enemy types (variants can share rigs), 3–5 rares, 1–2 dungeons, 1 world boss, 2–3 travel points and 3–5 secrets/resources. Scale these to actual playtime and production capacity. Start Rotwood with a single hub, 5–8 quests, 3 enemy families and one elite encounter; expand after validation.

## Acceptance criteria
- Existing starter quests, saves, combat, inventory and UI still work; migration is backward compatible or explicitly documented and tested.
- Ten planned definitions load with unique IDs; invalid references fail validation with helpful errors. No inaccessible content shown as playable.
- Player can walk into Rotwood, discover the region, return, save/reload and respawn without getting stuck or duplicating rewards. Pet follows or recovers if supported.
- Quest chain completes from fresh and migrated saves. Encounter levels stay fixed; XP and loot are measured and reviewed. No blocking gaps in the route.
- Combat telegraphs remain visible in fog; navmesh routes avoid unwalkable geometry; no obvious asset clipping or missing textures in critical paths.
- Record reproducible test steps, screenshots, baseline-vs-new performance, known issues and changed files. Run existing automated tests and report failures, including unrelated pre-existing failures.
- If AICritic exists, run its supported review/exploration workflow independently; provide actual evidence. Missing evidence is NOT EVALUATED, never an invented pass. Fix blocking issues before moving to biome 3.

## Suggested PR sequence
1. Discovery + tests + proposed data contracts. 2. Registry + Greenwood adapter. 3. Region loading, transitions and world-map metadata. 4. Rotwood greybox + travel tests. 5. Art and ambient profiles. 6. Combat/spawns. 7. Quest and reward integration. 8. Playtest, critic, optimization and release toggle. Keep each change reversible and avoid large unrelated refactors.
