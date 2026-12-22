using System.Collections.Generic;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.ClientCore
{
    /// <summary>A member of the player's group as the client knows it: the roster, and the stats the server sends.</summary>
    public sealed class GroupMemberInfo
    {
        public EntityGuid Guid;
        public string Name = "";
        public byte ClassId;
        public bool Online;
        public bool Dead;
        public byte Level;
        public int Health, MaxHealth, Power, MaxPower;
        public PowerType PowerType;
        /// <summary>The map the member is on and where (meters), from the last stats; 0 when offline or not known yet.</summary>
        public ushort MapId;
        public float X, Z;
        /// <summary>Stats have arrived for this member.</summary>
        public bool HasStats;
    }

    /// <summary>
    /// The player's group (docs/Social): who is in it and who leads it, each member's health, power and place, and the
    /// invitation waiting for an answer. Filled from the server's messages by <see cref="GameClient"/>; kept over map
    /// changes, cleared when the connection ends.
    /// </summary>
    public sealed class ClientGroup
    {
        private readonly List<GroupMemberInfo> _members = new List<GroupMemberInfo>();

        /// <summary>Every member, the local player included, in the server's order.</summary>
        public IReadOnlyList<GroupMemberInfo> Members => _members;
        public EntityGuid Leader { get; private set; }
        public bool InGroup => _members.Count > 0;
        /// <summary>Who invited the player and waits for an answer; null if nobody.</summary>
        public string PendingInviteFrom { get; private set; }

        public GroupMemberInfo Find(EntityGuid guid)
        {
            foreach (var m in _members)
                if (m.Guid == guid) return m;
            return null;
        }

        public bool IsMember(EntityGuid guid) => Find(guid) != null;

        /// <summary>The members other than <paramref name="self"/>, for the party frames.</summary>
        public IEnumerable<GroupMemberInfo> Others(EntityGuid self)
        {
            foreach (var m in _members)
                if (m.Guid != self) yield return m;
        }

        internal void Apply(GroupRoster roster)
        {
            var old = new Dictionary<EntityGuid, GroupMemberInfo>();
            foreach (var m in _members) old[m.Guid] = m;
            _members.Clear();
            Leader = roster.Leader;
            foreach (var entry in roster.Members)
            {
                // Keep the stats of members already known; the next stats message refreshes them.
                if (!old.TryGetValue(entry.Guid, out var member)) member = new GroupMemberInfo { Guid = entry.Guid };
                member.Name = entry.Name ?? "";
                member.ClassId = entry.ClassId;
                member.Online = entry.Online;
                _members.Add(member);
            }
            if (_members.Count == 0) Leader = EntityGuid.Empty;
        }

        internal void Apply(GroupMemberStats stats)
        {
            foreach (var e in stats.Entries)
            {
                var m = Find(e.Guid);
                if (m == null) continue;
                m.Online = e.Online;
                m.Dead = e.Dead;
                m.Level = e.Level;
                m.Health = e.Health;
                m.MaxHealth = e.MaxHealth;
                m.Power = e.Power;
                m.MaxPower = e.MaxPower;
                m.PowerType = e.PowerType;
                m.MapId = e.MapId;
                m.X = e.X;
                m.Z = e.Z;
                m.HasStats = true;
            }
        }

        internal void SetInvite(bool open, string inviter) => PendingInviteFrom = open ? inviter : null;

        internal void Clear()
        {
            _members.Clear();
            Leader = EntityGuid.Empty;
            PendingInviteFrom = null;
        }
    }
}
