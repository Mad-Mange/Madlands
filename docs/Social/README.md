# Social

Phase 6 of the [roadmap](../roadmap.md): chat channels, groups, friends, guilds, trade and mail. The first step is
done: **chat channels** (say, yell, emote, the map's General channel and whispers). Party and guild chat come with
groups and guilds.

## Chat channels

| Channel | Command | Who hears it | Color |
|---|---|---|---|
| Say | `/s`, `/say`, or a line without a command | players within 40 m (`GameConstants.SayRange`) | white |
| Yell | `/y`, `/yell`, `/sh`, `/shout` | players on the same map within 300 m (`GameConstants.YellRange`) | red |
| Emote | `/e`, `/em`, `/emote`, `/me` | like a said line ("Alice waves.") | orange |
| General | `/1`, `/general` | everyone on the same map instance ("[1. General] [Alice]: ...") | pale red |
| Whisper | `/w <name>`, `/whisper`, `/t`, `/tell`, `/msg`, `/send` | one player, on any map; the sender sees "To [Name]: ..." | pink |
| Reply | `/r`, `/reply` | a whisper to the last player who whispered | pink |

`/help` lists the commands. Lines starting with `.` are GM commands and are always said, whatever the channel.
As in WoW, the input shows the channel it writes to ("Say:", "Yell:", "Tell Dave:"), typing a channel command and a
space (`/y `, `/w Dave `, `/r `) switches it at once, and say, yell, General and whispers stick for the next line (an
emote does not). The `/` key opens the chat with a slash typed. **Reply to a whisper** is a key binding (Settings),
unbound by default because R is autorun. An incoming whisper plays a soft chime (`chat_whisper`, synthesized by
`art/audio/sounds.py`). Entering a map prints which General channel the player is on.

## How it works

| Part | Where |
|---|---|
| Wire | `ChatInput` carries a channel, a target name (whispers) and the text; `ChatMessage` a channel, the sender and the text (protocol 25). `ChatChannel` adds `Yell`, `Whisper`, `WhisperInform` (the sender's echo, naming the recipient), `Emote`, `General` and `PlayerNotFound` (no one of that name online; the client words it) |
| Server | `GameServer` refuses any channel a client may not write to (System, Error and the echoes count as a protocol violation) and rate-limits chat (2 lines/s; GM commands have their own budget). `ChatHandler.Handle` routes by channel: `MapInstance.Speak` sends to the players of the map instance within the channel's range, `GameServer.FindPlayer` finds a whisper's recipient by name (case-insensitive) anywhere in the realm |
| Client core | `ChatCommands` (ClientCore, engine-free) parses typed lines and the live channel switch; `GameClient.SendChat(channel, target, text)`, `SendChatLine(line)` (the slash commands, used by `-exec`) and `LastWhisperFrom` (for `/r`) |
| Client | `ChatPanel` (input header, sticky channel, live switch, lines without rich text so player text cannot inject tags), `HudController.OnChat` (formats and colors from `en.json` and `Hud.uss`), `GameSounds` (the whisper chime) |
| Tests | `ChatIntegrationTests` (ranges of say, yell, emote and General on two maps, whispers across maps with `/r`, case-insensitive names, unknown names, `.` in a whisper is no command, refused server-only channels), `ChatCommandTests` (the parser and the live switch), `CombatProtocolTests` (roundtrips) |

A whisper to a player on another map instance sends from the server's main loop. When map instances move to their own
threads or processes (Phase 8), whispers and the General channel go through a chat service instead.

## Next

- Party chat with groups (shared experience and loot, party frames), guild chat with guilds.
- Clickable names in chat (whisper, invite, target), an ignore list, `/join` for custom channels, a Trade channel in hubs.
- AFK and DND replies, `/who` for players.
