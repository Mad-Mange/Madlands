using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Movement;
using Madlands.Shared.Net;

namespace Madlands.Server.Tests;

public class InterpolationBufferTests
{
    private static MovementState At(float z, float speed = 0) =>
        new(new Vec3(0, 0, z), 0, new Vec3(0, 0, speed), speed > 0 ? MovementFlags.Forward : MovementFlags.None);

    [Fact]
    public void Interpolates_between_samples()
    {
        var buffer = new InterpolationBuffer();
        buffer.Add(1000, At(0));
        buffer.Add(1200, At(10));
        Assert.Equal(5f, buffer.Sample(1100).Position.Z, 3);
        Assert.False(buffer.Sample(1100).Extrapolated);
    }

    [Fact]
    public void Holds_oldest_before_first_sample()
    {
        var buffer = new InterpolationBuffer();
        buffer.Add(1000, At(3));
        buffer.Add(1100, At(4));
        Assert.Equal(3f, buffer.Sample(500).Position.Z);
    }

    [Fact]
    public void Dead_reckons_past_newest_and_caps_it()
    {
        var buffer = new InterpolationBuffer();
        buffer.Add(1000, At(0, speed: 7));
        var r = buffer.Sample(1500);
        Assert.True(r.Extrapolated);
        Assert.Equal(3.5f, r.Position.Z, 3);
        // capped at MaxExtrapolationMs (1 s => 7 m)
        Assert.Equal(7f, buffer.Sample(5000).Position.Z, 3);
    }

    [Fact]
    public void Ignores_out_of_order_and_duplicate_samples()
    {
        var buffer = new InterpolationBuffer();
        Assert.True(buffer.Add(1000, At(0)));
        Assert.False(buffer.Add(1000, At(5)));
        Assert.False(buffer.Add(900, At(5)));
        Assert.Equal(1, buffer.Count);
    }

    [Fact]
    public void Ring_buffer_keeps_newest_samples()
    {
        var buffer = new InterpolationBuffer();
        for (int i = 0; i < 40; i++) buffer.Add(i * 100, At(i));
        Assert.Equal(16, buffer.Count);
        Assert.Equal(3900, buffer.NewestTime);
        Assert.Equal(38.5f, buffer.Sample(3850).Position.Z, 3);
    }
}

public class ClockSyncTests
{
    [Fact]
    public void Estimates_offset_from_round_trips()
    {
        var clock = new ClockSync();
        // Server is 5000 ms ahead; one-way delay 20 ms.
        clock.AddSample(sentLocalMs: 100, receivedLocalMs: 140, serverTimeMs: 5120);
        Assert.Equal(5000, clock.OffsetMs, 1);
        Assert.Equal(5140, clock.ServerTimeAt(140), 1);
    }

    [Fact]
    public void Prefers_lowest_rtt_sample_and_slews_gradually()
    {
        var clock = new ClockSync();
        clock.AddSample(0, 40, 5020);    // rtt 40, offset 5000
        clock.AddSample(100, 400, 5300); // rtt 300 (queued), offset 5050 -> ignored, best is still rtt 40
        Assert.Equal(5000, clock.OffsetMs, 1);

        clock.AddSample(500, 510, 5535); // rtt 10, offset 5030 -> slew at most 10 ms per sample
        Assert.Equal(5010, clock.OffsetMs, 1);
    }
}

public class MovementSenderTests
{
    private static MovementState Idle => MovementState.Idle(Vec3.Zero, 0);

    private static MovementState Running(float z) =>
        new(new Vec3(0, 0, z), 0, new Vec3(0, 0, GameConstants.RunSpeed), MovementFlags.Forward);

    [Fact]
    public void Sends_first_state_and_flag_changes_immediately()
    {
        var sender = new MovementSender();
        Assert.True(sender.ShouldSend(Idle, 0));
        sender.MarkSent(Idle, 0);
        Assert.False(sender.ShouldSend(Idle, 10));
        Assert.True(sender.ShouldSend(Running(0), 10));
    }

