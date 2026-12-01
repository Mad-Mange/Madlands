# ADR 0017 – Mounts

**Status:** Decided and implemented 2026-12-02. The first mount is the Coppergate Pit Pony, the Amberfall Highlands'
"mount introduction" (`MadLands_BiomePack/concepts/03_amberfall_highlands`).

## Context

The biome pack introduces mounts in the third zone (levels 20-30), and its implementation notes ask for mounts to be
their own feature decision. The game had everything a mount needs except the riding itself: auras with a movement
speed change (`modSpeed`), auras that end in combat (`breakOnCombat`), spells that cannot be cast in combat
(`notInCombat`), beneficial auras the player can cancel (right-click), and an aura `displayId` that changes how its
holder looks (Crystal Prison's crystal).

## Decision

- **Riding is an aura**, data like every other spell (ADR 0005): an aura with a `mount` effect and a `modSpeed`
  (+60%). A mount aura lasts until it is dismissed (`durationMs` 0, the only aura allowed no duration), has
  `breakOnCombat`, and its spell is cast on yourself, flagged `notInCombat`, with a cast time (1.5 s). Content
  validation enforces all of it.
- **The server keeps the rules in one place.** Starting any cast or attack other than a mount's gets the caster off
  (`AuraSystem.Dismount` from `SpellSystem.TryCast`); a new mount replaces the old one; entering combat ends it
  (`breakOnCombat`). Mount auras are never saved (`AuraSystem.Persists` skips `breakOnCombat` auras): a character logs
  in on foot.
- **A mount is an item**, as in early WoW: item class `mount`, whose use spell gives the mount aura. It is never used
  up, its use spell may take a cast (other use spells stay instant), and using it while riding gets off. It can go on
  the action bar like any item. No riding skill or spell to learn: who owns the item can ride from its required level
  (20).
- **The look comes from the aura's `displayId`**: 100 or more is the creature display of the mount
  (`AuraLooks.FirstMount`). The client's `UnitView.SetMount` builds that creature under the unit, plays its walk and
  gallop from the unit's movement, and puts the rider's hips on the mount's `Saddle` bone every frame (so the rider
  rides the stride), playing the humanoid `Ride` clip. Nameplates and the camera rise with the rider (`RideLift`).
- **Mount models are quadrupeds with a saddle** from `art/blender/beasts.py` (`saddle=True` adds the saddle, the
  blanket and the `Saddle` bone). The pit pony's gallop is timed for a rider's mounted speed (11.2 m/s).

## Consequences

- A new mount is content plus a model: a quadruped with `saddle=True`, its creature display in `EntityVisuals`, a
  spell with a mount aura naming that display, and an item using the spell.
- Mounts in combat, flying mounts, faster riding at higher levels or a mount collection would each be a new decision;
  this one keeps riding out of fights.
