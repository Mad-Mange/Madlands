using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Movement;
using Madlands.Shared.Net;

namespace Madlands.Server.Tests;

public class ProtocolTests
{
    private static readonly MovementState SampleState = new(
        new Vec3(12.5f, 3.25f, -40f), 1.5f, new Vec3(7f, 2f, 0f), MovementFlags.Forward | MovementFlags.Airborne);

    internal static T Roundtrip<T>(T message) where T : IMessage, new()
    {
        var writer = new PacketWriter(8);
        Packet.Encode(writer, message);
        var reader = new PacketReader(writer.AsSpan());
        Assert.Equal(message.Opcode, Packet.ReadOpcode(ref reader));
        var copy = new T();
        copy.Read(ref reader);
        Assert.Equal(0, reader.Remaining);
        return copy;
    }

    [Fact]
    public void Primitives_roundtrip()
    {
        var w = new PacketWriter(4); // forces growth
        w.WriteByte(250);
        w.WriteBool(true);
        w.WriteUShort(65000);
        w.WriteShort(-1234);
        w.WriteUInt(4_000_000_000);
        w.WriteInt(-5);
        w.WriteULong(ulong.MaxValue - 1);
        w.WriteLong(long.MinValue + 7);
        w.WriteFloat(-0.125f);
        w.WriteVec3(new Vec3(1, 2, 3));
        w.WriteGuid(EntityGuid.Create(EntityType.Creature, 99));
        w.WriteString("Räksmörgås ⚔"); // deliberate non-ASCII test data (multi-byte UTF-8)
        w.WriteString(null!);

        var r = new PacketReader(w.AsSpan());
        Assert.Equal(250, r.ReadByte());
        Assert.True(r.ReadBool());
        Assert.Equal(65000, r.ReadUShort());
        Assert.Equal(-1234, r.ReadShort());
        Assert.Equal(4_000_000_000u, r.ReadUInt());
        Assert.Equal(-5, r.ReadInt());
        Assert.Equal(ulong.MaxValue - 1, r.ReadULong());
        Assert.Equal(long.MinValue + 7, r.ReadLong());
        Assert.Equal(-0.125f, r.ReadFloat());
        Assert.Equal(new Vec3(1, 2, 3), r.ReadVec3());
        Assert.Equal(EntityGuid.Create(EntityType.Creature, 99), r.ReadGuid());
        Assert.Equal("Räksmörgås ⚔", r.ReadString());
        Assert.Equal("", r.ReadString());
        Assert.Equal(0, r.Remaining);
    }

    [Fact]
    public void Truncated_packet_throws_PacketException()
    {
        var w = new PacketWriter();
        w.WriteUShort((ushort)Opcode.Ping);
        w.WriteInt(1); // Ping expects a long
        Assert.Throws<PacketException>(() =>
        {
            var r = new PacketReader(w.AsSpan());
            Packet.ReadOpcode(ref r);
            new Ping().Read(ref r);
        });
    }

    [Fact]
    public void Oversized_string_is_rejected()
    {
        var w = new PacketWriter();
        w.WriteString(new string('x', 100));
        Assert.Throws<PacketException>(() =>
        {
            var r = new PacketReader(w.AsSpan());
            r.ReadString(maxBytes: 64);
        });
    }

    [Fact]
    public void EntityMoves_with_lying_count_is_rejected()
    {
        var w = new PacketWriter();
        w.WriteLong(1000);
        w.WriteUShort(500); // claims 500 entries, has none
        Assert.Throws<PacketException>(() =>
        {
            var r = new PacketReader(w.AsSpan());
            new EntityMoves().Read(ref r);
        });
    }

    [Fact]
    public void Hello_roundtrips()
    {
        var copy = Roundtrip(new Hello { ProtocolVersion = 7, SessionToken = "abc-123_XYZ", CharacterId = 42 });
        Assert.Equal(7, copy.ProtocolVersion);
        Assert.Equal("abc-123_XYZ", copy.SessionToken);
        Assert.Equal(42UL, copy.CharacterId);
    }