    [Fact]
    public void Heartbeats_while_moving_but_not_when_idle()
    {
        var sender = new MovementSender();
        sender.MarkSent(Running(0), 0);
        // On the dead-reckoned path: nothing to send until the heartbeat.
        Assert.False(sender.ShouldSend(Running(GameConstants.RunSpeed * 0.3f), 300));
        Assert.True(sender.ShouldSend(Running(GameConstants.RunSpeed * 0.5f), MovementSender.HeartbeatMs));

        sender.MarkSent(Idle, 0);
        Assert.False(sender.ShouldSend(Idle, 5000));
    }

    [Fact]
    public void Sends_when_position_drifts_from_prediction()
    {
        var sender = new MovementSender();
        sender.MarkSent(Running(0), 0);
        var blocked = Running(0); // e.g. stuck against a wall while still pressing forward
        Assert.True(sender.ShouldSend(blocked, 200));
    }

    [Fact]
    public void Throttles_mouse_turning()
    {
        var sender = new MovementSender();
        sender.MarkSent(Idle, 0);
        var turned = MovementState.Idle(Vec3.Zero, 0.5f);
        Assert.False(sender.ShouldSend(turned, 50));
        Assert.True(sender.ShouldSend(turned, MovementSender.MinIntervalMs));
    }
}

public class ItemComparisonTests
{
    private static ItemInfo Item(InventoryType type, params (StatType Stat, int Value)[] stats)
    {
        var item = new ItemInfo { Name = type.ToString(), InventoryType = type };
        foreach (var (stat, value) in stats) item.Stats.Add(new ItemStat { Stat = stat, Value = value });
        return item;
    }

    private static ItemInfo Weapon(InventoryType type, int min, int max, int speedMs) =>
        new() { Name = "Weapon", InventoryType = type, MinDamage = min, MaxDamage = max, SpeedMs = speedMs };

    [Fact]
    public void Compares_with_the_worn_item_in_the_same_slot()
    {
        var worn = Item(InventoryType.Chest, (StatType.Armor, 40), (StatType.Stamina, 2), (StatType.Strength, 1));
        var found = Item(InventoryType.Chest, (StatType.Armor, 55), (StatType.Stamina, 1), (StatType.Agility, 3));
        var equipped = new Dictionary<EquipSlot, ItemInfo> { [EquipSlot.Chest] = worn };
        var replaced = ItemComparison.Replaced(found, slot => equipped.GetValueOrDefault(slot));
        Assert.Equal(worn, Assert.Single(replaced));

        var changes = ItemComparison.Changes(found, replaced).Select(c => (c.Stat, c.Delta)).ToList();
        // Armor first, then the stats in order; Stamina and Strength go down.
        Assert.Equal(new (StatType?, float)[] { (StatType.Armor, 15), (StatType.Strength, -1), (StatType.Agility, 3), (StatType.Stamina, -1) }, changes);

        // Nothing worn there: nothing to compare with.
        Assert.Empty(ItemComparison.Replaced(Item(InventoryType.Legs), slot => equipped.GetValueOrDefault(slot)));
    }

    [Fact]
    public void Two_handed_weapons_replace_both_hands()
    {
        var sword = Weapon(InventoryType.MainHand, 4, 8, 2000);   // 3 damage per second
        var shield = Item(InventoryType.OffHand, (StatType.Armor, 30));
        var axe = Weapon(InventoryType.TwoHand, 15, 25, 3200);    // 6.25 damage per second
        var equipped = new Dictionary<EquipSlot, ItemInfo> { [EquipSlot.MainHand] = sword, [EquipSlot.OffHand] = shield };
        var replaced = ItemComparison.Replaced(axe, slot => equipped.GetValueOrDefault(slot));
        Assert.Equal(new[] { sword, shield }, replaced);

        var changes = ItemComparison.Changes(axe, replaced);
        Assert.Null(changes[0].Stat);
        Assert.Equal(3.25f, changes[0].Delta, 3);
        Assert.Equal((StatType.Armor, -30f), (changes[1].Stat!.Value, changes[1].Delta));

        // A shield next to a two-handed weapon takes the weapon's place.
        equipped = new Dictionary<EquipSlot, ItemInfo> { [EquipSlot.MainHand] = axe };
        Assert.Equal(axe, Assert.Single(ItemComparison.Replaced(shield, slot => equipped.GetValueOrDefault(slot))));
        Assert.Empty(ItemComparison.Replaced(new ItemInfo { InventoryType = InventoryType.Bag, BagSlots = 6 }, slot => equipped.GetValueOrDefault(slot)));
    }
}

