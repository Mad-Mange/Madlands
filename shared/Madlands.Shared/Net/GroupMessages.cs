using System.Collections.Generic;
using Madlands.Shared.Game;

namespace Madlands.Shared.Net
{
    /// <summary>What a player asks of the group system (docs/Social).</summary>
    public enum GroupAction : byte
    {
        /// <summary>Invites the named player (the leader, or anyone not yet in a group).</summary>
        Invite = 1,
        /// <summary>Accepts the pending invitation.</summary>
        Accept = 2,
        /// <summary>Declines the pending invitation.</summary>
        Decline = 3,
        /// <summary>Leaves the group.</summary>
        Leave = 4,
        /// <summary>Removes the named member (leader only).</summary>
        Kick = 5,
        /// <summary>Makes the named member the leader (leader only).</summary>
        Promote = 6,
    }

    /// <summary>What happened, for the client to word (docs/Social). The message's Name says who.</summary>
    public enum GroupEvent : byte
    {
        /// <summary>You invited Name.</summary>
        Invited = 1,
        /// <summary>Name declined your invitation.</summary>
        InviteDeclined = 2,
        /// <summary>Name is already in a group.</summary>
        AlreadyInGroup = 3,
        /// <summary>No player named Name is online.</summary>
        PlayerNotFound = 4,
        /// <summary>The group already has <see cref="GameConstants.MaxGroupSize"/> members.</summary>
        GroupFull = 5,
        /// <summary>Only the leader may do that.</summary>
        NotLeader = 6,
        /// <summary>You are not in a group.</summary>
        NotInGroup = 7,
        /// <summary>You cannot invite yourself.</summary>
        InviteSelf = 8,
        /// <summary>Name joined the group.</summary>
        Joined = 9,
        /// <summary>You joined Name's group.</summary>
        YouJoined = 10,
        /// <summary>Name left the group.</summary>
        Left = 11,
        /// <summary>You left the group.</summary>
        YouLeft = 12,
        /// <summary>Name was removed from the group.</summary>
        Removed = 13,
        /// <summary>The leader removed you from the group.</summary>
        YouWereRemoved = 14,
        /// <summary>Name is now the leader.</summary>
        LeaderChanged = 15,
        /// <summary>The group broke up (one member was left).</summary>
        Disbanded = 16,
        /// <summary>The invitation from Name ran out.</summary>
        InviteExpired = 17,
        /// <summary>Name is already thinking about an invitation.</summary>
        AlreadyInvited = 18,
        /// <summary>Name is not in your group.</summary>
        NotInYourGroup = 19,
    }

    /// <summary>A group request (invite, accept, decline, leave, kick, promote) with the player it names.</summary>
    public sealed class GroupCommand : IMessage
    {
        public GroupAction Action;
        /// <summary>The player to invite, kick or promote; empty for the others.</summary>
        public string Name = "";

        public Opcode Opcode => Opcode.GroupCommand;

        public void Write(PacketWriter w)
        {
            w.WriteByte((byte)Action);
            w.WriteString(Name ?? "");
        }

        public void Read(ref PacketReader r)
        {
            Action = (GroupAction)r.ReadByte();
            Name = r.ReadString(Hello.MaxNameBytes);
        }
    }

    /// <summary>An invitation for the player to answer (Open), or that it is gone (it ran out, or the inviter left).</summary>
    public sealed class GroupInviteRequest : IMessage
    {
        public bool Open;
        public string InviterName = "";

        public Opcode Opcode => Opcode.GroupInviteRequest;

        public void Write(PacketWriter w)
        {
            w.WriteBool(Open);
            w.WriteString(InviterName ?? "");
        }

        public void Read(ref PacketReader r)
        {
            Open = r.ReadBool();
            InviterName = r.ReadString(Hello.MaxNameBytes);
        }
    }

    public struct GroupMemberEntry
    {
        public EntityGuid Guid;
        public string Name;
        public byte ClassId;
        public bool Online;
    }

