# Implementation plan — Voidweaver & companions

## 1. Inspect and integrate
Inspect repository conventions, existing class/combat systems, AI, navigation, UI, persistence and tests. Reuse existing systems; avoid unrelated changes. Record integration decisions. Use placeholder models until final assets are ready.

## 2. Class and spells
Add Warlock (visual identity: Voidweaver), dark charcoal robes and teal void magic. Integrate with existing character selection, progression and ability systems. Proposed abilities: Shadow Bolt (direct damage), Soul Rot (DoT), Drain Life (damage/heal), Curse of Weakness (debuff), Summon Demon, Life Tap (HP to mana, never lethal), Fear (crowd control), Health Funnel (transfer HP to pet). Use existing combat rules, costs, cooldowns and targeting validation. Soul Shards may be added as a data-driven summoning resource after core functionality works.

## 3. Generic companion system
Build reusable companion definitions and runtime state so a future Hunter can use the same infrastructure. One active companion per owner. Separate movement orders (follow/stay), explicit attack orders, and reaction modes (passive/defensive/aggressive). Default defensive. Explicit Attack validates target; Follow cancels attack and resumes following; Stay holds position; Defend protects owner; Dismiss removes companion. Passive never auto-engages; Defensive reacts to owner/pet being attacked; Aggressive acquires valid nearby hostile targets within a configurable radius. Add leash, pathfinding recovery, target invalidation, death handling, summon/dismiss lifecycle and cleanup on scene changes. Avoid duplicate pets and friendly fire. If multiplayer exists, enforce ownership and authority on server. Reuse existing threat/damage systems.

## 4. Pet roster (proposed, tunable)
| Pet | Unlock | Role | Signature ability | Relative height |
|---|---:|---|---|---:|
| Ember Imp | 1 | Ranged DPS | Firebolt | 0.5x |
| Void Guardian | 10 | Tank | Taunt, shield | 1.3x |
| Shadow Hound | 20 | Melee DPS | Bite, spell interrupt | 0.8x |
| Doom Bringer | 40 | Heavy DPS | Cleave, AoE | 1.5x |

Unlock levels and heights are starting proposals, not existing game facts. Store stats, abilities, costs, cooldowns and visuals in project-native data definitions. Keep tank and DPS roles distinct. Support autocast per eligible ability.

## 5. Pet UI
Use Art/UI/Pet_Control_Bar.png as visual direction. Build actual UI widgets using existing HUD framework, not the flattened mockup. Display correct pet portrait, name, level, HP and resource if applicable. Loyalty is decorative in the reference; do not implement a loyalty mechanic for MVP. Replace the mismatched beast portrait with the selected pet's actual portrait. Buttons: Attack, Follow, Stay, Defend, Passive, Defensive, Aggressive, pet-specific abilities, Dismiss. Show selected stance, cooldowns, tooltips, disabled states and autocast state. Bind to runtime data; no hardcoded mockup values. Support keybindings and HUD scaling.

## 6. Art pipeline
Import separate white-background PNGs into Tripo3D. Check silhouettes, hidden surfaces, hands, tails, cloth separation and topology. Retopologize as needed; separate armor/cloth where necessary. Rig bipeds with suitable humanoid/custom skeletons; Shadow Hound requires quadruped rig. Pet references are not strict T-poses. Create side views if needed. Use idle, movement, attack, hit, death and summon animations; add cast animation for Imp and Warlock. Use emissive materials for runes and separate VFX for magic. Match existing engine scale and import conventions. Validate rig deformation and performance.

## 7. Delivery sequence
1. Repository audit and implementation checklist.
2. Warlock + basic spells and Ember Imp using placeholders.
3. Generic companion AI and functional pet bar.
4. Void Guardian with threat/taunt; validate solo play.
5. Shadow Hound and Doom Bringer, art integration, balancing.
6. Regression tests and handover notes.

## 8. Acceptance tests
Verify unlocks, single active pet, valid/invalid targets, attack/follow/stay, all reaction modes, threat/taunt, ability cooldowns, resource limits, death and resummoning, navigation/leash, owner death and scene transitions, HUD updates, keybinds and no regressions in existing classes. Test actual gameplay with screenshots where possible. Report changes, test results and outstanding issues. Do not claim tests passed without evidence.
