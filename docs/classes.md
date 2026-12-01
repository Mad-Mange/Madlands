# Classes and their abilities

Four classes, each learning a new ability at every even level up to the level cap of 30 (abilities scale with level on
their own, so there are no ranks to buy). Abilities are data in `content/spells.json`, learned through `classes.json`
(`level`), and every one has an illustrated icon from `art/blender/icons.py` (`spell_icon`, `ability_icon`). A
`ContentTests` check keeps both promises: an ability every other level for every class, and an icon for each.

The abilities of levels 8 to 20 (added 2026-12-01) give each class what it lacked for the second zone, Rotwood Marsh, and
for groups: a way to deal with casters (interrupts and the Warden's stun), more than one enemy at a time (cleaves,
areas around the target, fears), a way to survive a bad pull (shields, heals, fears) and one heavy hitter at 20. Those of
22 to 30 (the same day, with the Amberfall Highlands and the cap at 30) round each class out for groups: a defensive
cooldown, a group buff or heal, another way to hold a foe (Concussion Blow, Deep Freeze, Shadowfury) and a capstone at 30
(Bladestorm, Moonfall, Dawnbreaker, Void Rend).

## New mechanics

- **Interrupt** (`interrupt` effect, `lockoutMs`): stops the spell the target is casting and keeps that spell from being
  cast again for a while; a longer cooldown of its own stays. Creatures' casts (Bog Bolt, Blackwater Surge, Cinder
  Quake) can now be stopped by Pummel and Shatterspell, not only by stuns. A melee interrupt can be dodged or parried,
  a spell one can miss, like any attack. Interrupting puts the caster in combat with the target.
- **Dispel** (`dispel` effect, `count`): takes up to `count` harmful auras off a friend, the newest first: bleeds,
  poisons, curses, slows, roots and stuns. Never usable on enemies (`ContentLoader` refuses it).
- **Fear around the caster**: `fear` auras may now land on enemies in an area (`enemiesNearCaster`), not only on the
  spell's enemy target (Intimidating Roar, Shrieking Terror). With `breakOnDamage`, direct damage ends them.
- **Crowd control that breaks on damage**: a `stun` aura with `breakOnDamage` is a long hold that any hit ends
  (Crystal Prison).
- **How a held unit looks**: an aura's `displayId` changes how its holder looks while it lasts (the client's
  `AuraLooks`): 1 encases it in a see-through crystal of the spell school's color that shatters when the aura ends
  (Crystal Prison).
- **Heal the caster from an attack**: an effect may target the `caster` while the spell hits an enemy (Wailing Coil).

## Balance

Numbers follow the existing abilities: an ability's base plus `perLevel` per level above 1, plus a share of attack or
spell power. Points of reference at level 20 against a level 20 creature (320 health for a normal one):

- Heavy hitters: Glacial Lance 145-153 frost, Soulflame 166-176 fire (plus spell power), Crushing Blow 130% of a swing
  plus 50. Shard Bolt does 88-93, Shadow Bolt 89-94.
- Areas: Shardfall 61-65 and Ashfall 61-65 to everything near the target, Radiant Pulse 54-57 around the Warden,
  Cleave 65% of a swing plus 23 to everything near the target.
- Survival: Second Wind heals 182 over 10 s (a warrior has about 500 health at 20), Prism Barrier absorbs 144 every
  25 s, Dawnward 173 for every friend nearby, Last Light heals 386-406 at once (3 min cooldown).
- Long cooldowns (1.5-3 min) on the strongest tools: Berserker Fury, Moonwell Trance, Last Light, Dawnward.


## Warrior

Melee and tank. Rage comes from dealing and taking blows; abilities spend it.

| Level | Ability | What it does | Cost | Cast | Cooldown |
|---|---|---|---|---|---|
| 1 | Heroic Strike | A mighty blow that deals your weapon damage plus extra damage. | 15 rage | instant | 3 s |
| 2 | Battle Shout | A rallying cry that raises the attack power of you and allies within 20 meters for 2 minutes. | 10 rage | instant | 30 s |
| 4 | Rend | Wounds the target, causing it to bleed over 12 seconds. | 10 rage | instant | 6 s |
| 6 | Hamstring | Maims the target, dealing damage and slowing its movement by 50% for 10 seconds. | 10 rage | instant | 10 s |
| 8 | Thunder Clap | Strikes the ground, damaging all enemies within 8 meters and slowing them by 30% for 10 seconds. | 20 rage | instant | 8 s |
| 10 | Cleave | A wide sweep that strikes the target and every other enemy within 5 meters of it. | 20 rage | instant | 6 s |
| 12 | Pummel | A quick blow that interrupts the spell the target is casting: it cannot cast that spell again for 4 seconds. Does not trigger the global cooldown. | 10 rage | instant | 10 s |
| 14 | Second Wind | Catch your breath in the middle of a fight, healing yourself every 2 seconds for 10 seconds. Does not trigger the global cooldown. | - | instant | 1.5 min |
| 16 | Crushing Blow | A slow, heavy strike that deals 130% of your weapon damage plus a large bonus. | 25 rage | instant | 6 s |
| 18 | Intimidating Roar | A terrifying roar that sends enemies within 8 meters fleeing for 6 seconds. Damage breaks the fear. | 20 rage | instant | 45 s |
| 20 | Berserker Fury | Give in to fury: gain 20 rage at once and deal 25% more damage for 15 seconds. Does not trigger the global cooldown. | - | instant | 2 min |
| 22 | Iron Bulwark | Brace behind your armor: 80% more armor for 10 seconds. Does not trigger the global cooldown. | 10 rage | instant | 1 min |
| 24 | Whirlwind | Spin with your weapon out, striking every enemy within 8 meters. | 25 rage | instant | 10 s |
| 26 | Rallying Cry | A cry that steadies you and every friend within 20 meters: 15% more Stamina (and so health) for 15 seconds. | 10 rage | instant | 3 min |
| 28 | Concussion Blow | A blow to the head that stuns the target for 4 seconds. | 15 rage | instant | 30 s |
| 30 | Bladestorm | A storm of steel: 160% of your weapon damage plus a large bonus to every enemy within 8 meters. | 40 rage | instant | 1.5 min |

