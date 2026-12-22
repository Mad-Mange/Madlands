# Roadmap

Every phase ends in something playable and tested. Architectural decisions are in [architecture.md](architecture.md) and [adr/](adr/).

## ✅ Phase 0 – Foundation (done 2026-10-16)

- [x] .NET 10 SDK, `.gitignore`, `.gitattributes` (LFS), `CLAUDE.md`
- [x] Solution: Shared, ClientCore, Server, Content, Bots, Tests and ContentTool. All build output goes to `/artifacts`
- [x] Unity 6 project (URP) with Shared and ClientCore as local packages, plus an asmdef guard against engine code
- [x] `deploy/docker-compose.yml` (Postgres + Seq) for Phase 2
- [x] Docs: architecture, ADR 0001–0007, game design draft

## ✅ Phase 1 – Walking skeleton (done 2026-10-16)

- [x] Server
  - [x] 20 Hz loop and LiteNetLib with a handshake and protocol version
  - [x] Dev login
  - [x] (mapId, instanceId), AoI grid, spawn/despawn
  - [x] EntityMoves chunked per MTU
- [x] Movement validation: clock, speed, map bounds, height map and NaN. Corrections with acknowledgement
- [x] Rate limits, violation counting, and kicks with a reason
- [x] Client
  - [x] WoW-style controls and camera, jumping without air control, autorun
  - [x] Interpolation and dead reckoning of other players
  - [x] Clock sync and a debug overlay (F3)
- [x] Code-generated test world and Export Map (height map) to `content/maps/0001`
- [x] Bots: 200 of them, using the same client code as the game
- [x] 46 tests, including real UDP integration
- [x] **Measured:** 200 bots + 1 client, 0 corrections, average tick 0.4–0.9 ms

**Open:** playtest controls and feel with two clients (see README).

## ✅ CI

- [x] GitHub Actions: build, all tests (with a PostgreSQL service) and content validation on every push and PR

## ✅ Phase 2 – Accounts, characters, persistence (done 2026-10-16)

- [x] PostgreSQL with DbUp migrations (embedded SQL, applied at startup). `--db memory` for runs without Docker
- [x] Accounts: register and log in over the HTTP account API with Argon2id hashes (PHC strings) and session tokens
  (SHA-256 hashed at rest, 24 h). In production the API sits behind a TLS reverse proxy
- [x] Brute-force protection: failed logins limited per account, requests limited per IP, constant-time "no such user"
- [x] Characters: create, list, select and soft-delete. Names unique per realm and case-insensitive. 10 per account.
  Races and classes are content (`content/races.json`, `classes.json`)
- [x] Player entity ids are persistent (`EntityGuid` = Player + character id)
- [x] Write-behind saving on logout, every 60 s and on shutdown. The game tick never waits for the database
- [x] One character per account in the world: a new login drops the old connection
- [x] Login, character select and create screens in UI Toolkit, plus an Esc menu. The client loads the map scene the server names
- [x] 72 tests, including a full realm restart on PostgreSQL. CI on GitHub Actions
- [ ] ~~Localization~~ moved to Phase 5: all UI text is already in UXML, ready for string tables

## ✅ Phase 3 – Core combat (done 2026-10-16)

- [x] Map export part 2: static colliders → `collision.bin`, `CreatureSpawnPoint` markers → `spawns.json` (ADR 0009)
- [x] Navmesh built at server startup with DotRecast (0.5 s for the test map); line of sight against terrain and obstacles
- [x] Targeting (click, right-click attack, Tab), auto-attack with the melee hit table (miss, dodge, parry, crit), armor
- [x] Spells and auras per ADR 0005: cast times, interrupts, cooldowns, global cooldown, projectiles, area effects,
  damage and heal over time, slows, roots, stuns, absorbs, stat buffs. 19 spells as data
- [x] Stats from class, race and level plus aura modifiers. Mana, rage (from dealing and taking damage) and regeneration
- [x] Three classes with 5–6 abilities each: Warrior (rage), Shardmage (mana, ranged), Warden (mana, healer)
- [x] Creatures as data: 5 templates, spawns from the map, AI (wander, aggro with line of sight, call for help, chase
  along the navmesh, threat, leash/evade), corpses and respawns, a training dummy, a caster that keeps its distance
