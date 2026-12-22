# Madlands – notes for AI sessions

WoW-like MMORPG. Unity 6 client (URP) + authoritative .NET 10 server + shared C# code.
**Language:** the user chats in Swedish — reply in Swedish. But the **entire project is English**: code,
comments, in-game UI text, docs, README, commit messages, GitHub description, file names, lore. Never write
Swedish into repo files (non-ASCII *test data* like "Räksmörgås" in ProtocolTests is intentional).
Roadmap and phase status: `docs/roadmap.md`. Architecture and the lock-in decisions: `docs/architecture.md`, `docs/adr/`.

## Layout

| Path | What |
|---|---|
| `shared/Madlands.Shared` | Protocol, movement rules, ids, `UnitValues`, `FactionTable`, `SpellInfo`, `ItemInfo`/`ItemRules`/`ItemPos`/`Money`, `QuestInfo`, height map + collision mesh formats. Compiled by dotnet AND Unity (local UPM package). |
| `shared/Madlands.ClientCore` | Engine-free client logic (GameClient with unit state/auras/casts/cooldowns, inventory, quest log, loot and NPC dialog state, ClientGameData, ClockSync, InterpolationBuffer, MovementSender). Used by Unity client and bots. |
| `server/Madlands.Server` | One realm process (`ServerHost`): UDP game server (20 Hz loop, map instances, AoI, movement validation), combat (`Combat/`: CombatSystem, SpellSystem, AuraSystem, StatFormulas), items (`Items/`: `Inventory` rules, ItemSystem, LootSystem), quests (`Quests/`: QuestSystem, QuestLog), creature AI (`AI/`), chat + GM commands (`Commands/`), HTTP account API (`Api/`), persistence (`Persistence/`: Postgres + in-memory, DbUp migrations, write-behind `CharacterSaver`), Argon2id auth (`Auth/`). |
| `server/Madlands.Navigation` | DotRecast navmesh (built at server startup from height map + `collision.bin`) and line-of-sight ray casts. |
| `server/Madlands.Content` | Loads + validates `content/` (JSON + binary), cross-checks references. Server/tools only. |
| `server/Madlands.Bots` | Headless bot players (register/login via the API, then hunt creatures or wander) for load/integration testing. |
| `server/Madlands.Server.Tests` | xUnit: protocol roundtrips, world logic, client core, real HTTP+UDP realm tests (`TestRealm`), Postgres tests (`[PostgresFact]`, skipped if no DB). |
| `tools/Madlands.ContentTool` | `validate` content (same checks as server startup; used by CI). |
| `tools/AICritic` | AI Builder/Critic (Python, `README.md`): Codex reviews builds (`/critic`, `/critic-audit`), playtests the game through the Playtest Controller (`/critic-explore`), and reviews fix loops built by Claude (`/critic-loop`). Runs land in `tools/AICritic/runs/` (gitignored). |
| `art/` | Low-poly art as Python scripts for Blender (ADR 0012, `art/README.md`): `blender/build.py` exports FBX into `client/Assets/Madlands/Art/`; characters are sculpted from blended shapes (`blender/sculpt.py`) in three LODs, `blender/lookbook.py` renders them in outfits; `blender/motions.py` takes motion-captured clips from Quaternius (ADR 0015); `audio/` synthesizes the sounds and imports the Suno music (ADR 0016) as OGG into `Audio/`. |
| `client/` | Unity project. Our code: `client/Assets/Madlands/{Scripts,Editor,UI}`. Scenes: `FrontEnd` (boot, UI, camera, networking) + `World_NNNN` map scenes loaded additively by mapId. In-game windows (bags, character, loot, vendor, quests) are plain C# classes owned by `HudController`, styled by `UI/Windows.uss`. |
| `docs/zones/` | Zone design: map, story, NPCs, creatures and quest chains (`hollowmere.md`, `rotwood.md`, `amberfall.md`). |
| `docs/classes.md` | The four classes' abilities by level. Every class learns one at every even level up to the cap, and every class ability needs its icon (`art/blender/icons.py`): a `ContentTests` check fails otherwise. |
| `content/` | Game data: races, classes, factions, spells, creatures, levels, items, loot, quests, world objects (gathered things and chests) (JSON + `schemas/`), `maps/<id>/` (height.bin, collision.bin, spawns.json, objects.json, map.json: written by Unity, Madlands > Export Map). |

