using System.Diagnostics;
using Madlands.Content;
using Madlands.Navigation;
using Madlands.Shared;
using Madlands.Shared.Terrain;
using Xunit.Abstractions;

namespace Madlands.Server.Tests;

public class NavigationTests
{
    private readonly ITestOutputHelper _output;

    public NavigationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    /// <summary>Axis-aligned box as 12 triangles (what the Unity exporter writes for a BoxCollider).</summary>
    internal static CollisionMesh Box(Vec3 min, Vec3 max)
    {
        var v = new List<float>();
        for (int i = 0; i < 8; i++)
        {
            v.Add((i & 1) == 0 ? min.X : max.X);
            v.Add((i & 2) == 0 ? min.Y : max.Y);
            v.Add((i & 4) == 0 ? min.Z : max.Z);
        }
        int[] quads = { 0, 1, 3, 2, 4, 6, 7, 5, 0, 4, 5, 1, 2, 3, 7, 6, 0, 2, 6, 4, 1, 5, 7, 3 };
        var tris = new List<int>();
        for (int q = 0; q < quads.Length; q += 4)
        {
            tris.AddRange(new[] { quads[q], quads[q + 1], quads[q + 2] });
            tris.AddRange(new[] { quads[q], quads[q + 2], quads[q + 3] });
        }
        return new CollisionMesh(v.ToArray(), tris.ToArray());
    }

    [Fact]
    public void Collision_mesh_file_roundtrip()
    {
        var box = Box(new Vec3(-1, 0, -2), new Vec3(1, 3, 2));
        using var stream = new MemoryStream();
        box.Write(stream);
        stream.Position = 0;
        var copy = CollisionMesh.Read(stream);
        Assert.Equal(box.Vertices, copy.Vertices);
        Assert.Equal(box.Indices, copy.Indices);
        Assert.Throws<InvalidDataException>(() => CollisionMesh.Read(new MemoryStream("MLHM"u8.ToArray())));
    }

    [Fact]
    public void Path_goes_around_a_wall()
    {
        var ground = HeightMap.CreateFlat(-30, -30, 1, 61, 61, 5f);
        // A wall 16 m wide across the straight line from (0, -10) to (0, 10).
        var wall = Box(new Vec3(-8, 4, -1), new Vec3(8, 9, 1));
        var nav = NavMesh.Build(ground, wall);
        _output.WriteLine($"{nav.TileCount} tiles, {nav.PolyCount} polys in {nav.BuildTime.TotalMilliseconds:0} ms");
        var query = nav.CreateQuery();

        var corners = new List<Vec3>();
        Assert.Equal(PathResult.Complete, query.FindPath(new Vec3(0, 5, -10), new Vec3(0, 5, 10), corners));
        Assert.True(corners.Count >= 3, "expected a detour around the wall");
        float length = 0;
        for (int i = 1; i < corners.Count; i++) length += Vec3.Distance(corners[i - 1], corners[i]);
        Assert.True(length > 25f, $"path length {length}");
        // No corner inside the wall (plus the agent radius).
        Assert.DoesNotContain(corners, c => MathF.Abs(c.X) < 8.4f && MathF.Abs(c.Z) < 1.4f);

        // The wall top (y = 9) is not walkable: the nearest navmesh point is on the ground beside it.
        if (query.TryGetNearest(new Vec3(0, 9, 0), out var nearWall)) Assert.True(nearWall.Y < 6f, $"walkable wall top at {nearWall}");
        Assert.True(query.TryRandomPointAround(new Vec3(0, 5, -10), 5f, new Random(1), out var random));
        Assert.True(Vec3.HorizontalDistance(random, new Vec3(0, 5, -10)) <= 5.5f);
    }

