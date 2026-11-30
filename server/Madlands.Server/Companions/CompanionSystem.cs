using Madlands.Content;
using Madlands.Server.Persistence;
using Madlands.Server.World;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.Server.Companions;

/// <summary>
/// Companions on one map instance (docs/Warlock): summoning (one per player), pet bar orders, dismissal and the
/// owner's state messages. A companion is an ordinary creature with a <see cref="Companion"/>: it is seen, fought and
/// killed like any other, takes its owner's level and faction, and leaves when its owner dies, logs out or leaves. It is
/// saved with its owner (<see cref="Save"/>) and comes back with them at login (<see cref="Restore"/>).
/// </summary>
public sealed class CompanionSystem
{
    private readonly MapInstance _map;
    private readonly PetState _stateMsg = new();
    private readonly ActionFailed _failedMsg = new();

    public CompanionSystem(MapInstance map)
    {
        _map = map;
    }

    /// <summary>Calls creature <paramref name="creatureId"/> to <paramref name="owner"/>, sending any other companion away.</summary>
    public Creature? Summon(Player owner, int creatureId, uint summonSpellId, long now)
    {
        var pet = Spawn(owner, creatureId, summonSpellId, now);
        if (pet is not null) SendState(owner, now);
        return pet;
    }

    /// <summary>What to save of the owner's companion: null without a living one.</summary>
    public static CompanionRecord? Save(Player owner) =>
        owner.Pet is { IsAlive: true, Companion: { } companion } pet
            ? new CompanionRecord(pet.Template.Id, companion.SummonSpellId, pet.Health, pet.Power, companion.Reaction,
                companion.Autocast.OrderBy(id => id).ToArray())
            : null;

    /// <summary>
    /// Calls back the companion the owner was saved with (logged out with): next to them, without a cast, with its health,
    /// power, reaction and autocast as they were. Nothing if the owner no longer knows the spell that called it, or the
    /// content no longer has it; the creature is the one that spell calls now.
    /// </summary>
    public Creature? Restore(Player owner, CompanionRecord saved, long now)
    {
        if (saved.Health <= 0 || !owner.KnownSpells.Contains(saved.SummonSpellId)) return null;
        if (!_map.Content.Spells.TryGetValue(saved.SummonSpellId, out var spell)) return null;
        var summon = spell.Effects.FirstOrDefault(e => e.Type == SpellEffectType.SummonCompanion);
        if (summon is null) return null;
        var pet = Spawn(owner, summon.Creature, saved.SummonSpellId, now);
        if (pet?.Companion is not { } companion) return null;
        pet.Health = Math.Clamp(saved.Health, 1, pet.MaxHealth);
        pet.Power = Math.Clamp(saved.Power, 0, pet.MaxPower);
        companion.Reaction = Enum.IsDefined(saved.Reaction) ? saved.Reaction : PetReaction.Defensive;
        companion.Autocast.Clear();
        foreach (var ability in saved.Autocast)
            if (companion.HasAbility(ability)) companion.Autocast.Add(ability);
        SendState(owner, now);
        return pet;
    }

    private Creature? Spawn(Player owner, int creatureId, uint summonSpellId, long now)
    {
        if (owner.IsDead || owner.Map != _map) return null;
        if (!_map.Content.Creatures.TryGetValue(creatureId, out var template) || template.Companion is not { } definition) return null;
        if (owner.Pet is not null) Dismiss(owner, now, notify: false);

        var spot = owner.Position + MathUtil.YawToDirection(owner.Yaw - 0.75f * MathF.PI) * definition.FollowDistance;
        var pet = _map.SpawnCreature(template, spot, owner.Yaw, spawn: null, now);
        pet.Companion = new Companion(owner, pet, definition, summonSpellId);
        pet.Level = owner.Level;
        pet.Faction = owner.Faction;
        pet.OwnerGuid = owner.Guid;
        pet.RecalculateStats();
        pet.Health = pet.MaxHealth;
        pet.Power = pet.MaxPower;
        owner.Pet = pet;
        return pet;
    }

    /// <summary>Sends the companion away (it simply disappears).</summary>
    public void Dismiss(Player owner, long now, bool notify = true)
    {
        var pet = owner.Pet;
        if (pet is null) return;
        owner.Pet = null;
        if (pet.Map == _map) _map.RemoveEntity(pet);
        if (notify) SendState(owner, now);
    }