- [x] Factions and reactions (hostile, neutral, friendly), shared by server and client
- [x] Death and release, experience (classic formula, gray levels), level-ups that teach spells, levels 1–10
- [x] HUD in UI Toolkit: unit frames, auras, cast bars, action bar with cooldowns, experience bar, tooltips, errors,
  chat, death panel, nameplates and floating combat text
- [x] GM commands (`.tele`, `.spawn`, `.level`, `.xp`, `.kill`, `.god`, `.aura`, `.cast`, `.info` …) and say chat
- [x] The server sends the client its display data at login (ADR 0008): content changes need no client rebuild
- [x] Persistence of experience, health and power; GM levels on accounts (migration 0002, `set-gm` command)
- [x] Bots fight creatures (`--mode fight`). Measured: 200 fighting bots, 0.8–1.1 ms average tick, p99 2–7 ms, 0 corrections
- [x] 98 tests, including combat end to end on a real realm (auto-attack kills, aggro and evade, casts and interrupts,
  refused casts, auras, death and release, chat, persistence)

**Open:** playtest the feel of combat (numbers, pacing, controls). All numbers are in `content/` and `StatFormulas.cs`.

## ✅ Phase 4 – Items, loot, economy, quests (done 2026-10-18)

- [x] Items as content (`content/items.json`, ADR 0010): quality, equip slot, stats, weapon damage and speed, stacks, prices, use
  spells and bags. 45 items, schemas for all new content files
- [x] Bags and inventory: 20 equipment slots, a 16-slot backpack and four bag slots. Move, swap, stack, split and destroy;
  two-handed weapons push the shield into the bags; only empty bags move. All rules in one tested class (`Inventory`)
- [x] Equipment that affects stats and the weapon swing; weapons and shields are visible in hand (`displayId`)
- [x] Loot tables (`content/loot.json`) rolled for the tapper; quest items only drop while a quest needs them; loot window,
  sparkling corpses, shift-right-click takes everything
- [x] Vendors and money (copper, silver, gold): buy, sell, sell all junk
- [x] Consumables: food and drink (break on combat, new `periodicEnergize` aura effect), healing and mana draughts
- [x] A data-driven quest system (`content/quests.json`, ADR 0011): givers and enders, prerequisites and chains, kill, collect,
  talk and explore objectives, rewards with a choice, experience falling off for high levels
- [x] Quest log (L), quest tracker, NPC dialogs, "!" and "?" over NPCs computed per player by the server
- [x] The Mirewatch Post at the spawn: Captain Edda Brand, Old Tamsin and Quartermaster Holt with 8 quests and a vendor
- [x] UI: bags (B), character sheet (C), item tooltips, loot, vendor and quest windows, drag and drop, a micro menu
- [x] Persistence: money, items and quests saved in one transaction (migration 0003); class starting kit on first login
- [x] GM commands `.additem`, `.money`, `.quest add|complete|reset`
- [x] Bots loot (and throw away junk when full). Measured: 200 bots, 0.9–1.5 ms average tick, p99 2–7.6 ms, 0 corrections
- [x] 132 tests, including loot, vendors, all four objective types, consumables and relogging on a real realm

**Open:** playtest the item and quest loop: drop rates, prices, quest experience and the reward choices. All numbers are in `content/`.

## Phase 5 – Vertical slice: the first real zone (the "is it fun?" gate)

- [x] Low-poly art made in Blender ([ADR 0012](adr/0012-art-pipeline-blender.md), `art/`): models are Python scripts that
  export FBX, kept very simple first and refined later. Done: the two races (Brightvale Human, Korrin), the humanoid
  NPCs (recolored per display), the creatures (frog, wolf, training dummy, each with idle, walk, run, attack, hit and
  death), the beasts of Hollowmere (boar, bear, crocodile, the world boss, spider, shardling), all nine weapons and
  shields, and 40 props (trees, rocks, reeds, cottages, an inn, watchtowers, palisades, tents, stalls, ruins...).
  Worn gear is visible on characters (protocol v8): body armor recolors the gear regions, and modeled pieces
  (`art/blender/gear.py`, 2026-10-21) show the rest: helmets, hoods, hats, shoulder pads, mantles, cloaks, robe
  skirts with bell sleeves, breastplates and aprons. Every race's model carries each piece, built from its own
  proportions and skinned to its skeleton (a robe's skirt follows the thighs, a cloak's hem swings back when
  running); the NPCs wear them too. The same day the mirelings got a model of their own, the frog, wolf, boar,
  bear, spider and shardling were remodeled, and so were Mirewatch (gates, palisade, inn, cottages, well, stalls,
  watchtowers), the trees, rocks and clutter of the valley, and the weapons.
  The two races were remodeled after classic fantasy MMOs (2026-10-20): heroic proportions with big deltoids and a
  tapering torso, faces with brows, eyes and a strong nose, swept hair, the Korrin's braided beard and topknot,
  fists, cuffed boots, belts with buckles, and darker trims that follow the gear colors. Hair hides under helmets
  and hoods; the avatar now maps the chest and shoulders, so the clips' torso twists play
