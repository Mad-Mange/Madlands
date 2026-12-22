# Social

Phase 6 of the [roadmap](../roadmap.md): chat channels, groups, friends, guilds, trade and mail. Done so far:
**chat channels** (say, yell, emote, the map's General channel, whispers) and **groups** (invitations, party frames,
party chat, shared experience, quest credit and loot). Guild chat comes with guilds.

## Chat channels

| Channel | Command | Who hears it | Color |
|---|---|---|---|
| Say | `/s`, `/say`, or a line without a command | players within 40 m (`GameConstants.SayRange`) | white |
| Yell | `/y`, `/yell`, `/sh`, `/shout` | players on the same map within 300 m (`GameConstants.YellRange`) | red |
| Emote | `/e`, `/em`, `/emote`, `/me` | like a said line ("Alice waves.") | orange |
| General | `/1`, `/general` | everyone on the same map instance ("[1. General] [Alice]: ...") | pale red |
| Party | `/p`, `/party` | the members of the player's group, on any map ("[Party] [Alice]: ...") | blue |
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

## Groups

Up to five players (`GameConstants.MaxGroupSize`) in a group with a leader, as in classic WoW.

| Command | What it does |
|---|---|
| `/invite <name>`, `/inv` | invites a player (without a name: the targeted player). The first invitation makes the inviter the leader of a new group |
| `/kick <name>`, `/uninvite` | the leader removes a member |
| `/promote <name>` | the leader hands the lead to another member |
| `/leave`, `/leaveparty` | leaves the group |
| `/p <text>` | party chat |

- **Invitations** show a popup with Accept and Decline (Esc declines). They run out after 60 s
  (`GroupInviteTimeoutMs`); a player has one invitation waiting at most, and nobody in a group can be invited.
- **Party frames**: a column under the player frame with each other member's name (a gold diamond on the leader),
  level, health and power. Members out of spell reach (40 m) or on another map are dimmed; the dead and the offline say
  so. A click targets a member in sight, a right-click opens a menu: whisper, and for the leader make leader and remove;
  leave group. Members in sight show their live values, the others the server's stats (sent twice a second when they
  changed). The frames move and resize in the interface editor (id `party`).
- **Logging out** keeps a player in the group, offline; the next login puts them back in it. A leader who logs out
  hands the lead to the first member online. A group of one breaks up. Groups live in the realm's memory: a server
  restart ends them.
- **Experience**: a kill rewards the members on the same map instance within 100 m of the creature
  (`GroupShareRange`), alive or dead. The experience is what the highest-level of them would get alone, times 1.166
  for three, 1.3 for four and 1.4 for five, split by level (`Experience.ForGroupKill`). A creature gray to the highest
  member gives nothing, however low the others are.
- **Quest credit**: every member the kill rewards gets the kill for their quests.
- **Loot**: the corpse sparkles for every member who gets something from it. The items go round robin: one member at a
  time owns all of a kill's items (`Group.NextLooter`, skipping members not rewarded by the kill). A quest item drops
  for each member whose quest still needs it, owned by that member. The money is shared: whoever takes it gets an even
  share and so does every member near the corpse on the same map (the taker gets what does not divide). One member at
  a time has a corpse open; the others are told it is busy. A chest still belongs to whoever opens it.

| Part | Where |
|---|---|
| Wire | `GroupCommand` (client: invite, accept, decline, leave, kick, promote; a name), `GroupInviteRequest` (an invitation opens or closes), `GroupRoster` (the leader and the members, online or not; empty = no group), `GroupMemberStats` (health, power, level, map and place), `GroupResult` (a `GroupEvent` and a name, worded by the client), `ChatChannel.Party` (protocol 26) |
| Server | `Social/GroupSystem` (realm-wide, on the main loop: invitations, membership, leader, stats, party chat), `Social/Group` (members by character guid, round robin), `CombatSystem.Rewarded` and `Kill` (who a kill rewards), `Items/Loot` (each item owned by one member, or anyone for chests), `LootSystem` (visibility, busy corpses, the money split) |
| Client core | `ClientGroup` (the group as the client knows it: kept over map changes, cleared at disconnect), `GameClient.SendGroupCommand`, `AcceptGroupInvite`, `DeclineGroupInvite`, `LeaveGroup` and the events `GroupChanged`, `GroupInviteChanged`, `GroupEventReceived`; `ChatCommands` parses the group commands (`ChatLineKind.Group`) |
| Client | `PartyFrames` (frames, the right-click menu, the invitation popup), `HudController.OnGroupEvent` (system lines, refusals also as errors), `ChatPanel` (party header and color) |
| Tests | `GroupIntegrationTests` (invite, decline, already invited, promote, kick, leave and break-up, party chat only to members, a full group, stats, logging out and back in, leader handover, shared experience and quest credit, round-robin items, the money split), `InventoryTests` (group loot rolls, the experience split), `ChatCommandTests`, `CombatProtocolTests` |

`-acceptgroup` makes a client accept every invitation (screenshots: one client with `-exec "/invite Bob"`, others with
`-acceptgroup`).

## Next

- Guild chat with guilds. Loot rules for groups (free for all, master looter, need/greed rolls for good items), a
  ready check, raid groups of up to 40, and groups saved over a server restart.
- Clickable names in chat (whisper, invite, target), an ignore list, `/join` for custom channels, a Trade channel in hubs.
- AFK and DND replies, `/who` for players.