    [Fact]
    public void Account_requests_roundtrip()
    {
        var register = Roundtrip(new RegisterRequest { Username = "åsa", Password = "hunter22!" });
        Assert.Equal(("åsa", "hunter22!"), (register.Username, register.Password));
        var login = Roundtrip(new LoginRequest { Username = "bob", Password = "secret-pw" });
        Assert.Equal(("bob", "secret-pw"), (login.Username, login.Password));
        Roundtrip(new CharacterListRequest());
        var create = Roundtrip(new CreateCharacterRequest { Name = "Alice", Race = 2, Class = 3 });
        Assert.Equal(("Alice", (byte)2, (byte)3), (create.Name, create.Race, create.Class));
        Assert.Equal(99UL, Roundtrip(new DeleteCharacterRequest { CharacterId = 99 }).CharacterId);
        Roundtrip(new LogoutRequest());
    }

    [Fact]
    public void Account_responses_roundtrip()
    {
        var auth = Roundtrip(new AuthResponse
        {
            Result = ApiResultCode.Ok, Message = "", SessionToken = "tok", RealmName = "Realm", RealmHost = "10.0.0.1", RealmPort = 7777,
        });
        Assert.Equal(("tok", "Realm", "10.0.0.1", (ushort)7777), (auth.SessionToken, auth.RealmName, auth.RealmHost, auth.RealmPort));
        Assert.True(auth.Ok);

        var character = new CharacterSummary { Id = 5, Name = "Alice", Race = 1, Class = 2, Level = 3, MapId = 1 };
        var list = new CharacterListResponse { Result = ApiResultCode.Ok, Message = "", MaxCharacters = 10 };
        list.Characters.Add(character);
        list.Races.Add(new NamedOption(1, "Brightvale Human"));
        list.Classes.Add(new NamedOption(2, "Shardmage"));
        var listCopy = Roundtrip(list);
        Assert.Equal(10, listCopy.MaxCharacters);
        Assert.Equal(character, listCopy.Characters.Single());
        Assert.Equal("Brightvale Human", listCopy.Races.Single().Name);
        Assert.Equal(2, listCopy.Classes.Single().Id);

        var created = Roundtrip(new CreateCharacterResponse { Result = ApiResultCode.Ok, Message = "", Character = character });
        Assert.Equal(character, created.Character);

        var error = Roundtrip(new ApiResult { Result = ApiResultCode.NameTaken, Message = "taken" });
        Assert.Equal((ApiResultCode.NameTaken, "taken"), (error.Result, error.Message));
        Assert.False(error.Ok);
    }

    [Fact]
    public void MoveUpdate_roundtrips()
    {
        var copy = Roundtrip(new MoveUpdate { CorrectionAck = 3, ClientTimeMs = 123456789, State = SampleState });
        Assert.Equal(3, copy.CorrectionAck);
        Assert.Equal(123456789, copy.ClientTimeMs);
        Assert.Equal(SampleState, copy.State);
    }

    [Fact]
    public void Ping_and_Pong_roundtrip()
    {
        Assert.Equal(42, Roundtrip(new Ping { ClientTimeMs = 42 }).ClientTimeMs);
        var pong = Roundtrip(new Pong { ClientTimeMs = 1, ServerTimeMs = 2 });
        Assert.Equal((1, 2), (pong.ClientTimeMs, pong.ServerTimeMs));
    }

    [Fact]
    public void Welcome_roundtrips()
    {
        var guid = EntityGuid.Create(EntityType.Player, 5);
        var welcome = new Welcome { PlayerGuid = guid, Name = "Alice", ServerTimeMs = 99, MapId = 2, InstanceId = 3, DisplayId = 7, Spawn = SampleState };
        welcome.Self.CopyFrom(CombatProtocolTests.SampleValues);
        var copy = Roundtrip(welcome);
        Assert.Equal(guid, copy.PlayerGuid);
        Assert.Equal("Alice", copy.Name);
        Assert.True(copy.Self.ValueEquals(CombatProtocolTests.SampleValues));
        Assert.Equal(99, copy.ServerTimeMs);
        Assert.Equal(2, copy.MapId);
        Assert.Equal(3u, copy.InstanceId);
        Assert.Equal(7u, copy.DisplayId);
        Assert.Equal(SampleState, copy.Spawn);
    }