public class ActionBarLayoutTests
{
    [Fact]
    public void New_spells_fill_empty_slots_and_moves_are_kept()
    {
        var layout = ActionBarLayout.Load(null);
        Assert.True(layout.AddNew(new uint[] { 1, 100, 103 }));
        Assert.Equal((1u, 100u, 103u, 0u), (layout[0], layout[1], layout[2], layout[3]));

        layout.Swap(0, 5);       // auto-attack to the sixth slot
        layout.Clear(2);         // Battle Shout off the bar
        var again = ActionBarLayout.Load(layout.Save());
        Assert.Equal((0u, 100u, 0u, 1u), (again[0], again[1], again[2], again[5]));

        // Learning Rend fills the first empty slot; Battle Shout stays off the bar.
        Assert.True(again.AddNew(new uint[] { 1, 100, 103, 101 }));
        Assert.Equal((101u, 0u), (again[0], again[2]));
        Assert.False(again.AddNew(new uint[] { 1, 100, 103, 101 }));

        again.Set(2, 103);       // dragged back from the spellbook
        Assert.Equal(103u, ActionBarLayout.Load(again.Save())[2]);
    }

    [Fact]
    public void Items_share_the_slots_with_spells()
    {
        var layout = ActionBarLayout.Load(null);
        layout.AddNew(new uint[] { 1, 100 });
        layout.SetItem(2, 1501);     // a healing draught from the bags
        layout.SetItem(1, 1502);     // replaces Heroic Strike
        Assert.Equal((0u, 1502u), (layout[1], layout.ItemAt(1)));
        Assert.Equal((0u, 1501u), (layout[2], layout.ItemAt(2)));

        // Saved and loaded; the old twelve-slot text still loads into the bottom row.
        var again = ActionBarLayout.Load(layout.Save());
        Assert.Equal((1u, 1502u, 1501u), (again[0], again.ItemAt(1), again.ItemAt(2)));
        Assert.Equal(1u, ActionBarLayout.Load("1,100,103|1,100,103")[0]);
        Assert.Equal(24, ActionBarLayout.SlotCount);

        // A new spell skips slots holding items; swapping moves items too; setting a spell clears the item.
        Assert.True(again.AddNew(new uint[] { 1, 100, 101 }));
        Assert.Equal(101u, again[3]);
        again.Swap(2, 20);
        Assert.Equal((0u, 1501u), (again.ItemAt(2), again.ItemAt(20)));
        again.Set(20, 103);
        Assert.Equal((103u, 0u), (again[20], again.ItemAt(20)));
        again.Clear(1);
        Assert.Equal((0u, 0u), (again[1], again.ItemAt(1)));
    }

    [Fact]
    public void Broken_text_loads_as_an_empty_layout()
    {
        var layout = ActionBarLayout.Load("x,y|z");
        Assert.True(layout.AddNew(new uint[] { 1 }));
        Assert.Equal(1u, layout[0]);
    }
}

public class HudLayoutTests
{
    private const float W = 1920, H = 1080;

    [Fact]
    public void A_frame_keeps_its_distance_to_the_edge_or_middle_it_is_nearest()
    {
        // Top left (the player frame): distances from the left and top edges.
        var p = HudLayout.Place(18, 18, 300, 76, W, H, 1f);
        Assert.Equal(new HudPlacement(HudAnchor.Start, 18, HudAnchor.Start, 18, 1f), p);

        // Bottom right (the menu buttons): distances from the right and bottom edges, to the frame's own edges.
        p = HudLayout.Place(1600, 1018, 300, 44, W, H, 1f);
        Assert.Equal((HudAnchor.End, 20f, HudAnchor.End, 18f), (p.AnchorX, p.X, p.AnchorY, p.Y));

        // Centered at the bottom (the action bar): from the middle line to the frame's middle.
        p = HudLayout.Place(570 + 40, 900, 780, 160, W, H, 0.8f);
        Assert.Equal((HudAnchor.Center, 40f, HudAnchor.End, 20f, 0.8f), (p.AnchorX, p.X, p.AnchorY, p.Y, p.Scale));

        // The same placement on a wider window keeps the frame at the bottom, 40 px right of the middle.
        Assert.Equal(1280f - 390f + 40f, HudLayout.Resolve(p.AnchorX, p.X, 780, 2560));
        Assert.Equal(1440f - 20f - 160f, HudLayout.Resolve(p.AnchorY, p.Y, 160, 1440));
        // And every anchor resolves back to where the frame was dropped.
        foreach (var (left, top) in new[] { (10f, 10f), (900f, 500f), (1700f, 1000f) })
        {
            var q = HudLayout.Place(left, top, 120, 40, W, H, 1f);
            Assert.Equal(left, HudLayout.Resolve(q.AnchorX, q.X, 120, W), 3);
            Assert.Equal(top, HudLayout.Resolve(q.AnchorY, q.Y, 40, H), 3);
        }
    }

