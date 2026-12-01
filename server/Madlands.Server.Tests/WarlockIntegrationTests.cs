using Madlands.ClientCore;
using Madlands.Content;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.Server.Tests;

/// <summary>
/// The Warlock and its companions end to end (docs/Warlock): a real realm with the repository's content on a flat
/// map and real clients over UDP. The player spawns at (0, 0) facing +Z.
/// </summary>
internal sealed class WarlockSession : IDisposable
{
    public const byte Warlock = 4;
    public const uint ShadowBolt = 400, SummonImpSpell = 401, SoulRot = 402, LifeTap = 403, DrainLife = 404, CurseOfWeakness = 405,
        Fear = 406, HealthFunnel = 407, Firebolt = 920;
    public const int MireCroaker = 1, DuskWolf = 2, TrainingDummy = 5;
    public const string Imp = "Ember Imp";

    public WarlockSession(TestRealm realm, GameClient client)
    {
        Realm = realm;
        Client = client;
        client.CombatEventReceived += e => Events.Add((e.Source, e.Target, e.SpellId, e.Amount, e.Flags));
        client.SpellFailed += f =>
        {
            Failures.Add(f.Result);
            if (f.Caster == client.LocalGuid) FailedCasts.Add((f.CastId, f.Result));
        };
        client.ActionFailed += (e, _) => Errors.Add(e);
        client.ChatReceived += c => Chat.Add(c.Text);
        client.ExperienceReceived += (amount, _, _) => Xp += amount;
    }

    public TestRealm Realm { get; }
    public GameClient Client { get; }
    public List<(EntityGuid Source, EntityGuid Target, uint Spell, int Amount, CombatFlags Flags)> Events { get; } = new();
    public List<CastResult> Failures { get; } = new();
    public List<(byte CastId, CastResult Result)> FailedCasts { get; } = new();
    public List<ActionError> Errors { get; } = new();
    public List<string> Chat { get; } = new();
    public int Xp;

    public static Task<(TestRealm Realm, WarlockSession Session)> StartAsync(params SpawnDefinition[] spawns) => StartAsClassAsync(Warlock, spawns);

