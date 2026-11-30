# The Warlock and companions

The fourth class, and a companion system any class can use (a future Hunter's beasts too). Plan:
[IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md); audit and decisions: [DISCOVERY.md](DISCOVERY.md). Steps 1-3 are
done: the class, its spells, the Ember Imp and the pet bar. The Void Guardian, Shadow Hound and Doom Bringer, and the
Voidweaver and pet models from Tripo, come next; until then the Warlock wears the shardmage's model with a teal light,
and the imp is a small mireling with an ember over its head.

## Playing it

Create a Warlock in character creation (any race). Spells by level (cap 10):

| Level | Spell | What it does |
|---:|---|---|
| 1 | Shadow Bolt | 2 s cast, shadow damage at range |
| 1 | Summon Ember Imp | 5 s cast: a ranged companion that throws Firebolts; summoning another sends it back |
| 2 | Soul Rot | shadow damage every 3 s for 15 s |
| 3 | Life Tap | health into mana; never takes your last point of health |
| 4 | Drain Life | damage every second for 5 s, healing you by what it deals |
| 5 | Curse of Weakness | the target deals 20% less damage for a minute |
| 6 | Fear | a creature runs from you for up to 8 s and cannot act; direct damage breaks it, damage over time does not |
| 8 | Health Funnel | moves your health to your companion every second for 5 s |

Players cannot be feared: they move themselves, and there is no player-versus-player combat yet.

While you have a companion, **its frame** sits under the player frame (its portrait, the summon spell's icon, with its
level, name, health and power) and **the pet bar** above the action bar's left end: small buttons named by their
tooltips, with their keys in the corner. Both can be moved and resized like every HUD frame (Esc menu, Edit interface):

| Button | Key | What the companion does |
|---|---|---|
| Attack | T | attacks your target (it must be something it may attack, within 50 m of you) |
| Follow | F | stops attacking and follows you |
| Stay | Settings | holds its spot; it still fights from there and comes back to it |
| Defend | Settings | stays with you and attacks whatever attacks you, even when passive |
| Passive / Defensive / Aggressive | Settings | when it starts a fight on its own: never; against what attacks you or it (the default); also against hostile creatures that come close |
| Its abilities | Settings (Pet ability 1-4) | click: use on your target; right-click: autocast on or off (the gold rim) |
| Dismiss | Settings | sends it back |

A companion takes your level and faction, keeps you in combat while it fights, and its kills give you the experience,
quest credit and loot. Further than 40 m from you it gives up its target and comes back; further than 60 m (a teleport, a
fall) it appears next to you. It leaves when you die and when you log out, but it is saved with you: log in again and the
same companion is at your side at once, with the health, power, reaction and autocast it had. One that died or that you
sent away stays gone until you summon it again. Its nameplate names you (`<Morwen's companion>`).

## How it works

| Part | Where |
|---|---|
| Wire | `shared/Madlands.Shared/Game/PetTypes.cs` (`PetOrder`, `PetReaction`, `PetAction`), `Net/PetMessages.cs` (`PetCommand` client to server, `PetState` server to owner), `UnitValues.Owner`; protocol 18 |
| Content | `content/creatures.json`: a creature with a `companion` section (role, follow distance, attack range, aggro radius, abilities with their default autocast); `spells.json`: `summonCompanion` (a creature), `healthToPower`, the auras `periodicDrain`, `periodicFunnel`, `fear`, `breakOnDamage`, the spell target `pet`. `ContentLoader` checks that summons point at companions and that companions have no loot, vendor or aggro radius of their own |
| Server | `Companions/Companion.cs` (one companion's behaviour, run instead of `CreatureAI`), `Companions/CompanionSystem.cs` (summoning, orders, dismissal, `PetState`, `Save`/`Restore` at logout and login: `CompanionRecord`, table `character_companions`, migration 0007), hooks in `CombatSystem` (kill credit, owner in combat, `LoseHealth`), `SpellSystem` (pet target, summon, Life Tap), `AuraSystem` (drain, funnel, fear, break on damage), `CreatureAI` (feared creatures run) |
| Client | `GameClient.Pet`, `PetChanged`, `SendPetCommand`, `TryGetPetCooldown`; `UI/PetBar.cs` (the frame and the bar, HUD layout ids `pet` and `petbar`) and `Hud.uss` (`.pet-*`); the pet keys in `KeyBindings`; the owner on nameplates (`WorldOverlay`); display ids 6 (Warlock) and 131 (Ember Imp) in `EntityVisuals` |
| Tests | `WarlockIntegrationTests.cs`: every spell, every order and reaction, invalid targets, one companion at a time, death and summoning again, the owner dying and logging out, coming back after logging in, catching up after a teleport, kill credit; `ProtocolTests` for the messages; `PostgresTests` (both databases) for saving it |
| Playtests | the Playtest Controller's `pet_command` (`order` attack, follow, stay, defend, passive, defensive, aggressive, dismiss, cast or autocast with `slot`), the companion in every observation (`pet`) and the owner on units (`owner`); the AICritic scenario `warlock` |

A companion reacts to creatures whose AI is fighting it or its owner right now, not to threat lists: every hit puts both
sides on each other's list, so a training dummy it shot would otherwise seem to attack it back.

## Adding a companion

1. A creature in `content/creatures.json` with a `companion` section and a display id (stats scale with its owner's
   level through the usual creature formulas: `health`, `damage`, `armor`, `mana` are multipliers).
2. Its abilities as hidden spells in `content/spells.json`, listed in the companion section.
3. A summon spell (`summonCompanion` with the creature) learned by the class at its level in `classes.json`.
4. Its look in `EntityVisuals` (a placeholder until its model is imported).
5. A test in `WarlockIntegrationTests.cs` for what it does differently (a tank's taunt, for example).
