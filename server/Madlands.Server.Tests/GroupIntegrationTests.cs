using Madlands.ClientCore;
using Madlands.Content;
using Madlands.Server.Combat;
using Madlands.Server.Items;
using Madlands.Server.World;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;

namespace Madlands.Server.Tests;

/// <summary>
/// Groups end to end (docs/Social): invitations and answers, the leader's kick and promote, leaving and breaking up,
/// party chat, members' stats and coming back after logging out, and kills that share experience, quest credit and loot.
/// </summary>
public class GroupIntegrationTests
{
    private const int DuskWolf = 2;
    private const uint WolvesAtDusk = 3;

    private sealed class Member : IDisposable
    {
        public Member(TestRealm realm, GameClient client, string name)
        {
            Realm = realm;
            Client = client;
            Name = name;
            Attach(client);
        }

        public TestRealm Realm { get; }
        public GameClient Client { get; private set; }
        public string Name { get; }
        public List<(GroupEvent Event, string Name)> Events { get; } = new();
        public List<(ChatChannel Channel, string From, string Text)> Heard { get; } = new();
        public List<string> Invites { get; } = new();
        public int Xp;
        public long MoneyGained;

        private void Attach(GameClient client)
        {
            client.GroupEventReceived += (e, n) => Events.Add((e, n));
            client.ChatReceived += m => Heard.Add((m.Channel, m.SenderName, m.Text));
            client.GroupInviteChanged += (open, from) => { if (open) Invites.Add(from); };
            client.ExperienceReceived += (amount, _, _) => Xp += amount;
            client.MoneyChanged += (delta, source) => { if (source == ReceiveSource.Loot) MoneyGained += delta; };
        }

        public bool Got(GroupEvent e, string name = "") => Events.Any(x => x.Event == e && (name.Length == 0 || x.Name == name));

        /// <summary>Logs out and in again with the same character (a new connection).</summary>
        public void Relog(AccountClient account, CharacterSummary character)
        {
            Client.Dispose();
            Client = Realm.Enter(account, character);
            Attach(Client);
        }

        public void Dispose() => Client.Dispose();
    }

    private sealed record Login(AccountClient Account, CharacterSummary Character);

    private static async Task<(Member Member, Login Login)> EnterAsync(TestRealm realm, string name)
    {
        var (account, character) = await realm.NewPlayerAsync(name.ToLowerInvariant(), name);
        var member = new Member(realm, realm.Enter(account, character), name);
        realm.Pump(new[] { member.Client }, () => member.Client.State == ClientState.InWorld);
        return (member, new Login(account, character));
    }

    private static GameClient[] All(params Member[] members) => members.Select(m => m.Client).ToArray();

    private static void Group(TestRealm realm, Member leader, params Member[] others)
    {
        var all = All(new[] { leader }.Concat(others).ToArray());
        foreach (var other in others)
        {
            leader.Client.SendChatLine("/invite " + other.Name);
            realm.Pump(all, () => other.Client.Group.PendingInviteFrom == leader.Name);
            other.Client.AcceptGroupInvite();
            realm.Pump(all, () => other.Client.Group.IsMember(leader.Client.LocalGuid) && leader.Client.Group.IsMember(other.Client.LocalGuid));
        }
        realm.Pump(all, () => all.All(c => c.Group.Members.Count == leader.Client.Group.Members.Count));
    }

