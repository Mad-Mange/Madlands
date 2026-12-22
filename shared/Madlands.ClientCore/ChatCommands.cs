using System;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.ClientCore
{
    /// <summary>What a typed chat line asks for (docs/Social).</summary>
    public enum ChatLineKind
    {
        /// <summary>Nothing (an empty line).</summary>
        None,
        /// <summary>Send <see cref="ChatLine.Text"/> to <see cref="ChatLine.Channel"/> (a whisper to <see cref="ChatLine.Target"/>).</summary>
        Send,
        /// <summary>A channel command without a message ("/y", "/w Name"): only switch the input's channel.</summary>
        Switch,
        /// <summary>"/help": list the chat commands.</summary>
        Help,
        /// <summary>A slash command no one knows (<see cref="ChatLine.Command"/>).</summary>
        UnknownCommand,
        /// <summary>"/w" without a name.</summary>
        MissingTarget,
        /// <summary>"/r" before anyone whispered.</summary>
        NoReplyTarget,
        /// <summary>A group command (<see cref="ChatLine.GroupAction"/>, naming <see cref="ChatLine.Target"/>, which may be empty: the target).</summary>
        Group,
    }

    public struct ChatLine
    {
        public ChatLineKind Kind;
        public ChatChannel Channel;
        /// <summary>The recipient of a whisper, else empty.</summary>
        public string Target;
        public string Text;
        /// <summary>The slash command as typed, without the slash (for <see cref="ChatLineKind.UnknownCommand"/>).</summary>
        public string Command;
        /// <summary>What a <see cref="ChatLineKind.Group"/> line asks for.</summary>
        public GroupAction GroupAction;
    }

    /// <summary>
    /// The chat's slash commands, as in WoW: /s say, /y yell, /e emote, /1 the map's General channel, /p the group,
    /// /w &lt;name&gt; whisper, /r reply to the last whisper, /invite /kick /promote [name] and /leave for the group, /help.
    /// A line without a command goes to the input's current channel; lines starting
    /// with '.' are GM commands and are always said (the server runs them). Engine-free, so the Unity client, the
    /// command-line -exec lines and the tests parse alike.
    /// </summary>
    public static class ChatCommands
    {
        /// <summary>Channels the next line keeps after sending on them (an emote does not stick, as in WoW).</summary>
        public static bool IsSticky(ChatChannel channel) =>
            channel == ChatChannel.Say || channel == ChatChannel.Yell || channel == ChatChannel.General || channel == ChatChannel.Whisper ||
            channel == ChatChannel.Party;

        /// <summary>
        /// Parses a typed line. <paramref name="channel"/> and <paramref name="target"/> are the input's current channel,
        /// <paramref name="replyTarget"/> the last player who whispered (for /r).
        /// </summary>
        public static ChatLine Parse(string line, ChatChannel channel = ChatChannel.Say, string target = null, string replyTarget = null)
        {
            var text = (line ?? "").Trim();
            if (text.Length == 0) return new ChatLine { Kind = ChatLineKind.None, Target = "", Text = "" };
            if (text[0] == '.') return Send(ChatChannel.Say, "", text);
            if (text[0] != '/')
            {
                if (channel == ChatChannel.Whisper && !string.IsNullOrEmpty(target)) return Send(ChatChannel.Whisper, target, text);
                return Send(IsTypable(channel) ? channel : ChatChannel.Say, "", text);
            }

            SplitWord(text.Substring(1), out var command, out var rest);
            switch (command.ToLowerInvariant())
            {
                case "s": case "say":
                    return ChannelLine(ChatChannel.Say, "", rest);
                case "y": case "yell": case "sh": case "shout":
                    return ChannelLine(ChatChannel.Yell, "", rest);
                case "e": case "em": case "emote": case "me":
                    return ChannelLine(ChatChannel.Emote, "", rest);
                case "1": case "general":
                    return ChannelLine(ChatChannel.General, "", rest);
                case "p": case "party":
                    return ChannelLine(ChatChannel.Party, "", rest);
                case "invite": case "inv":
                    return GroupLine(GroupAction.Invite, rest, command);
                case "uninvite": case "kick":
                    return GroupLine(GroupAction.Kick, rest, command);
                case "promote":
                    return GroupLine(GroupAction.Promote, rest, command);
                case "leave": case "leaveparty": case "pquit":
                    return GroupLine(GroupAction.Leave, "", command);
                case "w": case "whisper": case "t": case "tell": case "msg": case "send":
                {
                    SplitWord(rest, out var name, out var message);
                    if (name.Length == 0) return new ChatLine { Kind = ChatLineKind.MissingTarget, Channel = ChatChannel.Whisper, Target = "", Text = "", Command = command };
                    return ChannelLine(ChatChannel.Whisper, name, message);
                }
                case "r": case "reply":
                    if (string.IsNullOrEmpty(replyTarget)) return new ChatLine { Kind = ChatLineKind.NoReplyTarget, Channel = ChatChannel.Whisper, Target = "", Text = rest, Command = command };
                    return ChannelLine(ChatChannel.Whisper, replyTarget, rest);
                case "help": case "h": case "?": case "chathelp":
                    return new ChatLine { Kind = ChatLineKind.Help, Channel = channel, Target = "", Text = "", Command = command };
                default:
                    return new ChatLine { Kind = ChatLineKind.UnknownCommand, Channel = channel, Target = "", Text = rest, Command = command };
            }
        }

        /// <summary>
        /// The channel switch a line typed so far asks for, as soon as its command is complete: "/y " switches to yell,
        /// "/w Name " to a whisper to Name, "/r " to a whisper to <paramref name="replyTarget"/>. <paramref name="rest"/>
        /// is what follows (usually nothing; a pasted line keeps its message).
        /// </summary>
        public static bool TryParseSwitch(string typed, string replyTarget, out ChatChannel channel, out string target, out string rest)
        {
            channel = ChatChannel.Say;
            target = "";
            rest = "";
            if (string.IsNullOrEmpty(typed) || typed[0] != '/') return false;
            int space = typed.IndexOf(' ');
            if (space < 0) return false;
            var command = typed.Substring(1, space - 1).ToLowerInvariant();
            var after = typed.Substring(space + 1);
            if (command == "w" || command == "whisper" || command == "t" || command == "tell" || command == "msg" || command == "send")
            {
                // The name is complete when a space follows it.
                var name = after.TrimStart();
                int end = name.IndexOf(' ');
                if (end <= 0) return false;
                channel = ChatChannel.Whisper;
                target = name.Substring(0, end);
                rest = name.Substring(end + 1).TrimStart();
                return true;
            }
            if (command == "r" || command == "reply")
            {
                if (string.IsNullOrEmpty(replyTarget)) return false;
                channel = ChatChannel.Whisper;
                target = replyTarget;
                rest = after.TrimStart();
                return true;
            }
            var line = Parse("/" + command, ChatChannel.Say, null, replyTarget);
            if (line.Kind != ChatLineKind.Switch) return false;
            channel = line.Channel;
            rest = after.TrimStart();
            return true;
        }

        /// <summary>Channels a player can write to without naming someone.</summary>
        private static bool IsTypable(ChatChannel channel) =>
            channel == ChatChannel.Say || channel == ChatChannel.Yell || channel == ChatChannel.Emote || channel == ChatChannel.General ||
            channel == ChatChannel.Party;

        private static ChatLine GroupLine(GroupAction action, string rest, string command)
        {
            SplitWord(rest, out var name, out _);
            return new ChatLine { Kind = ChatLineKind.Group, GroupAction = action, Channel = ChatChannel.Say, Target = name, Text = "", Command = command };
        }

        private static ChatLine ChannelLine(ChatChannel channel, string target, string message) =>
            message.Length == 0
                ? new ChatLine { Kind = ChatLineKind.Switch, Channel = channel, Target = target, Text = "" }
                : Send(channel, target, message);

        private static ChatLine Send(ChatChannel channel, string target, string text) =>
            new ChatLine { Kind = ChatLineKind.Send, Channel = channel, Target = target ?? "", Text = text };

        private static void SplitWord(string text, out string word, out string rest)
        {
            text = (text ?? "").TrimStart();
            int space = text.IndexOf(' ');
            if (space < 0)
            {
                word = text;
                rest = "";
                return;
            }
            word = text.Substring(0, space);
            rest = text.Substring(space + 1).Trim();
        }
    }
}