    public void OnCompanionDied(Creature pet, long now)
    {
        var owner = pet.Companion!.Owner;
        if (owner.Pet != pet) return;
        owner.Pet = null;
        SendState(owner, now);
    }

    public void OnOwnerDied(Player owner, long now) => Dismiss(owner, now);

    /// <summary>The owner leaves the map (logout, another map): the companion goes too.</summary>
    public void OnOwnerRemoved(Player owner) => Dismiss(owner, _map.NowMs, notify: false);

    /// <summary>The companion grows with its owner, keeping its share of health.</summary>
    public void OnOwnerLevelChanged(Player owner, long now)
    {
        if (owner.Pet is not { IsAlive: true } pet || pet.Level == owner.Level) return;
        float health = pet.Values.HealthFraction;
        pet.Level = owner.Level;
        pet.RecalculateStats();
        pet.Health = Math.Max(1, (int)MathF.Round(pet.MaxHealth * health));
    }

    // ------------------------------------------------------------------ orders

    public void HandleCommand(Player owner, PetCommand command, long now)
    {
        if (owner.Pet is not { IsAlive: true, Companion: { } companion })
        {
            Fail(owner, ActionError.NoPet);
            return;
        }
        switch (command.Action)
        {
            case PetAction.Attack:
                if (_map.FindUnit(command.Target) is not { } target || !companion.OrderAttack(target, now)) Fail(owner, ActionError.InvalidPetTarget);
                break;
            case PetAction.Follow:
                companion.SetOrder(PetOrder.Follow, now);
                break;
            case PetAction.Stay:
                companion.SetOrder(PetOrder.Stay, now);
                break;
            case PetAction.Defend:
                companion.SetOrder(PetOrder.Defend, now);
                break;
            case PetAction.Passive:
                companion.Reaction = PetReaction.Passive;
                break;
            case PetAction.Defensive:
                companion.Reaction = PetReaction.Defensive;
                break;
            case PetAction.Aggressive:
                companion.Reaction = PetReaction.Aggressive;
                break;
            case PetAction.Dismiss:
                Dismiss(owner, now);
                return;
            case PetAction.Cast:
            {
                if (!companion.HasAbility(command.SpellId))
                {
                    Fail(owner, ActionError.NotUsable);
                    return;
                }
                var castTarget = _map.FindUnit(command.Target) ?? companion.Target;
                if (!companion.TryUse(command.SpellId, castTarget, now)) Fail(owner, ActionError.CantDoThatNow);
                return;
            }
            case PetAction.ToggleAutocast:
                if (!companion.HasAbility(command.SpellId))
                {
                    Fail(owner, ActionError.NotUsable);
                    return;
                }
                if (!companion.Autocast.Remove(command.SpellId)) companion.Autocast.Add(command.SpellId);
                break;
        }
        SendState(owner, now);
    }

    /// <summary>Tells the owner about the companion (or that there is none).</summary>
    public void SendState(Player owner, long now)
    {
        _stateMsg.Abilities.Clear();
        if (owner.Pet is { IsAlive: true, Companion: { } companion } pet)
        {
            _stateMsg.Pet = pet.Guid;
            _stateMsg.CreatureId = pet.Template.Id;
            _stateMsg.SummonSpellId = companion.SummonSpellId;
            _stateMsg.Order = companion.Order;
            _stateMsg.Reaction = companion.Reaction;
            foreach (var ability in companion.Definition.Abilities)
            {
                long ready = pet.Cooldowns.GetValueOrDefault(ability.Spell);
                _stateMsg.Abilities.Add(new PetAbilityState
                {
                    SpellId = ability.Spell,
                    Autocast = companion.Autocast.Contains(ability.Spell),
                    CooldownMs = (int)Math.Clamp(ready - now, 0, int.MaxValue),
                });
            }
        }
        else
        {
            _stateMsg.Pet = EntityGuid.Empty;
            _stateMsg.CreatureId = 0;
            _stateMsg.SummonSpellId = 0;
            _stateMsg.Order = PetOrder.Follow;
            _stateMsg.Reaction = PetReaction.Defensive;
        }
        _map.Send(owner, _stateMsg);
    }

    private void Fail(Player owner, ActionError error)
    {
        _failedMsg.Error = error;
        _failedMsg.Value = 0;
        _map.Send(owner, _failedMsg);
    }
}