## Shardmage

Ranged caster: arcane, frost and fire damage, crowd control and a mana well.

| Level | Ability | What it does | Cost | Cast | Cooldown |
|---|---|---|---|---|---|
| 1 | Shard Bolt | Hurls a sliver of moon shard at the target, dealing arcane damage. | 25 mana | 1.8 s | - |
| 2 | Frost Shard | Launches a freezing shard that deals frost damage and slows the target by 40% for 5 seconds. | 20 mana | 1.5 s | 6 s |
| 3 | Shard Insight | Fills a friendly target's mind with shard light, raising Intellect (and so maximum mana) for 30 minutes. | 30 mana | instant | - |
| 4 | Shard Nova | Erupts with frost, damaging enemies within 8 meters and freezing them in place for 6 seconds. | 35 mana | instant | 20 s |
| 6 | Overcharge | Lets raw shard power flow through you, increasing all damage you deal by 25% for 12 seconds. | 30 mana | instant | 45 s |
| 8 | Searing Shard | Embeds a burning shard in the target: fire damage now and more over 12 seconds. | 30 mana | instant | 8 s |
| 10 | Prism Barrier | Surrounds you with a barrier of moon crystal that absorbs damage for 30 seconds. | 40 mana | instant | 25 s |
| 12 | Shatterspell | Shatters the spell the target is casting: it cannot cast that spell again for 6 seconds. Does not trigger the global cooldown. | 25 mana | instant | 20 s |
| 14 | Crystal Prison | Encases an enemy in moon crystal for up to 20 seconds. It cannot move or act, and any damage shatters the prison. | 35 mana | 1.5 s | - |
| 16 | Shardfall | Calls a rain of frozen shards down on the target, hitting every enemy within 6 meters of it and slowing them by 30% for 4 seconds. | 50 mana | 2 s | 10 s |
| 18 | Moonwell Trance | Sink into a trance that restores mana every second for 8 seconds. Taking damage breaks it. | - | instant | 2 min |
| 20 | Glacial Lance | Hurls a lance of ice that deals heavy frost damage and slows the target by 50% for 4 seconds. | 55 mana | 2.5 s | 12 s |
| 22 | Shard Burst | Shatters a shard against the target at once, dealing arcane damage. | 45 mana | instant | 8 s |
| 24 | Deep Freeze | Freezes the ground under the target: frost damage to every enemy within 6 meters of it, held in place for 5 seconds. | 60 mana | 1.5 s | 20 s |
| 26 | Shard Brilliance | Shard light for you and every friend within 30 meters, raising Intellect (and so maximum mana) for 30 minutes. | 80 mana | instant | - |
| 28 | Glacier Ward | Wraps you in a thick shell of ice that absorbs a great deal of damage for 15 seconds. Does not trigger the global cooldown. | 70 mana | instant | 1 min |
| 30 | Moonfall | Brings a falling shard of the moon down on the target: very heavy arcane damage to every enemy within 8 meters of it. | 120 mana | 3 s | 30 s |

## Warden

Healer who can hold a line: holy and nature heals, shields, a stun and roots.