    [Fact]
    public void Rejected_roundtrips()
    {
        var copy = Roundtrip(new Rejected { Reason = RejectReason.ProtocolMismatch, Message = "update" });
        Assert.Equal(RejectReason.ProtocolMismatch, copy.Reason);
        Assert.Equal("update", copy.Message);
    }

    [Fact]
    public void EntitySpawn_and_Despawn_roundtrip()
    {
        var guid = EntityGuid.Create(EntityType.Creature, 77);
        var message = new EntitySpawn { Guid = guid, Name = "Wolf", DisplayId = 12, StateServerTimeMs = 555, State = SampleState };
        message.Unit.CopyFrom(CombatProtocolTests.SampleValues);
        var spawn = Roundtrip(message);
        Assert.True(spawn.Unit.ValueEquals(CombatProtocolTests.SampleValues));
        Assert.Equal(guid, spawn.Guid);
        Assert.Equal("Wolf", spawn.Name);
        Assert.Equal(12u, spawn.DisplayId);
        Assert.Equal(555, spawn.StateServerTimeMs);
        Assert.Equal(SampleState, spawn.State);
        Assert.Equal(guid, Roundtrip(new EntityDespawn { Guid = guid }).Guid);

        // Non-unit entities carry no unit values; gatherable objects carry the item they give.
        var objectGuid = EntityGuid.Create(EntityType.GameObject, 3);
        var mushrooms = Roundtrip(new EntitySpawn { Guid = objectGuid, Name = "Glowcap Mushrooms", DisplayId = 1, State = SampleState, ObjectItem = 3009 });
        Assert.Equal((objectGuid, "Glowcap Mushrooms", 3009u), (mushrooms.Guid, mushrooms.Name, mushrooms.ObjectItem));
    }

    [Fact]
    public void EntityMoves_roundtrips_and_respects_mtu()
    {
        var msg = new EntityMoves { ServerTimeMs = 10_000 };
        for (int i = 0; i < 3; i++)
            msg.Entries.Add(new EntityMoveEntry { Guid = EntityGuid.Create(EntityType.Player, (ulong)i + 1), AgeMs = (ushort)(i * 10), State = SampleState });
        var copy = Roundtrip(msg);
        Assert.Equal(10_000, copy.ServerTimeMs);
        Assert.Equal(msg.Entries.Select(e => (e.Guid, e.AgeMs, e.State.Quantized())), copy.Entries.Select(e => (e.Guid, e.AgeMs, e.State)));

        int max = EntityMoves.MaxEntriesFor(1200);
        Assert.True(EntityMoves.HeaderSize + max * EntityMoveEntry.MaxWireSize <= 1200);
        Assert.True(EntityMoves.HeaderSize + (max + 1) * EntityMoveEntry.MaxWireSize > 1200);

        // A full packet of the largest possible guids still fits.
        var full = new EntityMoves();
        for (int i = 0; i < max; i++)
            full.Entries.Add(new EntityMoveEntry { Guid = EntityGuid.Create(EntityType.Creature, EntityGuid.CounterMask - (ulong)i), State = SampleState });
        var w = new PacketWriter();
        Packet.Encode(w, full);
        Assert.True(w.Length <= 1200);
    }

    [Fact]
    public void Compact_movement_is_close_and_small()
    {
        var states = new[]
        {
            SampleState,
            new MovementState(new Vec3(-8191.99f, 812.5f, 8191.99f), -3.1f, new Vec3(-70f, -54f, 70f), MovementFlags.Backward | MovementFlags.Walking),
            MovementState.Idle(new Vec3(0.001f, -0.001f, 123.4567f), 6.2f),
        };
        foreach (var state in states)
        {
            var q = state.Quantized();
            Assert.True(Vec3.Distance(q.Position, state.Position) < 0.002f, $"position {q.Position} vs {state.Position}");
            Assert.True(MathF.Abs(MathUtil.WrapAngle(q.Yaw - state.Yaw)) < 0.0002f);
            Assert.True(Vec3.Distance(q.Velocity, state.Velocity) < 0.004f);
            Assert.Equal(state.Flags, q.Flags);
        }
        var writer = new PacketWriter();
        SampleState.WriteCompact(writer);
        Assert.Equal(MovementState.CompactWireSize, writer.Length);
        // Every flag others need fits the compact form's byte; sprinting stays between client and server.
        foreach (MovementFlags flag in Enum.GetValues(typeof(MovementFlags)))
            Assert.True((uint)flag <= byte.MaxValue || flag == MovementFlags.Sprinting, flag.ToString());
        var sprinting = SampleState;
        sprinting.Flags |= MovementFlags.Sprinting;
        Assert.Equal(SampleState.Flags, sprinting.Quantized().Flags);
    }