    /// <summary>The same session for a character of any class (the class abilities' tests).</summary>
    public static async Task<(TestRealm Realm, WarlockSession Session)> StartAsClassAsync(byte classId, params SpawnDefinition[] spawns)
    {
        var realm = await TestRealm.StartAsync(content: TestRealm.CombatContent(spawns), gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("voidweaver", "Morwen", classId);
        var session = new WarlockSession(realm, realm.Enter(account, character));
        session.Pump(() => session.Client.State == ClientState.InWorld && session.Client.KnownSpells.Count > 0);
        return (realm, session);
    }

    public static SpawnDefinition At(int creature, float x, float z) => new() { Creature = creature, X = x, Z = z, YawDegrees = 180 };

    public void Pump(Func<bool> until, int timeoutMs = 15000) => Realm.Pump(new[] { Client }, until, timeoutMs);
    public void PumpFor(int ms) => Realm.PumpFor(new[] { Client }, ms);

    public RemoteEntity Find(string name)
    {
        RemoteEntity? found = null;
        Pump(() => (found = Client.World.Entities.FirstOrDefault(e => e.Name == name && e.Unit is { Values.IsDead: false })) is not null);
        return found!;
    }

    /// <summary>Runs a GM chat command and waits for its reply.</summary>
    public void Command(string text)
    {
        int before = Chat.Count;
        Client.SendChat(text);
        Pump(() => Chat.Count > before);
    }

    public void CommandOn(EntityGuid target, string text)
    {
        Client.SetTarget(target);
        Command(text);
    }

    /// <summary>
    /// Casts and waits until the cast is over (cast time plus a little). The client's global cooldown is predicted, so
    /// under load the server's may last a little longer: a cast refused as not ready yet is sent again.
    /// </summary>
    public void Cast(uint spellId, EntityGuid target)
    {
        Client.Data.TryGetSpell(spellId, out var spell);
        for (int attempt = 0; attempt < 10; attempt++)
        {
            Pump(() => Client.GcdRemainingMs <= 0 && Client.Self.Cast is null);
            byte castId = Client.CastSpell(spellId, target);
            PumpFor(Math.Max(300, (spell?.CastTimeMs ?? 0) + 300));
            if (!FailedCasts.Any(f => f.CastId == castId && f.Result is CastResult.NotReady or CastResult.AlreadyCasting)) return;
            PumpFor(200);
        }
    }

    /// <summary>Summons the Ember Imp and returns it as the client sees it.</summary>
    public RemoteEntity SummonImp()
    {
        var before = Client.Pet.Pet;
        Cast(SummonImpSpell, Client.LocalGuid);
        RemoteEntity? imp = null;
        Pump(() => Client.Pet.HasPet && Client.Pet.Pet != before && Client.World.TryGet(Client.Pet.Pet, out imp), 10000);
        return imp!;
    }

    public RemoteEntity? Pet => Client.Pet.HasPet && Client.World.TryGet(Client.Pet.Pet, out var pet) ? pet : null;

    public static Vec3 Position(RemoteEntity e) => e.Movement.Newest.Position;

    public float PetDistance() => Pet is { } pet ? Vec3.HorizontalDistance(Position(pet), Client.LocalMovement.Position) : float.MaxValue;

    public int PetHits(EntityGuid target) => Events.Count(e => e.Source == Client.Pet.Pet && e.Target == target && e.Amount > 0);

    public void Dispose() => Client.Dispose();
}

public class WarlockSpellTests
{
    [Fact]
    public async Task A_new_warlock_learns_its_spells_by_level()
    {
        var (realm, s) = await WarlockSession.StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        Assert.Equal(PowerType.Mana, c.Self.Values.PowerType);
        Assert.Contains(WarlockSession.ShadowBolt, c.KnownSpells);
        Assert.Contains(WarlockSession.SummonImpSpell, c.KnownSpells);
        Assert.DoesNotContain(WarlockSession.HealthFunnel, c.KnownSpells);
        // Clients learn which spells summon (AutoPlay does not summon again in a fight).
        Assert.True(c.Data.TryGetSpell(WarlockSession.SummonImpSpell, out var summon) && summon.Has(SpellFlags.SummonsCompanion));
        Assert.True(c.Data.TryGetSpell(WarlockSession.ShadowBolt, out var bolt) && !bolt.Has(SpellFlags.SummonsCompanion));

        s.Command(".level 8");
        s.Pump(() => c.KnownSpells.Contains(WarlockSession.HealthFunnel));
        foreach (uint spell in new uint[] { 402, 403, 404, 405, 406, 407 }) Assert.Contains(spell, c.KnownSpells);
    }

    [Fact]
    public async Task Life_tap_never_kills_and_drain_life_heals_the_caster()
    {
        var (realm, s) = await WarlockSession.StartAsync(WarlockSession.At(WarlockSession.TrainingDummy, 0, 12));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 8");
        var dummy = s.Find("Training Dummy");

        // Spend some mana, then tap: health goes down, mana up.
        s.Cast(WarlockSession.SoulRot, dummy.Guid);
        s.Cast(WarlockSession.CurseOfWeakness, dummy.Guid);
        int health = c.Self.Values.Health, mana = c.Self.Values.Power;
        s.Cast(WarlockSession.LifeTap, c.LocalGuid);
        s.Pump(() => c.Self.Values.Health < health && c.Self.Values.Power > mana);

        // Tapping on and on stops at the last point of health.
        int lowest = c.Self.Values.Health;
        for (int i = 0; i < 12 && c.Self.Values.Health > 1; i++)
        {
            s.Cast(WarlockSession.LifeTap, c.LocalGuid);
            lowest = Math.Min(lowest, c.Self.Values.Health);
        }
        Assert.Equal(1, lowest);
        Assert.False(c.Self.Values.IsDead);

        // Drain Life: periodic shadow damage on the dummy, each tick healing the warlock.
        s.Cast(WarlockSession.DrainLife, dummy.Guid);
        s.Pump(() => s.Events.Count(e => e.Spell == WarlockSession.DrainLife && e.Target == c.LocalGuid && (e.Flags & CombatFlags.Heal) != 0) >= 2);
        Assert.Contains(s.Events, e => e.Spell == WarlockSession.DrainLife && e.Target == dummy.Guid && (e.Flags & CombatFlags.Periodic) != 0 && e.Amount > 0);
        Assert.True(c.Self.Values.Health > 1);

        // Soul Rot ticked meanwhile, and the curse sits on the dummy.
        Assert.Contains(s.Events, e => e.Spell == WarlockSession.SoulRot && e.Target == dummy.Guid && (e.Flags & CombatFlags.Periodic) != 0);
        Assert.True(dummy.Unit!.HasAura(WarlockSession.CurseOfWeakness));
    }