- [x] Localization, English first ([ADR 0013](adr/0013-localization.md)): every interface text comes from a string table
  (`Resources/Localization/en.json`, 278 keys) through `Loc.T` or `#key` in UXML, with a language setting. Our own
  tables instead of Unity's package (no Addressables). Game content from the server is still English
- [x] Rebindable key bindings (two keys per action) and a settings window: mouse sensitivity and inversion, interface
  scale, window mode, resolution, vsync and quality (Esc > Settings, or on the login screen)
- [x] Animations retargeted to a shared humanoid rig: 16 clips made once (idle, walk, run, backpedal, strafe, jump,
  fall, sit, three attacks, casting, hit, death) and played on every race through a small Playables graph, with
  attacks on the upper body only so the legs keep running. The player's model comes from the race (protocol v7)
- [x] 1–2 races and 3 classes (tank, DPS, healer): Brightvale Human and Korrin; Warrior, Shardmage and Warden
- [x] A level 1–10 zone: **Hollowmere** ([zone guide](zones/hollowmere.md)), 1 km of valley around a shallow mere,
  generated by code (`HollowmereBuilder`). The hub village Mirewatch, Westbrook's farms, the Reedfen marsh, the
  Greywood, the Shardscar quarry and the Drowned Ruins; 30 quests in six chains, 15 creature types, 10 NPCs and the
  world boss Gloomjaw in its lagoon. Area names on the minimap and when you enter them
- [x] Rested experience (as in WoW): resting in Mirewatch (a rest area, `restAreas` in map.json) or logging out there
  builds up a pool, a quarter as fast when logged out elsewhere; kills give double experience until it runs out
  (2.5% of the level per hour, at most 150%, in `levels.json`). A darker stretch on the blue experience bar shows it,
  "Zzz" on the portrait while resting (protocol v11)
- [x] Sprint: hold Shift to run 40% faster on stamina (about 5 s, refills after a short rest), shown under the
  player frame. The server simulates the same stamina and only allows the speed while it lasts (protocol v9)
- [x] A second boss: Ruukhar the Slagborn in the Cinder Cut past the Shardscar quarry, the one Lieutenant Vorn answered to
  (Brannoc's quest "The One Vorn Answered To", rare rewards: a cleaver, pauldrons, a skull hood). A hunched brute in
  slag-iron plate with a beast's skull for a hood, made in Blender with his own clips; a telegraphed area slam to run
  from, a stacking burn and an enrage below 30% health (`healthBelow` on creature spells)
- [x] Gatherable objects: glowcap mushrooms at the feet of the Greywood's trees shine while Old Tamsin's quest "Glowcaps
  for a Salve" needs them; right-click to pick, they grow back after 45 s (`content/objects.json`, protocol v13)
- [x] Chests, first come, first served: weathered chests (coin, food, draughts, now and then a tonic or a green) about
  Westbrook and the old mill, the Greywood and Reedfen's mireling camps, bandit strongboxes (more coin, elixirs, a green
  one time in five) in the bandit camp and the quarry. One chest of each place's pool is out at a time; emptied, it
  comes back 5 or 10 minutes later at another place of the pool. They shine, and the lid swings open while you look
  inside (`loot` objects and map pools, ADR 0010, protocol v15)
- [x] Action bar arranged by the player: Shift-drag buttons between slots or off the bar, drag spells from the spellbook (P)
  onto it; newly learned spells go into the first empty slot. Saved per character (`ActionBarLayout`). Two rows of
  twelve (the upper row has no keys by default: bound in Settings). Potions, food, drink and elixirs go on it too:
  drag or click them there from the bags; a button shows how many are left and the cooldown, and uses the first stack
