using Madlands.Server.World;
using Madlands.Shared;

namespace Madlands.Server.Social;

/// <summary>A member of a group: the character it stands for, and its player while it is online.</summary>
public sealed class GroupMember
{
    public GroupMember(Player player)
    {
        Guid = player.Guid;
        Name = player.Name;
        ClassId = player.ClassId;
        Level = player.Level;
        Player = player;
    }

    /// <summary>The character's persistent guid: the same after logging out and in again.</summary>
    public EntityGuid Guid { get; }
    public string Name { get; }
    public byte ClassId { get; }
    /// <summary>Last known level (kept while offline).</summary>
    public byte Level;
    /// <summary>Null while the character is offline: it stays in the group and comes back to it.</summary>
    public Player? Player;

    public bool Online => Player is not null;
}

/// <summary>
/// Up to <see cref="GameConstants.MaxGroupSize"/> players who share experience, quest credit and loot of the kills near
/// them, and a chat channel (docs/Social). Lives on the server only (not saved): a realm restart breaks up every group.
/// </summary>
public sealed class Group
{
    private int _lootTurn;

    public Group(Player leader)
    {
        Members.Add(new GroupMember(leader));
        Leader = leader.Guid;
    }

    public List<GroupMember> Members { get; } = new();
    public EntityGuid Leader;
    /// <summary>A checksum of the last stats sent, to skip unchanged ones; 0 forces the next send.</summary>
    public long LastStatsHash;

    public bool IsFull => Members.Count >= GameConstants.MaxGroupSize;

    public GroupMember? Find(EntityGuid guid) => Members.Find(m => m.Guid == guid);

    public GroupMember? Find(string name) => Members.Find(m => m.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<Player> OnlinePlayers
    {
        get
        {
            foreach (var m in Members)
                if (m.Player is { } p) yield return p;
        }
    }

    /// <summary>
    /// Round robin: the member of <paramref name="candidates"/> whose turn it is to own a kill's loot. The turn walks the
    /// member list, skipping members who were not near the kill.
    /// </summary>
    public Player NextLooter(IReadOnlyList<Player> candidates)
    {
        for (int i = 0; i < Members.Count; i++)
        {
            var member = Members[(_lootTurn + i) % Members.Count];
            foreach (var candidate in candidates)
            {
                if (candidate.Guid != member.Guid) continue;
                _lootTurn = (_lootTurn + i + 1) % Members.Count;
                return candidate;
            }
        }
        return candidates[0];
    }
}
