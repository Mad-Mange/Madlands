using Madlands.Content;
using Madlands.Server.AI;
using Madlands.Server.World;
using Madlands.Shared;
using Madlands.Shared.Game;

namespace Madlands.Server.Companions;

/// <summary>
/// A summoned creature's bond with its player and its behaviour (docs/Warlock): it follows, stays or defends,
/// attacks on an order or by its reaction mode, uses the abilities whose autocast is on, and keeps near its owner.
/// It runs instead of the hostile <see cref="CreatureAI"/>; fighting itself goes through the usual systems
/// (auto-attack, spells, threat), so creatures fight back at it like at anyone else.
/// </summary>
public sealed class Companion
{
    public const long ThinkIntervalMs = 200;
    /// <summary>Further than this from its anchor (the owner, or its stay spot) the companion gives up a target.</summary>
    public const float LeashRange = 40f;
    /// <summary>Further than this from its owner (a teleport, a fall) it is moved next to them.</summary>
    public const float WarpRange = 60f;
    /// <summary>An Attack order needs the target this close to the owner.</summary>
    public const float OrderRange = 50f;
    /// <summary>Runs faster while this much further behind than its follow distance (keeps up with a sprint).</summary>
    public const float CatchUpDistance = 6f;
    public const float CatchUpFactor = 1.6f;
    public const float RepathDistance = 1.5f;
    /// <summary>Close enough to its follow spot to stand still.</summary>
    public const float ArriveSlack = 1.2f;

    private readonly List<Unit> _scratch = new();
    private readonly List<Unit> _nearby = new();
    private long _nextThinkMs;

    public Companion(Player owner, Creature creature, CompanionDefinition definition, uint summonSpellId)
    {
        Owner = owner;
        Creature = creature;
        Definition = definition;
        SummonSpellId = summonSpellId;
        StayPosition = creature.Position;
        foreach (var ability in definition.Abilities)
            if (ability.Autocast) Autocast.Add(ability.Spell);
    }

    public Player Owner { get; }
    public Creature Creature { get; }
    public CompanionDefinition Definition { get; }
    public uint SummonSpellId { get; }
    public PetOrder Order { get; private set; } = PetOrder.Follow;
    public PetReaction Reaction { get; set; } = PetReaction.Defensive;
    public Vec3 StayPosition { get; private set; }
    public Unit? Target { get; private set; }
    /// <summary>The target came from an Attack order: kept until it dies, leaves reach or another order comes.</summary>
    public bool OrderedTarget { get; private set; }
    /// <summary>Abilities used automatically.</summary>
    public HashSet<uint> Autocast { get; } = new();
    public bool IsFighting => Target is not null;

    private MapInstance Map => Creature.Map!;

    public bool HasAbility(uint spellId) => Definition.Abilities.Any(a => a.Spell == spellId);

    // ------------------------------------------------------------------ orders

    public void SetOrder(PetOrder order, long now)
    {
        Order = order;
        DropTarget();
        if (order == PetOrder.Stay)
        {
            Creature.Mover.Stop(now);
            StayPosition = Creature.Position;
        }
        _nextThinkMs = now; // react this tick
    }

    /// <summary>Attack <paramref name="target"/> now. False if the companion may not (friendly, dead, too far from its owner).</summary>
    public bool OrderAttack(Unit target, long now)
    {
        if (!MayAttack(target) || Vec3.HorizontalDistance(Owner.Position, target.Position) > OrderRange) return false;
        if (Order == PetOrder.Defend) Order = PetOrder.Follow;
        SetTarget(target, ordered: true);
        _nextThinkMs = now;
        return true;
    }

    /// <summary>The companion may fight this unit: alive, here, hostile or neutral to it, not running home.</summary>
    public bool MayAttack(Unit unit) =>
        unit != Owner && unit != Creature && unit.IsAlive && unit.Map == Creature.Map &&
        Map.CanAttack(Creature, unit) && !unit.HasFlag(UnitFlags.Evading);

    // ------------------------------------------------------------------ behaviour

    public void Update(long now)
    {
        if (Creature.Map is null || Creature.IsDead || now < _nextThinkMs) return;
        _nextThinkMs = now + ThinkIntervalMs;

        // Recovery: the owner teleported or fell far away. A staying companion waits, unless it is left far behind.
        float toOwner = Vec3.HorizontalDistance(Creature.Position, Owner.Position);
        if (toOwner > WarpRange && (Order != PetOrder.Stay || toOwner > WarpRange * 2.5f))
        {
            WarpToOwner(now);
            return;
        }

        PruneAttackers();
        if (Target is not null && !StillWorthFighting(Target)) DropTarget();
        if (Target is null && PickTarget() is { } picked) SetTarget(picked, ordered: false);

        if (Target is not null) Fight(Target, now);
        else Idle(now);
    }