    [Fact]
    public async Task Invite_accept_decline_promote_kick_and_leave()
    {
        await using var realm = await TestRealm.StartAsync(content: TestRealm.CombatContent());
        var (alice, _) = await EnterAsync(realm, "Alice");
        var (bob, _) = await EnterAsync(realm, "Bob");
        var (carol, _) = await EnterAsync(realm, "Carol");
        var (dave, _) = await EnterAsync(realm, "Dave");
        using var a = alice; using var b = bob; using var c = carol; using var d = dave;
        var all = All(alice, bob, carol, dave);

        // Alice invites Bob, who accepts: Alice leads a group of two.
        alice.Client.SendChatLine("/invite bob");
        realm.Pump(all, () => bob.Invites.Contains("Alice") && alice.Got(GroupEvent.Invited, "Bob"));
        bob.Client.AcceptGroupInvite();
        realm.Pump(all, () => alice.Client.Group.Members.Count == 2 && bob.Client.Group.Members.Count == 2 &&
            alice.Got(GroupEvent.Joined, "Bob") && bob.Got(GroupEvent.YouJoined, "Alice"));
        Assert.True(alice.Client.IsGroupLeader);
        Assert.Equal(alice.Client.LocalGuid, bob.Client.Group.Leader);
        Assert.Null(bob.Client.Group.PendingInviteFrom);

        // Only the leader invites; nobody invites themselves, a member of another group, or a stranger twice.
        bob.Client.SendChatLine("/invite Carol");
        alice.Client.SendChatLine("/invite Alice");
        alice.Client.SendChatLine("/invite Nobody");
        realm.Pump(all, () => bob.Got(GroupEvent.NotLeader) && alice.Got(GroupEvent.InviteSelf) && alice.Got(GroupEvent.PlayerNotFound, "Nobody"));

        // Carol declines, then accepts a second invitation; Dave, invited at the same time, is busy.
        alice.Client.SendChatLine("/invite Carol");
        realm.Pump(all, () => carol.Invites.Count == 1);
        alice.Client.SendChatLine("/invite Carol");
        realm.Pump(all, () => alice.Got(GroupEvent.AlreadyInvited, "Carol"));
        carol.Client.DeclineGroupInvite();
        realm.Pump(all, () => alice.Got(GroupEvent.InviteDeclined, "Carol"));
        Group(realm, alice, carol);
        realm.Pump(all, () => bob.Got(GroupEvent.Joined, "Carol") && bob.Client.Group.Members.Count == 3);

        // Party chat reaches the members, nobody else.
        bob.Client.SendChatLine("/p Ready when you are.");
        dave.Client.SendChatLine("/p Hello?");
        realm.Pump(all, () => alice.Heard.Contains((ChatChannel.Party, "Bob", "Ready when you are.")) &&
            carol.Heard.Contains((ChatChannel.Party, "Bob", "Ready when you are.")) && dave.Got(GroupEvent.NotInGroup));
        Assert.DoesNotContain(dave.Heard, h => h.Channel == ChatChannel.Party);

        // Alice hands the lead to Bob, who removes Carol.
        alice.Client.SendChatLine("/promote Bob");
        realm.Pump(all, () => carol.Got(GroupEvent.LeaderChanged, "Bob") && carol.Client.Group.Leader == bob.Client.LocalGuid);
        alice.Client.SendChatLine("/kick Carol");
        realm.Pump(all, () => alice.Got(GroupEvent.NotLeader));
        bob.Client.SendChatLine("/kick carol");
        realm.Pump(all, () => carol.Got(GroupEvent.YouWereRemoved) && !carol.Client.Group.InGroup && alice.Got(GroupEvent.Removed, "Carol") &&
            alice.Client.Group.Members.Count == 2);

        // A group of one is no group: when Alice leaves, Bob's group breaks up.
        alice.Client.SendChatLine("/leave");
        realm.Pump(all, () => alice.Got(GroupEvent.YouLeft) && bob.Got(GroupEvent.Left, "Alice") && bob.Got(GroupEvent.Disbanded) &&
            !alice.Client.Group.InGroup && !bob.Client.Group.InGroup);
        Assert.Equal(0, realm.Game.Groups.GroupCount);
    }

    [Fact]
    public async Task A_full_group_takes_no_one_more()
    {
        await using var realm = await TestRealm.StartAsync(content: TestRealm.CombatContent());
        var members = new List<Member>();
        foreach (var name in new[] { "Anna", "Bert", "Cleo", "Dirk", "Edda", "Finn" }) members.Add((await EnterAsync(realm, name)).Member);
        try
        {
            Group(realm, members[0], members.Skip(1).Take(4).ToArray());
            members[0].Client.SendChatLine("/invite Finn");
            realm.Pump(All(members.ToArray()), () => members[0].Got(GroupEvent.GroupFull));
            Assert.Empty(members[5].Invites);
        }
        finally
        {
            foreach (var m in members) m.Dispose();
        }
    }

    [Fact]
    public async Task Members_see_each_others_health_and_stay_grouped_over_logging_out()
    {
        await using var realm = await TestRealm.StartAsync(content: TestRealm.CombatContent());
        var (alice, _) = await EnterAsync(realm, "Alice");
        var (bob, bobLogin) = await EnterAsync(realm, "Bob");
        using var a = alice; using var b = bob;
        Group(realm, alice, bob);

        realm.Pump(All(alice, bob), () => bob.Client.Group.Find(alice.Client.LocalGuid) is { HasStats: true, MapId: 1 } m && m.Health > 0 && m.MaxHealth > 0);
        var seen = bob.Client.Group.Find(alice.Client.LocalGuid)!;
        Assert.Equal(1, seen.Level);
        Assert.True(seen.Online);

        // Bob logs out: he stays in the group, offline; at his next login he is back in it.
        var bobGuid = bob.Client.LocalGuid;
        bob.Client.Disconnect();
        realm.Pump(All(alice), () => alice.Client.Group.Find(bobGuid) is { Online: false });
        bob.Relog(bobLogin.Account, bobLogin.Character);
        realm.Pump(All(alice, bob), () => bob.Client.Group.Members.Count == 2 && alice.Client.Group.Find(bobGuid) is { Online: true });
        Assert.Equal(alice.Client.LocalGuid, bob.Client.Group.Leader);

        // The leader logging out hands the lead to a member who is online.
        alice.Client.Disconnect();
        realm.Pump(All(bob), () => bob.Got(GroupEvent.LeaderChanged, "Bob") && bob.Client.IsGroupLeader);
    }

