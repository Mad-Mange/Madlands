# ADR 0018 – Crafting at stations

**Status:** Decided and implemented 2026-12-02. The first station is Smith Dagna Copperhand's forge in Coppergate, the
Amberfall Highlands' "crafting introduction" (`MadLands_BiomePack/concepts/03_amberfall_highlands`).

## Context

The biome pack introduces crafting in the third zone, whose material palette is copper ore, amber and slate. The game
already gathers things (objects such as copper veins), drops trade goods, casts spells with cast bars that moving
interrupts, and has NPCs whose dialog opens a window (vendors). Professions as in WoW (skills, ranks, trainers,
learned recipes saved per character) are a larger decision than an introduction needs.

## Decision

- **A recipe is a spell** (ADR 0005): a `createItem` effect (`item`, `count`) and the spell's `reagents`, the items the
  cast uses up when it completes. The caster must hold the reagents when the cast starts and when it finishes, and
  what it makes must fit in the bags (`MissingReagents`, `NoRoom`). Recipes take a cast (2-4 s), so moving interrupts
  them, and they are flagged `notInCombat` and `hidden`.
- **Recipes are made at a station, not learned.** A creature's `crafts` lists the recipes of its station (Dagna's
  forge); such an NPC is a `Crafter` (`NpcFlags`), its dialog offers "Show me what I can make here", and the server
  answers with a `CraftingStation` message (the recipe ids). The player casts a recipe with the NPC as the target; the
  server casts it as known only when that NPC is within interact range and offers it (`ItemSystem.IsCraftingAt`).
  Nothing is saved per character: whoever brings the materials to the forge can make anything it offers.
- **The client learns a recipe from its `SpellInfo`**: what it makes (`CreatesItem`, `CreatesCount`) and its
  `Reagents`. The crafting window (`UI/CraftingUi.cs`) lists the station's recipes with the counts in the bags, red
  where they fall short; made items arrive as `ReceiveSource.Created` ("You create: ...").
- **Materials come from the world**: Copper Deposits (object 11, not quest-only) in Copperdeep's upper works and on the
  Slate Crags, copper ore from crawlers and slatebound; pelts from crag bears. Content validation counts what stations
  make as obtainable, so quests can ask for crafted items ("Hammer and Anvil" wants three smelted bars).

## Consequences

- A new station is content: recipes (spells with `createItem` and `reagents`), their items, and a `crafts` list on an
  NPC. No code.
- Skills, recipe learning, failure chances or quality rolls would each be their own decision; so would stations that
  are objects (an anvil without a smith).