## Commands (PowerShell; dotnet may need PATH refresh in old shells)

```powershell
docker compose -f deploy/docker-compose.yml up -d   # PostgreSQL on localhost:15432 (+ Seq on 15341) for the server and the Postgres tests
dotnet build Madlands.slnx                      # all .NET projects (output in /artifacts)
dotnet test Madlands.slnx                       # 130+ tests incl. real HTTP+UDP realm, combat/loot/quests end to end, Postgres
dotnet run --project server/Madlands.Server -- --bind 127.0.0.1 --gm-all           # UDP 17777 + HTTP 7780, PostgreSQL, GM commands for all
dotnet run --project server/Madlands.Server -- --bind 127.0.0.1 --db memory        # no Docker; data lost on exit
dotnet run --project server/Madlands.Server -- set-gm <account> 3                  # permanent GM level for one account
dotnet run --project server/Madlands.Server -- set-password <account> <password>   # new password (ends the account's sessions)
# Public realm (docs/deployment.md): --bind 0.0.0.0 --api-bind 127.0.0.1 --trust-proxy --public-host <domain>, Caddy in front
dotnet run --project server/Madlands.Bots -- --count 200 --seconds 60   # fight creatures (--mode wander: just run); server needs --api-rate-limit 0
dotnet run --project tools/Madlands.ContentTool -- validate

$blender = "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe"
& $blender -b --factory-startup -P art/blender/build.py -- [asset ...] [--preview <dir>]   # FBX into the Unity project (+ pictures)
& $blender -b --factory-startup -P art/blender/lookbook.py -- [look ...] [--lod N]         # races in outfits -> builds/lookbook/*.png
& $blender -b --factory-startup -P art/blender/icons.py -- [icon ...]                      # interface symbols as PNG
& $blender -b --factory-startup -P art/audio/build.py -- [sound ...]                       # synthesized sounds/ambience as OGG
& $blender -b --factory-startup -P art/audio/suno.py -- [clip ...]                         # Suno music (WAVs in MADLANDS_SUNO_DIR) as OGG
python art/audio/kenney.py                                                                  # re-import the CC0 Kenney sounds

$unity = "C:\Program Files\Unity\Hub\Editor\6000.6.5f1\Editor\Unity.exe"
# Each: & $unity -batchmode -projectPath client -logFile <log> -executeMethod <method>   (no -quit; methods call Exit)
#   Madlands.Client.Editor.BuildTools.CompileCheck                 -> exit 0 if all scripts compile
#   Madlands.Client.Editor.BuildTools.BuildWindowsFromCommandLine  -> builds/client/Madlands.exe
#   Madlands.Client.Editor.BuildTools.CaptureWorldScreenshot       -> builds/screenshots/editor_*.png
#   Madlands.Client.Editor.HollowmereBuilder.BuildFromCommandLine  -> regenerates World_0001 (Hollowmere) + exports map
#   Madlands.Client.Editor.RotwoodBuilder.BuildFromCommandLine     -> regenerates World_0002 (Rotwood Marsh) + exports map 2
#   Madlands.Client.Editor.AmberfallBuilder.BuildFromCommandLine   -> regenerates World_0003 (Amberfall Highlands) + exports map 3
#   Madlands.Client.Editor.FrontEndBuilder.BuildFromCommandLine    -> regenerates FrontEnd scene + PanelSettings
#   Madlands.Client.Editor.MapExporter.ExportFromCommandLine       -> content/maps/0001/{height.bin,map.json}
#   Madlands.Client.Editor.ArtImporter.ReportFromCommandLine       -> logs every model: size, avatar, materials, clips
#   Madlands.Client.Editor.PlaytestBuild.BuildFromCommandLine      -> builds/playtest/Madlands.exe (+ the Playtest Controller)
# Unity cannot run batchmode while the user has the project open in the editor.

# Visual end-to-end checks (server running). -autoconnect logs in as the lowercased -name with the dev
# password, creating account and character if needed:
builds/client/Madlands.exe -screen-fullscreen 0 -autoconnect -name Tester -screenshot builds/screenshots/world.png -screenshotdelay 7 -quitafter 13
builds/client/Madlands.exe -screen-fullscreen 0 -autoconnect -name Tester -stopat charselect -screenshot builds/screenshots/chars.png -screenshotdelay 6 -quitafter 8
builds/client/Madlands.exe -screen-fullscreen 0 -screenshot builds/screenshots/login.png -screenshotdelay 4 -quitafter 6
# Combat (server with --gm-all): -class picks the class of a new character, -exec sends chat lines/GM commands
# after entering the world, -autofight targets the nearest enemy and uses the action bar.
builds/client/Madlands.exe -screen-fullscreen 0 -autoconnect -name Magetest -class shardmage -exec ".level 3;.tele -60 -62" -autofight -screenshot builds/screenshots/fight.png -screenshotdelay 10 -quitafter 20
# Spell effects are quick: -screenshotburst 40 takes 40 pictures a quarter second apart (fight_1.png .. fight_40.png).
# Items and quests: -open bags,character,questlog,spellbook,map,world opens windows (world: the map zoomed out to the whole world), -talkto "Old Tamsin" (+ -quest 1) opens an NPC dialog (with -open crafting: its station's recipes),
# -loot opens loot of corpses in reach, -gather gathers objects in reach (mushrooms) or opens a chest, -tooltip <item id> shows a bag item's
# tooltip, -markbag 2 marks the slots of bag slot 2 in the bags (as when pointing at it), -maphover -103,-42 points at world x,z on the open map, else
# on the minimap (a quest circle's tooltip), -equip 1020,1210 equips from the bags, -baritems "7=4003,13=4008" puts items onto action buttons 1-24 and
# -pressbar 13,7 presses buttons (a second apart). -face 180 turns the character to a compass direction (framing).
# -autorun runs forward from the start (-autorunafter 6: from 6 s in the world, after a mount's cast), -sprint holds the
# sprint key (test sprint and stamina against the server).
builds/client/Madlands.exe -screen-fullscreen 0 -autoconnect -name Shopper -exec ".money 5000;.tele 10 -142" -talkto "Quartermaster Holt" -screenshot builds/screenshots/vendor.png -screenshotdelay 9 -quitafter 13
```
Then read the PNG to verify (`-screenshotdelay` counts from entering the world, `-quitafter` from startup: leave
room for logging in and the `-exec` lines, sent 0.7 s apart; character names are letters only, so a `-name` with a
digit never gets into the world). Use `-logFile` for the player log. The server keeps characters between client runs:
use a new `-name` per screenshot run, or `.additem` lines add up. From PowerShell `Start-Process`, quote arguments
that contain spaces yourself (`"-exec", "`".tele 3 4`""`), it joins the list unquoted. A running Release server locks
`artifacts/bin/*/release`; build and test with `-c Debug` meanwhile (or run a second realm on other ports:
`--port 17778 --http-port 7790`, client `-httpport 7790`). UDP ports: 17777 development (default), 17778 test realms
(AICritic), 17779 production; 7777 clashed with other games.

## AI critic and playtests (tools/AICritic)

Claude Code builds, Codex CLI judges and playtests in a read-only sandbox. Every mode builds in its own worktree
under `../Madlands-aicritic/` (never the main checkout), plays a fresh in-memory test realm with new test
characters, and scores five weighted criteria: PASS (all scored, >= 8), IMPROVE (< 8), BLOCKED (a criterion
not evaluable or a required step failed). Reports: `tools/AICritic/runs/<run-id>/latest-review.md`.

```powershell
/critic                                   # review the last commit (or --snapshot --paths <files> for uncommitted work)
/critic-audit                             # review the game as it is
/critic-explore combat                    # Codex plays: world, combat, ui, navigation, smoke, warlock or all (camera, gm_tools, map_change: scripted)
/critic-explore all --max-actions 8       # every scenario, at most 8 AI actions each
/critic-explore ui --mode scripted        # the scenario's fixed script, no explorer calls
/critic-loop "Make enemy nameplates readable in groups" --from-run <run-id>   # you fix, Codex reviews, <= 3 rounds
/critic-report                            # the latest verdict, scores, issues and screenshots
# The same from a terminal (no Claude needed):
python tools/AICritic/aicritic.py audit
python tools/AICritic/aicritic.py review --snapshot --paths client/Assets/Madlands/Scripts/UI
python tools/AICritic/aicritic.py explore combat ui --max-actions 6
python tools/AICritic/aicritic.py explore smoke --mode scripted --no-review   # quick controller check
python tools/AICritic/aicritic.py report [run-id]
python tools/AICritic/aicritic.py approve <run-id>      # a person accepts a loop's changes (commit on its branch, never a merge)
python -m unittest discover -s tools/AICritic/tests     # the tool's own tests (no Unity, no AI)
```

- **Playtest Controller** (`Scripts/Playtest/PlaytestController.cs`) exists only in playtest builds
  (`PlaytestBuild` adds the `MADLANDS_PLAYTEST` define) and only runs with `-playtest <folder>`: it reads
  `commands/NNNN.json`, executes one allowlisted action and writes `observations/NNNN.json` plus a screenshot.
  Movement goes through `KeyBindings.SimulatedHeld/SimulatedPressed` (also `#if MADLANDS_PLAYTEST`), the rest
  through the client's own methods like `AutoPlay`. A new action needs a case in the controller, an entry in
  `ACTIONS`/`ACTION_HELP` in `tools/AICritic/orchestrator/playtest.py` (validation) and ideally a scenario step.
- `walk_to` walks a straight line: take a route's waypoints from the server's navmesh (path corners) and pass gates
  through their middle, or the walker sticks on a palisade post the navmesh corner hugs.
- Scenarios are `tools/AICritic/scenarios/*.toml` (goal, class, GM setup lines, start location, script);
  named places are in `locations.toml`. Codex can only pick allowlisted actions; GM commands come only from
  scenario files. Scripts may also use `gm_command` (a developer-menu command by id, e.g.
  `{ action = "gm_command", command = "spawn.entity", args = { creature = 2, count = 1 } }`) and
  `open_developer_menu`, `press_key` (Esc or §), `developer_pick_on_map` and `click_map` (mouse clicks on the
  world map); `gm_tools` is the sample (always scripted, marked as cheats for the critic).
- Never run `aicritic.py run` from inside Claude Code (it starts another Claude and refuses to): use
  `/critic-loop`. Audit, review and explore never change the game; approving and merging stay with the user.
- A loop round plays only the fixed Hollowmere scene (`scenes/hollowmere_smoke.toml`): the critic cannot see a fix
  in another zone and leaves it "unverified". Show such a fix with your own before/after screenshots, and play it
  with `/critic-explore <zone>` once it is on main. `approve` only takes a finished loop (PASS, BLOCKED or three rounds).

## Developer GM menu (docs/GMMenu)

GM sessions (account GM level, or `--gm-all` locally) get a left-docked developer menu: § (the key left of
1, the rebindable `GameAction.ToggleDeveloperMenu`) opens and closes it, Esc also closes it but otherwise still
opens the game menu, `-open gm` opens it for screenshots.
Commands have stable ids (`player.god_mode`, `spawn.entity`, `teleport.location` ...) and a typed schema in
`shared/Madlands.Shared/Game/GmCommands.cs`. Every caller (the menu, the Playtest Controller's `gm_command`)
goes through `GameClient.Gm` (`GmCommandClient`), and every server command through
`server/Madlands.Server/Commands/GmCommandService.cs`. The server checks rights and arguments and logs each
call. A new command needs: an entry in `GmCommands`, a handler in `GmCommandService` (or a client handler
registered with `GameClient.Gm.RegisterLocal` for overlays), a row in `DeveloperMenu.cs`, a test in
`GmCommandIntegrationTests`, and a line in `docs/GMMenu/README.md`. Don't fake unsupported features: show
them as unavailable, with the reason.

## Warlock and companions (docs/Warlock)

Class 4 (Warlock) and a companion system for any class: a creature with a `companion` section in `creatures.json`,
summoned by a `summonCompanion` spell, one per player. Its behaviour is `server/Madlands.Server/Companions/Companion.cs`
(run instead of `CreatureAI`), orders and state go through `CompanionSystem` (`PetCommand` in, `PetState` to the owner),
and the client shows `UI/PetBar.cs` (its frame under the player frame, its bar above the action bar). A companion takes its owner's level and faction, credits its
kills to the owner and leaves with them; it is saved with its owner and comes back at login (`CompanionSystem.Save`/`Restore`). React to who is fighting (a creature's AI target), not to
threat lists: every hit puts both sides on each other's list. Players cannot be feared (they move themselves).
Playtests order companions with `pet_command`; the AICritic scenario is `warlock`.

## Biomes and travel between maps (docs/Biomes)

Ten regions from level 1 to 100 in `content/biomes.json`: Greenwood Valley (Hollowmere, map 1), Rotwood Marsh (map 2)
and the Amberfall Highlands (map 3) are live, the other seven planned (greyed out on the world map, never enterable). The
level cap is 30.
Travel links (a circle on one map leading to a spot on another) move players between map instances: the server sends a
new `Welcome` and re-sends the player's state (`GameServer.Transfer`/`SendWorld`), the client swaps the map scene. The
home stone and `.tele <map> <x> <z>` cross maps too; companions come along. Biomes are discovered once per character
(stable ids, `discovered_biomes`). A new zone is generated by a builder using `Editor/ZoneKit.cs` (see
`RotwoodBuilder`); HollowmereBuilder keeps its own code so the starter zone never changes by accident. Map-specific
test data: Hollowmere's coordinates are only valid on map 1, Rotwood's on map 2; AICritic locations may name a map
(`[x, z, map]`), and the scenario `rotwood` plays the route and a whole quest (the playtest action `quest`).
The zone map marks the roads out (gold: to the next region, also on the minimap's rim); a right-click on it shows the
whole world (`Resources/WorldMap/`: the painted map and where each region's name sits on it, `-open world`).
Zone atmosphere comes from its builder: `GroundMist` sheets on the water and warm point lights in hubs (`ZoneKit`).
Terrain data lives in `Terrain/World_NNNN/` and goes through LFS (`.gitattributes`): a new binary asset path needs
its LFS rule, or the snapshot and the commit get a mangled text copy.

## Chat channels and groups (docs/Social)

Say (40 m), yell (300 m, same map), emote, the map instance's General channel (`/1`), party chat (`/p`) and whispers to
any map (`/w`, `/r`). The client parses the slash commands (`ClientCore/ChatCommands.cs`) and sends `ChatInput` with a channel and a
whisper target; the server refuses channels a client may not write to and routes in `ChatHandler`. Said lines starting
with `.` stay GM commands. `-exec` lines go through `GameClient.SendChatLine`, so `-exec "/w Bob hi"` works. Chat lines
are labels without rich text: player text never renders tags. `-open chat` opens the input for screenshots (`-open reply`:
a whisper to the last whisperer, so `-exec "/w <own name> hi"` first shows the whisper header).
Groups (`Social/GroupSystem`, realm-wide on the main loop) key members by character guid, so they survive logging out
and map changes but not a server restart. Who a kill rewards is `CombatSystem.Rewarded` (group members on the map within
100 m); experience, quest credit and loot all follow it, and every `Loot` item is owned by one member (`For`), or by
anyone for chests. `/invite`, `/kick`, `/promote` and `/leave` also work in `-exec`; `-acceptgroup` makes a client
accept every invitation (party frame screenshots).

## Movable HUD frames (interface editor)

Esc menu > Edit interface (`-open layout` for screenshots) lets the player drag every HUD frame anywhere and resize it
(50-150%) by the grip in its corner or the wheel. `UI/HudLayoutEditor.cs` draws the handles and applies the placements
as inline styles; the model (`ClientCore/HudLayout.cs`: per frame id an anchor per axis, the distance to it and a scale;
tests in `ClientCoreTests`) is saved in `Preferences.HudLayout`, per machine. A new HUD frame needs a `Register` call in
`HudController.BuildLayoutEditor` with a stable id (the saved key: never rename one), and must be hidden with the `hidden`
class, not an inline `display`, so the editor can show it while editing. `-hudlayout "<text>"` applies an arrangement
for one run without saving it (`petbar=c,0,e,200,0.7;chat=e,20,c,0,0.8`: anchor s/c/e and distance for x, then y, then
the scale).

## Gotchas learned the hard way

- Setting `UIDocument.panelSettings` from an editor script is NOT persisted: set the serialized field
  `m_PanelSettings` via `SerializedObject` (FrontEndBuilder does). Symptom: UI invisible in builds, no errors.
- Unity has its own `UnityEngine.CharacterInfo`; avoid type names that clash with UnityEngine in Shared.
- `ScreenCapture.CaptureScreenshot` does include UI Toolkit; if UI is missing, the UI is really not rendering.
- Content enums are camelCase strings in JSON (`"powerType": "rage"`); spell flags are a string list.
- `GameData` (spells, factions, classes, XP table, items, quests) is built from content at server startup and sent
  at login (ADR 0008): content changes need a server restart, not a client rebuild.
- URP uses linear color space: UI Toolkit backgrounds with even 5% transparency let bright text behind them show
  through. Windows and tooltips use opaque backgrounds.
- GM commands of GM accounts have their own rate limit (`GmCommandLimiter`); normal chat is 2 lines/s.
- Pushing changes to `.github/workflows/` needs a GitHub token with the `workflow` scope
  (`gh auth refresh -h github.com -s workflow`, run by the user: it opens a browser).
- Windows: a Git Credential Manager prompt cannot be shown from here; push with
  `git -c credential.helper= -c "credential.helper=!gh auth git-credential" push` (or the user runs `gh auth setup-git`).
- Windows reserves blocks of ports inside its dynamic range, and Docker Desktop then drops a published port without an
  error: the container says `Up`, `docker ps` shows `5432/tcp` without `->` and nothing listens on the host, so the
  server reports it cannot connect. Check `netsh interface ipv4 show excludedportrange protocol=tcp` and
  `netsh int ipv4 show dynamicport tcp`. The TCP range should start at 49152; if it starts at 1024 any TCP port can be
  hit, also 7780 (as admin, then restart Windows: `netsh int ipv4 set dynamicport tcp start=49152 num=16384`). This is
  why local Postgres and Seq use 15432 and 15341, below the default range. The server's and the tests' default
  connection strings follow; CI has its own Postgres on 5432.

- Unity keeps the orientation an FBX declares: changing Blender's export axes changes nothing. `ArtImporter`
  turns every model root 180 degrees so Blender's front (-Y) faces Unity's +Z.
- Humanoid avatars: `ArtImporter` maps all 21 bones by name (Unity's own guess drops `Chest` and the shoulders, and
  their clip rotations with them) and needs a stored skeleton for that; `ArtImporter.RemeasureSkeletons` (run by
  builds and the art report, and by the editor after imports) stores a new one when a race's bones moved. Unity
  only re-imports existing art after an importer change when `ArtImporter.GetVersion()` is raised.
- `HumanoidAnimations.fbx` has its own avatar: it is exported in the Brightvale rest pose. Copying the race's avatar
  fails (Unity drops the lone `Armature` node, the hierarchies differ) and silently imports no humanoid clips:
  check the art report's clip count. In the report, `idle ... weapon points` shows where a held weapon points.
- Unassigning a Blender action keeps its last pose: `lowpoly.export_fbx` resets the pose before exporting.
- To check animated poses in batch mode use `AnimationMode.SampleAnimationClip`; `PlayableGraph.Evaluate` does
  nothing there.
- A MonoBehaviour method named `Start` (or another Unity message) with parameters logs "Script error ... can not take
  parameters" in player builds: name helpers differently.
- Character meshes come three times, named `*_LOD0` .. `*_LOD2` (`humanoid.build_race`). `DisplayModel` strips the suffix
  (gear piece names), tints every body mesh (body, hair, beard) and builds the `LODGroup` at runtime (`SetUpLods`).
  New mesh names make `ArtImporter` measure the avatar again: harmless.
- `sculpt.Star` and `sculpt.sweep` cast rays from points that must lie inside the shape: an origin outside gives an
  empty, invisible mesh without any error (count the triangles). `humanoid.Head.surface` casts straight forward at a
  height; rays from the head's center reach the face at other heights.
- Blender's Workbench draws back faces: cloth (a surface plus a lining facing the other way) z-fights in previews
  unless backface culling is on (the lookbook turns it on; Unity culls back faces).
- A terrain detail prototype (ground cover) must have exactly one material, or the terrain silently draws nothing
  (`DetailPrototype.Validate` says why): `art/blender/landscape.py` bakes colors into vertex colors. Changes to a saved
  `TerrainData` (alpha maps, detail layers) only reach the disk after `EditorUtility.SetDirty`.
- The water is built over the terrain when a map loads (`WaterSurface`), colored by depth for `Madlands/Water`: a new
  pool or a lower shore needs no water mesh, only terrain below `WaterLevel`.
- A model with textures (`Art/Textures/<Name>_basecolor.png`, `_normal`, `_ms`, found by its material's name) has nothing
  to tint and no gear pieces. If `ArtImporter` warns that a texture is not imported yet, the model imported before it:
  raise `GetVersion()` or reimport the model. The art report lists each material's textures.
- A player's model comes from the class (`displayId` in `classes.json`), then the race. In an A-pose the hands hang at the
  hip, so automatic weights tie them to the belt: if a hand stretches into spikes when the arm moves, read the build's
  "follow both an arm and a leg" line (`tripo._limit_arms`, `_soften_skirt`). A wide A-pose needs none of that: ask for one.
- Unity measures the avatar of an animation-only FBX in the first frame of its first clip: that frame must be the rest pose
  (`motions.py` writes `A_TPose` first), or every clip retargets turned (arms swinging out to the sides). A humanoid
  measured wrong keeps its stored rotations (`RemeasureSkeletons` only updates positions): delete its `.meta` and reimport.
- Props with mesh colliders become navmesh obstacles (Madlands > Export Map). Anything hanging lower than the 2 m agent
  height over a path (a gate's banner, a beam) closes it for creatures; `NavigationTests` walks out of Mirewatch's gates.
  Players need more: the character controller lifts its 2 m capsule by its step offset (0.45 m) before moving on, so
  anything lower than about 2.5 m stops them while creatures pass (the banner in the middle of every ZoneKit gate once
  did; the navmesh and `collision.bin` show nothing wrong).
- An imported prop's root keeps Blender's axes: its own Y lies along the ground. A collider added to the root must be
  aligned to the world (`ZoneKit.AddTrunk` stands trunk capsules along whichever root axis points up); a capsule along
  the root's Y once lay flat beside every tree, lantern post and sign in all three zones, an invisible log while the
  trunk let players through. `content/maps/*/collision.bin` shows what the server and the navmesh get.

## Rules

- **Shared/ClientCore must compile in Unity**: netstandard2.1, C# 9, block-scoped namespaces, no records/init/
  file-scoped namespaces/global usings/nullable annotations, no NuGet deps in Shared. The asmdefs use
  `noEngineReferences: true`, so UnityEngine can never leak into shared code.
- **Any wire or shared-rule change bumps `ProtocolVersion.Current`.** Never renumber opcodes. Every message
  gets a roundtrip test in `ProtocolTests.cs`.
- **Client input goes through `KeyBindings`** (`IsHeld`/`WasPressed` of a `GameAction`), never `Keyboard.current[...]`
  directly, so every key stays rebindable. Exceptions: Esc and text-field submit. Settings live in `Preferences`.
- **Server is authoritative.** Clients only predict their own movement (and the global cooldown, and sprint stamina:
  `Movement/Stamina.cs` is simulated identically on both sides); the server validates
  (`MovementValidator`, `SpellSystem.Check`) and corrects. Never trust client data; reject NaN; rate-limit every message type.
- **Combat rules are data + one formula file.** New spell/aura behaviour = a new effect type with a handler, never a
  special case per spell id (ADR 0005). Balance numbers live in `content/` and `Combat/StatFormulas.cs`.
- **Art comes from the `art/` scripts** (ADR 0012); humanoid NPCs and the classes' models may come from Tripo through `art/blender/tripo.py` (ADR 0014: paid plan only, originals stay out of the repo). `ArtImporter` owns the import settings of everything in
  `Assets/Madlands/Art`; never set them by hand. Character material names are the gear regions the client recolors.
- **No hard-coded interface text** (ADR 0013): use `Loc.T("area.key")` in code and `text="#area.key"` in UXML, and
  add the English text to `client/Assets/Madlands/Resources/Localization/en.json`. Game content texts come from the
  server (content/) and are not keys.
- **Sounds are played by name** through `SoundSystem` (`Play`, `PlayAt`, `SetMusic`, `SetAmbience`); game events map
  to sounds in `GameSounds`. Only CC0 or self-made audio goes in the repo, plus music made with Suno on the owner's
  paid plan (ADR 0016: the WAV originals stay out of the repo); list third-party sources in `CREDITS.md`.
- **Content ids are stable and never reused.** Content is data (`content/`), validated by `ContentLoader`
  (collect all errors, then fail). The server sends `displayId`s, never asset names.
- Entities live in `(mapId, instanceId)`; map instances share no mutable state (future: one thread/process each).
- Coordinates: meters, +Y up, yaw 0 = +Z, same as Unity. Maps within +-8192 m.
- Keep LiteNetLib versions in sync: `shared/Madlands.ClientCore/*.csproj` and `server/Madlands.Server/*.csproj`.
  Building ClientCore copies `LiteNetLib.dll` into `shared/Madlands.ClientCore/Plugins/` for Unity.
- `Directory.Build.props` routes bin/obj to `/artifacts` — required, or Unity imports obj/*.cs from the shared packages.
- Unity writes `.meta` files into `shared/*`; commit them.
- Binary assets go through Git LFS (`.gitattributes`), except `docs/images/` (plain git so README images render).
- **The GitHub repo (Mad-Mange/Madlands) is PUBLIC.** Never commit paid/licensed asset packs (Synty etc.):
  they go in `client/Assets/ThirdParty/Paid/`, which is gitignored. Only free/CC0 or own assets in git.
- README progress images: `docs/images/phaseN-*.jpg`, captured with the client's `-screenshot` flags
  (`-campitch/-camdistance/-camyaw/-hidedebug/-hidehud` for framing, `-timeofday 19` for the light) and `BuildTools.CaptureWorldScreenshot`.
  Update the README progress table + development log when a phase completes.