    [Fact]
    public void Packed_numbers_roundtrip()
    {
        var w = new PacketWriter(4);
        foreach (int v in new[] { 0, 1, -1, 8388607, -8388608, 4_194_304, -123_456 }) w.WriteInt24(v);
        w.WriteInt24(int.MaxValue); // clamped
        foreach (ulong v in new[] { 0UL, 127UL, 128UL, 300UL, EntityGuid.CounterMask, ulong.MaxValue }) w.WriteVarULong(v);
        var guids = new[] { EntityGuid.Create(EntityType.Player, 5), EntityGuid.Create(EntityType.Creature, 100_000), EntityGuid.Create(EntityType.Item, EntityGuid.CounterMask) };
        foreach (var g in guids) w.WritePackedGuid(g);

        var r = new PacketReader(w.AsSpan());
        foreach (int v in new[] { 0, 1, -1, 8388607, -8388608, 4_194_304, -123_456 }) Assert.Equal(v, r.ReadInt24());
        Assert.Equal(8388607, r.ReadInt24());
        foreach (ulong v in new[] { 0UL, 127UL, 128UL, 300UL, EntityGuid.CounterMask, ulong.MaxValue }) Assert.Equal(v, r.ReadVarULong());
        foreach (var g in guids) Assert.Equal(g, r.ReadPackedGuid());
        Assert.Equal(0, r.Remaining);

        var small = new PacketWriter();
        small.WritePackedGuid(EntityGuid.Create(EntityType.Player, 42));
        Assert.Equal(2, small.Length);
    }

    [Fact]
    public void Overlong_numbers_are_rejected()
    {
        var w = new PacketWriter();
        for (int i = 0; i < 11; i++) w.WriteByte(0xFF);
        var bytes = w.ToArray();
        Assert.Throws<PacketException>(() =>
        {
            var r = new PacketReader(bytes);
            r.ReadVarULong();
        });
        var guid = new PacketWriter();
        guid.WriteByte((byte)EntityType.Player);
        guid.WriteVarULong(EntityGuid.CounterMask + 1);
        var guidBytes = guid.ToArray();
        Assert.Throws<PacketException>(() =>
        {
            var r = new PacketReader(guidBytes);
            r.ReadPackedGuid();
        });
    }

    [Fact]
    public void MoveCorrection_roundtrips()
    {
        var copy = Roundtrip(new MoveCorrection { CorrectionId = 9, State = SampleState });
        Assert.Equal(9, copy.CorrectionId);
        Assert.Equal(SampleState, copy.State);
    }

    [Fact]
    public void EntityGuid_packs_type_and_counter()
    {
        var guid = EntityGuid.Create(EntityType.Item, 123456789);
        Assert.Equal(EntityType.Item, guid.Type);
        Assert.Equal(123456789UL, guid.Counter);
        Assert.Throws<ArgumentOutOfRangeException>(() => EntityGuid.Create(EntityType.Player, EntityGuid.CounterMask + 1));
    }

