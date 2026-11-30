# Warlock and companions: repository audit and integration decisions

Step 1 of [IMPLEMENTATION_PLAN.md](IMPLEMENTATION_PLAN.md). What exists, what the Warlock and the companion
system reuse, and the decisions taken before building. Concept art and the Tripo conversions live outside the
repository (`D:\3D_Stuff\Characters\MadLands\Warlock\`, ADR 0014): nothing from there is committed.

## What exists

| Area | Where | Reused for |
|---|---|---|
| Classes | `content/classes.json` (`ClassDefinition`): stats, power type, spells learned by level, starting kit, `displayId` | Warlock is class 4; character creation lists classes from the server, so no client change is needed to pick it |
| Spells | `content/spells.json`, `SpellSystem` (cast, check, cost, cooldown, projectile, effects), `AuraSystem` (periodic ticks, stat mods, absorbs) | All Warlock spells are data; new behaviour comes as new effect types with one handler each (ADR 0005) |
| Creatures | `content/creatures.json`, `Creature`, `CreatureAI` (idle, combat, evade), `CreatureMover` (navmesh paths), `ThreatList` | Companions are creatures; a companion runs its own brain instead of the hostile creature AI |
| Combat | `CombatSystem`: damage, healing, threat, tapping, death, experience, combat state | Pets deal damage and draw threat through the same calls; their kills credit the owner |
| Factions | `FactionTable`, `MapInstance.CanAttack/IsFriendly` | A companion takes its owner's faction: no friendly fire by construction |
| Protocol | `UnitValues` (dirty mask, one bit left), opcodes, `ProtocolTests` | `UnitValues.Owner`, `PetCommand` (client) and `PetState` (server), protocol 18 |
| HUD | `HudController`, `FrontEnd.uxml`, `Hud.uss`; `KeyBindings`; `SpellIcons` (art by icon id, school tile with initials otherwise) | The pet bar is a HUD element built in code, below the player frame |
| Playtests | AICritic and the Playtest Controller | A `pet_command` action and a Warlock scenario come with the pet bar |

There was no notion of an owned unit, a pet or a summon anywhere.

## Decisions

- **Class:** Warlock (class 4), mana, intellect and stamina; visual identity Voidweaver (charcoal robes, teal void
  magic). It uses the Shardmage's model and starting kit as placeholders until the Voidweaver model is imported.
- **Spells** (ids 400-407, learned by level; the cap is 10): Shadow Bolt (1), Summon Ember Imp (1), Soul Rot (2),
  Life Tap (3), Drain Life (4), Curse of Weakness (5), Fear (6), Health Funnel (8). Later summons: Void Guardian (4),
  Shadow Hound (7), Doom Bringer (10), stored in content so the unlocks move with the level cap.
- **New spell effects:** `summonCompanion` (a creature with a `companion` block), `healthToPower` (Life Tap: never
  takes the last point of health). **New aura effects:** `periodicDrain` (Drain Life: damages the holder and heals the
  caster by what was dealt), `periodicFunnel` (Health Funnel: moves the caster's health to the holder, never the last
  point), `fear` (the holder runs away from the caster and cannot act). Auras may `breakOnDamage` (direct hits, not
  periodic ticks). **New spell target:** `pet` (the caster's living companion; `NoPet` otherwise).
- **Fear** works on creatures. Players are moved by their own clients, so a feared player would need server-driven
  movement; there is no player-versus-player combat yet, so players cannot be feared.
- **Companions** are creatures whose definition has a `companion` block (role, follow distance, attack range,
  aggro radius, abilities with their default autocast). One active companion per player: summoning another
  dismisses the first. The companion takes the owner's level and faction; the client learns its owner from
  `UnitValues.Owner`.
- **Orders** (server-validated `PetCommand`): Attack (the owner's target; must be attackable by the companion),
  Follow (cancels the attack), Stay (holds the spot, fights from there, returns to it), Defend (one-shot: attack what
  is attacking the owner, then follow), Dismiss, cast an ability, toggle an ability's autocast.
  **Reactions:** Passive (never engages on its own), Defensive (default: engages what attacks the owner or the
  companion), Aggressive (also engages hostile creatures within its aggro radius).
- **Recovery:** more than 40 m from the owner while fighting, the companion drops the target and returns; more than
  60 m away (a teleport, a fall) it is moved next to the owner. A target that dies, evades, leaves or turns friendly is
  dropped. The owner dying, logging out or leaving the map dismisses the companion; a dead companion leaves a corpse
  briefly and can be summoned again.
- **Combat:** a fighting companion keeps its owner in combat; damage by a companion taps the creature for the owner,
  so experience, quest credit and loot go to the owner. Creatures fight the companion through their threat lists, so
  a tank pet can hold them later (taunt in step 4).
- **Saved with its owner** (added after steps 2 and 3, at the owner's request): the companion out at logout comes back
  next to them at login, without a cast, with its health, power, reaction and autocast (`character_companions`). One
  that died or was dismissed is not saved. It is restored from the summon spell, so a content change to the spell's
  creature applies, and not at all if the owner no longer knows the spell.
- **Pet unlock levels** follow the level cap of 10: Imp 1, Void Guardian 4, Shadow Hound 7, Doom Bringer 10.

## Checklist (steps 2 and 3 of the plan)

- [x] Shared: `SpellTarget.Pet`, `CastResult.NoPet`, `UnitFlags.Fleeing`, `ActionError.NoPet`, `UnitValues.Owner`,
      `PetCommand`/`PetState` with roundtrip tests, protocol 18
- [x] Content: effect types, `companion` block, `breakOnDamage`, validation (summons point at companions, abilities
      exist), schemas; Warlock class, spells, Ember Imp and Firebolt
- [x] Server: spell and aura handlers, `CompanionSystem` (summon, dismiss, orders, reactions, leash, recovery,
      death, owner events, state messages), kill credit, owner combat state
- [x] Tests: every spell, every order and reaction, invalid targets, one pet per owner, death and resummon, owner
      death and logout, teleport recovery, kill credit
- [x] Client: pet state in `GameClient`, the pet bar (portrait, name, level, health, power, orders, reactions,
      abilities with cooldowns and autocast, dismiss, tooltips, key bindings), the owner on nameplates
- [x] Playtest Controller `pet_command`, a Warlock scenario, screenshots
- [x] `docs/Warlock/README.md`, CLAUDE.md, roadmap

Found while building: a companion's own threat list cannot tell who attacks it (every hit puts both sides on each
other's list, so a training dummy it shot would "attack" it back). A companion reacts to creatures whose AI is fighting
it or its owner right now.
