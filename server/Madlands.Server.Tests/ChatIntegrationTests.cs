using Madlands.ClientCore;
using Madlands.Content;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;
using Madlands.Shared.Terrain;

namespace Madlands.Server.Tests;

/// <summary>
/// Chat channels end to end (docs/Social): say, yell, emote and General carry as far as they should, whispers reach
/// another map and can be answered with /r, and clients cannot write to the server's own channels.
/// </summary>
public class ChatIntegrationTests
{
    /// <summary>Two flat 600 x 600 m maps with the repository's content, both with their spawn at the origin.</summary>
    private static ContentDatabase TwoMaps()
    {
        LoadedMap Flat(int id, string name) =>
            new(new MapDefinition { Id = id, Name = name, Spawn = new SpawnPoint { X = 0, Z = 0 } }, HeightMap.CreateFlat(-300, -300, 4, 151, 151, 10f));
        return TestRealm.CombatContent().WithMaps(new[] { Flat(1, "Valley"), Flat(2, "Marsh") });
    }

    private sealed class Talker : IDisposable
    {
        public Talker(TestRealm realm, GameClient client, string name)
        {
            Realm = realm;
            Client = client;
            Name = name;
            client.ChatReceived += m => Heard.Add((m.Channel, m.SenderName, m.Text));
        }

        public TestRealm Realm { get; }
        public GameClient Client { get; }
        public string Name { get; }
        public List<(ChatChannel Channel, string From, string Text)> Heard { get; } = new();

        public bool Got(ChatChannel channel, string text) => Heard.Any(h => h.Channel == channel && h.Text == text);

        public void Dispose() => Client.Dispose();
    }

    private static async Task<Talker> EnterAsync(TestRealm realm, string name)
    {
        var (account, character) = await realm.NewPlayerAsync(name.ToLowerInvariant(), name);
        var talker = new Talker(realm, realm.Enter(account, character), name);
        realm.Pump(new[] { talker.Client }, () => talker.Client.State == ClientState.InWorld);
        return talker;
    }

    /// <summary>A GM teleport, waited for on the server (and for the new map's Welcome when it changes maps).</summary>
    private static void Teleport(TestRealm realm, GameClient[] all, Talker who, string where, ushort map = 1)
    {
        who.Client.SendChat(".tele " + where);
        realm.Pump(all, () =>
        {
            var player = realm.Game.FindPlayer(who.Name);
            return player?.Map?.MapId == map && who.Client.MapId == map && who.Client.State == ClientState.InWorld &&
                who.Heard.Any(h => h.Channel == ChatChannel.System && (h.Text.StartsWith("Teleported") || h.Text.StartsWith("Travelling")));
        });
        who.Heard.Clear();
    }

    [Fact]
    public async Task Say_yell_emote_and_general_carry_as_far_as_they_should()
    {
        await using var realm = await TestRealm.StartAsync(content: TwoMaps(), gmAll: true);
        using var alice = await EnterAsync(realm, "Alice");
        using var bob = await EnterAsync(realm, "Bob");
        using var carol = await EnterAsync(realm, "Carol");
        using var dave = await EnterAsync(realm, "Dave");
        var all = new[] { alice.Client, bob.Client, carol.Client, dave.Client };

        // Bob 100 m from Alice (out of say range, in yell range), Carol 500 m (out of both), Dave on the other map.
        Teleport(realm, all, alice, "-250 0");
        Teleport(realm, all, bob, "-150 0");
        Teleport(realm, all, carol, "250 0");
        Teleport(realm, all, dave, "2 0 0", map: 2);

        // A General line after each test line marks where it would have arrived: each client hears in order.
        alice.Client.SendChatLine("Anyone near?");
        alice.Client.SendChatLine("/y Anyone at all?");
        alice.Client.SendChatLine("/e waves.");
        alice.Client.SendChatLine("/1 Hello, valley!");
        realm.Pump(all, () => bob.Got(ChatChannel.General, "Hello, valley!") && carol.Got(ChatChannel.General, "Hello, valley!") &&
            alice.Got(ChatChannel.General, "Hello, valley!"));

        Assert.True(alice.Got(ChatChannel.Say, "Anyone near?"));
        Assert.True(alice.Got(ChatChannel.Yell, "Anyone at all?"));
        Assert.True(alice.Got(ChatChannel.Emote, "waves."));
        Assert.False(bob.Got(ChatChannel.Say, "Anyone near?"));
        Assert.True(bob.Got(ChatChannel.Yell, "Anyone at all?"));
        Assert.False(bob.Got(ChatChannel.Emote, "waves."));
        Assert.False(carol.Got(ChatChannel.Yell, "Anyone at all?"));
        Assert.Equal("Alice", bob.Heard.Single(h => h.Channel == ChatChannel.Yell).From);

        // Dave is on another map: a whisper sent after the General line arrives, the General line never does.
        alice.Client.SendChatLine("/w Dave psst");
        realm.Pump(all, () => dave.Got(ChatChannel.Whisper, "psst"));
        Assert.DoesNotContain(dave.Heard, h => h.Channel == ChatChannel.General);

        // Close by, Bob hears the said line and the emote.
        Teleport(realm, all, bob, "-240 0");
        alice.Client.SendChatLine("There you are.");
        alice.Client.SendChatLine("/e grins.");
        realm.Pump(all, () => bob.Got(ChatChannel.Say, "There you are.") && bob.Got(ChatChannel.Emote, "grins."));
    }