    [Fact]
    public async Task Kills_share_experience_quest_credit_and_loot_in_turn()
    {
        var spawns = new[]
        {
            new SpawnDefinition { Creature = DuskWolf, X = 0, Z = 10, YawDegrees = 180 },
            new SpawnDefinition { Creature = DuskWolf, X = 6, Z = 10, YawDegrees = 180 },
        };
        await using var realm = await TestRealm.StartAsync(content: TestRealm.CombatContent(spawns), gmAll: true);
        var (alice, _) = await EnterAsync(realm, "Alice");
        var (bob, _) = await EnterAsync(realm, "Bob");
        var (carol, _) = await EnterAsync(realm, "Carol");
        using var a = alice; using var b = bob; using var c = carol;
        var all = All(alice, bob, carol);
        Group(realm, alice, bob);
        foreach (var m in new[] { alice, bob })
        {
            m.Client.SendChat(".quest add " + WolvesAtDusk);
            realm.Pump(all, () => m.Client.Quests.Find(WolvesAtDusk) is not null);
        }
        // Carol stands as close, in no group: a kill of Alice's gives her nothing.
        var map = realm.Game.World.GetInstance(1, WorldManager.OpenWorldInstance)!;
        var wolves = map.Creatures.Where(w => w.Template.Id == DuskWolf).OrderBy(w => w.Position.X).ToList();
        Assert.Equal(2, wolves.Count);

        // First kill: Alice's turn to own the items; the money is for both; experience and credit for both.
        var first = wolves[0];
        int level = first.Level;
        alice.Client.SetTarget(first.Guid);
        realm.Pump(all, () => alice.Client.Target == first.Guid);
        alice.Client.SendChat(".damage 99999");
        realm.Pump(all, () => first.IsDead && alice.Xp > 0 && bob.Xp > 0);
        var shares = new int[2];
        Experience.ForGroupKill(new[] { 1, 1 }, level, realm.Game.World.Content.Creatures[DuskWolf].Xp, shares);
        Assert.Equal((shares[0], shares[1]), (alice.Xp, bob.Xp));
        Assert.Equal(0, carol.Xp);
        realm.Pump(all, () => alice.Client.Quests.Find(WolvesAtDusk)!.Progress.FirstOrDefault() == 1 &&
            bob.Client.Quests.Find(WolvesAtDusk)!.Progress.FirstOrDefault() == 1);
        var loot = first.Loot!;
        Assert.All(loot.Items.Where(i => i.Item.Class != ItemClass.Quest), i => Assert.Equal(alice.Client.LocalGuid, i.For));
        Assert.Equal(new[] { alice.Client.LocalGuid, bob.Client.LocalGuid }.OrderBy(g => g.Raw), loot.Members.OrderBy(g => g.Raw));

        // Alice takes everything that is hers: half the money goes to Bob.
        long money = loot.Money;
        Assert.InRange(money, 2, 9);
        realm.Pump(all, () => alice.Client.IsLootable(first.Guid) && bob.Client.IsLootable(first.Guid));
        var alicePlayer = realm.Game.FindPlayer("Alice")!;
        alice.Client.SendChat(FormattableString.Invariant($".tele {first.Position.X:0.0} {first.Position.Z - 1:0.0}"));
        realm.Pump(all, () => Vec3.Distance(alicePlayer.Position, first.Position) < 3f);
        alice.Client.OpenLoot(first.Guid);
        realm.Pump(all, () => alice.Client.Loot.Corpse == first.Guid);
        Assert.Equal(money, alice.Client.Loot.Money);
        alice.Client.TakeLoot(LootTake.AllSlots);
        realm.Pump(all, () => bob.MoneyGained == money / 2 && alice.MoneyGained == money - money / 2);
        Assert.False(carol.Client.IsLootable(first.Guid));

        // Second kill: Bob's turn.
        var second = wolves[1];
        alice.Client.SetTarget(second.Guid);
        realm.Pump(all, () => alice.Client.Target == second.Guid);
        alice.Client.SendChat(".damage 99999");
        realm.Pump(all, () => second.IsDead && second.Loot is not null);
        Assert.All(second.Loot!.Items.Where(i => i.Item.Class != ItemClass.Quest), i => Assert.Equal(bob.Client.LocalGuid, i.For));
        realm.Pump(all, () => alice.Client.Quests.Find(WolvesAtDusk)!.Progress.FirstOrDefault() == 2 &&
            bob.Client.Quests.Find(WolvesAtDusk)!.Progress.FirstOrDefault() == 2);
    }
}