- [x] Long buffs, as in WoW: the Warden's Oakheart (Stamina, so health) and the Shardmage's Shard Insight (Intellect,
  so mana) last 30 minutes and can be cast on others; Holt sells elixirs (Stamina, Intellect) and tonics that restore
  health or mana every 5 seconds for 10 minutes. Long buffs survive logging out
- [x] Item comparison: tooltips of gear that is not worn show what equipping it changes (damage per second, armor,
  stats; green better, red worse) and the worn items it would replace beside them ("Currently Equipped")
- [x] Character select shows each character's level in a badge
- [x] NPC symbols: what an NPC is (`role` in creatures.json: general goods, innkeeper, weaponsmith) shows as a small
  symbol over its head (unless a quest mark is), a title under its name ("<Innkeeper>") and on the maps. The symbols
  are low-poly models rendered by `art/blender/icons.py` (protocol v12)
- [x] Minimap (north up, zoom, players, NPCs and quest marks) and world map (M) with the places active quests send you
  to: the place to explore, or circles where the creatures to kill (or that drop the items to collect) live and where
  the NPC to talk to stands, worked out from the spawns (protocol v10), also on the minimap. Export Map renders the
  map image from above. A finished quest shows a gold "?" where it is turned in, from anywhere: labeled with the
  NPC and the quests on the world map, on the minimap's rim pointing the way when it is out of sight (protocol v14).
  The world map's labels show each quest's level in its difficulty color (gray, green, yellow, orange, red); the
  target frame shows the target's level in the same colors, gray when a kill gives no experience (ClientCore `Difficulty`)
- [x] Sound and music: three synthesized music loops (Mirewatch, the valley, the drowned ruins) and five ambience
  loops that cross-fade with the area you are in; footsteps (grass, wood, splashing through water), swings, hits,
  spells by school, loot, coins, windows, quest and level jingles; volume sliders (Settings > Sound). Effects from
  Kenney's CC0 packs, everything else made by `art/audio/` ([CREDITS.md](../CREDITS.md))
- [x] Characters remodeled after reference sheets for the three classes (2026-10-27): heads, fists, hair and beards are
  sculpted like clay from shapes blended into each other (`art/blender/sculpt.py`: signed distance functions sampled
  along rays, so the resolution is a parameter) and shaded smoothly: square jaws, heavy brows, eyes with lids, thick
  swept hair with a beard and mustache, the Korrin's great beard with locks and braids, a crest gathered into a knot.
  Arms and legs are one surface each that bends at the elbow and knee, the trunk one surface with pecs and shoulder
  blades. Body, hair, beard and every gear piece are separate meshes in three levels of detail (`_LOD0` .. `_LOD2`,
  grouped by the client into a LOD group: about 9k triangles for a bare character up close, 2-3k far away). New gear
  for the classes' looks: tabards, a cowl with its hood thrown back, the shardmage's long coat with split tails and a
  glowing crystal, the warden's laced leather jerkin with a fur collar and belt flaps (warriors and wardens look apart
  from the start), a warden's harness and a cloak with the Greywood's tree, breastplates with tassets, gilded rims and
  the knights' star; new characters start in their class's look and Captain Brand wears the knight's plate. Two shields
  after the sheets: the knights' round steel shield with a gilded star (Captain Brand's, item 1037) and a warden's
  teal shield with the Greywood's tree (now the Mossback Scale Shield's look).
  `art/blender/lookbook.py` renders outfits (sides, poses, faces) to compare with the reference sheets
- [x] Beasts and spells remodeled (2026-10-28): the wolf, the boar and the bear sculpted like the heroes (bodies blended
  from masses of muscle, legs that bend at the joints, muzzles, paws, split hooves); the frog in one piece with a mouth
  that opens, the spider with jointed, banded legs, the crocodile with armor plates and interlocking teeth, Gloomjaw
  with crystal clusters; the shardling of chipped rock,
  Ruukhar's skull hood and the cleaver he drops; the Cinder Cut's slag pools (lying along the slope), slag heaps,
  shard crystals and giant skull. Spell effects are models from `art/blender/effects.py` instead of Unity primitives:
  bolts by school (a crystal, a star, a fireball, a leaf) with trails of flecks, bursts and flashes, a frost nova that
  raises ice crystals, a bolt growing between a caster's hands, a target ring with arrowheads, a gem over loot