    [Fact]
    public async Task Whispers_reach_another_map_and_are_answered_with_reply()
    {
        await using var realm = await TestRealm.StartAsync(content: TwoMaps(), gmAll: true);
        using var alice = await EnterAsync(realm, "Alice");
        using var dave = await EnterAsync(realm, "Dave");
        var all = new[] { alice.Client, dave.Client };
        Teleport(realm, all, dave, "2 0 0", map: 2);

        // Names are case-insensitive; the echo spells the recipient's name as they do.
        var line = alice.Client.SendChatLine("/w dave Meet me at the inn.");
        Assert.Equal(ChatLineKind.Send, line.Kind);
        realm.Pump(all, () => dave.Got(ChatChannel.Whisper, "Meet me at the inn.") && alice.Got(ChatChannel.WhisperInform, "Meet me at the inn."));
        Assert.Equal("Alice", dave.Heard.Single(h => h.Channel == ChatChannel.Whisper).From);
        Assert.Equal("Dave", alice.Heard.Single(h => h.Channel == ChatChannel.WhisperInform).From);
        Assert.Equal("Alice", dave.Client.LastWhisperFrom);

        dave.Client.SendChatLine("/r On my way.");
        realm.Pump(all, () => alice.Got(ChatChannel.Whisper, "On my way.") && dave.Got(ChatChannel.WhisperInform, "On my way."));

        // A whispered line starting with '.' is only words, never a GM command.
        alice.Client.SendChatLine("/w Dave .level 9");
        realm.Pump(all, () => dave.Got(ChatChannel.Whisper, ".level 9"));
        Assert.Equal(1, alice.Client.Self.Values.Level);

        alice.Client.SendChatLine("/w Nobody hello?");
        realm.Pump(all, () => alice.Heard.Any(h => h.Channel == ChatChannel.PlayerNotFound));
        Assert.Equal("Nobody", alice.Heard.Single(h => h.Channel == ChatChannel.PlayerNotFound).From);
    }

    [Fact]
    public async Task Clients_cannot_write_to_the_servers_own_channels()
    {
        await using var realm = await TestRealm.StartAsync(content: TestRealm.CombatContent());
        using var alice = await EnterAsync(realm, "Alice");
        using var bob = await EnterAsync(realm, "Bob");
        var both = new[] { alice.Client, bob.Client };

        alice.Client.SendChat(ChatChannel.WhisperInform, "Bob", "forged");
        alice.Client.SendChat(ChatChannel.System, "", "forged");
        alice.Client.SendChat(ChatChannel.PlayerNotFound, "Bob", "forged");
        alice.Client.SendChat("Hello, Bob.");
        realm.Pump(both, () => bob.Got(ChatChannel.Say, "Hello, Bob."));
        Assert.DoesNotContain(bob.Heard, h => h.Text == "forged");
        Assert.DoesNotContain(alice.Heard, h => h.Text == "forged");
    }
}