    /// <summary>Who is in the player's group and who leads it; no members = not in a group.</summary>
    public sealed class GroupRoster : IMessage
    {
        public EntityGuid Leader;
        public readonly List<GroupMemberEntry> Members = new List<GroupMemberEntry>();

        public Opcode Opcode => Opcode.GroupRoster;

        public void Write(PacketWriter w)
        {
            w.WriteGuid(Leader);
            w.WriteByte((byte)Members.Count);
            foreach (var m in Members)
            {
                w.WriteGuid(m.Guid);
                w.WriteString(m.Name ?? "");
                w.WriteByte(m.ClassId);
                w.WriteBool(m.Online);
            }
        }

        public void Read(ref PacketReader r)
        {
            Leader = r.ReadGuid();
            Members.Clear();
            int n = r.ReadByte();
            if (n > GameConstants.MaxGroupSize) throw new PacketException("Group roster of " + n + " members.");
            for (int i = 0; i < n; i++)
                Members.Add(new GroupMemberEntry { Guid = r.ReadGuid(), Name = r.ReadString(Hello.MaxNameBytes), ClassId = r.ReadByte(), Online = r.ReadBool() });
        }
    }

    public struct GroupMemberStatsEntry
    {
        public EntityGuid Guid;
        public bool Online;
        public bool Dead;
        public byte Level;
        public int Health, MaxHealth, Power, MaxPower;
        public PowerType PowerType;
        /// <summary>The map the member is on, and where (meters); 0 when offline.</summary>
        public ushort MapId;
        public float X, Z;
    }

    /// <summary>
    /// Health, power, level and place of every member, sent a few times a second while something changed: the party
    /// frames show members the client does not see (out of its area of interest, on another map).
    /// </summary>
    public sealed class GroupMemberStats : IMessage
    {
        public readonly List<GroupMemberStatsEntry> Entries = new List<GroupMemberStatsEntry>();

        public Opcode Opcode => Opcode.GroupMemberStats;

        public void Write(PacketWriter w)
        {
            w.WriteByte((byte)Entries.Count);
            foreach (var e in Entries)
            {
                w.WriteGuid(e.Guid);
                w.WriteByte((byte)((e.Online ? 1 : 0) | (e.Dead ? 2 : 0)));
                w.WriteByte(e.Level);
                w.WriteInt(e.Health);
                w.WriteInt(e.MaxHealth);
                w.WriteInt(e.Power);
                w.WriteInt(e.MaxPower);
                w.WriteByte((byte)e.PowerType);
                w.WriteUShort(e.MapId);
                w.WriteFloat(e.X);
                w.WriteFloat(e.Z);
            }
        }

        public void Read(ref PacketReader r)
        {
            Entries.Clear();
            int n = r.ReadByte();
            if (n > GameConstants.MaxGroupSize) throw new PacketException("Group stats of " + n + " members.");
            for (int i = 0; i < n; i++)
            {
                var e = new GroupMemberStatsEntry { Guid = r.ReadGuid() };
                byte flags = r.ReadByte();
                e.Online = (flags & 1) != 0;
                e.Dead = (flags & 2) != 0;
                e.Level = r.ReadByte();
                e.Health = r.ReadInt();
                e.MaxHealth = r.ReadInt();
                e.Power = r.ReadInt();
                e.MaxPower = r.ReadInt();
                e.PowerType = (PowerType)r.ReadByte();
                e.MapId = r.ReadUShort();
                e.X = r.ReadFloat();
                e.Z = r.ReadFloat();
                Entries.Add(e);
            }
        }
    }

    /// <summary>A group event or refusal for the client to word (<see cref="GroupEvent"/>).</summary>
    public sealed class GroupResult : IMessage
    {
        public GroupEvent Event;
        public string Name = "";

        public Opcode Opcode => Opcode.GroupResult;

        public void Write(PacketWriter w)
        {
            w.WriteByte((byte)Event);
            w.WriteString(Name ?? "");
        }

        public void Read(ref PacketReader r)
        {
            Event = (GroupEvent)r.ReadByte();
            Name = r.ReadString(Hello.MaxNameBytes);
        }
    }
}