    [Fact]
    public async Task Fear_makes_a_creature_run_until_direct_damage_breaks_it()
    {
        var (realm, s) = await WarlockSession.StartAsync(WarlockSession.At(WarlockSession.MireCroaker, 0, 10));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 6");
        var croaker = s.Find("Mire Croaker");
        float start = Vec3.HorizontalDistance(WarlockSession.Position(croaker), c.LocalMovement.Position);

        s.Cast(WarlockSession.Fear, croaker.Guid);
        s.Pump(() => croaker.Unit!.Values.Has(UnitFlags.Fleeing));
        s.Pump(() => Vec3.HorizontalDistance(WarlockSession.Position(croaker), c.LocalMovement.Position) > start + 4f);
        Assert.DoesNotContain(s.Events, e => e.Source == croaker.Guid && e.Amount > 0); // it cannot fight back

        // Direct damage (a GM hit here: no range to worry about) breaks it; Soul Rot's ticks would not.
        s.CommandOn(croaker.Guid, ".damage 1");
        s.Pump(() => !croaker.Unit!.Values.Has(UnitFlags.Fleeing) && !croaker.Unit.HasAura(WarlockSession.Fear));
    }
}

public class CompanionIntegrationTests
{
    [Fact]
    public async Task Orders_and_health_funnel_need_a_companion()
    {
        var (realm, s) = await WarlockSession.StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 8");
        c.SendPetCommand(PetAction.Follow);
        s.Pump(() => s.Errors.Contains(ActionError.NoPet));
        Assert.Equal(CastResult.NoPet, c.CheckCast(WarlockSession.HealthFunnel, EntityGuid.Empty));
        c.CastSpell(WarlockSession.HealthFunnel, EntityGuid.Empty);
        s.Pump(() => s.Failures.Contains(CastResult.NoPet));
    }

    [Fact]
    public async Task The_imp_comes_at_its_owners_level_and_one_at_a_time()
    {
        var (realm, s) = await WarlockSession.StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 4");
        var imp = s.SummonImp();
        Assert.Equal(c.LocalGuid, imp.Unit!.Values.Owner);
        Assert.Equal(4, imp.Unit.Values.Level);
        Assert.Equal(c.Self.Values.Faction, imp.Unit.Values.Faction);
        Assert.Equal(Reaction.Friendly, c.GetReaction(imp.Guid));
        Assert.Equal(PetOrder.Follow, c.Pet.Order);
        Assert.Equal(PetReaction.Defensive, c.Pet.Reaction);
        Assert.Equal(WarlockSession.SummonImpSpell, c.Pet.SummonSpellId);
        Assert.Contains(c.Pet.Abilities, a => a.SpellId == WarlockSession.Firebolt && a.Autocast);
        Assert.True(s.PetDistance() < 5f);

        // A second summon replaces the first: never two companions.
        var second = s.SummonImp();
        Assert.NotEqual(imp.Guid, second.Guid);
        s.Pump(() => !c.World.TryGet(imp.Guid, out var gone));
        Assert.Single(c.World.Entities, e => e.Unit?.Values.Owner == c.LocalGuid);

        // Levels carry over.
        s.Command(".level 6");
        s.Pump(() => second.Unit!.Values.Level == 6);
    }