    [Fact]
    public void Line_of_sight_is_blocked_by_obstacles_and_terrain()
    {
        // A 10 m high ridge along x = 0, flat ground elsewhere.
        var ground = HeightMap.Create(-50, -50, 1, 101, 101, (x, z) => MathF.Abs(x) < 3 ? 10f : 0f);
        var pillar = Box(new Vec3(19, -1, -1), new Vec3(21, 6, 1));
        var world = new CollisionWorld(ground, pillar);

        Assert.True(world.HasLineOfSight(new Vec3(10, 1.5f, -20), new Vec3(10, 1.5f, 20)));
        Assert.False(world.HasLineOfSight(new Vec3(-10, 1.5f, 0), new Vec3(10, 1.5f, 0)), "ridge blocks");
        Assert.True(world.HasLineOfSight(new Vec3(-10, 12, 0), new Vec3(10, 12, 0)), "above the ridge");
        Assert.False(world.HasLineOfSight(new Vec3(15, 1.5f, 0), new Vec3(25, 1.5f, 0)), "pillar blocks");
        Assert.True(world.HasLineOfSight(new Vec3(15, 7, 0), new Vec3(25, 7, 0)), "over the pillar");
        Assert.True(world.Raycast(new Vec3(15, 1.5f, 0), new Vec3(25, 1.5f, 0), out float fraction));
        Assert.Equal(0.4f, fraction, 2);
        // Diagonal through several grid cells, and backwards.
        Assert.False(world.HasLineOfSight(new Vec3(30, 2, 10), new Vec3(10, 2, -10)));
        Assert.False(world.HasLineOfSight(new Vec3(10, 2, -10), new Vec3(30, 2, 10)));
    }

    [Fact]
    public void Repository_map_builds_a_navmesh()
    {
        var root = ContentPaths.FindContentRoot(AppContext.BaseDirectory)!;
        var map = ContentLoader.Load(root).Maps[1];
        var sw = Stopwatch.StartNew();
        var nav = NavMesh.Build(map.HeightMap, map.Collision);
        _output.WriteLine($"Map 1: {nav.TileCount} tiles, {nav.PolyCount} polys, {map.Collision.TriangleCount} obstacle triangles in {sw.ElapsedMilliseconds} ms");
        var query = nav.CreateQuery();
        Assert.True(query.TryGetNearest(map.SpawnPosition, out var nearest));
        Assert.True(Vec3.HorizontalDistance(nearest, map.SpawnPosition) < 1f);
        var corners = new List<Vec3>();
        Assert.Equal(PathResult.Complete, query.FindPath(map.SpawnPosition, map.SpawnPosition + new Vec3(60, 0, 60), corners));
        // Out through each of Mirewatch's three gates (village center (0, -140), palisade radius 50: HollowmereBuilder),
        // the short way: art hanging too low in a gate (a banner, a beam) closes it for creatures without anything else
        // noticing, and the path then goes round through another gate.
        foreach (var (x, z) in new[] { (0f, -80f), (60f, -140f), (-60f, -140f) })
        {
            var outside = new Vec3(x, map.HeightMap.GetHeight(x, z), z);
            Assert.True(query.TryGetNearest(outside, out var target), $"no navmesh at {outside}");
            Assert.True(PathResult.Complete == query.FindPath(map.SpawnPosition, target, corners), $"no path out of Mirewatch to {outside}");
            float length = 0f;
            var from = map.SpawnPosition;
            foreach (var corner in corners)
            {
                length += Vec3.HorizontalDistance(from, corner);
                from = corner;
            }
            Assert.True(length < Vec3.HorizontalDistance(map.SpawnPosition, target) * 1.3f + 5f, $"the way to {outside} goes round ({length:F0} m): is its gate closed?");
        }
    }

