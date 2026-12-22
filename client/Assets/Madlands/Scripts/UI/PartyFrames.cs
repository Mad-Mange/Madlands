using System;
using System.Collections.Generic;
using System.Globalization;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// The group's member frames and the invitation popup (docs/Social). The frames, a column under the player frame: for each other member their name
    /// (a gold mark on the leader), level, health and power. Members far away or on another map are dimmed, the dead and
    /// the offline say so. A click targets a member in sight; a right-click opens a small menu (whisper, and for the
    /// leader promote and remove; leave the group). Moves and resizes in the interface editor (id "party"). An invitation
    /// shows a popup at the top of the screen with Accept and Decline until it is answered or runs out. Everything
    /// shown comes from <see cref="GameClient.Group"/>, live unit values for members in sight; the menu only sends group
    /// commands, and the server decides.
    /// </summary>
    public sealed class PartyFrames
    {
        /// <summary>Beyond this a member is dimmed, as out of reach of most spells (meters).</summary>
        private const float SpellReach = 40f;

        private sealed class Frame
        {
            public EntityGuid Guid;
            public VisualElement Root, Leader, HealthFill, PowerFill, Power;
            public Label Name, Level, HealthText, State;
        }

        private readonly Func<GameClient> _client;
        private readonly Action<EntityGuid> _select;
        private readonly Action<string> _whisper;
        private readonly VisualElement _root, _menu, _invite;
        private readonly Label _inviteText;
        private readonly List<Frame> _frames = new List<Frame>();
        private EntityGuid _menuFor;

        /// <param name="select">Targets a member (only called for members in sight).</param>
        /// <param name="whisper">Opens the chat input to whisper a member by name.</param>
        public PartyFrames(VisualElement parent, VisualElement overlay, Func<GameClient> client, Action<EntityGuid> select, Action<string> whisper)
        {
            _client = client;
            _select = select;
            _whisper = whisper;
            _root = new VisualElement { name = "party-frames", pickingMode = PickingMode.Ignore };
            _root.AddToClassList("party-frames");
            _root.AddToClassList("hidden");
            parent.Add(_root);
            for (int i = 0; i < GameConstants.MaxGroupSize - 1; i++) _frames.Add(MakeFrame());

            _menu = new VisualElement { pickingMode = PickingMode.Position };
            _menu.AddToClassList("party-menu");
            _menu.AddToClassList("hidden");
            overlay.Add(_menu);

            _invite = new VisualElement { name = "group-invite", pickingMode = PickingMode.Position };
            _invite.AddToClassList("group-invite");
            _invite.AddToClassList("hidden");
            _inviteText = Text("group-invite-text");
            _invite.Add(_inviteText);
            var buttons = Box("group-invite-buttons");
            _invite.Add(buttons);
            buttons.Add(InviteButton("party.accept", "primary", () => _client()?.AcceptGroupInvite()));
            buttons.Add(InviteButton("party.decline", null, () => _client()?.DeclineGroupInvite()));
            overlay.Add(_invite);
        }

        public bool InviteOpen => !_invite.ClassListContains("hidden");

        /// <summary>Shows or hides the invitation popup (the server's <see cref="GroupInviteRequest"/>).</summary>
        public void ShowInvite(bool open, string inviter)
        {
            _inviteText.text = open ? Loc.T("party.invited", inviter) : "";
            _invite.EnableInClassList("hidden", !open);
        }

        /// <summary>Esc: closes the menu, or declines an invitation. False if neither was open.</summary>
        public bool HandleEscape()
        {
            if (MenuOpen)
            {
                CloseMenu();
                return true;
            }
            if (InviteOpen)
            {
                _client()?.DeclineGroupInvite();
                ShowInvite(false, "");
                return true;
            }
            return false;
        }

        private Button InviteButton(string key, string style, Action action)
        {
            var button = new Button(() =>
            {
                ShowInvite(false, "");
                action();
            }) { text = Loc.T(key) };
            button.AddToClassList("button");
            if (style != null) button.AddToClassList(style);
            button.AddToClassList("group-invite-button");
            return button;
        }

        /// <summary>The column of frames, for the interface editor.</summary>
        public VisualElement Element => _root;

        public bool MenuOpen => !_menu.ClassListContains("hidden");

        public void CloseMenu()
        {
            _menu.AddToClassList("hidden");
            _menuFor = EntityGuid.Empty;
        }

        /// <summary>Called every frame: fills each frame from the roster, the stats and the units in sight.</summary>
        public void Update()
        {
            var client = _client();
            var group = client?.Group;
            int shown = 0;
            if (group != null && group.InGroup)
            {
                var self = client.LocalGuid;
                var here = client.LocalMovement.Position;
                foreach (var member in group.Members)
                {
                    if (member.Guid == self || shown >= _frames.Count) continue;
                    Fill(_frames[shown++], member, member.Guid == group.Leader, client, here);
                }
            }
            for (int i = 0; i < _frames.Count; i++) _frames[i].Root.EnableInClassList("hidden", i >= shown);
            _root.EnableInClassList("hidden", shown == 0);
            if (MenuOpen && (group == null || !group.IsMember(_menuFor))) CloseMenu();
            if (InviteOpen && (group == null || group.PendingInviteFrom == null)) ShowInvite(false, "");
        }

        private void Fill(Frame frame, GroupMemberInfo member, bool leader, GameClient client, Vec3 here)
        {
            frame.Guid = member.Guid;
            frame.Name.text = member.Name;
            frame.Leader.EnableInClassList("hidden", !leader);

            // A member in sight has live values; the others the server's stats, twice a second.
            int level = member.Level, health = member.Health, maxHealth = member.MaxHealth, power = member.Power, maxPower = member.MaxPower;
            var powerType = member.PowerType;
            bool dead = member.Dead, inSight = false;
            float distance = float.MaxValue;
            if (member.Online && client.World.TryGet(member.Guid, out var entity) && entity.IsUnit)
            {
                var v = entity.Unit.Values;
                level = v.Level;
                health = v.Health;
                maxHealth = v.MaxHealth;
                power = v.Power;
                maxPower = v.MaxPower;
                powerType = v.PowerType;
                dead = v.IsDead;
                inSight = true;
                if (entity.Movement.Count > 0) distance = Vec3.Distance(entity.Movement.Newest.Position, here);
            }
            else if (member.Online && member.HasStats && member.MapId == client.MapId)
            {
                float dx = member.X - here.X, dz = member.Z - here.Z;
                distance = Mathf.Sqrt(dx * dx + dz * dz);
            }

            frame.Level.text = level > 0 ? level.ToString(CultureInfo.InvariantCulture) : "";
            bool known = member.Online && (member.HasStats || inSight);
            SetBar(frame.HealthFill, known && !dead ? health : 0, maxHealth);
            frame.HealthText.text = known && !dead && maxHealth > 0 ? health + " / " + maxHealth : "";
            bool hasPower = known && maxPower > 0 && !dead;
            frame.Power.EnableInClassList("hidden", !hasPower);
            if (hasPower)
            {
                SetBar(frame.PowerFill, power, maxPower);
                frame.Power.EnableInClassList("rage", powerType == PowerType.Rage);
                frame.Power.EnableInClassList("energy", powerType == PowerType.Energy);
            }

            string state = !member.Online ? Loc.T("party.offline") : dead ? Loc.T("party.dead") : "";
            frame.State.text = state;
            frame.State.EnableInClassList("hidden", state.Length == 0);
            frame.Root.EnableInClassList("offline", !member.Online);
            frame.Root.EnableInClassList("dead", member.Online && dead);
            frame.Root.EnableInClassList("far", member.Online && distance > SpellReach);
            frame.Root.EnableInClassList("targeted", client.Target == member.Guid);
        }

        private static void SetBar(VisualElement fill, int value, int max)
        {
            float f = max > 0 ? Mathf.Clamp01((float)value / max) : 0f;
            fill.style.width = Length.Percent(f * 100f);
        }

        private Frame MakeFrame()
        {
            var frame = new Frame();
            var root = frame.Root = new VisualElement { pickingMode = PickingMode.Position };
            root.AddToClassList("party-frame");
            root.AddToClassList("hidden");
            _root.Add(root);

            var top = Box("party-top");
            root.Add(top);
            frame.Leader = Box("party-leader");
            top.Add(frame.Leader);
            frame.Name = Text("party-name");
            top.Add(frame.Name);
            frame.Level = Text("party-level");
            top.Add(frame.Level);

            root.Add(Bar("health", out frame.HealthFill, out frame.HealthText));
            frame.Power = Bar("power", out frame.PowerFill, out _);
            root.Add(frame.Power);
            frame.State = Text("party-state");
            root.Add(frame.State);

            root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (frame.Guid.IsEmpty) return;
                if (e.button == 0)
                {
                    CloseMenu();
                    var client = _client();
                    if (client != null && client.World.TryGet(frame.Guid, out _)) _select(frame.Guid);
                }
                else if (e.button == 1) OpenMenu(frame.Guid, root);
                e.StopPropagation();
            });
            return frame;
        }

        // ------------------------------------------------------------------ the right-click menu

        private void OpenMenu(EntityGuid guid, VisualElement anchor)
        {
            var client = _client();
            var member = client?.Group.Find(guid);
            if (member == null) return;
            _menuFor = guid;
            _menu.Clear();
            var title = Text("party-menu-title");
            title.text = member.Name;
            _menu.Add(title);
            AddItem("party.whisper", () => _whisper(member.Name));
            if (client.IsGroupLeader)
            {
                AddItem("party.promote", () => client.SendGroupCommand(GroupAction.Promote, member.Name));
                AddItem("party.remove", () => client.SendGroupCommand(GroupAction.Kick, member.Name));
            }
            AddItem("party.leave", client.LeaveGroup);
            AddItem("party.cancel", () => { });

            var at = anchor.worldBound;
            var parent = _menu.parent.worldBound;
            _menu.style.left = at.xMax + 4f - parent.xMin;
            _menu.style.top = at.yMin - parent.yMin;
            _menu.RemoveFromClassList("hidden");
        }

        private void AddItem(string key, Action action)
        {
            var button = new Button(() =>
            {
                CloseMenu();
                action();
            }) { text = Loc.T(key) };
            button.AddToClassList("party-menu-item");
            _menu.Add(button);
        }

        // ------------------------------------------------------------------ building blocks

        private static VisualElement Box(string classes)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            foreach (var c in classes.Split(' ')) e.AddToClassList(c);
            return e;
        }

        private static Label Text(string cls)
        {
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList(cls);
            return label;
        }

        private static VisualElement Bar(string kind, out VisualElement fill, out Label text)
        {
            var bar = Box("bar " + kind);
            fill = Box("bar-fill");
            bar.Add(fill);
            text = Text("bar-text");
            bar.Add(text);
            return bar;
        }
    }
}