    [Fact]
    public void Frames_stay_on_screen_and_snap_to_the_grid_and_the_middle()
    {
        // Saved on a big screen, shown on a small one: pulled back inside.
        var far = new HudPlacement(HudAnchor.Start, 1800, HudAnchor.End, -50, 1f);
        var kept = HudLayout.Clamp(far, 300, 80, 1280, 720);
        Assert.Equal((980f, 0f), (kept.X, kept.Y));
        var centered = HudLayout.Clamp(new HudPlacement(HudAnchor.Center, -900, HudAnchor.Center, 0, 1f), 300, 80, 1280, 720);
        Assert.Equal(-490f, centered.X);

        var snapped = HudLayout.Snap(new HudPlacement(HudAnchor.Center, 9.5f, HudAnchor.Start, 101f, 1f), 4f, 12f);
        Assert.Equal((0f, 100f), (snapped.X, snapped.Y));
        Assert.Equal(16f, HudLayout.Snap(new HudPlacement(HudAnchor.Center, 15f, HudAnchor.Start, 0, 1f), 4f, 12f).X);
    }

    [Fact]
    public void Layouts_save_and_load_and_skip_what_they_cannot_read()
    {
        var layout = new HudLayout();
        layout.Set("petbar", new HudPlacement(HudAnchor.Center, -200.5f, HudAnchor.End, 180, 0.8f));
        layout.Set("player", new HudPlacement(HudAnchor.Start, 18, HudAnchor.Start, 18, 3f));   // clamped to 1.5
        Assert.Equal("petbar=c,-200.5,e,180,0.8;player=s,18,s,18,1.5", layout.Save());

        var again = HudLayout.Load(layout.Save());
        Assert.True(again.TryGet("petbar", out var bar));
        Assert.Equal(new HudPlacement(HudAnchor.Center, -200.5f, HudAnchor.End, 180, 0.8f), bar);
        Assert.True(again.Reset("player"));
        Assert.False(again.TryGet("player", out _));

        var broken = HudLayout.Load("chat=s,1,s,2,1;Bad Id=s,1,s,1,1;x=q,1,s,1,1;y=s,NaN,s,1,1;z=s,1;=s,1,s,1,1;garbage");
        Assert.Equal(new[] { "chat" }, broken.Ids);
        Assert.Throws<ArgumentException>(() => layout.Set("Chat!", default));
    }
}

public class DifficultyTests
{
    [Theory]
    [InlineData(10, 15, LevelDifficulty.VeryHard)]   // five or more above: red
    [InlineData(10, 20, LevelDifficulty.VeryHard)]
    [InlineData(10, 14, LevelDifficulty.Hard)]       // three or four above: orange
    [InlineData(10, 13, LevelDifficulty.Hard)]
    [InlineData(10, 12, LevelDifficulty.Even)]       // within two levels: yellow
    [InlineData(10, 10, LevelDifficulty.Even)]
    [InlineData(10, 8, LevelDifficulty.Even)]
    [InlineData(10, 7, LevelDifficulty.Easy)]        // lower, still worth experience: green
    [InlineData(10, 5, LevelDifficulty.Easy)]
    [InlineData(10, 4, LevelDifficulty.Trivial)]     // gray: 10 - 5 - 1 = 4 gives nothing
    [InlineData(1, 1, LevelDifficulty.Even)]
    [InlineData(5, 1, LevelDifficulty.Easy)]         // nothing is gray before level 6
    [InlineData(6, 1, LevelDifficulty.Trivial)]
    [InlineData(6, 2, LevelDifficulty.Easy)]
    public void Creatures_take_the_con_color_of_their_level(int playerLevel, int creatureLevel, LevelDifficulty expected) =>
        Assert.Equal(expected, Difficulty.OfCreature(creatureLevel, playerLevel));