    [Fact]
    public async Task The_imp_attacks_on_order_follows_stays_and_catches_up_after_a_teleport()
    {
        var (realm, s) = await WarlockSession.StartAsync(WarlockSession.At(WarlockSession.TrainingDummy, 0, 14));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var imp = s.SummonImp();
        var dummy = s.Find("Training Dummy");

        // Not at its owner.
        c.SendPetCommand(PetAction.Attack, c.LocalGuid);
        s.Pump(() => s.Errors.Contains(ActionError.InvalidPetTarget));

        c.SendPetCommand(PetAction.Attack, dummy.Guid);
        s.Pump(() => s.Events.Any(e => e.Source == imp.Guid && e.Target == dummy.Guid && e.Spell == WarlockSession.Firebolt && e.Amount > 0), 10000);
        Assert.Equal(dummy.Guid, imp.Unit!.Values.Target);

        c.SendPetCommand(PetAction.Follow);
        s.Pump(() => imp.Unit!.Values.Target.IsEmpty);
        s.PumpFor(2500); // a firebolt in flight still lands
        int hits = s.PetHits(dummy.Guid);
        s.PumpFor(3000);
        Assert.Equal(hits, s.PetHits(dummy.Guid));

        // Follow across the field.
        s.Command(".tele 0 -30");
        s.Pump(() => s.PetDistance() < 5f, 10000);

        // Stay: the owner walks off, the imp keeps its spot.
        c.SendPetCommand(PetAction.Stay);
        s.Pump(() => c.Pet.Order == PetOrder.Stay);
        s.PumpFor(600);
        var spot = WarlockSession.Position(imp);
        s.Command(".tele 20 -30");
        s.PumpFor(2500);
        Assert.True(Vec3.HorizontalDistance(WarlockSession.Position(imp), spot) < 1.5f);
        Assert.True(s.PetDistance() > 15f);
        c.SendPetCommand(PetAction.Follow);
        s.Pump(() => s.PetDistance() < 5f, 10000);

        // A long teleport: the imp is moved next to its owner.
        s.Command(".tele 0 150");
        s.Pump(() => s.Pet is not null && s.PetDistance() < 6f, 10000);
    }

    [Fact]
    public async Task Reactions_and_defend_decide_what_the_imp_fights_by_itself()
    {
        var (realm, s) = await WarlockSession.StartAsync(WarlockSession.At(WarlockSession.DuskWolf, 0, 45), WarlockSession.At(WarlockSession.DuskWolf, 60, 0));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 5");
        var imp = s.SummonImp();

        // Passive: a wolf attacks the owner, the imp does nothing.
        c.SendPetCommand(PetAction.Passive);
        s.Pump(() => c.Pet.Reaction == PetReaction.Passive);
        s.Command(".tele 0 34");
        s.Pump(() => s.Events.Any(e => e.Target == c.LocalGuid && e.Source != c.LocalGuid && c.World.TryGet(e.Source, out var w) && w.Name == "Dusk Wolf"), 10000);
        var attacker = s.Events.Last(e => e.Target == c.LocalGuid && e.Source != c.LocalGuid).Source;
        s.PumpFor(3000);
        Assert.Equal(0, s.Events.Count(e => e.Source == imp.Guid));

        // Defend: whatever attacks the owner, passive or not.
        c.SendPetCommand(PetAction.Defend);
        s.Pump(() => s.PetHits(attacker) > 0, 10000);
        s.CommandOn(attacker, ".kill");
        c.SendPetCommand(PetAction.Follow);
        c.SendPetCommand(PetAction.Defensive);
        s.Pump(() => c.Pet.Order == PetOrder.Follow && c.Pet.Reaction == PetReaction.Defensive);

        // Defensive, owner in god mode: nobody attacks, so the imp leaves the other wolf alone ...
        s.Command(".god");
        s.Command(".tele 60 -8");
        s.Pump(() => s.PetDistance() < 5f, 10000);
        var other = c.World.Entities.First(e => e.Name == "Dusk Wolf" && e.Guid != attacker && e.Unit is { Values.IsDead: false });
        s.PumpFor(3000);
        Assert.Equal(0, s.PetHits(other.Guid));

        // ... aggressive, it goes for the hostile wolf in reach.
        c.SendPetCommand(PetAction.Aggressive);
        s.Pump(() => s.PetHits(other.Guid) > 0, 10000);
    }