| Level | Ability | What it does | Cost | Cast | Cooldown |
|---|---|---|---|---|---|
| 1 | Mending Light | Heals a friendly target. Heals you if your target is not friendly. | 25 mana | 2 s | - |
| 1 | Judgment Spark | Smites the target with a spark of sealing light, dealing holy damage. | 20 mana | 1.5 s | 6 s |
| 2 | Renewal | Heals a friendly target over 12 seconds. | 30 mana | instant | 4 s |
| 3 | Oakheart | Gives a friendly target the endurance of the old oaks, raising Stamina (and so maximum health) for 30 minutes. | 30 mana | instant | - |
| 4 | Ward | Shields a friendly target, absorbing damage for 20 seconds. | 35 mana | instant | 12 s |
| 6 | Binding Seal | Seals the target in light, dealing holy damage and stunning it for 3 seconds. | 30 mana | instant | 30 s |
| 8 | Cleanse | Washes a friendly target clean, removing up to two harmful effects: poisons, curses, bleeds, slows and the like. | 25 mana | instant | - |
| 10 | Radiant Pulse | Releases a pulse of light that deals holy damage to every enemy within 8 meters. | 40 mana | instant | 10 s |
| 12 | Verdant Surge | An instant surge of living green that heals a friendly target. | 40 mana | instant | 15 s |
| 14 | Circle of Light | Heals you and every friend within 20 meters. | 70 mana | 2.5 s | 8 s |
| 16 | Grasping Roots | Roots burst from the ground and hold an enemy in place for 8 seconds, dealing nature damage every 2 seconds. | 35 mana | 1.5 s | 15 s |
| 18 | Last Light | Calls down the last light of dusk to heal a friendly target for a very large amount at once. Does not trigger the global cooldown. | 60 mana | instant | 3 min |
| 20 | Dawnward | Wraps you and every friend within 20 meters in morning light that absorbs damage for 10 seconds. | 90 mana | instant | 2 min |
| 22 | Sunlance | A lance of noon light that strikes the target at once, dealing holy damage. | 35 mana | instant | 8 s |
| 24 | Wild Growth | Living green spreads to you and every friend within 20 meters, healing them every 2 seconds for 10 seconds. | 90 mana | instant | 12 s |
| 26 | Grovekeeper's Blessing | The grove's blessing on you and every friend within 30 meters, raising Spirit for 30 minutes. | 80 mana | instant | - |
| 28 | Guardian Spirit | A guardian spirit shields a friendly target, absorbing a great deal of damage for 8 seconds. Does not trigger the global cooldown. | 60 mana | instant | 2 min |
| 30 | Dawnbreaker | The sun breaks over you: holy damage to every enemy within 10 meters, and a large heal for you and every friend within 25. | 120 mana | 2 s | 1 min |

## Warlock

Shadow and fire over time, terror, life traded for mana, and a companion (docs/Warlock).

| Level | Ability | What it does | Cost | Cast | Cooldown |
|---|---|---|---|---|---|
| 1 | Shadow Bolt | Sends a bolt of teal-black void at the target, dealing shadow damage. | 25 mana | 2 s | - |
| 1 | Summon Ember Imp | Calls an Ember Imp out of the void to fight at your side, hurling firebolts at your enemies. Summoning another companion sends it back. | 35 mana | 5 s | - |
| 2 | Soul Rot | Rots the target's soul, dealing shadow damage every 3 seconds for 15 seconds. | 25 mana | instant | - |
| 3 | Life Tap | Turns 20 of your health into as much mana, more at higher levels. It never takes your last point of health. | - | instant | - |
| 4 | Drain Life | Drains the target's life every second for 5 seconds, healing you by the damage dealt. | 35 mana | instant | 8 s |
| 5 | Curse of Weakness | Curses the target, reducing all damage it deals by 20% for 1 minute. | 20 mana | instant | - |
| 6 | Fear | Fills the target with terror: it runs from you for up to 8 seconds and cannot act. Direct damage breaks the fear; damage over time does not. | 30 mana | 1.5 s | 15 s |
| 8 | Health Funnel | Pours your own life into your companion: every second for 5 seconds you lose 8 health and it gains as much, more at higher levels. It never takes your last point of health. | - | instant | - |
| 10 | Ember Brand | Brands the target with imp fire, dealing fire damage at once and more every 3 seconds for 15 seconds. | 30 mana | 1.5 s | - |
| 12 | Wailing Coil | A coil of wailing shadow that deals shadow damage, heals you, and makes the target run in terror for 3 seconds. | 40 mana | instant | 30 s |
| 14 | Shrieking Terror | A shriek from the void sends every enemy within 10 meters fleeing in terror for 8 seconds. Damage breaks the terror. | 45 mana | instant | 40 s |
| 16 | Ashfall | Brings a storm of burning ash down on the target, dealing fire damage to every enemy within 7 meters of it and burning them for 6 more seconds. | 60 mana | 2.5 s | 12 s |
| 18 | Infernal Bond | Feeds your companion a sliver of your own fire: it deals 40% more damage and heals every 2 seconds for 15 seconds. | 40 mana | instant | 1 min |
| 20 | Soulflame | Burns the target with fire torn from a soul: a slow cast that deals very heavy fire damage. | 60 mana | 3 s | 15 s |
| 22 | Creeping Blight | A blight that creeps through the target, dealing shadow damage every 3 seconds for 18 seconds. | 35 mana | instant | - |
| 24 | Shadow Ward | A ward of shadow that absorbs damage for 30 seconds. | 50 mana | instant | 30 s |
| 26 | Hellfire Nova | Fire bursts out of you, burning every enemy within 8 meters. | 60 mana | instant | 15 s |
| 28 | Shadowfury | Shadow erupts round the target: shadow damage to every enemy within 6 meters of it, stunned for 3 seconds. | 70 mana | instant | 30 s |
| 30 | Void Rend | Tears open the void behind the target: a slow cast that deals tremendous shadow damage. | 90 mana | 3 s | 20 s |