    [Fact]
    public void Creatures_are_gray_exactly_when_the_server_gives_no_experience()
    {
        for (int player = 1; player <= 50; player++)
        {
            Assert.Equal(Madlands.Server.Combat.Experience.GrayLevel(player), Difficulty.GrayLevel(player));
            for (int creature = 1; creature <= player + 10; creature++)
            {
                bool noXp = Madlands.Server.Combat.Experience.ForKill(player, creature) == 0;
                bool gray = Difficulty.OfCreature(creature, player) == LevelDifficulty.Trivial;
                Assert.True(noXp == gray, $"player {player}, creature {creature}: no experience {noXp}, gray {gray}");
            }
        }
    }

    [Theory]
    [InlineData(10, 15, LevelDifficulty.VeryHard)]
    [InlineData(10, 13, LevelDifficulty.Hard)]
    [InlineData(10, 8, LevelDifficulty.Even)]
    [InlineData(10, 5, LevelDifficulty.Easy)]        // five below still gives full quest experience
    [InlineData(10, 4, LevelDifficulty.Trivial)]     // six below: the experience falls off
    public void Quests_share_the_thresholds_but_turn_gray_when_their_experience_falls_off(int playerLevel, int questLevel, LevelDifficulty expected) =>
        Assert.Equal(expected, Difficulty.OfQuest(questLevel, playerLevel));
}

public class ChatCommandTests
{
    [Theory]
    [InlineData("/s Hello", ChatChannel.Say, "", "Hello")]
    [InlineData("/say Hello", ChatChannel.Say, "", "Hello")]
    [InlineData("/y Help!", ChatChannel.Yell, "", "Help!")]
    [InlineData("/SHOUT Help!", ChatChannel.Yell, "", "Help!")]
    [InlineData("/e waves.", ChatChannel.Emote, "", "waves.")]
    [InlineData("/me waves.", ChatChannel.Emote, "", "waves.")]
    [InlineData("/1 LFG Gloomjaw", ChatChannel.General, "", "LFG Gloomjaw")]
    [InlineData("/w Dave  Meet me at the inn. ", ChatChannel.Whisper, "Dave", "Meet me at the inn.")]
    [InlineData("/tell dave hi", ChatChannel.Whisper, "dave", "hi")]
    [InlineData(".tele 10 20", ChatChannel.Say, "", ".tele 10 20")]
    [InlineData("  plain words  ", ChatChannel.Say, "", "plain words")]
    public void Slash_commands_pick_the_channel(string typed, ChatChannel channel, string target, string text)
    {
        var line = ChatCommands.Parse(typed);
        Assert.Equal(ChatLineKind.Send, line.Kind);
        Assert.Equal((channel, target, text), (line.Channel, line.Target, line.Text));
    }

    [Fact]
    public void A_line_without_a_command_goes_to_the_current_channel()
    {
        var yell = ChatCommands.Parse("Over here!", ChatChannel.Yell);
        Assert.Equal((ChatChannel.Yell, "Over here!"), (yell.Channel, yell.Text));
        var whisper = ChatCommands.Parse("still there?", ChatChannel.Whisper, "Dave");
        Assert.Equal((ChatChannel.Whisper, "Dave"), (whisper.Channel, whisper.Target));
        // A whisper with no one to whisper to, or a channel no one types on, falls back to say.
        Assert.Equal(ChatChannel.Say, ChatCommands.Parse("hm", ChatChannel.Whisper, "").Channel);
        Assert.Equal(ChatChannel.Say, ChatCommands.Parse("hm", ChatChannel.System).Channel);
        // GM commands are said whatever the channel.
        var command = ChatCommands.Parse(".level 5", ChatChannel.Whisper, "Dave");
        Assert.Equal((ChatChannel.Say, "", ".level 5"), (command.Channel, command.Target, command.Text));
    }