    private Vec3 Anchor => Order == PetOrder.Stay ? StayPosition : Owner.Position;

    private bool StillWorthFighting(Unit target)
    {
        if (!MayAttack(target)) return false;
        if (Vec3.HorizontalDistance(Creature.Position, Anchor) > LeashRange) return false;
        // Not an order: the reaction may have changed to passive meanwhile (Defend keeps protecting the owner).
        if (!OrderedTarget && Reaction == PetReaction.Passive && !(Order == PetOrder.Defend && IsAttacking(target, Owner)))
            return false;
        return true;
    }

    /// <summary>
    /// <paramref name="unit"/> is fighting <paramref name="victim"/> right now. Threat lists are not enough: every hit puts
    /// both sides on each other's list, so a training dummy the companion shot would seem to attack it back.
    /// </summary>
    private static bool IsAttacking(Unit unit, Unit victim) => unit is World.Creature { Ai: { IsFighting: true } ai } && ai.Target == victim;

    /// <summary>
    /// Defend: what attacks the owner. Defensive and aggressive: also what attacks the companion; aggressive: also hostile
    /// creatures within its aggro radius. The owner's own target comes first, then the closest.
    /// </summary>
    private Unit? PickTarget()
    {
        _scratch.Clear();
        bool defend = Order == PetOrder.Defend;
        bool react = Reaction != PetReaction.Passive;
        bool aggressive = Reaction == PetReaction.Aggressive && Definition.AggroRadius > 0;
        if (!defend && !react) return null;
        _nearby.Clear();
        Map.QueryUnits(Anchor, LeashRange, _nearby);
        foreach (var unit in _nearby)
        {
            if (unit is not World.Creature { Companion: null } creature) continue;
            if (IsAttacking(creature, Owner) || (react && IsAttacking(creature, Creature)))
            {
                AddCandidate(creature);
            }
            else if (aggressive && Map.GetReaction(Creature, creature) == Shared.Game.Reaction.Hostile &&
                     Creature.DistanceTo(creature) <= Definition.AggroRadius && Map.HasLineOfSight(Creature, creature))
            {
                AddCandidate(creature);
            }
        }
        if (_scratch.Count == 0) return null;

        var ownerTarget = Map.FindUnit(Owner.TargetGuid);
        if (ownerTarget is not null && _scratch.Contains(ownerTarget)) return ownerTarget;
        Unit? best = null;
        float bestDistance = float.MaxValue;
        foreach (var unit in _scratch)
        {
            float distance = Creature.DistanceTo(unit);
            if (distance < bestDistance)
            {
                best = unit;
                bestDistance = distance;
            }
        }
        return best;
    }

    private void AddCandidate(Unit unit)
    {
        if (!_scratch.Contains(unit) && MayAttack(unit) && Vec3.HorizontalDistance(Anchor, unit.Position) <= LeashRange) _scratch.Add(unit);
    }

    private void Fight(Unit target, long now)
    {
        Creature.TargetGuid = target.Guid;
        if (Creature.IsStunned || Creature.IsFleeing || Creature.Casting is not null) return;

        float distance = Creature.DistanceTo(target);
        bool canSee = Map.HasLineOfSight(Creature, target);
        bool ranged = Definition.AttackRange > GameConstants.MeleeRange;
        float wanted = ranged ? Definition.AttackRange : CreatureAI.MeleeApproach;
        if (distance > wanted || !canSee)
        {
            Chase(target.Position, now);
        }
        else
        {
            if (Creature.Mover.IsMoving) Creature.Mover.Stop(now);
            Creature.Mover.Face(target.Position, now);
        }

        if (distance <= GameConstants.MeleeRange && Creature.AttackTarget != target) Map.Combat.StartAutoAttack(Creature, target, now);
        else if (distance > GameConstants.MeleeRange + 2f && Creature.AttackTarget is not null) Map.Combat.StopAutoAttack(Creature);

        foreach (var ability in Definition.Abilities)
            if (Autocast.Contains(ability.Spell) && TryUse(ability.Spell, target, now)) break;
    }

