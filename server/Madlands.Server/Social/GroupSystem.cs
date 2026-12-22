using LiteNetLib;
using Madlands.Server.World;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;
using Serilog;

namespace Madlands.Server.Social;

/// <summary>
/// Groups for the whole realm (docs/Social): invitations, joining, leaving, the leader's kick and promote, party chat,
/// and the members' health, power and place for the party frames. Members on other maps stay in the group; a member
/// who logs out stays in it, offline, and is back in it at the next login. Kills share experience, quest credit and
/// loot through <see cref="Player.Group"/> (CombatSystem, LootSystem).
/// Runs on the server's main loop, like whispers: when map instances get threads of their own, this becomes a service.
/// </summary>
public sealed class GroupSystem
{
    private static readonly ILogger Log = Serilog.Log.ForContext<GroupSystem>();

    /// <summary>How often the members' stats are sent (when they changed).</summary>
    public const long StatsIntervalMs = 500;

    private sealed record Invite(EntityGuid Inviter, string InviterName, long ExpiresAtMs);

    private readonly GameServer _server;
    private readonly PacketWriter _writer = new(1024);
    private readonly GroupResult _result = new();
    private readonly GroupInviteRequest _inviteMsg = new();
    private readonly GroupRoster _roster = new();
    private readonly GroupMemberStats _stats = new();
    private readonly ChatMessage _chat = new();
    private readonly List<Group> _groups = new();
    /// <summary>Every member's group, online or not, by character guid.</summary>
    private readonly Dictionary<EntityGuid, Group> _byMember = new();
    /// <summary>Pending invitations by the invited player's guid.</summary>
    private readonly Dictionary<EntityGuid, Invite> _invites = new();
    private readonly List<EntityGuid> _scratch = new();
    private long _nextStatsAtMs;

    public GroupSystem(GameServer server)
    {
        _server = server;
    }

    public int GroupCount => _groups.Count;

    public static bool IsValid(GroupAction action) => action is >= GroupAction.Invite and <= GroupAction.Promote;

    public void Handle(Player player, GroupAction action, string? name, long now)
    {
        name = (name ?? "").Trim();
        switch (action)
        {
            case GroupAction.Invite: Invite_(player, name, now); break;
            case GroupAction.Accept: Accept(player); break;
            case GroupAction.Decline: Decline(player); break;
            case GroupAction.Leave: Leave(player); break;
            case GroupAction.Kick: Kick(player, name); break;
            case GroupAction.Promote: Promote(player, name); break;
        }
    }

    // ------------------------------------------------------------------ login and logout

    /// <summary>A character entered the world: if it is in a group, it is back in it (online), and everyone hears.</summary>
    public void OnEnteredWorld(Player player)
    {
        if (!_byMember.TryGetValue(player.Guid, out var group) || group.Find(player.Guid) is not { } member)
        {
            player.Group = null;
            return;
        }
        member.Player = player;
        member.Level = player.Level;
        player.Group = group;
        // A group whose leader is offline gets one when the first member comes back.
        if (group.Find(group.Leader) is not { Online: true }) group.Leader = player.Guid;
        Changed(group);
    }

    /// <summary>A character left the world: it stays in its group, offline; invitations to and from it are dropped.</summary>
    public void OnLeftWorld(Player player)
    {
        if (_invites.Remove(player.Guid, out var invite) && _server.FindPlayer(invite.Inviter) is { } inviter)
            Send(inviter, GroupEvent.InviteDeclined, player.Name);
        _scratch.Clear();
        foreach (var (invitee, i) in _invites)
            if (i.Inviter == player.Guid) _scratch.Add(invitee);
        foreach (var invitee in _scratch)
        {
            _invites.Remove(invitee);
            if (_server.FindPlayer(invitee) is { } p) SendInvite(p, false, player.Name);
        }

        if (player.Group is not { } group || group.Find(player.Guid) is not { } member) return;
        member.Player = null;
        member.Level = player.Level;
        player.Group = null;
        if (group.Leader == player.Guid && group.OnlinePlayers.FirstOrDefault() is { } next)
        {
            group.Leader = next.Guid;
            Tell(group, GroupEvent.LeaderChanged, next.Name);
        }
        Changed(group);
    }

    // ------------------------------------------------------------------ actions