    [Fact]
    public void Reply_whispers_the_last_whisperer()
    {
        var reply = ChatCommands.Parse("/r On my way.", replyTarget: "Alice");
        Assert.Equal((ChatLineKind.Send, ChatChannel.Whisper, "Alice", "On my way."), (reply.Kind, reply.Channel, reply.Target, reply.Text));
        Assert.Equal(ChatLineKind.NoReplyTarget, ChatCommands.Parse("/r hello?").Kind);
    }

    [Fact]
    public void Commands_without_a_message_only_switch_the_channel()
    {
        var yell = ChatCommands.Parse("/y");
        Assert.Equal((ChatLineKind.Switch, ChatChannel.Yell), (yell.Kind, yell.Channel));
        var whisper = ChatCommands.Parse("/w Dave");
        Assert.Equal((ChatLineKind.Switch, ChatChannel.Whisper, "Dave"), (whisper.Kind, whisper.Channel, whisper.Target));
        Assert.Equal(ChatLineKind.MissingTarget, ChatCommands.Parse("/w").Kind);
        Assert.Equal(ChatLineKind.Help, ChatCommands.Parse("/help").Kind);
        var unknown = ChatCommands.Parse("/dance now");
        Assert.Equal((ChatLineKind.UnknownCommand, "dance"), (unknown.Kind, unknown.Command));
        Assert.Equal(ChatLineKind.None, ChatCommands.Parse("   ").Kind);
    }

    [Theory]
    [InlineData("/y ", true, ChatChannel.Yell, "", "")]
    [InlineData("/1 ", true, ChatChannel.General, "", "")]
    [InlineData("/w Dave ", true, ChatChannel.Whisper, "Dave", "")]
    [InlineData("/r ", true, ChatChannel.Whisper, "Alice", "")]
    [InlineData("/y pasted line", true, ChatChannel.Yell, "", "pasted line")]
    [InlineData("/y", false, ChatChannel.Say, "", "")]
    [InlineData("/w Dave", false, ChatChannel.Say, "", "")]
    [InlineData("/w ", false, ChatChannel.Say, "", "")]
    [InlineData("/dance ", false, ChatChannel.Say, "", "")]
    [InlineData("hello ", false, ChatChannel.Say, "", "")]
    public void Typing_a_complete_channel_command_switches_the_input(string typed, bool switches, ChatChannel channel, string target, string rest)
    {
        Assert.Equal(switches, ChatCommands.TryParseSwitch(typed, "Alice", out var c, out var t, out var r));
        if (switches) Assert.Equal((channel, target, rest), (c, t, r));
    }

    [Theory]
    [InlineData("/invite Bob", GroupAction.Invite, "Bob")]
    [InlineData("/inv", GroupAction.Invite, "")]
    [InlineData("/kick Carol", GroupAction.Kick, "Carol")]
    [InlineData("/uninvite Carol", GroupAction.Kick, "Carol")]
    [InlineData("/promote bob", GroupAction.Promote, "bob")]
    [InlineData("/leave", GroupAction.Leave, "")]
    [InlineData("/leaveparty", GroupAction.Leave, "")]
    public void Group_commands_name_the_player_or_leave_it_to_the_target(string typed, GroupAction action, string name)
    {
        var line = ChatCommands.Parse(typed);
        Assert.Equal((ChatLineKind.Group, action, name), (line.Kind, line.GroupAction, line.Target));
    }

    [Fact]
    public void Party_lines_go_to_the_group_and_stick()
    {
        var line = ChatCommands.Parse("/p pull the next one");
        Assert.Equal((ChatLineKind.Send, ChatChannel.Party, "pull the next one"), (line.Kind, line.Channel, line.Text));
        Assert.Equal(ChatChannel.Party, ChatCommands.Parse("on my way", ChatChannel.Party).Channel);
        Assert.True(ChatCommands.TryParseSwitch("/p ", null, out var channel, out _, out _));
        Assert.Equal(ChatChannel.Party, channel);
        Assert.True(ChatCommands.IsSticky(ChatChannel.Party));
    }

    [Fact]
    public void Say_yell_general_and_whispers_stick_but_emotes_do_not()
    {
        Assert.True(ChatCommands.IsSticky(ChatChannel.Yell));
        Assert.True(ChatCommands.IsSticky(ChatChannel.Whisper));
        Assert.False(ChatCommands.IsSticky(ChatChannel.Emote));
    }
}
