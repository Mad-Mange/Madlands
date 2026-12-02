# Credits

Everything in Madlands is made for the project (code, the Blender-script models in `art/`, the synthesized music
and sounds in `art/audio/`), except the following.

## Models

Generated with [Tripo](https://www.tripo3d.ai) on a Pro plan by the project owner and processed by `art/blender/tripo.py`:
the Mire Croaker, the Warrior, the Shardmage, the Korrin Warden, Ruukhar the Slagborn and Gloomjaw
(`client/Assets/Madlands/Art/Characters/MireCroaker.fbx`, `Warrior.fbx`, `Shardmage.fbx`, `KorrinWarden.fbx`, `Ruukhar.fbx`,
`client/Assets/Madlands/Art/Creatures/Gloomjaw.fbx` and their textures).

Generated the same way and rigged by the project owner in Reallusion's free ActorCore AccuRIG (only the joints and skin
weights are kept, none of AccuRIG's motions): the Shard Bandit, the Bandit Shardcaster, Lieutenant Vorn, Captain Edda
Brand, Old Tamsin and the Mirelings (`ShardBandit.fbx`, `BanditShardcaster.fbx`, `LieutenantVorn.fbx`,
`CaptainEddaBrand.fbx`, `OldTamsin.fbx`, `ReedfenMireling.fbx`, `ReedfenOracle.fbx` and their textures).

## Animations

Motion-captured humanoid clips from [Quaternius](https://quaternius.com)'s Universal Animation Library and Universal
Animation Library 2 (Standard packs, [CC0](https://creativecommons.org/publicdomain/zero/1.0/)), retargeted by
`art/blender/motions.py` into `client/Assets/Madlands/Art/Characters/HumanoidMotions.fbx`: idling, the run, jumping and
falling, the sword and fist attacks, the cast, a hit and a death ([ADR 0015](docs/adr/0015-motion-captured-clips.md)).

## Music

Generated with [Suno](https://suno.com) on a Pro plan by the project owner and processed by `art/audio/suno.py`
([ADR 0016](docs/adr/0016-music-from-suno.md)): "Hollowmere Valley" (`music_hollowmere_1`, `_2`), "Mirewatch"
(`music_mirewatch_1`, `_2`), "The Drowned Ruins" (`music_drowned_1`, `_2`), "The Greywood" (`music_greywood_1`),
"Reedfen" (`music_reedfen_1`, `_2`), "Rotwood Marsh" (`music_rotwood_1`, `_2`), "Amberfall Highlands"
(`music_amberfall_1`, `_2`), "Copperdeep" (`music_copperdeep_1`, `_2`), the title theme "Madlands" (`music_title_1`) and the boss music "The Slagborn
Wakes" (`music_boss_1`, `_2`) in `client/Assets/Madlands/Audio/Music/`.

## Sound effects

Footsteps, impacts, coins, cloth, books and interface sounds from **Kenney** (www.kenney.nl), released under
[CC0 1.0](http://creativecommons.org/publicdomain/zero/1.0/): no attribution required, but thank you.

- [Impact Sounds](https://kenney.nl/assets/impact-sounds)
- [RPG Audio](https://kenney.nl/assets/rpg-audio)
- [Interface Sounds](https://kenney.nl/assets/interface-sounds)

They live in `client/Assets/Madlands/Audio/Kenney/` (imported and renamed by `art/audio/kenney.py`).
