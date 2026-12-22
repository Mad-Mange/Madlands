using System;
using System.Collections.Generic;
using Madlands.ClientCore;
using Madlands.Shared.Game;
using Madlands.Shared.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// The chat box (docs/Social): a log of recent lines that fade after a while, and an input line opened with
    /// Enter (Esc cancels). The input shows the channel it writes to ("Say:", "Yell:", "Tell Dave:"); typing a
    /// channel command and a space ("/y ", "/w Dave ", "/r ") switches it, as in WoW. Say, yell, General and
    /// whispers stick for the next line. Lines starting with '.' are GM commands; the server decides.
    /// </summary>
    public sealed class ChatPanel
    {
        private const int MaxLines = 60;
        private const int VisibleLines = 16;
        private const float FadeAfterSeconds = 30f;

        private static readonly string[] ChannelClasses =
        {
            "channel-say", "channel-yell", "channel-emote", "channel-general", "channel-whisper", "channel-party",
        };

        private readonly VisualElement _log;
        private readonly TextField _input;
        private readonly Action<ChatChannel, string, string> _send;
        private readonly Action<GroupAction, string> _group;
        private readonly Func<string> _replyTarget;
        private readonly List<(Label Label, float Time)> _lines = new List<(Label, float)>();
        private int _closedFrame = -1;
        private ChatChannel _channel = ChatChannel.Say, _stickyChannel = ChatChannel.Say;
        private string _target = "", _stickyTarget = "";

        /// <param name="send">Sends a line: channel, whisper target, text.</param>
        /// <param name="group">Sends a group command (/invite, /kick, /promote, /leave) naming a player, or empty: the target.</param>
        /// <param name="replyTarget">The last player who whispered (for /r), or null.</param>
        public ChatPanel(VisualElement log, TextField input, Action<ChatChannel, string, string> send, Action<GroupAction, string> group,
            Func<string> replyTarget)
        {
            _log = log;
            _input = input;
            _send = send;
            _group = group;
            _replyTarget = replyTarget;
            _input.selectAllOnFocus = false;
            _input.selectAllOnMouseUp = false;
            _input.RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);
            _input.RegisterCallback<FocusOutEvent>(_ => Close());
            _input.RegisterValueChangedCallback(OnTyped);
            SetChannel(ChatChannel.Say, "");
        }

        public bool IsOpen { get; private set; }

        /// <summary>True on the frame the input was closed, so the Enter that sent the line does not reopen it.</summary>
        public bool ClosedThisFrame => _closedFrame == Time.frameCount;

        /// <summary>Opens the input on the channel the last line stuck to.</summary>
        public void Open(string prefill = "") => Open(_stickyChannel, _stickyTarget, prefill);

        /// <summary>Opens the input to whisper <paramref name="name"/> (the reply key).</summary>
        public void OpenWhisper(string name) => Open(ChatChannel.Whisper, name, "");

        private void Open(ChatChannel channel, string target, string prefill)
        {
            if (IsOpen) return;
            IsOpen = true;
            InputGate.Typing = true;
            SetChannel(channel, target);
            _input.RemoveFromClassList("hidden");
            _input.value = prefill;
            _input.Focus();
            PlaceCaretAtEnd();
            foreach (var (label, _) in _lines) label.style.opacity = 1f;
        }

        public void Close()
        {
            if (!IsOpen) return;
            IsOpen = false;
            InputGate.Typing = false;
            _input.SetValueWithoutNotify("");
            _input.AddToClassList("hidden");
            _input.Blur();
            _closedFrame = Time.frameCount;
        }

        /// <summary>Adds a line (several for text with line breaks). Player text is shown as typed: no rich-text tags.</summary>
        public void AddLine(string text, string cssClass = null)
        {
            foreach (var part in text.Split('\n'))
            {
                var label = new Label(part) { pickingMode = PickingMode.Ignore, enableRichText = false };
                label.AddToClassList("chat-line");
                if (cssClass != null) label.AddToClassList(cssClass);
                _log.Add(label);
                _lines.Add((label, Time.time));
            }
            while (_lines.Count > MaxLines)
            {
                _lines[0].Label.RemoveFromHierarchy();
                _lines.RemoveAt(0);
            }
            for (int i = 0; i < _lines.Count; i++)
                _lines[i].Label.style.display = i >= _lines.Count - VisibleLines ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void Update()
        {
            if (IsOpen) return;
            float now = Time.time;
            foreach (var (label, time) in _lines)
            {
                float age = now - time;
                label.style.opacity = age < FadeAfterSeconds ? 1f : Mathf.Clamp01(1f - (age - FadeAfterSeconds) / 3f);
            }
        }

        private void SetChannel(ChatChannel channel, string target)
        {
            _channel = channel;
            _target = target ?? "";
            _input.label = Header(channel, _target);
            foreach (var c in ChannelClasses) _input.RemoveFromClassList(c);
            _input.AddToClassList(ChannelClass(channel));
        }

        private static string Header(ChatChannel channel, string target)
        {
            switch (channel)
            {
                case ChatChannel.Yell: return Loc.T("chat.header.yell");
                case ChatChannel.Emote: return Loc.T("chat.header.emote");
                case ChatChannel.General: return Loc.T("chat.header.general");
                case ChatChannel.Party: return Loc.T("chat.header.party");
                case ChatChannel.Whisper: return Loc.T("chat.header.whisper", target);
                default: return Loc.T("chat.header.say");
            }
        }

        /// <summary>The USS class that colors a channel's lines and input (Hud.uss).</summary>
        public static string ChannelClass(ChatChannel channel)
        {
            switch (channel)
            {
                case ChatChannel.Yell: return "channel-yell";
                case ChatChannel.Emote: return "channel-emote";
                case ChatChannel.General: return "channel-general";
                case ChatChannel.Party: return "channel-party";
                case ChatChannel.Whisper:
                case ChatChannel.WhisperInform: return "channel-whisper";
                default: return "channel-say";
            }
        }

        private void OnTyped(ChangeEvent<string> e)
        {
            if (!IsOpen || !ChatCommands.TryParseSwitch(e.newValue, _replyTarget(), out var channel, out var target, out var rest)) return;
            SetChannel(channel, target);
            _input.SetValueWithoutNotify(rest);
            PlaceCaretAtEnd();
        }

        private void PlaceCaretAtEnd()
        {
            // After the field has taken the focus and the new text, or the caret stays where the typing left it.
            _input.schedule.Execute(() =>
            {
                int end = _input.value?.Length ?? 0;
                _input.SelectRange(end, end);
            });
        }

        private void Submit()
        {
            var line = ChatCommands.Parse(_input.value, _channel, _target, _replyTarget());
            switch (line.Kind)
            {
                case ChatLineKind.Send:
                    _send(line.Channel, line.Target, line.Text);
                    // A GM command keeps the channel the player was on.
                    if (ChatCommands.IsSticky(line.Channel) && !line.Text.StartsWith("."))
                    {
                        _stickyChannel = line.Channel;
                        _stickyTarget = line.Target;
                    }
                    break;
                case ChatLineKind.Group:
                    _group(line.GroupAction, line.Target);
                    break;
                case ChatLineKind.Switch:
                    // "/y" and Enter: the input stays open on the new channel.
                    SetChannel(line.Channel, line.Target);
                    _input.SetValueWithoutNotify("");
                    return;
                case ChatLineKind.Help:
                    AddLine(Loc.T("chat.help"), "system");
                    break;
                case ChatLineKind.UnknownCommand:
                    AddLine(Loc.T("chat.unknownCommand", line.Command), "system");
                    break;
                case ChatLineKind.MissingTarget:
                    AddLine(Loc.T("chat.whisperWho"), "system");
                    break;
                case ChatLineKind.NoReplyTarget:
                    AddLine(Loc.T("chat.noReplyTarget"), "system");
                    break;
            }
            Close();
        }

        private void OnKeyDown(KeyDownEvent e)
        {
            if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
            {
                Submit();
                e.StopPropagation();
            }
            else if (e.keyCode == KeyCode.Escape)
            {
                Close();
                e.StopPropagation();
            }
        }
    }
}