    /// <summary>
    /// Rotwood Marsh (map 2, docs/zones/rotwood.md, RotwoodBuilder): from where travellers arrive over the west pass, the
    /// causeway reaches Reedwatch through its gates, the three pools of "Something in the Water", the Leech Pools,
    /// Spider Hollow, the Drowned Grove, Mirecross over the troll bridge and the Sunken Coven, and for levels 13-20 the creek up
    /// to Pike's Landing, Fenhold, the Mudgut Wallows and Blackwater Fen (the abbey, the altar, the Shard Pool), along paths not much
    /// longer than the way as the crow flies would allow for a winding causeway. No foe stands in Reedwatch or in water
    /// deeper than half a meter, and the arrival is clear of the travel link back.
    /// </summary>
    [Fact]
    public void Rotwood_marsh_can_be_walked_from_the_west_pass_to_every_place()
    {
        var root = ContentPaths.FindContentRoot(AppContext.BaseDirectory)!;
        var content = ContentLoader.Load(root);
        var map = content.Maps[2];
        var nav = NavMesh.Build(map.HeightMap, map.Collision);
        _output.WriteLine($"Map 2: {nav.TileCount} tiles, {nav.PolyCount} polys, {map.Collision.TriangleCount} obstacle triangles");
        var query = nav.CreateQuery();
        Vec3 At(float x, float z) => new(x, map.HeightMap.GetHeight(x, z), z);
        var arrival = content.Biomes.SelectMany(b => b.Links).Single(l => l.Map == 1 && l.ToMap == 2);
        Assert.True(query.TryGetNearest(At(arrival.ToX, arrival.ToZ), out var start));
        var corners = new List<Vec3>();
        foreach (var (name, x, z, detour) in new[]
                 {
                     ("Reedwatch", -160f, -40f, 1.4f), ("Stillpool", -62f, -112f, 1.6f), ("Greenrush", -236f, 62f, 1.6f), ("Witchlight", 28f, -22f, 1.6f),
                     ("the Leech Pools", -122f, -168f, 1.6f), ("Spider Hollow", -212f, 118f, 1.6f), ("the Drowned Grove", 78f, -98f, 1.6f),
                     ("Mirecross", 150f, 132f, 1.6f), ("the Sunken Coven", 222f, 206f, 1.7f), ("the East Pass", 336f, 42f, 1.6f),
                     // Levels 13-20: up the creek, Fenhold and on to the wallows and Blackwater, and every quest place there.
                     ("Snapjaw Creek", 45f, 200f, 1.6f), ("Pike's Landing", -4f, 262f, 1.6f), ("Fenhold", 200f, -30f, 1.6f),
                     ("the Mudgut Wallows", 232f, -102f, 1.6f), ("the Gorging Pit", 262f, -160f, 1.7f), ("Hrugg's seat", 272f, -108f, 1.7f),
                     ("the Drowned Abbey", 88f, -226f, 1.6f), ("Vessa's altar", 80f, -272f, 1.7f), ("the Shard Pool's shore", 150f, -222f, 1.7f),
                     ("the Shard Pool's island", 165f, -259f, 1.8f),
                 })
        {
            Assert.True(query.TryGetNearest(At(x, z), out var target), $"no navmesh at {name}");
            Assert.True(PathResult.Complete == query.FindPath(start, target, corners), $"no path from the west pass to {name}");
            float length = 0f;
            var from = start;
            foreach (var corner in corners)
            {
                length += Vec3.HorizontalDistance(from, corner);
                from = corner;
            }
            Assert.True(length < Vec3.HorizontalDistance(start, target) * detour + 20f, $"the way to {name} goes round ({length:F0} m)");
        }

        const float waterLevel = 21f;
        foreach (var spawn in map.Spawns)
        {
            var creature = content.Creatures[spawn.Creature];
            if (creature.Faction == 1) continue; // people
            Assert.True(Vec3.HorizontalDistance(new Vec3(spawn.X, 0, spawn.Z), new Vec3(-160, 0, -40)) > 50f, $"{creature.Name} stands in Reedwatch");
            Assert.True(map.HeightMap.GetHeight(spawn.X, spawn.Z) > waterLevel - 0.55f, $"{creature.Name} at ({spawn.X}, {spawn.Z}) stands in deep water");
        }
        float dx = arrival.ToX - -358f, dz = arrival.ToZ - -20f;
        Assert.True(MathF.Sqrt(dx * dx + dz * dz) > 9f, "the arrival is inside the way back");
    }