    [Fact]
    public async Task A_kill_by_the_imp_gives_its_owner_the_experience()
    {
        var (realm, s) = await WarlockSession.StartAsync(WarlockSession.At(WarlockSession.MireCroaker, 0, 16));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        var imp = s.SummonImp();
        var croaker = s.Find("Mire Croaker");
        c.SendPetCommand(PetAction.Attack, croaker.Guid);
        s.Pump(() => croaker.Unit!.Values.IsDead, 30000);
        s.Pump(() => s.Xp > 0);
        Assert.All(s.Events.Where(e => e.Target == croaker.Guid && e.Amount > 0), e => Assert.Equal(imp.Guid, e.Source));
    }

    [Fact]
    public async Task Fights_with_the_imp_end_and_the_home_stone_works_again()
    {
        var (realm, s) = await WarlockSession.StartAsync(WarlockSession.At(WarlockSession.DuskWolf, 0, 20));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 5");
        s.SummonImp();
        var wolf = s.Find("Dusk Wolf");
        c.SendPetCommand(PetAction.Attack, wolf.Guid);
        s.Pump(() => wolf.Unit!.Values.IsDead, 30000);
        // Combat ends 5 s after the last blow; the bug was that it never did. Room for a loaded test machine.
        s.Pump(() => !c.Self.Values.Has(UnitFlags.InCombat), 15000);

        // Away from the start, the Home Stone takes the warlock back (it would refuse in combat).
        s.Command(".tele 40 40");
        var stone = c.Inventory.All.First(e => e.Value.ItemId == HomeStone.ItemId).Key;
        c.UseItem(stone, c.LocalGuid);
        s.Pump(() => Vec3.HorizontalDistance(c.LocalMovement.Position, new Vec3(0, 0, 0)) < 1f, 8000);
        Assert.DoesNotContain(CastResult.InCombat, s.Failures);
    }

    [Fact]
    public async Task Health_funnel_heals_the_imp_and_it_leaves_when_it_or_its_owner_dies()
    {
        var (realm, s) = await WarlockSession.StartAsync();
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 8");
        var imp = s.SummonImp();

        s.CommandOn(imp.Guid, ".damage 40");
        s.Pump(() => imp.Unit!.Values.Health < imp.Unit.Values.MaxHealth);
        s.Cast(WarlockSession.HealthFunnel, EntityGuid.Empty);
        s.Pump(() => s.Events.Any(e => e.Spell == WarlockSession.HealthFunnel && e.Target == imp.Guid && (e.Flags & CombatFlags.Heal) != 0 && e.Amount > 0));
        Assert.Contains(s.Events, e => e.Spell == WarlockSession.HealthFunnel && e.Target == c.LocalGuid && e.Amount > 0);
        Assert.True(imp.Unit!.HasAura(WarlockSession.HealthFunnel));

        // The imp dies: no companion; another can be summoned.
        s.CommandOn(imp.Guid, ".kill");
        s.Pump(() => !c.Pet.HasPet);
        var next = s.SummonImp();

        // The owner dies: the imp leaves with them.
        s.CommandOn(c.LocalGuid, ".kill");
        s.Pump(() => c.Self.Values.IsDead && !c.Pet.HasPet);
        s.Pump(() => !c.World.TryGet(next.Guid, out var gone));
    }