    [Fact]
    public void Biomes_and_discoveries_roundtrip()
    {
        var data = new GameData();
        var marsh = new BiomeInfo { Id = "rotwood_marsh", Name = "Rotwood Marsh", Description = "Räksmörgås in the reeds.", MinLevel = 10, MaxLevel = 20, Live = true, Next = "amberfall_highlands" };
        marsh.MapIds.Add(2);
        marsh.Hubs.Add(new BiomeHubInfo { Name = "Reedwatch", MapId = 2, X = -150, Z = -50 });
        marsh.Links.Add(new TravelLinkInfo { Id = "rotwood_west", Name = "The Causeway", MapId = 2, X = -352, Z = -20, Radius = 7, ToBiome = "greenwood_valley", Open = true });
        marsh.Links.Add(new TravelLinkInfo { Id = "rotwood_east", Name = "Amberfall Road", MapId = 2, X = 360, Z = 40, Radius = 6, ToBiome = "amberfall_highlands", Open = false });
        data.Biomes.Add(marsh);
        data.Biomes.Add(new BiomeInfo { Id = "shattered_realm", Name = "The Shattered Realm", MinLevel = 90, MaxLevel = 100 });
        var copy = Roundtrip(data);
        Assert.Equal(2, copy.Biomes.Count);
        var b = copy.Biomes[0];
        Assert.Equal(("rotwood_marsh", "Rotwood Marsh", "Räksmörgås in the reeds.", (byte)10, (byte)20, true, "amberfall_highlands"),
            (b.Id, b.Name, b.Description, b.MinLevel, b.MaxLevel, b.Live, b.Next));
        Assert.True(b.HasMap(2));
        Assert.Equal(("Reedwatch", (ushort)2, -150f, -50f), (b.Hubs[0].Name, b.Hubs[0].MapId, b.Hubs[0].X, b.Hubs[0].Z));
        Assert.Equal(("rotwood_east", 360f, 6f, "amberfall_highlands", false), (b.Links[1].Id, b.Links[1].X, b.Links[1].Radius, b.Links[1].ToBiome, b.Links[1].Open));
        Assert.True(b.Links[0].Open);
        Assert.False(copy.Biomes[1].Live);
        Assert.Empty(copy.Biomes[1].MapIds);

        var discoveries = new Discoveries { NewBiome = "rotwood_marsh" };
        discoveries.Biomes.AddRange(new[] { "greenwood_valley", "rotwood_marsh" });
        var read = Roundtrip(discoveries);
        Assert.Equal(new[] { "greenwood_valley", "rotwood_marsh" }, read.Biomes);
        Assert.Equal("rotwood_marsh", read.NewBiome);
    }

    [Fact]
    public void Pet_messages_roundtrip_and_units_carry_their_owner()
    {
        var command = Roundtrip(new PetCommand { Action = PetAction.Cast, Target = EntityGuid.Create(EntityType.Creature, 12), SpellId = 920 });
        Assert.Equal(PetAction.Cast, command.Action);
        Assert.Equal(EntityGuid.Create(EntityType.Creature, 12), command.Target);
        Assert.Equal(920u, command.SpellId);

        var state = new PetState
        {
            Pet = EntityGuid.Create(EntityType.Creature, 99), CreatureId = 40, SummonSpellId = 401,
            Order = PetOrder.Stay, Reaction = PetReaction.Aggressive,
        };
        state.Abilities.Add(new PetAbilityState { SpellId = 920, Autocast = true, CooldownMs = 0 });
        state.Abilities.Add(new PetAbilityState { SpellId = 921, Autocast = false, CooldownMs = 4500 });
        var copy = Roundtrip(state);
        Assert.True(copy.HasPet);
        Assert.Equal(state.Pet, copy.Pet);
        Assert.Equal(40, copy.CreatureId);
        Assert.Equal(401u, copy.SummonSpellId);
        Assert.Equal(PetOrder.Stay, copy.Order);
        Assert.Equal(PetReaction.Aggressive, copy.Reaction);
        Assert.Equal(2, copy.Abilities.Count);
        Assert.Equal((921u, false, 4500), (copy.Abilities[1].SpellId, copy.Abilities[1].Autocast, copy.Abilities[1].CooldownMs));
        Assert.False(Roundtrip(new PetState()).HasPet);

        var values = new UnitValues { Owner = EntityGuid.Create(EntityType.Player, 7) };
        var writer = new PacketWriter(8);
        values.Write(writer, UnitFieldMask.Owner);
        var reader = new PacketReader(writer.AsSpan());
        var read = new UnitValues();
        read.Read(ref reader, UnitFieldMask.Owner);
        Assert.Equal(values.Owner, read.Owner);
        Assert.True((UnitFieldMask.All & UnitFieldMask.Owner) != 0);
    }