    /// <summary>
    /// The Amberfall Highlands (map 3, docs/zones/amberfall.md, AmberfallBuilder): from where travellers arrive through the
    /// Rainshadow Gap, roads reach Coppergate through its gates, the Amber Woods and Old Rustbristle's wallow, Copperdeep's
    /// upper works, the Broodmother's gallery mouth, the deep gate and the bottom of the deep pit where Kragg stands, the hill
    /// forts of Amberwatch and Splitrock up their slopes, the Slate Crags and the Colossus's shelf, and the East Pass. No foe
    /// stands in Coppergate or Amberwatch, and the arrival is clear of the travel link back.
    /// </summary>
    [Fact]
    public void Amberfall_can_be_walked_from_the_rainshadow_gap_to_every_place()
    {
        var root = ContentPaths.FindContentRoot(AppContext.BaseDirectory)!;
        var content = ContentLoader.Load(root);
        var map = content.Maps[3];
        var nav = NavMesh.Build(map.HeightMap, map.Collision);
        _output.WriteLine($"Map 3: {nav.TileCount} tiles, {nav.PolyCount} polys, {map.Collision.TriangleCount} obstacle triangles");
        var query = nav.CreateQuery();
        Vec3 At(float x, float z) => new(x, map.HeightMap.GetHeight(x, z), z);
        var arrival = content.Biomes.SelectMany(b => b.Links).Single(l => l.ToMap == 3);
        Assert.True(query.TryGetNearest(At(arrival.ToX, arrival.ToZ), out var start));
        var corners = new List<Vec3>();
        foreach (var (name, x, z, detour) in new[]
                 {
                     ("Coppergate", -120f, -30f, 1.4f), ("the Amber Woods", -40f, 150f, 1.6f), ("Old Rustbristle's wallow", -95f, 225f, 1.6f),
                     ("Copperdeep's upper works", -215f, -165f, 1.6f), ("the gallery mouth", -244f, -186f, 1.7f), ("the deep gate", -235f, -215f, 1.6f),
                     ("the bottom of the deep pit", -262f, -280f, 1.8f), ("the Amber Tarn's shore", 0f, 40f, 1.6f), ("Amberwatch", 130f, 190f, 1.7f),
                     ("Splitrock Hold", 235f, -60f, 1.6f), ("Grukka's gate", 245f, -40f, 1.6f), ("the Slate Crags", 60f, -230f, 1.6f),
                     ("the Colossus's shelf", 70f, -275f, 1.7f), ("the East Pass", 350f, -150f, 1.5f),
                 })
        {
            Assert.True(query.TryGetNearest(At(x, z), out var target), $"no navmesh at {name}");
            Assert.True(PathResult.Complete == query.FindPath(start, target, corners), $"no path from the Rainshadow Gap to {name}");
            float length = 0f;
            var from = start;
            foreach (var corner in corners)
            {
                length += Vec3.HorizontalDistance(from, corner);
                from = corner;
            }
            Assert.True(length < Vec3.HorizontalDistance(start, target) * detour + 25f, $"the way to {name} goes round ({length:F0} m)");
        }

        foreach (var spawn in map.Spawns)
        {
            var creature = content.Creatures[spawn.Creature];
            if (creature.Faction == 1) continue; // people
            Assert.True(Vec3.HorizontalDistance(new Vec3(spawn.X, 0, spawn.Z), new Vec3(-120, 0, -30)) > 55f, $"{creature.Name} stands in Coppergate");
            Assert.True(Vec3.HorizontalDistance(new Vec3(spawn.X, 0, spawn.Z), new Vec3(130, 0, 190)) > 45f, $"{creature.Name} stands in Amberwatch");
        }
        float dx = arrival.ToX - -360f, dz = arrival.ToZ - 40f;
        Assert.True(MathF.Sqrt(dx * dx + dz * dz) > 9f, "the arrival is inside the way back");
    }
}
