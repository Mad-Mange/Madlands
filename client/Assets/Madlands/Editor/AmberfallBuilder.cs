using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Collide = Madlands.Client.Editor.ZoneKit.Collide;

namespace Madlands.Client.Editor
{
    /// <summary>
    /// Generates the Amberfall Highlands (map 3, World_0003, docs/zones/amberfall.md) from code with <see cref="ZoneKit"/>
    /// and exports it to content/maps/0003/: highlands 768 m across east of Rotwood Marsh, levels 20-30. The trade road
    /// comes in through the Rainshadow Gap in the western crags and runs to Coppergate, the Korrin mining town on the
    /// Copperrun; north lie the Amber Woods, south-west the open pit of Copperdeep with its deep pit beyond the deep gate.
    /// East of the Amber Tarn the road climbs to Amberwatch, the hill fort that holds, and on to Splitrock Hold, the one the
    /// orcs took; south of the road the Slate Crags, where the stone walks. Places are constants here; quests use the
    /// same numbers.
    ///   Batch: Unity -batchmode -projectPath client -executeMethod Madlands.Client.Editor.AmberfallBuilder.BuildFromCommandLine
    /// </summary>
    public static class AmberfallBuilder
    {
        public const int MapId = 3;
        private const float Size = 768f;
        private const float MaxHeight = 200f;
        public const float WaterLevel = 30f;

        // Places (x = east, z = north), meters.
        public static readonly Vector2 WestGate = new Vector2(-335f, 40f);
        public static readonly Vector2 Coppergate = new Vector2(-120f, -30f);
        private const float CoppergateRadius = 36f;
        public static readonly Vector2 AmberWoods = new Vector2(-40f, 150f);
        /// <summary>Old Rustbristle's wallow, at the woods' far edge under the crags.</summary>
        public static readonly Vector2 RustbristleWallow = new Vector2(-95f, 225f);
        public static readonly Vector2 UpperWorks = new Vector2(-215f, -165f);
        /// <summary>The Broodmother in the mouth of the old gallery, at the upper works' back wall.</summary>
        public static readonly Vector2 GalleryMouth = new Vector2(-250f, -190f);
        /// <summary>The way down from the upper works into the deep pit ("What the Miners Saw").</summary>
        public static readonly Vector2 DeepGate = new Vector2(-235f, -215f);
        public static readonly Vector2 DeepPit = new Vector2(-250f, -255f);
        /// <summary>Kragg at the bottom of the deep pit, by the broken Old Seal.</summary>
        public static readonly Vector2 KraggsFloor = new Vector2(-262f, -285f);
        public static readonly Vector2 AmberTarn = new Vector2(40f, 60f);
        public static readonly Vector2 Amberwatch = new Vector2(130f, 190f);
        private const float AmberwatchRadius = 28f;
        public static readonly Vector2 SplitrockHold = new Vector2(235f, -60f);
        private const float SplitrockRadius = 26f;
        /// <summary>Grukka Ironhide at Splitrock's gate, out of the reach of the camp inside.</summary>
        public static readonly Vector2 GrukkasGate = new Vector2(245f, -40f);
        public static readonly Vector2 SlateCrags = new Vector2(60f, -230f);
        /// <summary>The Orebound Colossus on the crags' far shelf, apart from the slatebound.</summary>
        public static readonly Vector2 ColossusShelf = new Vector2(70f, -275f);
        public static readonly Vector2 EastGate = new Vector2(350f, -150f);

        /// <summary>The roads (packed dirt, slightly raised and smoothed).</summary>
        private static readonly Vector2[][] Roads =
        {
            // The trade road from the Rainshadow Gap to Coppergate's west gate.
            new[] { new Vector2(-384f, 40f), WestGate, new Vector2(-285f, 36f), new Vector2(-230f, 18f), new Vector2(-185f, -5f), Coppergate + new Vector2(-CoppergateRadius - 6f, 0f) },
            // East from Coppergate past the tarn's south shore to the junction, and on as the Highland Road to Splitrock.
            new[] { Coppergate + new Vector2(CoppergateRadius + 6f, 0f), new Vector2(-40f, -10f), new Vector2(0f, 10f), new Vector2(40f, 18f), new Vector2(80f, 10f),
                    new Vector2(140f, -20f), new Vector2(190f, -40f), SplitrockHold + new Vector2(-SplitrockRadius - 6f, 0f) },
            // North from the junction up to Amberwatch: the road winds up the hill's south face.
            new[] { new Vector2(80f, 10f), new Vector2(98f, 70f), new Vector2(118f, 118f), new Vector2(160f, 140f), new Vector2(150f, 158f), Amberwatch + new Vector2(0f, -AmberwatchRadius - 4f) },
            // Coppergate's south gate down to the upper works, and on through the deep gate into the deep pit.
            new[] { Coppergate + new Vector2(0f, -CoppergateRadius - 6f), new Vector2(-150f, -110f), new Vector2(-185f, -145f), UpperWorks, DeepGate, DeepPit + new Vector2(4f, 14f) },
            // Coppergate's north gate into the Amber Woods.
            new[] { Coppergate + new Vector2(0f, CoppergateRadius + 6f), new Vector2(-100f, 60f), new Vector2(-70f, 110f), new Vector2(-45f, 150f) },
            // South from the Highland Road to the Slate Crags.
            new[] { new Vector2(140f, -20f), new Vector2(118f, -95f), new Vector2(90f, -165f), SlateCrags + new Vector2(10f, 22f) },
            // East from Splitrock's foot to the closed East Pass.
            new[] { new Vector2(190f, -40f), new Vector2(240f, -105f), new Vector2(300f, -135f), EastGate, new Vector2(384f, -150f) },
        };

        /// <summary>
        /// The Copperrun: out of the tarn's south-west shore, round Coppergate's south (clear of its level ground), under the
        /// mine road and west through a gorge in the crags.
        /// </summary>
        private static readonly Vector2[][] Stream =
        {
            new[] { AmberTarn + new Vector2(-24f, -18f), new Vector2(-15f, -20f), new Vector2(-40f, -62f), new Vector2(-72f, -102f),
                    new Vector2(-122f, -118f), new Vector2(-175f, -108f), new Vector2(-240f, -100f), new Vector2(-310f, -96f), new Vector2(-384f, -92f) },
        };

        /// <summary>The way down from the upper works through the deep gate to the deep pit's floor.</summary>
        private static readonly Vector2[] DeepWay = { UpperWorks, DeepGate, DeepPit + new Vector2(4f, 14f) };