    /// <summary>Uses an ability on a target if it is ready; tells the owner about a new cooldown.</summary>
    public bool TryUse(uint spellId, Unit? target, long now)
    {
        if (!Map.Content.Spells.TryGetValue(spellId, out var spell)) return false;
        if (Creature.Cooldowns.TryGetValue(spellId, out long ready) && now < ready) return false;
        if (Creature.Casting is not null || (spell.GcdMs > 0 && now < Creature.GcdEndsMs)) return false;
        var guid = spell.Target is SpellTarget.Enemy or SpellTarget.Friend ? target?.Guid ?? EntityGuid.Empty : Creature.Guid;
        if (Map.Spells.TryCast(Creature, spellId, guid, 0, now) != CastResult.Success) return false;
        if (spell.CooldownMs > 0) Map.Companions.SendState(Owner, now);
        return true;
    }

    private void Idle(long now)
    {
        if (Creature.AttackTarget is not null) Map.Combat.StopAutoAttack(Creature);
        Creature.TargetGuid = EntityGuid.Empty;
        if (Creature.Casting is not null || Creature.IsImmobile || Creature.IsFleeing) return;
        if (Order == PetOrder.Stay)
        {
            MoveTowards(StayPosition, 0.5f, now);
            return;
        }
        MoveTowards(FollowSpot(), ArriveSlack, now);
    }

    private void MoveTowards(Vec3 spot, float slack, long now)
    {
        float distance = Vec3.HorizontalDistance(Creature.Position, spot);
        if (distance <= slack)
        {
            if (Creature.Mover.IsMoving) Creature.Mover.Stop(now);
            Creature.Mover.SpeedFactor = 1f;
            if (Order != PetOrder.Stay) Creature.Mover.Face(Creature.Position + MathUtil.YawToDirection(Owner.Yaw), now);
            return;
        }
        // Standing nearly in place: don't start running for a step.
        if (!Creature.Mover.IsMoving && distance < slack + 0.8f) return;
        Creature.Mover.SpeedFactor = Vec3.HorizontalDistance(Creature.Position, Owner.Position) > Definition.FollowDistance + CatchUpDistance
            ? CatchUpFactor : 1f;
        if (!Creature.Mover.IsMoving || Vec3.HorizontalDistance(Creature.Mover.Destination, spot) > RepathDistance)
            Creature.Mover.MoveTo(spot, walk: false, now);
    }

    private void Chase(Vec3 goal, long now)
    {
        if (Creature.IsImmobile) return;
        Creature.Mover.SpeedFactor = 1f;
        if (!Creature.Mover.IsMoving || Vec3.HorizontalDistance(Creature.Mover.Destination, goal) > RepathDistance)
            Creature.Mover.MoveTo(goal, walk: false, now);
    }

    /// <summary>Behind the owner and a little to the left, at the companion's follow distance.</summary>
    public Vec3 FollowSpot()
    {
        var offset = MathUtil.YawToDirection(Owner.Yaw - 0.75f * MathF.PI) * Definition.FollowDistance;
        var spot = Owner.Position + offset;
        return spot.WithY(Map.GroundHeight(spot.X, spot.Z));
    }

    private void WarpToOwner(long now)
    {
        DropTarget();
        Creature.Mover.Stop(now);
        Creature.Movement.Position = FollowSpot();
        Creature.Movement.Yaw = Owner.Yaw;
        Creature.MovementTimeMs = now;
        Creature.LastChangeMs = now;
        Map.OnMoved(Creature);
        if (Order == PetOrder.Stay)
        {
            Order = PetOrder.Follow;
            Map.Companions.SendState(Owner, now);
        }
    }

    private void SetTarget(Unit target, bool ordered)
    {
        Target = target;
        OrderedTarget = ordered;
        Creature.TargetGuid = target.Guid;
    }

    private void DropTarget()
    {
        Target = null;
        OrderedTarget = false;
        if (Creature.AttackTarget is not null) Map.Combat.StopAutoAttack(Creature);
        Creature.TargetGuid = EntityGuid.Empty;
    }

    /// <summary>Forgets attackers that died, left or turned friendly (the hostile AI does this in its own combat update).</summary>
    private void PruneAttackers()
    {
        if (Creature.Threat.Count == 0) return;
        _scratch.Clear();
        foreach (var unit in Creature.Threat.Units)
            if (!MayAttack(unit)) _scratch.Add(unit);
        foreach (var unit in _scratch) Creature.Threat.Remove(unit);
    }
}