    [Fact]
    public async Task The_imp_leaves_the_world_with_its_owner()
    {
        await using var realm = await TestRealm.StartAsync(content: TestRealm.CombatContent(), gmAll: true);
        var (ownerAccount, ownerCharacter) = await realm.NewPlayerAsync("voidweaver", "Morwen", WarlockSession.Warlock);
        var (watcherAccount, watcherCharacter) = await realm.NewPlayerAsync("watcher", "Watcher");
        var owner = new WarlockSession(realm, realm.Enter(ownerAccount, ownerCharacter));
        using var watcher = new WarlockSession(realm, realm.Enter(watcherAccount, watcherCharacter));
        realm.Pump(new[] { owner.Client, watcher.Client }, () => owner.Client.State == ClientState.InWorld && watcher.Client.State == ClientState.InWorld);

        owner.Client.CastSpell(WarlockSession.SummonImpSpell, owner.Client.LocalGuid);
        RemoteEntity? seen = null;
        realm.Pump(new[] { owner.Client, watcher.Client },
            () => (seen = watcher.Client.World.Entities.FirstOrDefault(e => e.Name == WarlockSession.Imp)) is not null, 10000);
        Assert.Equal(owner.Client.LocalGuid, seen!.Unit!.Values.Owner);

        owner.Dispose();
        realm.Pump(new[] { watcher.Client }, () => !watcher.Client.World.TryGet(seen.Guid, out _), 10000);
    }

    [Fact]
    public async Task The_imp_comes_back_after_logging_out_as_it_was()
    {
        var database = new Persistence.InMemoryGameDatabase();
        await using var realm = await TestRealm.StartAsync(database, TestRealm.CombatContent(), gmAll: true);
        var (account, character) = await realm.NewPlayerAsync("voidweaver", "Morwen", WarlockSession.Warlock);
        using (var s = new WarlockSession(realm, realm.Enter(account, character)))
        {
            var c = s.Client;
            s.Pump(() => c.State == ClientState.InWorld && c.KnownSpells.Count > 0);
            var imp = s.SummonImp();
            c.SendPetCommand(PetAction.Passive);
            c.SendPetCommand(PetAction.ToggleAutocast, default, WarlockSession.Firebolt);
            s.Pump(() => c.Pet.Reaction == PetReaction.Passive && c.Pet.Abilities.Count == 1 && !c.Pet.Abilities[0].Autocast);
            int max = imp.Unit!.Values.MaxHealth;
            s.CommandOn(imp.Guid, ".damage " + max * 6 / 10);
            s.Pump(() => imp.Unit!.Values.Health < max / 2);
            c.Disconnect();
            realm.Pump(Array.Empty<GameClient>(), () => realm.Game.World.PlayerCount == 0);
        }
        await WorldIntegrationTests.WaitUntilAsync(() => realm.Host.Saver.SavedCount >= 1);
        var saved = (await database.LoadCharacterDataAsync((long)character.Id)).Companion;
        Assert.NotNull(saved);
        Assert.Equal((WarlockSession.SummonImpSpell, PetReaction.Passive), (saved.SummonSpellId, saved.Reaction));
        Assert.Empty(saved.Autocast);
        Assert.InRange(saved.Health, 1, 1000);

        // Back in the world: the same imp is at its side at once (no cast), hurt as it was, passive, autocast off.
        using var again = new WarlockSession(realm, realm.Enter(account, character));
        var c2 = again.Client;
        again.Pump(() => c2.State == ClientState.InWorld && again.Pet is not null, 10000);
        var back = again.Pet!;
        Assert.Equal(WarlockSession.Imp, back.Name);
        Assert.Equal(c2.LocalGuid, back.Unit!.Values.Owner);
        Assert.InRange(back.Unit.Values.Health, saved.Health, back.Unit.Values.MaxHealth - 1);
        Assert.Equal((WarlockSession.SummonImpSpell, PetReaction.Passive, PetOrder.Follow), (c2.Pet.SummonSpellId, c2.Pet.Reaction, c2.Pet.Order));
        Assert.False(Assert.Single(c2.Pet.Abilities).Autocast);
        Assert.Null(c2.Self.Cast);
        Assert.True(again.PetDistance() < 6f);

        // Sent away before logging out: it stays away.
        c2.SendPetCommand(PetAction.Dismiss);
        again.Pump(() => !c2.Pet.HasPet);
        long savesBefore = realm.Host.Saver.SavedCount;
        c2.Disconnect();
        realm.Pump(Array.Empty<GameClient>(), () => realm.Game.World.PlayerCount == 0);
        await WorldIntegrationTests.WaitUntilAsync(() => realm.Host.Saver.SavedCount > savesBefore);
        Assert.Null((await database.LoadCharacterDataAsync((long)character.Id)).Companion);
    }
}