        /// <summary>Distance from p to a polyline, and how far along it (0 at its start, 1 at its end) the nearest point lies.</summary>
        private static (float distance, float along) DistanceAlong(Vector2 p, Vector2[] line)
        {
            float total = 0f;
            for (int i = 0; i + 1 < line.Length; i++) total += Vector2.Distance(line[i], line[i + 1]);
            float best = float.MaxValue, bestAlong = 0f, walked = 0f;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                var a = line[i];
                var ab = line[i + 1] - a;
                float length = ab.magnitude;
                float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / (length * length));
                float d = Vector2.Distance(p, a + ab * t);
                if (d < best)
                {
                    best = d;
                    bestAlong = (walked + t * length) / total;
                }
                walked += length;
            }
            return (best, bestAlong);
        }

        /// <summary>Level ground for the hubs, the forts and the gates: (center, radius, height above the base).</summary>
        private static readonly (Vector2 center, float radius, float height)[] Pads =
        {
            (Coppergate, CoppergateRadius + 6f, 34.5f), (WestGate, 12f, 37f), (EastGate, 12f, 40f),
            (Amberwatch, AmberwatchRadius + 5f, 66f), (SplitrockHold, SplitrockRadius + 5f, 52f),
        };

        private const int HaddaBrask = 81, CorwinBale = 82, DagnaCopperhand = 83, MabliStout = 84, OttisVarn = 85,
            RhosynAshford = 86, AnselmHart = 87, IvoBrandt = 88, HettaLark = 89;
        private const int AmberwoodBoar = 90, CragBear = 91, OldRustbristle = 92, CopperbackCrawler = 93, BroodmotherKesh = 94,
            SplitrockRaider = 95, SplitrockShaman = 96, GrukkaIronhide = 97, Slatebound = 98, OreboundColossus = 99,
            DeepstoneGolem = 100, SplitrockIronguard = 101, KraggTheBreaker = 102, OstlerHalloway = 103, PitPony = 104;
        private const int CopperVeinObject = 7, SealStoneObject = 8, HighlandStrongbox = 9, FeedSackObject = 10, CopperDepositObject = 11;
        /// <summary>Where the boars ran the feed cart off the trade road ("Feed for the Pit Ponies").</summary>
        private static readonly Vector2 FeedCart = new Vector2(-232f, 9f);

        private static ZoneKit _kit;

        [MenuItem("Madlands/Rebuild Amberfall Highlands (World_0003)")]
        public static void BuildMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild Amberfall Highlands", "Regenerates World_0003 from code and overwrites manual edits to it. Continue?", "Rebuild", "Cancel"))
                return;
            Build();
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                Build();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            _kit = new ZoneKit(MapId, Size, MaxHeight, WaterLevel, HeightAt);
            var scene = _kit.NewScene();
            CreateTerrain();
            _kit.CreateWater();
            ZoneKit.SetupLighting(new ZoneEnvironment
            {
                // A high, warm sun in dry air: the haze is golden and far off after the marsh's mist.
                SunRotation = Quaternion.Euler(42f, -35f, 0f), SunColor = new Color(1f, 0.9f, 0.72f), SunIntensity = 1.35f,
                FogColor = new Color(0.74f, 0.66f, 0.52f), FogStart = 110f, FogEnd = 620f,
                AmbientSky = new Color(0.62f, 0.62f, 0.6f), AmbientEquator = new Color(0.52f, 0.46f, 0.36f), AmbientGround = new Color(0.26f, 0.22f, 0.16f),
            });
            CreateCoppergate();
            CreateAmberwatch();
            CreateSplitrock();
            CreateMine(new System.Random(4105));
            CreateCrags(new System.Random(4106));
            CreateGates();
            CreateWilds(new System.Random(4101));
            CreateSpawns(new System.Random(4102));
            CreateObjects(new System.Random(4107));
            CreateLights();
            PlantGroundCover(new System.Random(4103));
            CreateMapInfo();
            Debug.Log("[AmberfallBuilder] " + _kit.SaveAndExport(scene));
        }

        // ------------------------------------------------------------------ terrain shape

        private static float N(float x, float z, float f, float a, float s = 0f) => ZoneKit.Noise(x, z, f, a, s);
        private static float Near(float x, float z, Vector2 c, float r) => ZoneKit.Influence(x, z, c, r);
        private static float Smooth(float t) => ZoneKit.Smooth01(t);
        private static float RoadDistance(Vector2 p) => ZoneKit.DistanceToLines(p, Roads);
        private static float StreamDistance(Vector2 p) => ZoneKit.DistanceToLines(p, Stream);

        /// <summary>The crags round the highlands, opened into the Rainshadow Gap in the west and the East Pass.</summary>
        private static float Crags(float x, float z)
        {
            float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) + N(x, z, 0.012f, 24f, 23f);
            float rim = Mathf.Max(0f, edge - 295f) / 85f;
            float m = rim * rim * 95f + Smooth((edge - 295f) / 45f) * (N(x, z, 0.03f, 12f, 17f) + N(x, z, 0.09f, 3f, 29f));
            float pass = Mathf.Max(Near(x, z, new Vector2(-372f, 40f), 55f), Near(x, z, new Vector2(372f, -150f), 55f));
            pass = Mathf.Max(pass, 1f - Smooth((RoadDistance(new Vector2(x, z)) - 7f) / 18f));
            return m * (1f - Mathf.Clamp01(pass * 1.2f));
        }

        /// <summary>
        /// The mountain in the south-west that Copperdeep is dug into: its slope rises behind the upper works, the deep pit
        /// is cut into it beyond the deep gate.
        /// </summary>
        private static float Mountain(float x, float z) =>
            Near(x, z, new Vector2(-320f, -330f), 230f) * (60f + N(x, z, 0.02f, 10f, 41f));

        public static float HeightAt(float x, float z)
        {
            var p = new Vector2(x, z);
            // Rolling highland: long swells of meadow with shorter hummocks on them.
            float h = 38f + N(x, z, 0.007f, 6f) + N(x, z, 0.022f, 3f, 3f) + N(x, z, 0.08f, 0.5f, 7f);
            h += Near(x, z, AmberWoods, 170f) * (4f + N(x, z, 0.03f, 2f, 11f));
            h += Mountain(x, z);
            // The Slate Crags: a shelf of rough high ground with spires (props) on it.
            h += Near(x, z, SlateCrags, 95f) * (12f + N(x, z, 0.06f, 4f, 43f));
            // The hills under the forts: Amberwatch higher and steeper than Splitrock.
            h += Near(x, z, Amberwatch, 140f) * 34f;
            h += Near(x, z, SplitrockHold, 75f) * 13f;
            h += Crags(x, z);

            // Copperdeep: the upper works' terraced pit at the mountain's foot, the deep pit cut far down beyond the deep gate.
            // Along the mine road the terraces give way to an even ramp, so the way down is walked, not climbed.
            float ramp = Smooth((RoadDistance(p) - 4f) / 5f);
            float works = Vector2.Distance(p, UpperWorks);
            if (works < 55f)
            {
                float t = Mathf.Max(0f, works - 22f);
                float floor = Mathf.Lerp(44f + t / 8f * 2.5f, 44f + Mathf.Floor(t / 8f) * 2.5f, ramp);
                h = Mathf.Lerp(Mathf.Min(h, floor), h, Smooth((works - 40f) / 15f));
            }
            float deep = Vector2.Distance(p, DeepPit);
            if (deep < 60f)
            {
                float t = Mathf.Max(0f, deep - 26f);
                float floor = Mathf.Lerp(36f + t / 7f * 3f, 36f + Mathf.Floor(t / 7f) * 3f, ramp);
                h = Mathf.Lerp(Mathf.Min(h, floor), h, Smooth((deep - 42f) / 18f));
            }

            // The cutting from the upper works through the rim down to the deep pit: an even ramp along the mine road, its sides
            // sloping up into the rock.
            var (cut, along) = DistanceAlong(p, DeepWay);
            if (cut < 11f) h = Mathf.Lerp(Mathf.Min(h, Mathf.Lerp(41f, 36f, along)), h, Smooth((cut - 4.5f) / 6.5f));

            // The tarn and the stream: wadeable water, banks sloping in.
            float tarn = Vector2.Distance(p, AmberTarn) + N(x, z, 0.04f, 6f, 47f);
            if (tarn < 70f) h = Mathf.Lerp(WaterLevel - 1.2f, h, Smooth((tarn - 38f) / 32f));
            float stream = StreamDistance(p);
            if (stream < 16f) h = Mathf.Lerp(WaterLevel - 0.8f, h, Smooth((stream - 3.5f) / 12f));

            // The roads: smoothed to an even grade over what is under them.
            float road = RoadDistance(p);
            if (road < 9f)
            {
                float even = ZoneKit.Noise(x, z, 0.012f, 1f, 51f) * 0.2f;
                float graded = Mathf.Max(h, WaterLevel + 0.6f) + even;
                h = Mathf.Lerp(graded, h, Smooth((road - 3.5f) / 5.5f));
            }
            foreach (var (center, radius, height) in Pads)
            {
                float f = Vector2.Distance(p, center) / radius;
                if (f < 1.7f) h = Mathf.Lerp(height + N(x, z, 0.08f, 0.1f, 31f), h, Smooth((f - 1f) / 0.7f));
            }
            return Mathf.Clamp(h, 1f, MaxHeight - 1f);
        }

        // ------------------------------------------------------------------ terrain paint

        private const int MeadowLayer = 0, GoldLayer = 1, PathLayer = 2, RockLayer = 3, ForestLayer = 4, SlateLayer = 5;

        private static void CreateTerrain()
        {
            var layers = new[]
            {
                _kit.Layer("AmberfallMeadow", 71, 6f, 0.08f, 0.5f, c => GroundPainter.Grass(c, "#6b6a2c", "#8a8238", "#56521f", "#b0a04a", "#9a7a34", 8000)),
                _kit.Layer("AmberfallGold", 72, 7f, 0.08f, 0.5f, c => GroundPainter.Grass(c, "#8a6a28", "#b08a34", "#6e5420", "#d8b456", "#c07a2a", 7500)),
                _kit.Layer("AmberfallPath", 73, 4f, 0.12f, 0.8f, c => GroundPainter.Dirt(c, "#6a4e32", "#86684a", "#56402a", "#9a8a72", 280)),
                _kit.Layer("AmberfallRock", 74, 9f, 0.12f, 1f, c => GroundPainter.Rock(c, "#5c5a56", "#86827a", "#363430", "#7a6a3a")),
                _kit.Layer("AmberfallForest", 75, 5f, 0.06f, 0.7f, c => GroundPainter.Forest(c, "#3e3220", "#52422a", "#5a5a2a",
                    new[] { "#b8742a", "#d08c34", "#9a4e22", "#c8a040", "#7a4a1e" }, 2600)),
                _kit.Layer("AmberfallSlate", 76, 6f, 0.2f, 1f, c => GroundPainter.Shingle(c, "#44474e", "#62666e",
                    new[] { "#585c64", "#6e727a", "#4c5058", "#7a6a5a" }, 900)),
            };
            _kit.CreateTerrain(layers, (x, z, steep, w) =>
            {
                var p = new Vector2(x, z);
                float height = HeightAt(x, z);
                float rock = Mathf.Max(Smooth((steep - 30f) / 9f), Smooth((height - 95f) / 25f) * 0.8f);
                float road = 1f - Smooth((RoadDistance(p) - 2.6f) / 1.8f);
                float hubs = Mathf.Max(Near(x, z, Coppergate, CoppergateRadius - 2f) * 1.6f,
                                 Mathf.Max(Near(x, z, Amberwatch, AmberwatchRadius) * 1.6f, Near(x, z, SplitrockHold, SplitrockRadius) * 1.6f))
                             * Smooth(N(x, z, 0.12f, 1f, 85f) + 0.7f);
                float path = Mathf.Clamp01(Mathf.Max(road, hubs));
                // Slate: the crags, the mine's pits and spoil, the stream's bed.
                float slate = Mathf.Max(Near(x, z, SlateCrags, 90f) * 1.8f * Smooth(N(x, z, 0.05f, 1f, 93f) + 0.6f),
                    Mathf.Max(Near(x, z, UpperWorks, 55f) * 2f, Near(x, z, DeepPit, 62f) * 2f));
                slate = Mathf.Max(slate, Smooth((WaterLevel + 0.6f - height) / 0.8f));
                float forest = Mathf.Clamp01(Near(x, z, AmberWoods, 160f) * 2.0f) * Smooth(N(x, z, 0.03f, 1f, 3f) + 0.6f);
                float gold = Smooth(N(x, z, 0.012f, 1f, 87f) * 1.6f + 0.3f);

                float left = 1f;
                float Take(float amount)
                {
                    float share = Mathf.Clamp01(amount) * left;
                    left -= share;
                    return share;
                }
                w[RockLayer] = Take(rock);
                w[PathLayer] = Take(path);
                w[SlateLayer] = Take(slate);
                w[ForestLayer] = Take(forest);
                w[GoldLayer] = Take(gold);
                w[MeadowLayer] = left;
            });
        }

        private static readonly string[] Cover = { "GrassTuftMeadow", "GrassTall", "FlowersYellow", "Pebbles", "FlowersWhite" };

        private static void PlantGroundCover(System.Random rng)
        {
            _kit.PlantGroundCover(Cover, (x, z, w) =>
            {
                float clump = Smooth(N(x, z, 0.09f, 1f, 91f) + 0.55f);
                return new[]
                {
                    (w[MeadowLayer] + w[GoldLayer]) * (0.5f + 1.5f * clump),
                    w[GoldLayer] * 1.4f * clump * (1f - w[PathLayer]),
                    (w[MeadowLayer] * 0.5f + w[GoldLayer] * 0.4f) * Smooth(N(x, z, 0.05f, 1f, 97f) + 0.1f),
                    w[PathLayer] * (1f - w[PathLayer]) * 1.1f + w[SlateLayer] * 0.9f + w[RockLayer] * (1f - w[RockLayer]) * 1.2f,
                    w[MeadowLayer] * 0.3f * Smooth(N(x, z, 0.07f, 1f, 99f) + 0.2f),
                };
            }, rng);
        }

        // ------------------------------------------------------------------ helpers

        private static GameObject Place(string prop, Transform parent, float x, float z, float yaw, float scale = 1f, Collide collide = Collide.Mesh,
            float sink = 0.1f, float trunkRadius = 0.4f) => _kit.Place(prop, parent, x, z, yaw, scale, collide, sink, trunkRadius);

        private static GameObject Place(string prop, Transform parent, Vector2 at, float yaw, float scale = 1f, Collide collide = Collide.Mesh, float sink = 0.1f) =>
            _kit.Place(prop, parent, at.x, at.y, yaw, scale, collide, sink);

        private static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        private static Vector2 Around(System.Random rng, Vector2 center, float radius)
        {
            float a = Range(rng, 0f, Mathf.PI * 2f), r = radius * Mathf.Sqrt((float)rng.NextDouble());
            return center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }

        private static Vector2 At(Vector2 center, float degrees, float distance)
        {
            float a = degrees * Mathf.Deg2Rad;
            return center + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * distance;
        }

        private static float Face(Vector2 from, Vector2 to) => Mathf.Atan2(to.x - from.x, to.y - from.y) * Mathf.Rad2Deg;

        /// <summary>Somewhere the wilds may grow: off the roads and the stream, out of the hubs, the forts, the gates and the crags.</summary>
        private static bool Wild(Vector2 p, float roadMargin = 6f)
        {
            if (Mathf.Abs(p.x) > 325f || Mathf.Abs(p.y) > 325f) return false;
            if (RoadDistance(p) < roadMargin || StreamDistance(p) < 4f) return false;
            foreach (var (center, radius, _) in Pads)
                if (Vector2.Distance(p, center) < radius + 6f) return false;
            return true;
        }

        /// <summary>No trees in the places that must be seen and fought in.</summary>
        private static bool OpenPlaceClear(Vector2 p) =>
            Vector2.Distance(p, UpperWorks) > 58f && Vector2.Distance(p, DeepPit) > 62f && Vector2.Distance(p, RustbristleWallow) > 16f
            && Vector2.Distance(p, GrukkasGate) > 18f && Vector2.Distance(p, SplitrockHold) > 45f && Vector2.Distance(p, ColossusShelf) > 22f;

        // ------------------------------------------------------------------ Coppergate

        /// <summary>
        /// The Korrin mining town on the Copperrun: a palisade with gates west (the trade road), east (to the tarn and
        /// Amberwatch), north (the Amber Woods) and south (the mine); the Copper Kettle inn, the foreman's hall, the
        /// smithy with its anvil fire, houses, the market, ore carts and crates of copper.
        /// </summary>
        private static void CreateCoppergate()
        {
            var parent = ZoneKit.Group("Coppergate");
            var c = Coppergate;
            _kit.Palisade(parent, c, CoppergateRadius, new[] { 0f, 90f, 180f, 270f });
            Place("Watchtower", parent, c.x - 25f, c.y + 25f, 45f);
            Place("Watchtower", parent, c.x + 25f, c.y - 25f, 225f);
            Place("Longhouse", parent, c.x - 2f, c.y + 22f, 180f, sink: 0.3f);   // the Copper Kettle
            Place("Longhouse", parent, c.x - 23f, c.y - 4f, 90f, sink: 0.3f);    // the foreman's hall
            Place("GroveHouse", parent, c.x + 23f, c.y + 8f, 270f, sink: 0.2f);
            Place("Cottage", parent, c.x - 16f, c.y - 23f, 30f, sink: 0.3f);
            Place("Cottage", parent, c.x + 16f, c.y - 22f, -30f, sink: 0.3f);
            Place("MarketStall", parent, c.x + 10f, c.y + 9f, 200f);
            Place("MarketStall", parent, c.x + 14f, c.y - 3f, 250f);
            Place("Campfire", parent, c.x, c.y, 0f, 1f, Collide.None);
            Place("Well", parent, c.x - 6f, c.y - 8f, 0f);
            // The smithy: an anvil fire by the east wall, a cart of ore and crates.
            Place("SlagRock", parent, c.x + 22f, c.y - 10f, 20f, 0.45f);
            Place("Campfire", parent, c.x + 20f, c.y - 14f, 0f, 1.2f, Collide.None);
            Place("OreCart", parent, c.x + 9f, c.y - 16f, 120f);
            Place("OreCart", parent, c.x - 8f, c.y - 30f, 0f);
            foreach (var (x, z) in new[] { (-7f, -7f), (7f, -7f), (-7f, 12f), (7f, 12f) })
                Place("LanternPost", parent, c.x + x, c.y + z, x < 0 ? 90f : 270f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("BannerPole", parent, c.x - 6f, c.y + 6f, 200f, 1f, Collide.Trunk, trunkRadius: 0.12f);
            foreach (var (x, z, yaw) in new[] { (12f, 18f, 10f), (13.5f, 19f, 40f), (25f, -2f, 70f), (-12f, 14f, 0f) })
                Place("Crate", parent, c.x + x, c.y + z, yaw);
            Place("Barrel", parent, c.x + 8f, c.y + 19f, 0f);
            Place("Barrel", parent, c.x - 9f, c.y + 18f, 0f);
            Place("Sacks", parent, c.x + 16f, c.y + 14f, 0f, 1f, Collide.None);
            // The stable corner by the west gate, behind the foreman's hall: feed, a water barrel and the ostler's ponies.
            Place("Sacks", parent, c.x - 25f, c.y + 19f, 30f, 1f, Collide.None);
            Place("Barrel", parent, c.x - 31f, c.y + 8f, 0f);
            Place("Signpost", parent, c.x - CoppergateRadius - 7f, c.y - 4f, 270f, 1f, Collide.Trunk, trunkRadius: 0.1f);
            Place("Signpost", parent, c.x + CoppergateRadius + 7f, c.y + 4f, 90f, 1f, Collide.Trunk, trunkRadius: 0.1f);
        }

        // ------------------------------------------------------------------ the forts

        /// <summary>
        /// Amberwatch on its hill: a palisade with a gate to the south (the road up) and one to the north, the keep (a
        /// longhouse), two watchtowers, the stores, the mess fire, the lorekeeper's shrine of standing stones.
        /// </summary>
        private static void CreateAmberwatch()
        {
            var parent = ZoneKit.Group("Amberwatch");
            var c = Amberwatch;
            _kit.Palisade(parent, c, AmberwatchRadius, new[] { 0f, 180f });
            Place("Watchtower", parent, c.x - 19f, c.y - 19f, 225f);
            Place("Watchtower", parent, c.x + 19f, c.y + 19f, 45f);
            Place("Watchtower", parent, c.x + 20f, c.y - 18f, 135f);
            Place("Longhouse", parent, c.x, c.y + 15f, 180f, sink: 0.3f);   // the keep
            Place("Tent", parent, c.x + 15f, c.y + 2f, 270f);
            Place("Tent", parent, c.x - 15f, c.y + 4f, 90f);
            Place("Campfire", parent, c.x - 6f, c.y - 6f, 0f, 1f, Collide.None);
            Place("Cauldron", parent, c.x - 9f, c.y - 8f, 0f);
            foreach (var (x, z, yaw) in new[] { (12f, -10f, 0f), (13.5f, -11.5f, 35f), (14f, -8f, 60f) })
                Place(yaw > 40f ? "Barrel" : "Crate", parent, c.x + x, c.y + z, yaw);
            Place("Sacks", parent, c.x + 10f, c.y - 13f, 0f, 1f, Collide.None);
            // The shrine: three standing stones round a waystone in the north-west corner.
            Place("Waystone", parent, c.x - 14f, c.y + 13f, 135f, 1.2f);
            foreach (float a in new[] { 0f, 120f, 240f })
                Place("RuinPillar", parent, At(new Vector2(c.x - 14f, c.y + 13f), a, 4.5f), a, 0.8f, sink: 0.3f);
            foreach (var (x, z) in new[] { (-5f, -16f), (5f, -16f), (8f, 6f), (-8f, 6f) })
                Place("LanternPost", parent, c.x + x, c.y + z, 0f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("BannerPole", parent, c.x + 3f, c.y - 2f, 180f, 1.2f, Collide.Trunk, trunkRadius: 0.12f);
            Place("Signpost", parent, c.x + 6f, c.y - AmberwatchRadius - 6f, 180f, 1f, Collide.Trunk, trunkRadius: 0.1f);
        }

        /// <summary>
        /// Splitrock Hold, taken: its palisade broken in places, the orcs' tents and fires inside and round it, bone totems
        /// and skulls, the gate on the west where Grukka stands.
        /// </summary>
        private static void CreateSplitrock()
        {
            var parent = ZoneKit.Group("SplitrockHold");
            var c = SplitrockHold;
            var rng = new System.Random(4104);
            _kit.Palisade(parent, c, SplitrockRadius, new[] { 270f, 60f, 140f });
            Place("Watchtower", parent, c.x + 17f, c.y + 17f, 45f);
            Place("Longhouse", parent, c.x + 6f, c.y - 12f, 0f, sink: 0.3f);
            foreach (var (x, z, yaw) in new[] { (-12f, 10f, 120f), (12f, 6f, 230f), (-8f, -12f, 40f), (16f, -6f, 280f) })
                Place("Tent", parent, c.x + x, c.y + z, yaw);
            foreach (var (x, z) in new[] { (-4f, 2f), (4f, 12f) })
                Place("Campfire", parent, c.x + x, c.y + z, 0f, 1f, Collide.None);
            Place("Cauldron", parent, c.x + 1f, c.y + 1f, 0f, 1.2f);
            // Bone totems round the hill, the shamans' places.
            foreach (float a in new[] { 20f, 100f, 170f, 230f, 320f })
            {
                var at = At(c, a, SplitrockRadius + 10f);
                Place("BannerPole", parent, at, Range(rng, 0f, 360f), 1.1f, Collide.Trunk);
                Place("BeastSkull", parent, at + new Vector2(1.5f, -1f), Range(rng, 0f, 360f), 0.8f, Collide.None);
            }
            // The orcs' war camp spilling down the slope outside: tents and fires.
            foreach (var (x, z, yaw) in new[] { (-38f, -22f, 70f), (30f, -38f, 200f), (40f, 20f, 250f), (-20f, 40f, 160f) })
                Place("Tent", parent, c.x + x, c.y + z, yaw);
            foreach (var (x, z) in new[] { (-34f, -14f), (34f, -30f), (-12f, 38f) })
                Place("Campfire", parent, c.x + x, c.y + z, 0f, 1f, Collide.None);
            // Grukka's gate: two skulls on poles.
            Place("BeastSkull", parent, GrukkasGate.x + 4f, GrukkasGate.y + 3f, 250f, 1.3f, Collide.None);
            Place("BannerPole", parent, GrukkasGate.x - 3f, GrukkasGate.y + 4f, 250f, 1.3f, Collide.Trunk);
        }

        // ------------------------------------------------------------------ Copperdeep

        /// <summary>
        /// Copperdeep: the upper works (terraced pit, two mine mouths in its back wall, carts, spoil heaps and slag, copper
        /// veins), the deep gate (pillars and lanterns at the top of the ramp) and the deep pit with the broken Old Seal at
        /// its bottom, where Kragg stands.
        /// </summary>
        private static void CreateMine(System.Random rng)
        {
            var parent = ZoneKit.Group("Copperdeep");
            var w = UpperWorks;
            // Mine mouths in the back wall, facing out of the pit.
            foreach (var at in new[] { w + new Vector2(-30f, -24f), GalleryMouth + new Vector2(-6f, -6f) })
            {
                var spot = at;
                Place("MineEntrance", parent, spot, Face(spot, w) + 180f, 1.2f, Collide.Mesh, sink: 0.2f);
                Place("Cliff2", parent, spot + (spot - w).normalized * 6f, Face(spot, w), 1.1f, Collide.Mesh, sink: 1f);
            }
            foreach (var (x, z, yaw) in new[] { (12f, 8f, 30f), (-6f, 18f, 110f), (20f, -14f, 200f) })
                Place("OreCart", parent, w.x + x, w.y + z, yaw);
            for (int i = 0; i < 6; i++)
            {
                var at = Around(rng, w, 34f);
                if (Vector2.Distance(at, DeepGate) < 12f) continue;
                Place(i % 2 == 0 ? "SlagRock" : "Boulder", parent, at, Range(rng, 0f, 360f), Range(rng, 0.4f, 0.7f), sink: 0.3f);
            }
            foreach (var (x, z) in new[] { (8f, 24f), (-24f, 10f), (24f, -4f) })
                Place("LanternPost", parent, w.x + x, w.y + z, Range(rng, 0f, 360f), 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("Crate", parent, w.x + 16f, w.y + 12f, 20f);
            Place("Barrel", parent, w.x + 17.5f, w.y + 13.5f, 0f);
            Place("Tent", parent, w.x + 28f, w.y + 22f, 210f);

            // The deep gate: pillars and lanterns where the ramp goes down.
            var g = DeepGate;
            float down = Face(g, DeepPit);
            Place("RuinPillar", parent, At(g, down - 90f, 5f), down, 1.4f, sink: 0.4f);
            Place("RuinPillar", parent, At(g, down + 90f, 5f), down, 1.4f, sink: 0.4f);
            foreach (float side in new[] { -90f, 90f })
            {
                var lamp = At(g, down + side, 3.5f);
                Place("LanternPost", parent, lamp.x, lamp.y, down, 1f, Collide.Trunk, trunkRadius: 0.15f);
            }

            // The deep pit: the Old Seal, broken (walls of carved slate, fallen), copper glowing in the rock, the orcs' fires.
            var k = KraggsFloor;
            Place("RuinWall", parent, k.x - 6f, k.y - 8f, 20f, 1.8f, sink: 0.5f);
            Place("RuinWall", parent, k.x + 7f, k.y - 9f, -15f, 1.8f, sink: 0.5f);
            Place("RuinWall", parent, k.x + 1f, k.y - 4f, 80f, 1.5f, sink: 1.4f);
            Place("RuinPillar", parent, k.x - 11f, k.y - 2f, 0f, 1.6f, sink: 0.4f);
            Place("RuinPillar", parent, k.x + 12f, k.y - 1f, 0f, 1.6f, sink: 0.4f);
            for (int i = 0; i < 8; i++)
            {
                float a = i * 45f + Range(rng, -15f, 15f);
                var at = At(DeepPit, a, Range(rng, 30f, 38f));
                Place("CopperVein", parent, at, Range(rng, 0f, 360f), Range(rng, 1.2f, 1.8f), sink: 0.4f);
            }
            Place("Campfire", parent, DeepPit.x + 10f, DeepPit.y + 12f, 0f, 1f, Collide.None);
            Place("Tent", parent, DeepPit.x + 16f, DeepPit.y + 4f, 260f);
        }

        // ------------------------------------------------------------------ the Slate Crags

        /// <summary>Rock spires, outcrops and boulders on the slate shelf; copper glowing in some of the stone.</summary>
        private static void CreateCrags(System.Random rng)
        {
            var parent = ZoneKit.Group("SlateCrags");
            int placed = 0;
            for (int tries = 0; placed < 26 && tries < 600; tries++)
            {
                var p = Around(rng, SlateCrags, 80f);
                if (RoadDistance(p) < 8f || Vector2.Distance(p, ColossusShelf) < 16f) continue;
                double roll = rng.NextDouble();
                string prop = roll < 0.35 ? "RockSpireNatural" : roll < 0.6 ? "Outcrop1Natural" : roll < 0.8 ? "Outcrop2Natural" : "Boulder";
                Place(prop, parent, p, Range(rng, 0f, 360f), Range(rng, 0.7f, 1.3f), sink: 0.5f);
                placed++;
            }
            for (int i = 0; i < 6; i++)
                Place("CopperVein", parent, Around(rng, SlateCrags, 60f), Range(rng, 0f, 360f), Range(rng, 1f, 1.5f), sink: 0.3f);
            Place("RockSpireNatural", parent, ColossusShelf + new Vector2(-10f, -12f), 30f, 1.6f, sink: 0.6f);
            Place("RockSpireNatural", parent, ColossusShelf + new Vector2(12f, -10f), 200f, 1.4f, sink: 0.6f);
        }

        /// <summary>The Rainshadow Gap where the trade road from Rotwood comes in, and the closed East Pass.</summary>
        private static void CreateGates()
        {
            var parent = ZoneKit.Group("Gates");
            Place("Waystone", parent, WestGate.x + 4f, WestGate.y + 7f, 90f, 1f, Collide.None);
            Place("LanternPost", parent, WestGate.x + 6f, WestGate.y - 5f, 90f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("LanternPost", parent, WestGate.x + 6f, WestGate.y + 5f, 90f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("Signpost", parent, WestGate.x + 9f, WestGate.y - 7f, 90f, 1f, Collide.Trunk, trunkRadius: 0.1f);
            // The feed cart, run off the trade road with its sacks spilt round it.
            Place("OreCart", parent, FeedCart.x, FeedCart.y, 75f);
            Place("Sacks", parent, FeedCart.x + 2f, FeedCart.y - 2.5f, 40f, 1f, Collide.None);
            // The East Pass: a barricade of carts and crates where the road to Sunscar is closed.
            Place("OreCart", parent, EastGate.x + 6f, EastGate.y - 3f, 20f);
            Place("Crate", parent, EastGate.x + 7f, EastGate.y + 3f, 40f);
            Place("Crate", parent, EastGate.x + 8f, EastGate.y + 4.5f, 10f);
            Place("Signpost", parent, EastGate.x - 4f, EastGate.y + 6f, 90f, 1f, Collide.Trunk, trunkRadius: 0.1f);
        }

        // ------------------------------------------------------------------ the wilds

        /// <summary>
        /// Amber and copper-leaved woods north of Coppergate, thinning into meadows with lone trees; dark pines on the
        /// mountain and the crags; rocks and bushes everywhere, stumps where the miners cut timber.
        /// </summary>
        private static void CreateWilds(System.Random rng)
        {
            var trees = ZoneKit.Group("Trees");
            var plants = ZoneKit.Group("Plants");
            int placed = 0;
            for (int tries = 0; placed < 1300 && tries < 30000; tries++)
            {
                var p = new Vector2(Range(rng, -325f, 325f), Range(rng, -325f, 325f));
                if (!Wild(p, 7f) || _kit.Steepness(p) > 28f || !OpenPlaceClear(p) || !_kit.Dry(p, 0.5f)) continue;
                if (Vector2.Distance(p, SlateCrags) < 70f || Vector2.Distance(p, AmberTarn) < 46f) continue;
                float woods = Near(p.x, p.y, AmberWoods, 165f);
                float density = 0.12f + woods * 1.4f + Smooth(N(p.x, p.y, 0.02f, 1f, 41f) + 0.1f) * 0.35f + Near(p.x, p.y, new Vector2(-320f, -330f), 230f) * 0.6f;
                if (rng.NextDouble() > density * 0.7f) continue;
                float height = _kit.GroundAt(p.x, p.y);
                double roll = rng.NextDouble();
                // Pines up high and on the mountain; amber and copper oaks below; a few green oaks and dead trees among them.
                string tree = height > 62f ? (roll < 0.5 ? "TreePine1" : "TreePine2")
                    : roll < 0.42 ? "TreeAmber1" : roll < 0.74 ? "TreeAmber2" : roll < 0.84 ? "TreePine1" : roll < 0.92 ? "TreeOak2" : roll < 0.97 ? "TreePine2" : "TreeDead";
                Place(tree, trees, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.9f, 1.35f), Collide.Trunk, sink: 0.15f, trunkRadius: 0.35f);
                placed++;
            }
            for (int i = 0, tries = 0; i < 140 && tries < 4000; tries++)
            {
                var p = new Vector2(Range(rng, -325f, 325f), Range(rng, -325f, 325f));
                if (!Wild(p) || !_kit.Dry(p, 0.3f) || !OpenPlaceClear(p)) continue;
                double roll = rng.NextDouble();
                string prop = roll < 0.3 ? "Rock1" : roll < 0.5 ? "Rock2" : roll < 0.7 ? "Stump" : roll < 0.85 ? "Log" : "Boulder";
                Place(prop, plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.7f, 1.2f), prop == "Stump" || prop == "Log" ? Collide.None : Collide.Mesh);
                i++;
            }
            for (int i = 0, tries = 0; i < 220 && tries < 8000; tries++)
            {
                var p = new Vector2(Range(rng, -325f, 325f), Range(rng, -325f, 325f));
                if (!Wild(p) || !_kit.Dry(p, 0.3f)) continue;
                double roll = rng.NextDouble();
                string prop = roll < 0.45 ? "Bush1" : roll < 0.8 ? "Bush2" : "Mushrooms";
                Place(prop, plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.7f, 1.2f), Collide.None);
                i++;
            }
            for (int i = 0, tries = 0; i < 160 && tries < 12000; tries++)
            {
                var p = new Vector2(Range(rng, -325f, 325f), Range(rng, -325f, 325f));
                if (!Wild(p, 4f)) continue;
                float h = _kit.GroundAt(p.x, p.y);
                if (h < WaterLevel - 0.4f || h > WaterLevel + 0.3f) continue;
                Place("Reeds", plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.7f, 1.1f), Collide.None, sink: 0.05f);
                i++;
            }
        }

        // ------------------------------------------------------------------ creatures and people

        private static void CreateSpawns(System.Random rng)
        {
            // Solo foes keep `spacing` apart from everything already placed (farther than they notice a player), so a careful
            // player pulls them one at a time; the orcs stand closer round their fires on purpose.
            var occupied = new List<Vector2>();
            void Pack(int creature, Vector2 center, float radius, int count, float wander, float spacing = 0f, Func<Vector2, bool> allowed = null,
                bool inHold = false)
            {
                int placed = 0;
                for (int tries = 0; placed < count && tries < count * 200; tries++)
                {
                    var p = Around(rng, center, radius);
                    bool ground = inHold ? RoadDistance(p) > 4f : Wild(p, 7f);
                    if (!ground || (allowed != null && !allowed(p)) || !_kit.Dry(p, 0.2f) || _kit.Steepness(p) > 30f) continue;
                    bool crowded = false;
                    foreach (var other in occupied) crowded |= Vector2.Distance(p, other) < spacing;
                    if (crowded) continue;
                    _kit.Spawn(creature, p.x, p.y, Range(rng, 0f, 360f), wander);
                    occupied.Add(p);
                    placed++;
                }
                if (placed < count) Debug.LogWarning($"[AmberfallBuilder] placed {placed} of {count} creatures {creature} around {center}");
            }
            void One(int creature, Vector2 at, float yaw, float wander = 0f)
            {
                _kit.Spawn(creature, at.x, at.y, yaw, wander);
                occupied.Add(at);
            }

            // Coppergate.
            var c = Coppergate;
            _kit.Spawn(HaddaBrask, c.x - 15f, c.y - 3f, 90f);
            _kit.Spawn(CorwinBale, c.x + 28f, c.y + 4f, 270f);
            _kit.Spawn(DagnaCopperhand, c.x + 17f, c.y - 12f, 300f);
            _kit.Spawn(MabliStout, c.x - 2f, c.y + 14f, 180f);
            _kit.Spawn(OttisVarn, c.x + 9f, c.y + 5f, 200f);
            _kit.Spawn(OstlerHalloway, c.x - 22f, c.y + 13f, 120f);
            _kit.Spawn(PitPony, c.x - 27f, c.y + 17f, 200f);
            _kit.Spawn(PitPony, c.x - 28f, c.y + 10f, 160f);
            // Amberwatch.
            var a = Amberwatch;
            _kit.Spawn(RhosynAshford, a.x + 1f, a.y + 7f, 180f);
            _kit.Spawn(AnselmHart, a.x - 10f, a.y + 9f, 135f);
            _kit.Spawn(IvoBrandt, a.x + 10f, a.y - 9f, 270f);
            _kit.Spawn(HettaLark, a.x - 5f, a.y - 10f, 30f);

            // Levels 20-23: boars in the woods and meadows north of Coppergate, bears at the edges under the crags, Old
            // Rustbristle in his wallow; crawlers in the upper works, the Broodmother in the gallery mouth.
            One(OldRustbristle, RustbristleWallow, Face(RustbristleWallow, AmberWoods), 2f);
            bool AwayFromRustbristle(Vector2 p) => Vector2.Distance(p, RustbristleWallow) > 28f;
            Pack(AmberwoodBoar, new Vector2(-60f, 110f), 70f, 12, 4f, spacing: 22f, allowed: AwayFromRustbristle);
            Pack(AmberwoodBoar, new Vector2(10f, 150f), 50f, 5, 4f, spacing: 22f, allowed: AwayFromRustbristle);
            Pack(CragBear, new Vector2(-140f, 190f), 50f, 5, 3f, spacing: 24f, allowed: AwayFromRustbristle);
            Pack(CragBear, new Vector2(40f, 235f), 45f, 4, 3f, spacing: 24f, allowed: AwayFromRustbristle);
            One(BroodmotherKesh, GalleryMouth, Face(GalleryMouth, UpperWorks), 1.5f);
            // Off the mine road and apart from each other, so the way in does not pull two at once.
            bool InWorks(Vector2 p) => Vector2.Distance(p, GalleryMouth) > 22f && Vector2.Distance(p, DeepGate) > 10f && RoadDistance(p) > 9f;
            Pack(CopperbackCrawler, UpperWorks, 40f, 8, 3f, spacing: 19f, allowed: InWorks);

            // Levels 23-26: raiders along the Highland Road, the hold's orcs at their fires, shamans at the totems, Grukka at the gate.
            One(GrukkaIronhide, GrukkasGate, Face(GrukkasGate, SplitrockHold) + 180f, 1f);
            bool AwayFromGrukka(Vector2 p) => Vector2.Distance(p, GrukkasGate) > 24f;
            Pack(SplitrockRaider, new Vector2(160f, -30f), 40f, 6, 4f, spacing: 20f, allowed: AwayFromGrukka);
            // Inside the palisade and round the camp outside it, clear of the tents (the hold's middle is their fires).
            bool InCamp(Vector2 p) => AwayFromGrukka(p) && Vector2.Distance(p, SplitrockHold) > 6f;
            Pack(SplitrockRaider, SplitrockHold, 48f, 9, 2f, spacing: 13f, allowed: InCamp, inHold: true);
            Pack(SplitrockShaman, SplitrockHold, 44f, 7, 1.5f, spacing: 13f, allowed: InCamp, inHold: true);

            // Levels 25-27: the slatebound on the crags; the Colossus on its shelf.
            One(OreboundColossus, ColossusShelf, Face(ColossusShelf, SlateCrags), 1.5f);
            bool AwayFromColossus(Vector2 p) => Vector2.Distance(p, ColossusShelf) > 30f;
            Pack(Slatebound, SlateCrags, 75f, 14, 3f, spacing: 21f, allowed: AwayFromColossus);

            // Levels 27-30: the deep pit: golems in the rock, Kragg's ironguard round the seal, Kragg at the bottom.
            One(KraggTheBreaker, KraggsFloor, Face(KraggsFloor, DeepPit), 1f);
            bool AwayFromKragg(Vector2 p) => Vector2.Distance(p, KraggsFloor) > 22f && Vector2.Distance(p, DeepGate) > 12f;
            Pack(DeepstoneGolem, DeepPit, 36f, 8, 2f, spacing: 15f, allowed: AwayFromKragg);
            Pack(SplitrockIronguard, DeepPit + new Vector2(0f, -8f), 30f, 6, 1.5f, spacing: 11f, allowed: AwayFromKragg);
        }

        /// <summary>
        /// Copper veins in the upper works' walls ("Copper for the Forge"), broken seal-stones round the Old Seal in the
        /// deep pit ("Seal-Stones"), and highland strongboxes (one of each pool out at a time).
        /// </summary>
        private static void CreateObjects(System.Random rng)
        {
            Physics.SyncTransforms();
            Vector2 Clear(Vector2 at)
            {
                for (int ring = 0; ring <= 60; ring++)
                {
                    int steps = ring == 0 ? 1 : 8 + ring * 2;
                    for (int i = 0; i < steps; i++)
                    {
                        float an = i * Mathf.PI * 2f / steps;
                        var q = at + new Vector2(Mathf.Cos(an), Mathf.Sin(an)) * (ring * 0.5f);
                        float ground = _kit.GroundAt(q.x, q.y);
                        if (ground < WaterLevel + 0.2f || _kit.Steepness(q) > 32f) continue;
                        bool blocked = false;
                        foreach (var hit in Physics.OverlapBox(new Vector3(q.x, ground + 0.5f, q.y), new Vector3(0.9f, 0.4f, 0.9f)))
                            if (!(hit is TerrainCollider)) blocked = true;
                        if (!blocked) return q;
                    }
                }
                Debug.LogWarning($"[AmberfallBuilder] no clear spot near {at}");
                return at;
            }
            for (int i = 0; i < 12; i++)
            {
                float an = i * 30f + Range(rng, -10f, 10f);
                var at = Clear(At(UpperWorks, an, Range(rng, 18f, 34f)));
                _kit.ObjectSpawn(CopperVeinObject, at.x, at.y, Range(rng, 0f, 360f));
            }
            for (int i = 0; i < 10; i++)
            {
                var at = Clear(At(KraggsFloor + new Vector2(0f, 18f), i * 36f + Range(rng, -12f, 12f), Range(rng, 12f, 24f)));
                _kit.ObjectSpawn(SealStoneObject, at.x, at.y, Range(rng, 0f, 360f));
            }
            // Copper deposits anyone can dig for Dagna's forge: in the upper works between the quest's veins, and on the crags.
            for (int i = 0; i < 8; i++)
            {
                var at = Clear(At(UpperWorks, i * 45f + 15f + Range(rng, -8f, 8f), Range(rng, 24f, 38f)));
                _kit.ObjectSpawn(CopperDepositObject, at.x, at.y, Range(rng, 0f, 360f));
            }
            for (int i = 0; i < 8; i++)
            {
                var at = Clear(At(SlateCrags, i * 45f + Range(rng, -12f, 12f), Range(rng, 20f, 60f)));
                _kit.ObjectSpawn(CopperDepositObject, at.x, at.y, Range(rng, 0f, 360f));
            }
            // Feed sacks spilt along the trade road below Coppergate, round the cart the boars ran off it.
            for (int i = 0; i < 9; i++)
            {
                float an = i * 40f + Range(rng, -12f, 12f);
                var at = Clear(At(FeedCart, an, Range(rng, 6f, 22f)));
                _kit.ObjectSpawn(FeedSackObject, at.x, at.y, Range(rng, 0f, 360f));
            }
            void Box(int pool, Vector2 at, Vector2 facing)
            {
                var spot = Clear(at);
                _kit.ObjectSpawn(HighlandStrongbox, spot.x, spot.y, Face(spot, facing), pool);
            }
            Box(12, AmberWoods + new Vector2(-40f, 30f), AmberWoods);
            Box(12, AmberWoods + new Vector2(50f, -20f), AmberWoods);
            Box(12, RustbristleWallow + new Vector2(30f, -20f), RustbristleWallow);
            Box(13, UpperWorks + new Vector2(24f, 16f), UpperWorks);
            Box(13, UpperWorks + new Vector2(-12f, 28f), UpperWorks);
            Box(13, SplitrockHold + new Vector2(-6f, 8f), SplitrockHold);
            Box(14, SlateCrags + new Vector2(-30f, 20f), SlateCrags);
            Box(14, SlateCrags + new Vector2(40f, -10f), SlateCrags);
            Box(14, DeepPit + new Vector2(20f, 8f), DeepPit);
        }

        /// <summary>Warm light in the hubs and forts and at the orcs' fires; copper glow in the deep pit and the crags.</summary>
        private static void CreateLights()
        {
            var parent = ZoneKit.Group("Lights");
            var warm = new Color(1f, 0.72f, 0.38f);
            var fire = new Color(1f, 0.6f, 0.25f);
            var c = Coppergate;
            _kit.PointLight(parent, c.x, c.y, 1.2f, fire, 11f, 2.2f);
            _kit.PointLight(parent, c.x + 20f, c.y - 14f, 1.2f, fire, 9f, 2f);
            foreach (var (x, z) in new[] { (-7f, -7f), (7f, -7f), (-7f, 12f), (7f, 12f) })
                _kit.PointLight(parent, c.x + x, c.y + z, 2.6f, warm, 8f, 1.4f);
            foreach (float angle in new[] { 0f, 90f, 180f, 270f })
            {
                var at = At(c, angle, CoppergateRadius + 3f);
                _kit.PointLight(parent, at.x, at.y, 2.6f, warm, 9f, 1.4f);
            }
            var a = Amberwatch;
            _kit.PointLight(parent, a.x - 6f, a.y - 6f, 1.2f, fire, 10f, 2f);
            foreach (var (x, z) in new[] { (-5f, -16f), (5f, -16f), (8f, 6f), (-8f, 6f) })
                _kit.PointLight(parent, a.x + x, a.y + z, 2.6f, warm, 8f, 1.4f);
            var s = SplitrockHold;
            foreach (var (x, z) in new[] { (-4f, 2f), (4f, 12f), (-34f, -14f), (34f, -30f), (-12f, 38f) })
                _kit.PointLight(parent, s.x + x, s.y + z, 1.2f, new Color(1f, 0.55f, 0.22f), 10f, 1.8f);
            var copper = new Color(1f, 0.55f, 0.25f);
            _kit.PointLight(parent, KraggsFloor.x, KraggsFloor.y - 4f, 2.5f, copper, 22f, 2.6f);
            _kit.PointLight(parent, DeepPit.x, DeepPit.y, 3f, copper, 30f, 2f);
            _kit.PointLight(parent, UpperWorks.x + 8f, UpperWorks.y + 24f, 2.6f, warm, 9f, 1.4f);
            _kit.PointLight(parent, ColossusShelf.x, ColossusShelf.y, 3f, copper, 18f, 2f);
            _kit.PointLight(parent, EastGate.x, EastGate.y, 1.2f, fire, 8f, 1.4f);
        }

        private static void CreateMapInfo()
        {
            _kit.CreateMapInfo("Amberfall Highlands", "music_amberfall", "amb_wilds", Coppergate + new Vector2(0f, -18f), 0f, new[]
            {
                new MapArea { name = "Coppergate", center = Coppergate, radius = CoppergateRadius + 8f, music = "music_mirewatch", ambience = "amb_village", rest = true },
                new MapArea { name = "Amberwatch", center = Amberwatch, radius = AmberwatchRadius + 8f, music = "music_mirewatch", ambience = "amb_village", rest = true },
                new MapArea { name = "Splitrock Hold", center = SplitrockHold, radius = SplitrockRadius + 26f, music = "music_drowned" },
                new MapArea { name = "The Old Seal", center = KraggsFloor, radius = 22f, music = "music_boss" },
                new MapArea { name = "Copperdeep's Deep Pit", center = DeepPit, radius = 48f, music = "music_copperdeep", ambience = "amb_ruins" },
                new MapArea { name = "Copperdeep", center = UpperWorks, radius = 52f, music = "music_copperdeep", ambience = "amb_ruins" },
                new MapArea { name = "Old Rustbristle's Wallow", center = RustbristleWallow, radius = 18f },
                new MapArea { name = "The Rainshadow Gap", center = WestGate, radius = 34f },
                new MapArea { name = "The East Pass", center = EastGate, radius = 30f },
                new MapArea { name = "The Amber Tarn", center = AmberTarn, radius = 60f },
                new MapArea { name = "The Slate Crags", center = SlateCrags, radius = 95f, music = "music_drowned" },
                new MapArea { name = "The Amber Woods", center = AmberWoods, radius = 150f, music = "music_greywood", ambience = "amb_forest" },
            });
        }
    }
}