    private void Invite_(Player inviter, string name, long now)
    {
        if (name.Length == 0 || _server.FindPlayer(name) is not { } target)
        {
            Send(inviter, GroupEvent.PlayerNotFound, name);
            return;
        }
        if (target == inviter)
        {
            Send(inviter, GroupEvent.InviteSelf, "");
            return;
        }
        if (inviter.Group is { } group)
        {
            if (group.Leader != inviter.Guid)
            {
                Send(inviter, GroupEvent.NotLeader, "");
                return;
            }
            if (group.IsFull)
            {
                Send(inviter, GroupEvent.GroupFull, "");
                return;
            }
        }
        if (target.Group is not null)
        {
            Send(inviter, GroupEvent.AlreadyInGroup, target.Name);
            return;
        }
        if (_invites.ContainsKey(target.Guid))
        {
            Send(inviter, GroupEvent.AlreadyInvited, target.Name);
            return;
        }
        _invites[target.Guid] = new Invite(inviter.Guid, inviter.Name, now + GameConstants.GroupInviteTimeoutMs);
        SendInvite(target, true, inviter.Name);
        Send(inviter, GroupEvent.Invited, target.Name);
    }

    private void Accept(Player player)
    {
        if (!_invites.Remove(player.Guid, out var invite)) return;
        SendInvite(player, false, invite.InviterName);
        if (_server.FindPlayer(invite.Inviter) is not { } inviter)
        {
            Send(player, GroupEvent.InviteExpired, invite.InviterName);
            return;
        }
        if (player.Group is not null)
        {
            Send(player, GroupEvent.AlreadyInGroup, player.Name);
            return;
        }
        var group = inviter.Group;
        if (group is null)
        {
            group = new Group(inviter);
            _groups.Add(group);
            _byMember[inviter.Guid] = group;
            inviter.Group = group;
        }
        else if (group.IsFull)
        {
            Send(player, GroupEvent.GroupFull, "");
            return;
        }
        Tell(group, GroupEvent.Joined, player.Name);
        group.Members.Add(new GroupMember(player));
        _byMember[player.Guid] = group;
        player.Group = group;
        var leader = group.Find(group.Leader);
        Send(player, GroupEvent.YouJoined, leader?.Name ?? inviter.Name);
        Log.Information("{Player} joined the group of {Leader}", player, leader?.Name);
        Changed(group);
    }

    private void Decline(Player player)
    {
        if (!_invites.Remove(player.Guid, out var invite)) return;
        SendInvite(player, false, invite.InviterName);
        if (_server.FindPlayer(invite.Inviter) is { } inviter) Send(inviter, GroupEvent.InviteDeclined, player.Name);
    }

    private void Leave(Player player)
    {
        if (player.Group is not { } group)
        {
            Send(player, GroupEvent.NotInGroup, "");
            return;
        }
        Send(player, GroupEvent.YouLeft, "");
        Tell(group, GroupEvent.Left, player.Name, except: player);
        Remove(group, group.Find(player.Guid)!);
        AfterRemoval(group);
    }

    private void Kick(Player leader, string name)
    {
        if (leader.Group is not { } group)
        {
            Send(leader, GroupEvent.NotInGroup, "");
            return;
        }
        if (group.Leader != leader.Guid)
        {
            Send(leader, GroupEvent.NotLeader, "");
            return;
        }
        if (group.Find(name) is not { } member)
        {
            Send(leader, GroupEvent.NotInYourGroup, name);
            return;
        }
        if (member.Guid == leader.Guid)
        {
            Leave(leader);
            return;
        }
        if (member.Player is { } kicked) Send(kicked, GroupEvent.YouWereRemoved, "");
        Tell(group, GroupEvent.Removed, member.Name, except: member.Player);
        Remove(group, member);
        AfterRemoval(group);
    }

    private void Promote(Player leader, string name)
    {
        if (leader.Group is not { } group)
        {
            Send(leader, GroupEvent.NotInGroup, "");
            return;
        }
        if (group.Leader != leader.Guid)
        {
            Send(leader, GroupEvent.NotLeader, "");
            return;
        }
        if (group.Find(name) is not { } member)
        {
            Send(leader, GroupEvent.NotInYourGroup, name);
            return;
        }
        if (member.Guid == leader.Guid) return;
        group.Leader = member.Guid;
        Tell(group, GroupEvent.LeaderChanged, member.Name);
        Changed(group);
    }

    /// <summary>Takes a member out (it gets an empty roster); a leader who goes hands the lead to the next member.</summary>
    private void Remove(Group group, GroupMember member)
    {
        group.Members.Remove(member);
        _byMember.Remove(member.Guid);
        if (member.Player is { } player)
        {
            player.Group = null;
            SendRoster(player, null);
        }
        if (group.Leader == member.Guid && group.Members.Count > 0)
        {
            var next = group.OnlinePlayers.FirstOrDefault();
            group.Leader = next?.Guid ?? group.Members[0].Guid;
            Tell(group, GroupEvent.LeaderChanged, group.Find(group.Leader)!.Name);
        }
    }