- [x] The land livened up (2026-10-29): the valley floor rolls in swells and knolls, Shardscar and the mountains are
  stepped into cliff bands with grassy ledges, camps stand on level ground. Terrain layers painted from code with normal
  maps (`GroundPainter`: grass, a sunlit meadow, earth, rock, mud, forest floor, a pebble beach, snow), forest floor under
  every tree and trodden earth round the camps; ground cover from `art/blender/landscape.py` scattered by the terrain
  (grass tufts, tall grass, three kinds of flowers in drifts, ferns, pebbles; one vertex-colored material, swaying in the
  wind); copses, pines on the mountainsides, cliffs, outcrops and a spire; water built over the terrain when the map
  loads, colored by depth, with foam along the shore, and water lilies
- [x] Characters from Tripo (2026-11-04, ADR 0014): `art/blender/tripo.py` turns a textured Tripo model in a T-pose into
  a character on the humanoid skeleton, in three levels of detail. The mire frogs became the Mire Croakers, a frog-folk;
  Old Tamsin's two quests and the frog items were rewritten to suit
- [x] The classes' own models from Tripo (2026-11-04, ADR 0014): each class shows its model whatever the race (`displayId`
  on the class), holding its weapon. `tripo.py` bakes an A-pose into a T-pose, corrects the automatic weights of arms and
  skirts, and takes models rigged by Tripo (the classes and the Mire Croaker), whose hands close round what they hold.
  Staffs are shorter and stand clear of the arm, a bare hand hangs straight. Worn armor no longer shows on players
- [x] Ruukhar the Slagborn from Tripo (2026-11-08, ADR 0014): a one-eyed brute on the humanoid skeleton, playing the
  heroes' clips instead of his own, holding the Slagborn Cleaver (creature equipment) at 1.5 times its size. Built
  with a human's hip height so the clips' strides fit, then scaled up 1.3 times in the client. `brute.py` is gone
- [x] Gloomjaw from Tripo (2026-11-09, ADR 0014): `tripo.py` takes four-legged models too, rigged onto the beasts'
  skeleton (bones placed by its `MODELS` row, automatic weights) with the crocodile's clips, the legs swinging under the
  body. The sculpted Gloomjaw and its crystals are gone from `beasts.py`
- [x] Motion-captured clips (2026-11-09, ADR 0015): idling, running, jumping, attacks, casts, hits and deaths from
  Quaternius's CC0 Universal Animation Library (`motions.py`), retargeted onto every humanoid; walking, strafing and
  sitting stay scripted. Held weapons turn forward and staffs stand upright whatever the clip does with the arm
- [x] Arms clear of the body (2026-11-10, ADR 0015): the classes' bulky models hold their upper arms out from their
  sides out of attacks and casts, and a held weapon points a little outward, so neither sinks into the body or legs
- [x] Hollowmere's folk from Tripo (2026-11-17, ADR 0014): Captain Edda Brand, Old Tamsin, the Shard Bandits and their
  shardcasters, Lieutenant Vorn, the mirelings and their oracles (the same model, recolored), rigged in AccuRIG.
  `tripo.py` reads AccuRIG's USD export, folds its extra bones into ours and hangs long coats from the hips
- [x] Music from Suno (2026-11-24, ADR 0016): three-minute takes for the valley, Mirewatch, the Greywood, Reedfen and
  the drowned places, played in turn with a pause between them; a title theme for the login, and boss music while
  Ruukhar or Gloomjaw fights nearby. `art/audio/suno.py` trims, fades and levels the WAV originals. The synthesized
  themes are retired
- [x] The Warlock and companions, steps 1-3 (2026-11-28, [docs/Warlock](Warlock/README.md)): the fourth class with
  Shadow Bolt, Soul Rot, Life Tap, Drain Life, Curse of Weakness, Fear and Health Funnel, and a companion system any
  class can use: one summoned creature per player that follows, stays, defends, attacks on orders or by its reaction
  (passive, defensive, aggressive), uses its abilities with autocast and keeps up with its owner. The Ember Imp and a
  pet bar under the player frame; placeholder models for now
- [ ] The Warlock, steps 4-6: the Void Guardian (taunt), the Shadow Hound and the Doom Bringer, the Voidweaver and pet
  models from Tripo, balance