    [Fact]
    public void Pet_command_rejects_unknown_actions()
    {
        var writer = new PacketWriter(8);
        Packet.Encode(writer, new PetCommand { Action = (PetAction)200 });
        Assert.Throws<PacketException>(() =>
        {
            var reader = new PacketReader(writer.AsSpan());
            Packet.ReadOpcode(ref reader);
            new PetCommand().Read(ref reader);
        });
    }

    [Fact]
    public void Gm_messages_roundtrip()
    {
        var command = new GmCommand { RequestId = 77, CommandId = GmCommands.AddItem };
        command.Args.Add(new KeyValuePair<string, string>("item", "1020"));
        command.Args.Add(new KeyValuePair<string, string>("count", "3"));
        var commandCopy = Roundtrip(command);
        Assert.Equal(77u, commandCopy.RequestId);
        Assert.Equal(GmCommands.AddItem, commandCopy.CommandId);
        Assert.Equal(command.Args, commandCopy.Args);

        var result = new GmCommandResult { RequestId = 77, CommandId = GmCommands.AddItem, Code = GmResultCode.Partial, Message = "Added 2 of 3." };
        result.Data.Add(new KeyValuePair<string, string>("added", "2"));
        var resultCopy = Roundtrip(result);
        Assert.Equal(GmResultCode.Partial, resultCopy.Code);
        Assert.True(resultCopy.Ok);
        Assert.Equal("Added 2 of 3.", resultCopy.Message);
        Assert.Equal(result.Data, resultCopy.Data);

        var status = Roundtrip(new GmStatus { GmLevel = 3, Overrides = GmOverrides.GodMode | GmOverrides.NoCooldowns, SpeedPercent = 250, DamagePercent = 0, DebugSpawns = 4 });
        Assert.Equal((byte)3, status.GmLevel);
        Assert.Equal(GmOverrides.GodMode | GmOverrides.NoCooldowns, status.Overrides);
        Assert.Equal((ushort)250, status.SpeedPercent);
        Assert.Equal((ushort)0, status.DamagePercent);
        Assert.Equal((ushort)4, status.DebugSpawns);

        var catalog = new GmCatalog { MapId = 1 };
        catalog.Creatures.Add(new GmCreatureEntry { Id = 15, Name = "Brannoc Ironvein", MinLevel = 10, MaxLevel = 10, Reaction = Reaction.Friendly });
        catalog.Destinations.Add(new GmDestination { Id = "npc:15", Name = "Brannoc Ironvein", Kind = GmDestinationKind.Npc, X = 159f, Z = 123f });
        var catalogCopy = Roundtrip(catalog);
        Assert.Equal(catalog.Creatures, catalogCopy.Creatures);
        Assert.Equal(catalog.Destinations, catalogCopy.Destinations);

        var geometry = new GmDebugGeometry { Kind = GmGeometryKind.NavMesh, Center = new Vec3(100f, 20f, -50f), Radius = 40f, Truncated = true };
        geometry.Points.Add(new Vec3(101.5f, 20.25f, -49f));
        geometry.Points.Add(new Vec3(70f, 18f, -80.0625f));
        var geometryCopy = Roundtrip(geometry);
        Assert.Equal(GmGeometryKind.NavMesh, geometryCopy.Kind);
        Assert.True(geometryCopy.Truncated);
        Assert.Equal(1, geometryCopy.SegmentCount);
        Assert.Equal(geometry.Points, geometryCopy.Points); // all on the 1/16 m grid
    }

    [Fact]
    public void Gm_command_rejects_too_many_arguments()
    {
        var command = new GmCommand { RequestId = 1, CommandId = GmCommands.HealFull };
        for (int i = 0; i <= GmCommands.MaxArgs; i++) command.Args.Add(new KeyValuePair<string, string>("k" + i, "v"));
        var writer = new PacketWriter();
        Packet.Encode(writer, command);
        var bytes = writer.ToArray();
        Assert.Throws<PacketException>(() =>
        {
            var r = new PacketReader(bytes);
            Packet.ReadOpcode(ref r);
            new GmCommand().Read(ref r);
        });
    }
}