    /// <summary>A group of one is no group: it breaks up.</summary>
    private void AfterRemoval(Group group)
    {
        if (group.Members.Count > 1)
        {
            Changed(group);
            return;
        }
        Tell(group, GroupEvent.Disbanded, "");
        foreach (var member in group.Members.ToList()) Remove(group, member);
        _groups.Remove(group);
    }

    // ------------------------------------------------------------------ party chat

    /// <summary>A line to every online member, wherever they are ("/p").</summary>
    public void Say(Player speaker, string text)
    {
        if (speaker.Group is not { } group)
        {
            Send(speaker, GroupEvent.NotInGroup, "");
            return;
        }
        _chat.Channel = ChatChannel.Party;
        _chat.Sender = speaker.Guid;
        _chat.SenderName = speaker.Name;
        _chat.Text = text;
        Packet.Encode(_writer, _chat);
        var bytes = _writer.AsSpan();
        foreach (var member in group.OnlinePlayers) member.Session.SendRaw(bytes, DeliveryMethod.ReliableOrdered);
    }

    // ------------------------------------------------------------------ updates

    /// <summary>Lets invitations run out and sends the members' stats a few times a second while they change.</summary>
    public void Update(long now)
    {
        if (_invites.Count > 0)
        {
            _scratch.Clear();
            foreach (var (invitee, invite) in _invites)
                if (now >= invite.ExpiresAtMs) _scratch.Add(invitee);
            foreach (var invitee in _scratch)
            {
                var invite = _invites[invitee];
                _invites.Remove(invitee);
                if (_server.FindPlayer(invitee) is { } p)
                {
                    SendInvite(p, false, invite.InviterName);
                    Send(p, GroupEvent.InviteExpired, invite.InviterName);
                }
            }
        }
        if (now < _nextStatsAtMs) return;
        _nextStatsAtMs = now + StatsIntervalMs;
        foreach (var group in _groups) SendStats(group);
    }

    private void SendStats(Group group)
    {
        _stats.Entries.Clear();
        long hash = 17;
        foreach (var m in group.Members)
        {
            var e = new GroupMemberStatsEntry { Guid = m.Guid, Level = m.Level };
            if (m.Player is { } p)
            {
                m.Level = p.Level;
                e.Online = true;
                e.Dead = p.IsDead;
                e.Level = p.Level;
                e.Health = p.Health;
                e.MaxHealth = p.MaxHealth;
                e.Power = p.Power;
                e.MaxPower = p.MaxPower;
                e.PowerType = p.PowerType;
                e.MapId = p.Map?.MapId ?? 0;
                // Places to the meter are plenty for range checks and the map, and keep the checksum steady.
                e.X = MathF.Round(p.Position.X);
                e.Z = MathF.Round(p.Position.Z);
            }
            _stats.Entries.Add(e);
            hash = hash * 31 + HashCode.Combine(e.Guid, e.Online, e.Dead, e.Level, e.Health, e.MaxHealth, e.Power, e.MaxPower);
            hash = hash * 31 + HashCode.Combine(e.PowerType, e.MapId, e.X, e.Z);
        }
        if (hash == 0) hash = 1;
        if (hash == group.LastStatsHash) return;
        group.LastStatsHash = hash;
        Packet.Encode(_writer, _stats);
        var bytes = _writer.AsSpan();
        foreach (var player in group.OnlinePlayers) player.Session.SendRaw(bytes, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>The members or their states changed: everyone online gets the roster, and fresh stats follow.</summary>
    private void Changed(Group group)
    {
        foreach (var player in group.OnlinePlayers) SendRoster(player, group);
        group.LastStatsHash = 0;
        SendStats(group);
    }

    // ------------------------------------------------------------------ sending

    private void SendRoster(Player player, Group? group)
    {
        _roster.Members.Clear();
        _roster.Leader = group?.Leader ?? EntityGuid.Empty;
        if (group is not null)
            foreach (var m in group.Members)
                _roster.Members.Add(new GroupMemberEntry { Guid = m.Guid, Name = m.Name, ClassId = m.ClassId, Online = m.Online });
        player.Session.Send(_writer, _roster, DeliveryMethod.ReliableOrdered);
    }

    private void SendInvite(Player player, bool open, string inviter)
    {
        _inviteMsg.Open = open;
        _inviteMsg.InviterName = inviter;
        player.Session.Send(_writer, _inviteMsg, DeliveryMethod.ReliableOrdered);
    }

    private void Send(Player player, GroupEvent e, string name)
    {
        _result.Event = e;
        _result.Name = name;
        player.Session.Send(_writer, _result, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>An event to every online member (but <paramref name="except"/>).</summary>
    private void Tell(Group group, GroupEvent e, string name, Player? except = null)
    {
        foreach (var player in group.OnlinePlayers)
            if (player != except) Send(player, e, name);
    }
}
