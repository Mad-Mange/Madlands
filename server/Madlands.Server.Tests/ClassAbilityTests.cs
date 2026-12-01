using Madlands.ClientCore;
using Madlands.Content;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.Server.Tests;

/// <summary>
/// The class abilities of levels 8 to 20 (docs/classes.md) end to end, with the repository's content on a flat map:
/// interrupts and their lockout, Cleanse, Crystal Prison, the fears around the caster and Wailing Coil.
/// </summary>
public class ClassAbilityTests
{
    private const byte Warrior = 1, Shardmage = 2, Warden = 3, Warlock = 4;
    private const uint IntimidatingRoar = 114, Shatterspell = 211, CrystalPrison = 212, Oakheart = 305, Cleanse = 306, WailingCoil = 409;
    private const uint CripplingBite = 939, HexOfWeakness = 942, BogBolt = 943;
    private const int MireCroaker = 1, MudgutTroll = 74, MudgutBonecaster = 75;

    [Fact]
    public async Task Shatterspell_stops_a_bog_bolt_and_locks_it_out()
    {
        var (realm, s) = await WarlockSession.StartAsClassAsync(Shardmage, WarlockSession.At(MudgutBonecaster, 0, 18));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 20");
        s.Command(".god");
        s.Pump(() => c.KnownSpells.Contains(Shatterspell));
        var caster = s.Find("Mudgut Bonecaster");
        c.SetTarget(caster.Guid);
        s.Command(".damage 1");                                  // it comes for us, and casts from range
        var map = realm.Game.World.GetInstance(1, 1)!;
        var server = map.Creatures.Single(x => x.Guid == caster.Guid);

        // At level 20 against 15-16 a spell misses 1 time in 100: try again on its next bolt.
        for (int attempt = 0; attempt < 4; attempt++)
        {
            s.Pump(() => caster.Unit!.Cast?.SpellId == BogBolt, 15000);
            s.Command(".cooldowns");
            s.Client.CastSpell(Shatterspell, caster.Guid);
            s.PumpFor(400);
            if (caster.Unit!.Cast is null) break;
        }
        Assert.Null(caster.Unit!.Cast);
        Assert.Contains(CastResult.Interrupted, s.Failures);
        // Bog Bolt has no cooldown of its own: the lockout keeps it away for 6 seconds.
        Assert.True(server.Cooldowns.TryGetValue(BogBolt, out long ready) && ready > map.NowMs + 4000);
        s.PumpFor(3000);
        Assert.NotEqual(BogBolt, caster.Unit!.Cast?.SpellId ?? 0);
    }

    [Fact]
    public async Task Cleanse_takes_harmful_auras_off_and_leaves_buffs()
    {
        var (realm, s) = await WarlockSession.StartAsClassAsync(Warden);
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 8");
        s.Pump(() => c.KnownSpells.Contains(Cleanse));
        s.Cast(Oakheart, c.LocalGuid);
        s.Pump(() => c.Self.HasAura(Oakheart));
        c.SetTarget(c.LocalGuid);
        s.Command($".aura {CripplingBite}");
        s.Command($".aura {HexOfWeakness}");
        s.Pump(() => c.Self.HasAura(CripplingBite) && c.Self.HasAura(HexOfWeakness));

        s.Cast(Cleanse, c.LocalGuid);
        s.Pump(() => !c.Self.HasAura(CripplingBite) && !c.Self.HasAura(HexOfWeakness));
        Assert.True(c.Self.HasAura(Oakheart));
    }

    [Fact]
    public async Task Crystal_prison_holds_a_creature_until_damage_shatters_it()
    {
        var (realm, s) = await WarlockSession.StartAsClassAsync(Shardmage, WarlockSession.At(MireCroaker, 0, 12));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 14");
        s.Command(".god");
        s.Pump(() => c.KnownSpells.Contains(CrystalPrison));
        var croaker = s.Find("Mire Croaker");
        var start = WarlockSession.Position(croaker);

        s.Cast(CrystalPrison, croaker.Guid);
        s.Pump(() => croaker.Unit!.HasAura(CrystalPrison) && croaker.Unit.Values.Has(UnitFlags.Stunned));
        // In combat with us, but it cannot come: still where it stood, and no blows.
        s.PumpFor(3000);
        Assert.True(Vec3.HorizontalDistance(start, WarlockSession.Position(croaker)) < 0.5f);
        Assert.DoesNotContain(s.Events, e => e.Source == croaker.Guid && e.Amount > 0);

        s.CommandOn(croaker.Guid, ".damage 1");
        s.Pump(() => !croaker.Unit!.HasAura(CrystalPrison) && !croaker.Unit.Values.Has(UnitFlags.Stunned));
    }

    [Fact]
    public async Task Intimidating_roar_sends_the_enemies_around_the_warrior_fleeing()
    {
        var (realm, s) = await WarlockSession.StartAsClassAsync(Warrior,
            WarlockSession.At(MireCroaker, 3, 4), WarlockSession.At(MireCroaker, -3, 4), WarlockSession.At(MireCroaker, 0, 28));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 18");
        s.Command(".god");
        s.Pump(() => c.KnownSpells.Contains(IntimidatingRoar));
        RemoteEntity[] croakers = null!;
        s.Pump(() => (croakers = c.World.Entities.Where(e => e.Name == "Mire Croaker").ToArray()).Length == 3);
        var near = croakers.Where(e => Vec3.HorizontalDistance(WarlockSession.Position(e), c.LocalMovement.Position) < 8f).ToArray();
        var far = croakers.Single(e => !near.Contains(e));
        Assert.Equal(2, near.Length);

        s.Cast(IntimidatingRoar, c.LocalGuid);
        s.Pump(() => near.All(e => e.Unit!.Values.Has(UnitFlags.Fleeing)));
        Assert.False(far.Unit!.HasAura(IntimidatingRoar));
    }

    [Fact]
    public async Task Wailing_coil_hurts_heals_the_warlock_and_terrifies()
    {
        // A troll that lives through the coil (a croaker would just die), with the warlock high enough to hit it surely.
        var (realm, s) = await WarlockSession.StartAsClassAsync(Warlock, WarlockSession.At(MudgutTroll, 0, 14));
        await using var _ = realm;
        using var __ = s;
        var c = s.Client;
        s.Command(".level 20");
        s.Pump(() => c.KnownSpells.Contains(WailingCoil));
        var troll = s.Find("Mudgut Troll");
        c.SetTarget(c.LocalGuid);
        s.Command(".damage 60");
        s.Cast(WailingCoil, troll.Guid);
        s.Pump(() => s.Events.Any(e => e.Spell == WailingCoil && e.Target == troll.Guid && e.Amount > 0)
                     && s.Events.Any(e => e.Spell == WailingCoil && e.Target == c.LocalGuid && (e.Flags & CombatFlags.Heal) != 0));
        s.Pump(() => troll.Unit!.Values.Has(UnitFlags.Fleeing));
    }
}