- [x] A movable interface (2026-11-28): Esc menu > Edit interface drags and resizes every HUD frame, saved per machine;
  the pet bar is compact and movable, and the Warlock's companion comes back at login
- [x] Biomes and Rotwood Marsh (2026-11-30, [docs/Biomes](Biomes/README.md)): ten regions from level 1 to 100 as
  data, travel between maps (the server's first cross-map transfer, home stones and GM teleports included), discovery
  per character, the level cap raised to 20, roads out on the zone map and minimap and the painted world map on a
  right-click; Rotwood Marsh (map 2, levels 10-20) as the first new zone, generated by `RotwoodBuilder` with the shared
  `ZoneKit`: Reedwatch and Mirecross, nine quests, three enemy families, an elite, a rare and a boss
- [x] Rotwood Marsh to level 20 (2026-12-01, [docs/zones/rotwood.md](zones/rotwood.md)): two more acts for 13-20,
  Mirecross's creek and Pike's Landing, Fenhold (a forward camp and inn), the Mudgut Wallows and Blackwater Fen with the
  Drowned Abbey and the Shard Pool; 22 quests, five new kinds of foe, three named foes and the Blackwater Heart for a
  group; gear for 13-20, potions, gathered crystal and strongboxes; quest experience scaled to reach the cap
- [x] Class abilities to level 20 (2026-12-01, [classes.md](classes.md)): a new ability at every even level for all four
  classes (25 new, each with an icon, and icons for the Warlock's first eight), the spell effects `interrupt` (with a
  lockout) and `dispel`, fears around the caster
- [x] The Amberfall Highlands, levels 20-30 (2026-12-01, [zones/amberfall.md](zones/amberfall.md)): the cap raised to 30,
  map 3 with Coppergate, Copperdeep's mine and deep pit, the Amber Woods and Tarn, Amberwatch and Splitrock Hold and the
  Slate Crags; 26 quests, 13 kinds of foe with three named, an elite and Kragg the Breaker; gear for 20-30, greater potions
- [ ] Rotwood and Amberfall to an AICritic PASS (Rotwood: IMPROVE 5.55 in AI mode, fixes in, 2026-12-01)
- [ ] Replace the other NPC models with Tripo models, one at a time
- [ ] First deployment to a VPS and playtests with friends (prepared: [deployment.md](deployment.md), Caddy for TLS,
  SIGTERM saves everyone, production database password)

## Phase 6 – Social

- [x] Chat channels (2026-12-22, [docs/Social](Social/README.md)): say, yell, emote, whispers across maps with /r, and
  the map's General channel; WoW's slash commands, a channel header in the input that switches as you type, sticky
  channels, colors per channel and a whisper chime (protocol 25). Party and guild chat come with groups and guilds
- [x] Groups (2026-12-22, [docs/Social](Social/README.md)): invitations with a popup, up to five members with a leader,
  `/invite` `/kick` `/promote` `/leave` and party chat `/p`; party frames (health, power, level, leader, dimmed when far,
  offline or dead; click to target, right-click menu); kills share experience (classic group bonus, split by level)
  and quest credit among members within 100 m; items go round robin, quest items to each member who needs them, money
  is split (protocol 26). Members stay grouped over logging out
- [ ] Friends list and guilds
- [ ] Player-to-player trade and mail, both transactional

## Phase 7 – Instances and dungeons

- [ ] Instance servers. They reuse `(mapId, instanceId)`, so the model already exists
- [ ] Boss scripting with phases, timers and abilities
- [ ] Loot rules (need/greed) and lockouts
- [ ] The first 5-player dungeon

## Phase 8 – Bigger world and operations

- [ ] Several zones, seamless transitions and flight paths
- [x] Mounts (2026-12-02, [ADR 0017](adr/0017-mounts.md)): riding is an aura (+60%, until dismissed, off in combat or
      when casting), the mount an item; the Coppergate Pit Pony from "Feed for the Pit Ponies" in Amberfall
- [ ] Graveyards and hearthstone
- [ ] **Splitting the monolith** into login and one or more world servers along the module boundaries
- [ ] Layering when a zone fills up
- [ ] Monitoring (Prometheus/Grafana), backups and a launcher/patcher (Addressables)

## Phase 9 – Depth (ongoing)

- [ ] Talents and specializations
- [ ] Professions: gathering and crafting. First step (2026-12-02, [ADR 0018](adr/0018-crafting.md)): recipes are spells
      made at an NPC's station from gathered materials, Dagna's forge in Amberfall; no skills or learned recipes yet
- [ ] Auction house and reputation
- [ ] PvP: duels first, then battlegrounds
- [ ] Achievements and raids

## Phase 10 – Launch and live ops (ongoing)

- [ ] Alpha and beta
- [ ] Load tests with bots
- [ ] Basic anti-cheat
- [ ] Account security
- [ ] Legal: GDPR, terms of service, asset licenses and possibly payments

## Tech debt and follow-ups

- **Players are not checked against walls**, only the terrain. Reject moves that cross obstacle triangles, with
  tolerance for the client capsule sliding along colliders (ADR 0009).
- **Combat balance is a first guess.** Tune with real playtests; the formulas are in `StatFormulas.cs`.
- ~~**Action bar layout is automatic**~~ (done 2026-10-19): players arrange the bar themselves (Shift-drag, the spellbook).
  **Open:** the layout is saved on this computer (per realm and character), not on the server, so it does not follow
  the player to another machine.
- **No spell queueing:** pressing a key just before the global cooldown ends does nothing (WoW queues it).
- ~~**Kill credit and loot go to one player.**~~ (done 2026-12-22): groups share credit, experience and loot.
  **Open:** one loot rule only (round robin); no need/greed rolls for good items, no master looter.
- **Items have no per-instance ids or properties** (durability, enchantments). Trade and mail (Phase 6) need instance ids
  and transactional transfers (ADR 0010).
- **No buyback at vendors:** a mis-sold item is gone.
- ~~**Consumables cannot go on the action bar**~~ (done 2026-10-20): items share the slots with spells.
- **Quests:** no quest-starting items, escort, timed, repeatable or daily quests yet (ADR 0011).
- ~~**Only weapons and shields are visible on characters**~~ (done 2026-10-19): armor shows as recolored regions and
  modeled pieces (`GearVisuals`, `art/blender/gear.py`, 2026-10-21). More pieces (gloves, boots, belts as meshes)
  are a new function in `gear.py` each; the display ids stay.
- **Tree crowns have no colliders**, so they block neither line of sight nor the camera.
- **Only male bodies, two races.** The shardmage's reference sheet shows an elven woman: that needs a body type chosen at
  character creation (saved with the character, sent with its display) and an elf race with its own proportions and head.
- **Gear pieces bend rigidly or by simple blends:** a long coat or tabard still cuts into a thigh swung far forward.

- ~~**Bandwidth**~~ (done 2026-10-18): `EntityMoves` entries are packed (guid as type + varint, ~2 mm positions, 16-bit
  yaw and velocity: about 24 bytes instead of 42) and far entities are sent at 5 Hz (50–100 m) or 2.5 Hz (beyond 100 m).
  200 bots seeing each other: 2–3 MB/s out instead of 8–15 MB/s.
- **Tick spikes:** p99 and max sometimes reached 8–17 ms under bot load. Profile GC and scheduling, and run the bots on another machine when measuring.
- **Movement timestamps:** the server stamps with receive time, which adds some jitter over the internet. Consider mapping the client's (already validated) time instead.
- ~~**IMGUI is still used for the debug overlay (F3)**~~ (done 2026-10-19): it is a UI Toolkit panel you can drag with the mouse.
- **LiteNetLib reports 0 RTT in threaded mode.** The overlay uses our own Ping/Pong measurement instead.
- **Addressables** get installed when first needed (asset streaming). Localization uses our own tables (ADR 0013).
- ~~**TLS for the account API**~~ (done 2026-10-18): `deploy/Caddyfile` and [deployment.md](deployment.md); the API binds to
  loopback behind the proxy (`--api-bind`, `--trust-proxy`), and a public realm refuses to start with plain-HTTP passwords.
- ~~**Session cleanup**~~ (done 2026-10-18): expired sessions are deleted at startup and every hour.
- **The game connection (UDP) is not encrypted:** the session token travels in the first UDP message. Exchange a key over
  HTTPS for the handshake before a wider public test (fine for playtests with friends).
- **Quick-login button** on the login screen (playtest shortcut: one account, the public dev password, local-network
  servers only). Remove it before any public test.
