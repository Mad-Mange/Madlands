using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Collide = Madlands.Client.Editor.ZoneKit.Collide;

namespace Madlands.Client.Editor
{
    /// <summary>
    /// Generates Rotwood Marsh (map 2, World_0002, docs/zones/rotwood.md) from code with <see cref="ZoneKit"/> and
    /// exports it to content/maps/0002/: a flooded forest 768 m across behind the mountains east of Hollowmere. A raised
    /// causeway runs from the west pass (the road from Reedfen) to Reedwatch, the hub on its island, and on over the
    /// troll bridge to Mirecross and the Sunken Coven; branches lead to the Leech Pools, Spider Hollow and the Drowned
    /// Grove. The east pass leads on to the Amberfall Highlands. Levels 13-20: a trail up the creek from the bridge to Snapjaw
    /// Creek and Pike's Landing; a track south from the east causeway to Fenhold, the soldiers' forward camp, on to the
    /// trolls of the Mudgut Wallows and to Blackwater Fen, where the Drowned Abbey stands beside the Shard Pool. Places are
    /// constants here; quests use the same numbers.
    ///   Batch: Unity -batchmode -projectPath client -executeMethod Madlands.Client.Editor.RotwoodBuilder.BuildFromCommandLine
    /// </summary>
    public static class RotwoodBuilder
    {
        public const int MapId = 2;
        private const float Size = 768f;
        private const float MaxHeight = 160f;
        public const float WaterLevel = 21f;

        // Places (x = east, z = north), meters.
        public static readonly Vector2 WestGate = new Vector2(-335f, -20f);
        public static readonly Vector2 Reedwatch = new Vector2(-160f, -40f);
        private const float ReedwatchRadius = 38f;
        public static readonly Vector2 LeechPools = new Vector2(-110f, -205f);
        public static readonly Vector2 SpiderHollow = new Vector2(-235f, 175f);
        public static readonly Vector2 DrownedGrove = new Vector2(95f, -115f);
        public static readonly Vector2 TrollBridge = new Vector2(62f, 70f);
        public static readonly Vector2 Mirecross = new Vector2(150f, 132f);
        private const float MirecrossRadius = 24f;
        public static readonly Vector2 CovenShallows = new Vector2(232f, 222f);
        public static readonly Vector2 SunkenCoven = new Vector2(292f, 292f);
        public static readonly Vector2 EastGate = new Vector2(336f, 42f);
        /// <summary>Clearings in Spider Hollow where the spiders gather: no trees, so a fight there can be seen.</summary>
        private static readonly Vector2[] SpiderClearings =
        {
            SpiderHollow + new Vector2(-30f, 25f), SpiderHollow + new Vector2(28f, -12f), SpiderHollow + new Vector2(0f, 48f),
            SpiderHollow + new Vector2(-48f, -22f), SpiderHollow + new Vector2(42f, 34f),
        };
        /// <summary>Wide enough that the camera behind a fighter in the middle stays out of the trees too.</summary>
        private const float ClearingRadius = 16f;
        // The three contaminated pools of "Something in the Water".
        public static readonly Vector2 Stillpool = new Vector2(-62f, -112f);
        public static readonly Vector2 Greenrush = new Vector2(-236f, 62f);
        public static readonly Vector2 Witchlight = new Vector2(28f, -22f);
        // Levels 13-20 (docs/zones/rotwood.md).
        /// <summary>The creek north of the bridge, where the snapjaws lie; Pike's Landing, the fishers' camp, at its head.</summary>
        public static readonly Vector2 SnapjawCreek = new Vector2(8f, 205f);
        public static readonly Vector2 PikesLanding = new Vector2(-4f, 262f);
        /// <summary>Old Ironjaw's bank, downstream of the landing: far enough that searching the landing does not wake him.</summary>
        public static readonly Vector2 IronjawBank = new Vector2(-12f, 226f);
        public static readonly Vector2 Fenhold = new Vector2(200f, -30f);
        private const float FenholdRadius = 20f;
        public static readonly Vector2 MudgutWallows = new Vector2(250f, -140f);
        public static readonly Vector2 GorgingPit = new Vector2(262f, -160f);
        /// <summary>Warchief Hrugg's heap of bones at the wallows' edge, out of reach of whoever looks into the pit.</summary>
        public static readonly Vector2 HruggsSeat = new Vector2(272f, -108f);
        public static readonly Vector2 BlackwaterFen = new Vector2(125f, -250f);
        public static readonly Vector2 DrownedAbbey = new Vector2(85f, -258f);
        /// <summary>The abbey's broken door, where the track from Fenhold ends ("Where the Light Went").</summary>
        public static readonly Vector2 AbbeyGate = new Vector2(88f, -226f);
        /// <summary>Vessa at the abbey's altar, deep enough inside that a visit to the door does not draw her.</summary>
        public static readonly Vector2 VessaAltar = new Vector2(80f, -272f);
        /// <summary>The pool with the piece of the shard in it; the Blackwater Heart stands on its island.</summary>
        public static readonly Vector2 ShardPool = new Vector2(165f, -262f);
        /// <summary>Where the quest looks at the pool from: far enough from the Heart not to wake it.</summary>
        public static readonly Vector2 ShardPoolShore = new Vector2(150f, -222f);

        /// <summary>The causeway and its branches (raised above the water, painted as a path).</summary>
        private static readonly Vector2[][] Roads =
        {
            new[] { new Vector2(-384f, -20f), WestGate, new Vector2(-290f, -28f), new Vector2(-240f, -40f), new Vector2(-196f, -40f) },
            new[] { new Vector2(-124f, -40f), new Vector2(-60f, -30f), new Vector2(0f, -5f), new Vector2(35f, 35f), TrollBridge, new Vector2(95f, 100f), new Vector2(130f, 124f) },
            new[] { new Vector2(-160f, -78f), new Vector2(-145f, -130f), new Vector2(-122f, -168f) },
            new[] { new Vector2(-160f, -2f), new Vector2(-185f, 60f), new Vector2(-212f, 118f) },
            new[] { new Vector2(166f, 146f), new Vector2(200f, 178f), new Vector2(222f, 206f) },
            new[] { new Vector2(172f, 124f), new Vector2(225f, 105f), new Vector2(290f, 70f), EastGate, new Vector2(384f, 42f) },
            new[] { new Vector2(0f, -5f), new Vector2(40f, -55f), new Vector2(78f, -98f) },
            // Up the creek's east bank from the bridge to Pike's Landing.
            new[] { new Vector2(95f, 100f), new Vector2(75f, 150f), new Vector2(45f, 200f), new Vector2(18f, 245f), PikesLanding + new Vector2(6f, -2f) },
            // South from the east causeway to Fenhold, and on from its gates to the wallows and to Blackwater's abbey.
            new[] { new Vector2(225f, 105f), new Vector2(220f, 40f), Fenhold + new Vector2(0f, 24f) },
            new[] { Fenhold + new Vector2(10f, -22f), new Vector2(222f, -80f), new Vector2(232f, -102f) },
            new[] { Fenhold + new Vector2(-12f, -20f), new Vector2(170f, -110f), new Vector2(150f, -175f), new Vector2(118f, -210f), AbbeyGate },
        };

        /// <summary>
        /// Where the causeway crosses the creek, and the causeway's heading there: the troll bridge spans the creek here.
        /// The creek meanders, so it crosses some meters past <see cref="TrollBridge"/> (the causeway's bend); a bridge on
        /// the bend itself once stood on dry causeway, the creek dammed to both sides of it.
        /// </summary>
        private static readonly (Vector2 at, float yaw) BridgeCrossing = FindBridgeCrossing();

        /// <summary>Half the bridge's length (the model is 10 m long, placed at scale 1.1).</summary>
        private const float BridgeHalfLength = 5.5f;

        /// <summary>Level islands: the hubs, the gates and the coven's doorstep.</summary>
        private static readonly (Vector2 center, float radius, float height)[] Pads =
        {
            (Reedwatch, ReedwatchRadius + 6f, WaterLevel + 1.7f), (Mirecross, MirecrossRadius + 4f, WaterLevel + 1.5f),
            (WestGate, 12f, WaterLevel + 1.6f), (EastGate, 12f, WaterLevel + 1.6f), (SunkenCoven + new Vector2(-14f, -14f), 9f, WaterLevel + 0.9f),
            (Fenhold, FenholdRadius + 4f, WaterLevel + 1.5f), (PikesLanding, 9f, WaterLevel + 1.1f), (ShardPool, 7f, WaterLevel + 0.8f),
        };

        private const int RotwoodLeech = 50, BogSpider = 51, BogboundDead = 52, CovenAcolyte = 53, SisterMorrow = 54, Gutrot = 55, OldBloatback = 56, MotherRotmaw = 57;
        private const int WardenYsolde = 60, HerbalistBrin = 61, InnkeeperDorrit = 62, TraderMossel = 63, CaptainHale = 64, WardenOstra = 65;
        private const int SergeantCrane = 66, MenderOsric = 67, QuartermasterWynn = 68, LieutenantVane = 69, BrotherHalvard = 70, CookBarra = 71;
        private const int Snapjaw = 72, OldIronjaw = 73, MudgutTroll = 74, MudgutBonecaster = 75, WarchiefHrugg = 76, Rotshard = 77,
            BlackwaterKnight = 78, Vessa = 79, BlackwaterHeart = 80;
        private const int MossyChest = 4, RotshardGrowth = 5, SunkenStrongbox = 6;

        private static ZoneKit _kit;

        [MenuItem("Madlands/Rebuild Rotwood Marsh (World_0002)")]
        public static void BuildMenu()
        {
            if (!EditorUtility.DisplayDialog("Rebuild Rotwood Marsh", "Regenerates World_0002 from code and overwrites manual edits to it. Continue?", "Rebuild", "Cancel"))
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
                // A low sun through the haze; olive-teal mist that closes in sooner than Hollowmere's blue air.
                SunRotation = Quaternion.Euler(34f, -50f, 0f), SunColor = new Color(1f, 0.88f, 0.7f), SunIntensity = 1.25f,
                FogColor = new Color(0.43f, 0.5f, 0.42f), FogStart = 55f, FogEnd = 420f,
                AmbientSky = new Color(0.46f, 0.55f, 0.5f), AmbientEquator = new Color(0.4f, 0.45f, 0.35f), AmbientGround = new Color(0.22f, 0.22f, 0.16f),
                // A damp, washed-out sky, grey-green toward the horizon rather than Hollowmere's clear blue.
                Skybox = _kit.Sky(new Color(0.42f, 0.5f, 0.44f), new Color(0.3f, 0.32f, 0.26f), 1.7f, 1.15f),
            });
            CreateReedwatch();
            CreateMirecross();
            CreateFenhold();
            CreateBoardwalks();
            CreateGates();
            CreateLandmarks();
            CreateSouthEast(new System.Random(3105));
            CreateWilds(new System.Random(3101));
            CreateMountainsides(new System.Random(3107));
            CreateSpawns(new System.Random(3102));
            CreateChests();
            CreateGrowths(new System.Random(3106));
            CreateLights();
            PlantGroundCover(new System.Random(3103));
            CreateMapInfo();
            Debug.Log("[RotwoodBuilder] " + _kit.SaveAndExport(scene));
        }

        // ------------------------------------------------------------------ terrain shape

        private static float N(float x, float z, float f, float a, float s = 0f) => ZoneKit.Noise(x, z, f, a, s);
        private static float Near(float x, float z, Vector2 c, float r) => ZoneKit.Influence(x, z, c, r);
        private static float Smooth(float t) => ZoneKit.Smooth01(t);
        private static float RoadDistance(Vector2 p) => ZoneKit.DistanceToLines(p, Roads);

        /// <summary>The creek under the troll bridge: from the north-west past the bridge to the south-east.</summary>
        private static float CreekDistance(float x, float z)
        {
            float cx = TrollBridge.x - (z - TrollBridge.y) * 0.45f + 9f * Mathf.Sin(z * 0.035f);
            return z < -150f || z > 330f ? 999f : Mathf.Abs(x - cx);
        }

        /// <summary>The point of the causeway's two legs either side of <see cref="TrollBridge"/> nearest the creek's middle.</summary>
        private static (Vector2, float) FindBridgeCrossing()
        {
            var legs = new[] { (new Vector2(35f, 35f), TrollBridge), (TrollBridge, new Vector2(95f, 100f)) };
            var best = (TrollBridge, 0f);
            float nearest = float.MaxValue;
            foreach (var (from, to) in legs)
                for (int i = 0; i <= 1000; i++)
                {
                    var p = Vector2.Lerp(from, to, i / 1000f);
                    float d = CreekDistance(p.x, p.y);
                    if (d >= nearest) continue;
                    nearest = d;
                    best = (p, Face(from, to));
                }
            return best;
        }

        /// <summary>Ridged noise, 0..1: 1 along sharp crests, falling away into the valleys between them.</summary>
        private static float Ridge(float x, float z, float frequency, float seed)
        {
            float n = 1f - Mathf.Abs(Mathf.PerlinNoise(x * frequency + seed, z * frequency - seed * 0.7f) * 2f - 1f);
            return n * n;
        }

        /// <summary>Stairs: <paramref name="v"/> rounded down to steps of <paramref name="step"/>, each rising over the last <paramref name="rise"/> of it.</summary>
        private static float Terrace(float v, float step, float rise)
        {
            float t = v / step, i = Mathf.Floor(t);
            return (i + Smooth((t - i - (1f - rise)) / rise)) * step;
        }

        /// <summary>
        /// The mountains around the marsh, opened into passes where the causeway leaves west and east: crags with sharp
        /// ridges running down them, some flanks stepped into bands of cliff with ledges between.
        /// </summary>
        private static float Mountains(float x, float z)
        {
            float edge = Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) + N(x, z, 0.01f, 22f, 23f);
            float rim = Mathf.Max(0f, edge - 300f) / 90f;
            float m = rim * rim * 75f + Smooth((edge - 300f) / 50f) * (N(x, z, 0.025f, 9f, 17f) + N(x, z, 0.08f, 2f, 29f));
            float crags = Smooth((edge - 320f) / 40f);
            m += crags * (Ridge(x, z, 0.016f, 61f) * 16f + Ridge(x, z, 0.043f, 67f) * 5f);
            float cliffs = Smooth(N(x, z, 0.008f, 1f, 73f) * 2.2f + 0.5f);
            float stepped = Terrace(m + N(x, z, 0.015f, 6f, 71f) + N(x, z, 0.05f, 1.5f, 75f), 9f, 0.4f);
            m = Mathf.Lerp(m, stepped, Smooth((m - 5f) / 10f) * cliffs);
            // The causeway leaves through the rim at both ends: the mountains open along it.
            float pass = Mathf.Max(Near(x, z, new Vector2(-372f, -20f), 60f), Near(x, z, new Vector2(372f, 42f), 60f));
            pass = Mathf.Max(pass, 1f - Smooth((RoadDistance(new Vector2(x, z)) - 8f) / 22f));
            return m * (1f - Mathf.Clamp01(pass * 1.2f));
        }

        public static float HeightAt(float x, float z)
        {
            var p = new Vector2(x, z);
            // The marsh floor: hummocks just above the water with pools between them.
            float h = WaterLevel + 0.3f + N(x, z, 0.012f, 0.9f) + N(x, z, 0.045f, 0.5f, 3f) + N(x, z, 0.11f, 0.15f, 7f);
            // Spider Hollow is the wet woodland on higher ground; the Leech Pools and the coven's shallows lie lower.
            h += Near(x, z, SpiderHollow, 150f) * (2.2f + N(x, z, 0.02f, 1.4f, 11f));
            h -= Near(x, z, LeechPools, 85f) * 0.8f;
            h -= Near(x, z, CovenShallows, 75f) * 1.1f;
            h -= Near(x, z, SunkenCoven, 45f) * 1.3f;
            h -= Near(x, z, DrownedGrove, 70f) * 0.4f;
            // Levels 13-20: Fenhold on a dry rise; the wallows churned mud with the Gorging Pit's shallow water in their middle;
            // Blackwater lower than the rest, the abbey on its half-drowned mound and the Shard Pool deepest (still wadeable).
            h += Near(x, z, Fenhold, 60f) * 0.6f;
            h += Near(x, z, MudgutWallows, 70f) * 0.3f;
            h -= Near(x, z, GorgingPit, 16f) * 1.0f;
            h -= Near(x, z, BlackwaterFen, 95f) * 0.5f;
            h += Near(x, z, DrownedAbbey, 32f) * 1.1f;
            h -= Near(x, z, ShardPool, 30f) * 1.0f;
            // The abbey's floor: dry flagstones inside its walls, its edges running down into the fen.
            float abbey = Vector2.Distance(p, DrownedAbbey);
            if (abbey < 30f) h = Mathf.Max(h, Mathf.Lerp(WaterLevel + 0.7f + N(x, z, 0.1f, 0.12f, 37f), h, Smooth((abbey - 18f) / 12f)));
            // The creek: a channel of deeper (still wadeable) water under the troll bridge.
            float creek = CreekDistance(x, z);
            if (creek < 14f) h = Mathf.Lerp(WaterLevel - 0.9f, h, Smooth((creek - 4f) / 10f));
            h += Mountains(x, z);

            // The causeway rides above the water, its shoulders sloping down into the marsh.
            float road = RoadDistance(p);
            float causeway = WaterLevel + 1.35f + N(x, z, 0.05f, 0.12f, 13f);
            if (road < 10f) h = Mathf.Lerp(Mathf.Max(h, causeway), h, Smooth((road - 3.5f) / 6.5f));
            // Under the troll bridge the creek cuts through the causeway between steep banks, which the bridge's ends rest
            // on; shallower than the rest of the creek, so the bridge's posts reach its bed.
            float bridge = Vector2.Distance(p, BridgeCrossing.at);
            if (bridge < 14f)
            {
                float cut = Mathf.Lerp(WaterLevel - 0.5f, h, Smooth((creek - 2.5f) / 2.5f));
                h = Mathf.Lerp(Mathf.Min(h, cut), h, Smooth((bridge - 9f) / 5f));
            }
            // Islands for the hubs and the gates.
            foreach (var (center, radius, height) in Pads)
            {
                float f = Vector2.Distance(p, center) / radius;
                if (f < 1.6f) h = Mathf.Lerp(height + N(x, z, 0.08f, 0.08f, 31f), h, Smooth((f - 1f) / 0.6f));
            }
            return Mathf.Clamp(h, 1f, MaxHeight - 1f);
        }

        // ------------------------------------------------------------------ terrain paint

        private const int MossLayer = 0, ReedbedLayer = 1, MudLayer = 2, PathLayer = 3, RockLayer = 4, ForestLayer = 5;

        private static void CreateTerrain()
        {
            var layers = new[]
            {
                _kit.Layer("RotwoodMoss", 61, 6f, 0.08f, 0.5f, c => GroundPainter.Grass(c, "#3a4a24", "#4f5f2c", "#2c3a1a", "#66733a", "#5b6a3a", 8000)),
                _kit.Layer("RotwoodReedbed", 62, 7f, 0.08f, 0.5f, c => GroundPainter.Grass(c, "#5a5a30", "#76703c", "#45462a", "#9a8f52", "#7c7d46", 7000)),
                _kit.Layer("RotwoodMud", 63, 5f, 0.4f, 0.6f, c => GroundPainter.Mud(c, "#2f2b1e", "#433b28", "#26261a", "#5c5644")),
                _kit.Layer("RotwoodPath", 64, 4f, 0.12f, 0.8f, c => GroundPainter.Dirt(c, "#4a3a28", "#634e34", "#3d3122", "#7d6b52", 260)),
                _kit.Layer("RotwoodRock", 65, 9f, 0.12f, 1f, c => GroundPainter.Rock(c, "#4f4d44", "#78746a", "#2f2d28", "#4c5a32")),
                _kit.Layer("RotwoodForest", 66, 5f, 0.06f, 0.7f, c => GroundPainter.Forest(c, "#25301c", "#36412a", "#3c5228",
                    new[] { "#5a4a2a", "#6b5a2e", "#4a4a24", "#7a5226", "#40381f" }, 2400)),
            };
            _kit.CreateTerrain(layers, (x, z, steep, w) =>
            {
                var p = new Vector2(x, z);
                float height = HeightAt(x, z);
                float rock = Mathf.Max(Smooth((steep - 28f) / 9f), Smooth((height - 40f) / 20f) * 0.7f);
                float road = 1f - Smooth((RoadDistance(p) - 2.4f) / 1.8f);
                float hubs = Mathf.Max(Mathf.Max(Near(x, z, Reedwatch, ReedwatchRadius - 4f) * 1.6f, Near(x, z, Mirecross, MirecrossRadius) * 1.6f),
                                 Near(x, z, Fenhold, FenholdRadius) * 1.6f) * Smooth(N(x, z, 0.12f, 1f, 85f) + 0.7f);
                // The abbey's old flagstones show through the moss.
                rock = Mathf.Max(rock, Near(x, z, DrownedAbbey, 24f) * Smooth(N(x, z, 0.2f, 1f, 89f) + 0.4f));
                float path = Mathf.Clamp01(Mathf.Max(road, hubs));
                float mud = Mathf.Max(Smooth((WaterLevel + 0.85f - height) / 0.9f), Near(x, z, MudgutWallows, 62f) * 1.5f * Smooth(N(x, z, 0.05f, 1f, 93f) + 0.6f));
                float forest = Mathf.Clamp01(Near(x, z, SpiderHollow, 150f) * 2.2f + Near(x, z, DrownedGrove, 80f) * 1.4f) * Smooth(N(x, z, 0.03f, 1f, 3f) + 0.6f);
                // Peat: dark patches of leaf litter out in the marsh, so the moss is not one even green.
                forest = Mathf.Max(forest, Smooth(N(x, z, 0.035f, 1f, 105f) * 1.8f - 0.35f) * 0.75f);
                // The mountains' foot is wooded (the trees of CreateMountainsides stand there), their upper slopes dry grass
                // between the stone.
                float above = height - WaterLevel;
                forest = Mathf.Max(forest, Smooth((above - 4f) / 4f) * (1f - Smooth((above - 26f) / 10f)) * Smooth(N(x, z, 0.04f, 1f, 109f) + 0.7f));
                float alpine = Smooth((above - 18f) / 12f) * Smooth(N(x, z, 0.03f, 1f, 101f) * 1.5f + 0.5f);
                float reeds = Mathf.Max(Smooth(N(x, z, 0.014f, 1f, 87f) * 1.8f + 0.2f) * (1f - Smooth((height - WaterLevel - 1.4f) / 1f)), alpine);

                float left = 1f;
                float Take(float amount)
                {
                    float share = Mathf.Clamp01(amount) * left;
                    left -= share;
                    return share;
                }
                w[RockLayer] = Take(rock);
                w[PathLayer] = Take(path);
                w[MudLayer] = Take(mud);
                w[ForestLayer] = Take(forest);
                w[ReedbedLayer] = Take(reeds);
                w[MossLayer] = left;
            });
        }

        private static readonly string[] Cover = { "GrassTuft", "GrassTall", "Fern", "Pebbles", "GrassTuftMeadow", "BogCotton", "FlowersYellow" };

        private static void PlantGroundCover(System.Random rng)
        {
            _kit.PlantGroundCover(Cover, (x, z, w) =>
            {
                float clump = Smooth(N(x, z, 0.09f, 1f, 91f) + 0.55f);
                float wet = 1f - Smooth((HeightAt(x, z) - WaterLevel - 1.2f) / 0.8f);
                return new[]
                {
                    w[MossLayer] * (0.4f + 1.6f * clump),
                    (w[ReedbedLayer] * 1.6f + wet * 0.8f) * clump * (1f - w[PathLayer]),
                    w[ForestLayer] * Smooth(N(x, z, 0.06f, 1f, 97f) + 0.45f) * 0.7f,
                    w[PathLayer] * (1f - w[PathLayer]) * 1.1f + w[RockLayer] * (1f - w[RockLayer]) * 1.2f,
                    w[ReedbedLayer] * 0.6f * clump,
                    // Bog cotton in white drifts on the wet ground, marsh marigolds in clumps along the water's edge.
                    wet * Smooth(N(x, z, 0.05f, 1f, 107f) * 2f - 0.5f) * 0.9f * (1f - w[PathLayer]),
                    wet * (1f - wet * 0.6f) * Smooth(N(x, z, 0.07f, 1f, 111f) * 2f - 0.5f) * 1.2f * (1f - w[PathLayer]),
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

        /// <summary>Somewhere the wilds may grow: off the causeway, out of the hubs, the gates and the mountains.</summary>
        private static bool Wild(Vector2 p, float roadMargin = 6f)
        {
            if (Mathf.Abs(p.x) > 330f || Mathf.Abs(p.y) > 330f) return false;
            if (RoadDistance(p) < roadMargin) return false;
            foreach (var (center, radius, _) in Pads)
                if (Vector2.Distance(p, center) < radius + 6f) return false;
            return CreekDistance(p.x, p.y) > 3f;
        }

        private static float Face(Vector2 from, Vector2 to) => Mathf.Atan2(to.x - from.x, to.y - from.y) * Mathf.Rad2Deg;

        /// <summary>No trees in the places that must be seen: the landing, the pit, the abbey and the Shard Pool.</summary>
        private static bool OpenPlaceClear(Vector2 p) =>
            Vector2.Distance(p, PikesLanding) > 14f && Vector2.Distance(p, GorgingPit) > 20f && Vector2.Distance(p, HruggsSeat) > 18f
            && Vector2.Distance(p, DrownedAbbey) > 26f && Vector2.Distance(p, ShardPool) > 26f;

        /// <summary>The nearest spot to <paramref name="at"/> whose ground is no deeper than ankle-deep water.</summary>
        private static Vector2 Ashore(Vector2 at, float minHeight)
        {
            for (int ring = 0; ring <= 60; ring++)
            {
                int steps = ring == 0 ? 1 : 8 + ring * 2;
                for (int i = 0; i < steps; i++)
                {
                    float a = i * Mathf.PI * 2f / steps;
                    var q = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (ring * 0.5f);
                    if (_kit.GroundAt(q.x, q.y) >= minHeight) return q;
                }
            }
            Debug.LogWarning($"[RotwoodBuilder] no ground above {minHeight} near {at}");
            return at;
        }

        // ------------------------------------------------------------------ Reedwatch

        /// <summary>
        /// The hub on its island: a palisade with gates west (the causeway from Hollowmere), east (on to Mirecross), north
        /// (Spider Hollow) and south (the Leech Pools); the Dry Boot inn, huts, the trader's tent, a fire in the middle and
        /// a jetty into the water.
        /// </summary>
        private static void CreateReedwatch()
        {
            var parent = ZoneKit.Group("Reedwatch");
            var c = Reedwatch;
            _kit.Palisade(parent, c, ReedwatchRadius, new[] { 0f, 90f, 180f, 270f });
            Place("Watchtower", parent, c.x - 27f, c.y + 27f, 45f);
            Place("Watchtower", parent, c.x + 27f, c.y - 27f, 225f);
            Place("Longhouse", parent, c.x, c.y + 22f, 180f, sink: 0.3f);
            Place("GroveHouse", parent, c.x - 24f, c.y + 2f, 90f, sink: 0.2f);
            Place("GroveHouse", parent, c.x + 24f, c.y + 6f, 270f, sink: 0.2f);
            Place("Cottage", parent, c.x - 18f, c.y - 22f, 30f, sink: 0.3f);
            Place("Cottage", parent, c.x + 16f, c.y - 22f, -30f, sink: 0.3f);
            Place("Tent", parent, c.x + 18f, c.y - 8f, 270f);
            Place("MarketStall", parent, c.x + 12f, c.y + 8f, 200f);
            Place("MarketStall", parent, c.x - 12f, c.y + 8f, 160f);
            Place("Campfire", parent, c.x, c.y, 0f, 1f, Collide.None);
            foreach (var (x, z) in new[] { (-7f, -7f), (7f, -7f), (-7f, 12f), (7f, 12f) })
                Place("LanternPost", parent, c.x + x, c.y + z, x < 0 ? 90f : 270f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("BannerPole", parent, c.x - 6f, c.y - 14f, 200f, 1f, Collide.Trunk, trunkRadius: 0.12f);
            Place("Cauldron", parent, c.x - 14f, c.y - 10f, 0f);
            Place("Mushrooms", parent, c.x - 16f, c.y - 12f, 40f, 1f, Collide.None);
            foreach (var (x, z, yaw) in new[] { (21f, -11f, 10f), (22f, -13f, 35f), (20f, -4f, 70f) })
                Place("Crate", parent, c.x + x, c.y + z, yaw);
            Place("Barrel", parent, c.x + 9f, c.y + 18f, 0f);
            Place("Sacks", parent, c.x - 9f, c.y + 18f, 0f, 1f, Collide.None);
            // A jetty from the south-west shore into the water.
            Place("Dock", parent, c.x - 40f, c.y - 32f, 225f, 1f, Collide.None, sink: 0f);
            Place("Signpost", parent, c.x - ReedwatchRadius - 6f, c.y - 4f, 270f, 1f, Collide.Trunk, trunkRadius: 0.1f);
            Place("Signpost", parent, c.x + ReedwatchRadius + 6f, c.y + 4f, 90f, 1f, Collide.Trunk, trunkRadius: 0.1f);
        }

        /// <summary>
        /// Boardwalks out over the water: from Reedwatch's jetty side across the pond to the south-west, and from Mirecross
        /// out to a fishing platform. Decoration on posts above the water (the way is waded, as everywhere here); a stretch
        /// that would stand on dry ground is left out.
        /// </summary>
        private static void CreateBoardwalks()
        {
            var parent = ZoneKit.Group("Boardwalks");
            void Walk(params Vector2[] path)
            {
                for (int i = 0; i + 1 < path.Length; i++)
                {
                    var a = path[i];
                    var b = path[i + 1];
                    float yaw = Face(a, b) + 180f; // the prop runs along its -Y (its back)
                    int segments = Mathf.Max(1, Mathf.RoundToInt(Vector2.Distance(a, b) / 3.9f));
                    for (int k = 0; k < segments; k++)
                    {
                        var p = Vector2.Lerp(a, b, (float)k / segments);
                        if (_kit.GroundAt(p.x, p.y) > WaterLevel + 0.3f) continue;
                        _kit.Place("Boardwalk", parent, p.x, p.y, yaw, 1f, Collide.None, sink: 0f, y: WaterLevel + 0.02f);
                    }
                }
            }
            var r = Reedwatch;
            Walk(r + new Vector2(-44f, -26f), r + new Vector2(-62f, -48f), r + new Vector2(-70f, -76f), r + new Vector2(-92f, -90f));
            Walk(Mirecross + new Vector2(24f, 6f), Mirecross + new Vector2(44f, 14f), Mirecross + new Vector2(58f, 34f));
            _kit.Place("Dock", parent, Mirecross.x + 60f, Mirecross.y + 38f, Face(Mirecross + new Vector2(58f, 34f), Mirecross + new Vector2(64f, 48f)),
                1f, Collide.None, sink: 0f);
        }

        /// <summary>Mirecross: a soldiers' outpost on a smaller island past the troll bridge.</summary>
        private static void CreateMirecross()
        {
            var parent = ZoneKit.Group("Mirecross");
            var c = Mirecross;
            Place("Watchtower", parent, c.x + 12f, c.y + 14f, 225f);
            Place("Tent", parent, c.x - 10f, c.y + 8f, 120f);
            Place("Tent", parent, c.x + 8f, c.y - 9f, 300f);
            Place("Tent", parent, c.x - 12f, c.y - 8f, 45f);
            Place("Campfire", parent, c.x, c.y, 0f, 1f, Collide.None);
            Place("BannerPole", parent, c.x + 3f, c.y + 6f, 200f, 1f, Collide.Trunk, trunkRadius: 0.12f);
            foreach (var (x, z) in new[] { (-16f, 0f), (16f, 2f), (0f, -16f), (2f, 17f) })
                Place("LanternPost", parent, c.x + x, c.y + z, 0f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            foreach (var (x, z, yaw) in new[] { (-6f, 12f, 20f), (-4.5f, 13f, 50f), (9f, -2f, 0f) })
                Place(yaw > 40f ? "Barrel" : "Crate", parent, c.x + x, c.y + z, yaw);
            foreach (float a in new[] { 20f, 60f, 200f, 240f, 300f })
            {
                float r = a * Mathf.Deg2Rad;
                Place("Fence", parent, c.x + Mathf.Sin(r) * (MirecrossRadius - 2f), c.y + Mathf.Cos(r) * (MirecrossRadius - 2f), a + 90f);
            }
        }

        /// <summary>
        /// Fenhold: Lieutenant Vane's forward camp on a dry rise south of the east causeway. A fence with three ways out (north to
        /// the causeway, south-east to the wallows, south-west to Blackwater), tents, a watchtower, Barra's fire and cookpot.
        /// </summary>
        private static void CreateFenhold()
        {
            var parent = ZoneKit.Group("Fenhold");
            var c = Fenhold;
            Place("Watchtower", parent, c.x - 13f, c.y + 12f, 135f);
            Place("Tent", parent, c.x + 11f, c.y + 9f, 220f);
            Place("Tent", parent, c.x - 12f, c.y - 6f, 70f);
            Place("Tent", parent, c.x + 12f, c.y - 9f, 300f);
            Place("Campfire", parent, c.x, c.y, 0f, 1f, Collide.None);
            Place("Cauldron", parent, c.x + 6f, c.y + 2f, 0f);
            Place("BannerPole", parent, c.x - 3f, c.y + 8f, 200f, 1f, Collide.Trunk, trunkRadius: 0.12f);
            foreach (var (x, z) in new[] { (-6f, 15f), (6f, 15f), (14f, -15f), (-15f, -12f) })
                Place("LanternPost", parent, c.x + x, c.y + z, 0f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            foreach (var (x, z, yaw) in new[] { (8f, 11f, 15f), (9.5f, 12.5f, 50f), (-8f, -12f, 0f), (7f, -14f, 30f) })
                Place(yaw > 40f ? "Barrel" : "Crate", parent, c.x + x, c.y + z, yaw);
            Place("Sacks", parent, c.x + 8f, c.y + 4f, 0f, 1f, Collide.None);
            // A fence round the rise with gaps where the tracks leave: north (0), south-east (155) and south-west (211).
            foreach (float a in new[] { 40f, 75f, 110f, 250f, 285f, 320f })
            {
                float r = a * Mathf.Deg2Rad;
                Place("Fence", parent, c.x + Mathf.Sin(r) * (FenholdRadius - 1f), c.y + Mathf.Cos(r) * (FenholdRadius - 1f), a + 90f);
            }
            Place("Signpost", parent, c.x + 4f, c.y + FenholdRadius + 3f, 0f, 1f, Collide.Trunk, trunkRadius: 0.1f);
        }

        /// <summary>
        /// Levels 13-20: Pike's Landing at the head of the creek; the Mudgut Wallows (troll huts, fires, bone totems and the
        /// crystal round the Gorging Pit, Hrugg's heap of bones); Blackwater Fen (the Drowned Abbey's walls and pillars, the
        /// Shard Pool with the green shard growing out of its island).
        /// </summary>
        private static void CreateSouthEast(System.Random rng)
        {
            var parent = ZoneKit.Group("Levels13to20");
            // Pike's Landing: the fishers' camp, empty, its boats gone; a jetty out into the creek.
            var l = PikesLanding;
            Place("Tent", parent, l.x + 3f, l.y + 4f, 250f);
            Place("Tent", parent, l.x - 2f, l.y - 5f, 300f);
            Place("Dock", parent, l.x - 10f, l.y - 2f, 270f, 1f, Collide.None, sink: 0f);
            Place("Barrel", parent, l.x + 5f, l.y - 2f, 20f);
            Place("Crate", parent, l.x + 6f, l.y - 3.5f, 60f);
            Place("Sacks", parent, l.x + 1f, l.y + 0.5f, 0f, 1f, Collide.None);
            Place("Log", parent, l.x - 4f, l.y + 2f, 80f);
            Place("Signpost", parent, l.x + 8f, l.y - 7f, 200f, 1f, Collide.Trunk, trunkRadius: 0.1f);

            // The Mudgut Wallows: huts round fires, bone totems, stewpots, and the crystal they dig out of the pit.
            var w = MudgutWallows;
            foreach (var (x, z, yaw) in new[] { (-22f, 18f, 140f), (-30f, -8f, 80f), (16f, 26f, 200f), (28f, 2f, 260f), (-8f, -34f, 20f) })
                Place("Tent", parent, w.x + x, w.y + z, yaw);
            foreach (var (x, z) in new[] { (-16f, 6f), (14f, 12f) })
            {
                Place("Campfire", parent, w.x + x, w.y + z, 0f, 1f, Collide.None);
                Place("Cauldron", parent, w.x + x + 3f, w.y + z - 2f, 0f, 1.2f);
            }
            foreach (var (x, z) in new[] { (-34f, 22f), (30f, 30f), (-26f, -30f), (36f, -12f) })
            {
                Place("BannerPole", parent, w.x + x, w.y + z, Range(rng, 0f, 360f), 1f, Collide.Trunk, trunkRadius: 0.12f);
                Place("BeastSkull", parent, w.x + x + 1.5f, w.y + z - 1f, Range(rng, 0f, 360f), 0.8f, Collide.None);
            }
            for (int i = 0; i < 7; i++)
            {
                float a = i * Mathf.PI * 2f / 7f + Range(rng, -0.2f, 0.2f);
                var at = GorgingPit + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Range(rng, 15f, 19f);
                Place("RotshardCluster", parent, at, Range(rng, 0f, 360f), Range(rng, 0.8f, 1.3f), Collide.None, sink: 0.2f);
            }
            Place("RotshardCluster", parent, GorgingPit + new Vector2(3f, -2f), 40f, 1.6f, Collide.None, sink: 0.4f);
            // Hrugg's seat: a heap of bones and a skull as big as a cart, his banner and a fire.
            var s = HruggsSeat;
            Place("BeastSkull", parent, s.x + 3f, s.y + 2f, 200f, 1.5f, Collide.None);
            Place("BeastSkull", parent, s.x - 2f, s.y + 4f, 120f, 0.9f, Collide.None);
            Place("BannerPole", parent, s.x + 4f, s.y - 3f, 220f, 1.3f, Collide.Trunk, trunkRadius: 0.15f);
            Place("Campfire", parent, s.x - 5f, s.y - 6f, 0f, 1f, Collide.None);
            Place("Log", parent, s.x + 1f, s.y + 6f, 30f);

            // Blackwater Fen: the Drowned Abbey, a nave of broken walls and two rows of pillars running north-south, the altar at
            // its south end; the Shard Pool east of it with green crystal breaking out of the island and round its shore.
            var abbey = DrownedAbbey;
            foreach (float side in new[] { -9f, 9f })
            {
                for (int i = 0; i < 4; i++)
                    if (!(side < 0f && i == 2)) // a wall fallen in on the west side
                        Place("RuinWall", parent, abbey.x + side, abbey.y + 18f - i * 10f, 0f, 1.6f, sink: 0.5f);
                for (int i = 0; i < 4; i++)
                    Place("RuinPillar", parent, abbey.x + side * 0.55f, abbey.y + 14f - i * 9f, Range(rng, 0f, 360f), 1.6f, sink: 0.4f);
            }
            Place("RuinWall", parent, abbey.x - 4f, abbey.y - 22f, 90f, 1.6f, sink: 0.5f);
            Place("RuinWall", parent, abbey.x + 5f, abbey.y - 22f, 90f, 1.6f, sink: 0.5f);
            Place("Waystone", parent, VessaAltar.x + 2f, VessaAltar.y - 3f, 0f, 1.3f, Collide.Mesh);
            Place("RotshardCluster", parent, VessaAltar + new Vector2(-3f, -4f), 120f, 0.9f, Collide.None, sink: 0.2f);
            Place("RuinPillar", parent, AbbeyGate.x - 4f, AbbeyGate.y + 2f, 0f, 1.4f, sink: 0.4f);
            Place("RuinPillar", parent, AbbeyGate.x + 4f, AbbeyGate.y + 2f, 0f, 1.4f, sink: 0.4f);
            var pool = ShardPool;
            Place("RotshardCluster", parent, pool + new Vector2(-1f, -4f), 0f, 2.6f, Collide.None, sink: 0.3f);
            for (int i = 0; i < 9; i++)
            {
                float a = i * Mathf.PI * 2f / 9f + Range(rng, -0.15f, 0.15f);
                var at = pool + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Range(rng, 20f, 27f);
                if (Vector2.Distance(at, ShardPoolShore) < 8f) continue;
                Place("RotshardCluster", parent, at, Range(rng, 0f, 360f), Range(rng, 0.9f, 1.8f), Collide.None, sink: 0.3f);
            }
        }

        /// <summary>The west pass where the road from Hollowmere comes in, and the east pass on to Amberfall.</summary>
        private static void CreateGates()
        {
            var parent = ZoneKit.Group("Gates");
            Place("Waystone", parent, WestGate.x + 4f, WestGate.y + 7f, 90f, 1f, Collide.None);
            Place("LanternPost", parent, WestGate.x + 6f, WestGate.y - 5f, 90f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("LanternPost", parent, WestGate.x + 6f, WestGate.y + 5f, 90f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("Signpost", parent, WestGate.x + 9f, WestGate.y - 7f, 90f, 1f, Collide.Trunk, trunkRadius: 0.1f);
            // Ostra's watch at the east pass: a tent, a fire and a barricade where the causeway is broken.
            Place("Tent", parent, EastGate.x - 6f, EastGate.y + 9f, 200f);
            Place("Campfire", parent, EastGate.x - 3f, EastGate.y - 6f, 0f, 1f, Collide.None);
            Place("LanternPost", parent, EastGate.x + 4f, EastGate.y - 4f, 270f, 1f, Collide.Trunk, trunkRadius: 0.15f);
            Place("Signpost", parent, EastGate.x + 6f, EastGate.y + 6f, 90f, 1f, Collide.Trunk, trunkRadius: 0.1f);
        }

        /// <summary>The troll bridge, the drowned grove's ruins, the coven, and the three contaminated pools.</summary>
        private static void CreateLandmarks()
        {
            var parent = ZoneKit.Group("Landmarks");
            // The bridge over the creek, along the causeway, its ends level with the banks (the model's deck ends 0.65 m
            // above its root, scale 1.1) and walked over; old bones under it.
            var (crossing, bridgeYaw) = BridgeCrossing;
            var along = new Vector2(Mathf.Sin(bridgeYaw * Mathf.Deg2Rad), Mathf.Cos(bridgeYaw * Mathf.Deg2Rad)) * BridgeHalfLength;
            float banks = Mathf.Max(_kit.GroundAt(crossing.x + along.x, crossing.y + along.y), _kit.GroundAt(crossing.x - along.x, crossing.y - along.y));
            _kit.Place("Bridge", parent, crossing.x, crossing.y, bridgeYaw, 1.1f, Collide.Mesh, sink: 0f, y: banks - 0.65f * 1.1f + 0.03f);
            Place("BeastSkull", parent, TrollBridge.x - 9f, TrollBridge.y + 5f, 60f, 0.7f, Collide.None);
            Place("Log", parent, TrollBridge.x + 8f, TrollBridge.y - 7f, 20f);

            // The Drowned Grove: a sunken chapel's walls and pillars among the dead trees.
            var rng = new System.Random(3104);
            for (int i = 0; i < 7; i++)
            {
                var p = Around(rng, DrownedGrove, 32f);
                Place(i % 3 == 0 ? "RuinWall" : "RuinPillar", parent, p, Range(rng, 0f, 360f), Range(rng, 0.8f, 1.1f), sink: 0.5f);
            }

            // The coven's shallows: their fires, cauldrons and a dark tent; the Sunken Coven's doorway of ruins.
            Place("Cauldron", parent, CovenShallows.x + 4f, CovenShallows.y - 3f, 0f, 1.3f);
            Place("Cauldron", parent, CovenShallows.x - 9f, CovenShallows.y + 6f, 0f);
            Place("Campfire", parent, CovenShallows.x, CovenShallows.y, 0f, 1f, Collide.None);
            Place("Tent", parent, CovenShallows.x - 4f, CovenShallows.y + 14f, 160f);
            Place("GlowcapMushrooms", parent, CovenShallows.x + 10f, CovenShallows.y + 6f, 30f, 1f, Collide.None);
            var door = SunkenCoven + new Vector2(-6f, -6f);
            float doorYaw = Face(SunkenCoven, CovenShallows);
            Place("RuinWall", parent, door.x - 5f, door.y + 5f, doorYaw + 90f, 1.2f, sink: 0.4f);
            Place("RuinWall", parent, door.x + 5f, door.y - 5f, doorYaw + 90f, 1.2f, sink: 0.4f);
            Place("RuinPillar", parent, door.x - 2f, door.y + 2f, 0f, 1.3f, sink: 0.4f);
            Place("RuinPillar", parent, door.x + 2f, door.y - 2f, 0f, 1.3f, sink: 0.4f);
            Place("Cauldron", parent, SunkenCoven, 0f, 2f);
            Place("BeastSkull", parent, SunkenCoven.x + 6f, SunkenCoven.y + 3f, 200f, 1f, Collide.None);

            // The contaminated pools: glowing caps and a shard of green crystal at the water's edge.
            foreach (var pool in new[] { Stillpool, Greenrush, Witchlight })
            {
                Place("CrystalCluster", parent, pool.x + 3f, pool.y + 2f, Range(rng, 0f, 360f), 0.7f, Collide.None);
                for (int i = 0; i < 5; i++)
                {
                    var p = Around(rng, pool, 7f);
                    Place("GlowcapMushrooms", parent, p, Range(rng, 0f, 360f), Range(rng, 0.8f, 1.2f), Collide.None);
                }
            }
        }

        // ------------------------------------------------------------------ the wilds

        /// <summary>
        /// The flooded forest. Its trees grow in stands, so the kind changes as you go: stilt-rooted marsh trees (some
        /// yellowing with the rot), tall bald cypresses with their knees round them (some rust-red), willows trailing their
        /// curtains over the water's edge, and drowned dead trees and snags; thickest in Spider Hollow and the Drowned Grove,
        /// dead in Blackwater. A few old giants stand out over the rest. Reeds along every margin, lily pads on the open water,
        /// fallen trees, stumps, logs, rocks.
        /// </summary>
        private static void CreateWilds(System.Random rng)
        {
            var trees = ZoneKit.Group("Trees");
            var plants = ZoneKit.Group("Plants");
            int placed = 0;
            for (int tries = 0; placed < 1550 && tries < 30000; tries++)
            {
                var p = new Vector2(Range(rng, -330f, 330f), Range(rng, -330f, 330f));
                if (!Wild(p, 7f) || _kit.Steepness(p) > 26f) continue;
                bool inClearing = false;
                foreach (var clearing in SpiderClearings) inClearing |= Vector2.Distance(p, clearing) < ClearingRadius;
                if (inClearing || !OpenPlaceClear(p)) continue;
                float density = 0.25f + Near(p.x, p.y, SpiderHollow, 150f) * 1.1f + Near(p.x, p.y, DrownedGrove, 85f) * 1.1f + Smooth(N(p.x, p.y, 0.02f, 1f, 41f) + 0.2f) * 0.4f
                                + Near(p.x, p.y, BlackwaterFen, 100f) * 0.9f - Near(p.x, p.y, MudgutWallows, 75f) * 0.6f;
                if (rng.NextDouble() > density * 0.7f) continue;
                string tree = MarshTree(rng, p);
                bool dead = tree == "TreeDead" || tree.StartsWith("TreeSnag", StringComparison.Ordinal);
                bool dry = _kit.Dry(p, 0.6f);
                // A few old giants among the living trees.
                float scale = !dead && rng.NextDouble() < 0.04 ? Range(rng, 1.5f, 1.8f) : Range(rng, 0.8f, Near(p.x, p.y, SpiderHollow, 150f) > 0.3f ? 1.45f : 1.3f);
                if (tree.StartsWith("TreeCypress", StringComparison.Ordinal)) scale *= 0.9f;
                float sink = tree.StartsWith("TreeMarsh", StringComparison.Ordinal) ? 0f : dry ? 0.1f : tree.StartsWith("TreeCypress", StringComparison.Ordinal) ? 0.3f : 0.6f;
                float trunk = tree.StartsWith("TreeCypress", StringComparison.Ordinal) ? 0.55f : tree.StartsWith("TreeWillow", StringComparison.Ordinal) ? 0.45f : tree.StartsWith("TreeMarsh", StringComparison.Ordinal) ? 0.3f : 0.38f;
                var go = Place(tree, trees, p.x, p.y, Range(rng, 0f, 360f), scale, Collide.Trunk, sink: sink, trunkRadius: trunk);
                // The dead lean where the mud gave under them.
                if (dead) go.transform.rotation = Quaternion.Euler(Range(rng, -9f, 9f), 0f, Range(rng, -9f, 9f)) * go.transform.rotation;
                placed++;
            }
            // Trees that fell: off the causeway and out of the camps, lying every way across the marsh.
            for (int i = 0, tries = 0; i < 28 && tries < 3000; tries++)
            {
                var p = new Vector2(Range(rng, -320f, 320f), Range(rng, -320f, 320f));
                if (!Wild(p, 12f) || !OpenPlaceClear(p) || _kit.GroundAt(p.x, p.y) < WaterLevel - 0.3f || _kit.Steepness(p) > 12f) continue;
                bool inClearing = false;
                foreach (var clearing in SpiderClearings) inClearing |= Vector2.Distance(p, clearing) < ClearingRadius + 4f;
                if (inClearing) continue;
                Place("FallenTree", plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.85f, 1.2f), Collide.Mesh, sink: 0.15f);
                i++;
            }
            for (int i = 0, tries = 0; i < 120 && tries < 4000; tries++)
            {
                var p = new Vector2(Range(rng, -330f, 330f), Range(rng, -330f, 330f));
                if (!Wild(p) || !_kit.Dry(p, 0.3f)) continue;
                Place(rng.NextDouble() < 0.5 ? "Stump" : "Log", plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.8f, 1.2f), rng.NextDouble() < 0.5 ? Collide.Mesh : Collide.None);
                i++;
            }
            for (int i = 0, tries = 0; i < 520 && tries < 20000; tries++)
            {
                var p = new Vector2(Range(rng, -330f, 330f), Range(rng, -330f, 330f));
                if (!Wild(p, 4.5f)) continue;
                float h = _kit.GroundAt(p.x, p.y);
                if (h < WaterLevel - 0.45f || h > WaterLevel + 0.35f) continue;
                Place("Reeds", plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.8f, 1.3f), Collide.None, sink: 0.05f);
                i++;
            }
            for (int i = 0, tries = 0; i < 180 && tries < 12000; tries++)
            {
                var p = new Vector2(Range(rng, -330f, 330f), Range(rng, -330f, 330f));
                if (!Wild(p, 4f) || _kit.GroundAt(p.x, p.y) > WaterLevel - 0.2f) continue;
                _kit.Place("LilyPads", plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.8f, 1.3f), Collide.None, sink: 0f, y: WaterLevel + 0.02f);
                i++;
            }
            for (int i = 0, tries = 0; i < 160 && tries < 6000; tries++)
            {
                var p = new Vector2(Range(rng, -330f, 330f), Range(rng, -330f, 330f));
                if (!Wild(p) || !_kit.Dry(p, 0.3f)) continue;
                double roll = rng.NextDouble();
                string prop = roll < 0.35 ? "Bush1" : roll < 0.6 ? "Bush2" : roll < 0.8 ? "Mushrooms" : roll < 0.9 ? "GlowcapMushrooms" : "Rock1";
                Place(prop, plants, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.7f, 1.2f), prop == "Rock1" ? Collide.Mesh : Collide.None);
                i++;
            }
        }

        /// <summary>
        /// The kind of tree at <paramref name="p"/>: stands of one kind follow a slow noise, with strays of the others in them.
        /// </summary>
        private static string MarshTree(System.Random rng, Vector2 p)
        {
            float stand = N(p.x, p.y, 0.011f, 1f, 47f) + N(p.x, p.y, 0.04f, 0.25f, 49f);
            float rot = N(p.x, p.y, 0.018f, 1f, 53f);
            bool dry = _kit.Dry(p, 0.6f);
            bool shore = _kit.GroundAt(p.x, p.y) < WaterLevel + 1.1f && _kit.Dry(p, 0.05f);
            double roll = rng.NextDouble();
            string Dead() => roll < 0.5 ? "TreeDead" : roll < 0.78 ? "TreeSnag2" : "TreeSnag1";
            string Marsh() => rot > 0.28f && roll < 0.75 ? "TreeMarsh3" : roll < 0.5 ? "TreeMarsh1" : "TreeMarsh2";
            string Cypress() => rot > 0.05f ? "TreeCypress2" : "TreeCypress1";
            // Blackwater's trees drowned with the abbey: most of them stand dead, the cypresses there gone to rust.
            if (Near(p.x, p.y, BlackwaterFen, 100f) > 0.25f)
                return roll < 0.62 ? Dead() : roll < 0.85 ? "TreeCypress2" : Marsh();
            if (Near(p.x, p.y, DrownedGrove, 85f) > 0.3f && roll < 0.45) return Dead();
            // Spider Hollow is living wet woodland: no dead stands there, only a dead tree here and there.
            if (Near(p.x, p.y, SpiderHollow, 150f) > 0.3f)
                return roll < 0.08 ? Dead() : roll < 0.2 && shore ? "TreeWillow1" : roll < 0.3 ? "TreeWillow2" : roll < 0.4 ? Cypress() : roll < 0.48 && dry ? "TreeOak2" : Marsh();
            // Strays: one in ten is not of its stand.
            if (rng.NextDouble() < 0.1)
                return roll < 0.3 ? Dead() : roll < 0.55 ? Cypress() : roll < 0.75 && dry ? "TreeWillow" + (roll < 0.65 ? 1 : 2) : Marsh();
            if (shore && stand > -0.15f && roll < 0.4) return roll < 0.2 ? "TreeWillow1" : "TreeWillow2";
            if (stand > 0.3f) return !dry || roll < 0.7 ? Cypress() : Marsh();
            if (stand < -0.35f) return dry && roll < 0.35 ? Marsh() : Dead();
            if (dry && Near(p.x, p.y, SpiderHollow, 150f) > 0.3f && roll > 0.9) return roll > 0.95 ? "TreeOak1" : "TreeOak2";
            return roll < 0.12 ? Dead() : Marsh();
        }

        /// <summary>
        /// The mountains round the marsh (their cliffs are the terrain's own terraces): a wood of dark pines, dead trees and
        /// snags climbing their foot and thinning out with height, boulders fallen at the bottom. Out of the passes, where
        /// the causeway runs through.
        /// </summary>
        private static void CreateMountainsides(System.Random rng)
        {
            var parent = ZoneKit.Group("Mountainsides");
            bool Clear(Vector2 p, float margin)
            {
                if (Mathf.Abs(p.x) > 375f || Mathf.Abs(p.y) > 375f) return false;
                if (RoadDistance(p) < margin) return false;
                foreach (var (center, radius, _) in Pads)
                    if (Vector2.Distance(p, center) < radius + margin) return false;
                return Vector2.Distance(p, SunkenCoven) > 30f;
            }
            float Slope(Vector2 p)
            {
                const float d = 2f;
                float gx = HeightAt(p.x + d, p.y) - HeightAt(p.x - d, p.y), gz = HeightAt(p.x, p.y + d) - HeightAt(p.x, p.y - d);
                return Mathf.Atan(new Vector2(gx, gz).magnitude / (2f * d)) * Mathf.Rad2Deg;
            }

            // The wood on the mountains' foot.
            for (int placed = 0, tries = 0; placed < 420 && tries < 30000; tries++)
            {
                var p = new Vector2(Range(rng, -380f, 380f), Range(rng, -380f, 380f));
                float m = Mountains(p.x, p.y);
                if (m < 1.5f || rng.NextDouble() > 1.1f - m / 38f || !Clear(p, 12f)) continue;
                if (Slope(p) > 33f) continue;
                double roll = rng.NextDouble();
                string tree = roll < 0.6 ? (roll < 0.3 ? "TreePine1" : "TreePine2") : roll < 0.78 ? "TreeDead" : roll < 0.9 ? "TreeSnag2" : "TreeMarsh2";
                var go = Place(tree, parent, p.x, p.y, Range(rng, 0f, 360f), Range(rng, 0.75f, 1.25f), Collide.Trunk, sink: 0.3f, trunkRadius: 0.3f);
                if (tree == "TreeDead" || tree == "TreeSnag2")
                    go.transform.rotation = Quaternion.Euler(Range(rng, -8f, 8f), 0f, Range(rng, -8f, 8f)) * go.transform.rotation;
                placed++;
            }
            // Boulders fallen to the foot of the slopes.
            for (int count = 0, tries = 0; count < 90 && tries < 20000; tries++)
            {
                var p = new Vector2(Range(rng, -380f, 380f), Range(rng, -380f, 380f));
                float m = Mountains(p.x, p.y);
                if (m < 0.8f || m > 14f || !Clear(p, 10f)) continue;
                double roll = rng.NextDouble();
                string rock = roll < 0.35 ? "Boulder" : roll < 0.75 ? "Rock2" : "Rock1";
                Place(rock, parent, p, Range(rng, 0f, 360f), Range(rng, 0.7f, 1.5f), sink: 0.4f);
                count++;
            }
        }

        // ------------------------------------------------------------------ creatures and people

        private static void CreateSpawns(System.Random rng)
        {
            // Every creature so far: a pack keeps its members `spacing` apart from all of them, so a player who fights one
            // is not inside another's aggro radius (11-13 m, more against lower levels) and can pull them one at a time.
            var occupied = new List<Vector2>();
            void Pack(int creature, Vector2 center, float radius, int count, float wander, bool water, float spacing = 0f, Func<Vector2, bool> allowed = null)
            {
                int placed = 0;
                for (int tries = 0; placed < count && tries < count * 200; tries++)
                {
                    var p = Around(rng, center, radius);
                    if (!Wild(p, 7f) || (allowed != null && !allowed(p))) continue;
                    // Out of the deep water; marsh creatures may stand in the shallows.
                    float h = _kit.GroundAt(p.x, p.y);
                    if (h < WaterLevel - (water ? 0.5f : 0.05f)) continue;
                    bool crowded = false;
                    foreach (var other in occupied) crowded |= Vector2.Distance(p, other) < spacing;
                    if (crowded) continue;
                    _kit.Spawn(creature, p.x, p.y, Range(rng, 0f, 360f), wander);
                    occupied.Add(p);
                    placed++;
                }
                if (placed < count) Debug.LogWarning($"[RotwoodBuilder] placed {placed} of {count} creatures {creature} around {center}");
            }

            // Reedwatch and the gates.
            var r = Reedwatch;
            _kit.Spawn(WardenYsolde, r.x - 3f, r.y + 6f, 180f);
            _kit.Spawn(HerbalistBrin, r.x - 16f, r.y - 14f, 60f);
            _kit.Spawn(InnkeeperDorrit, r.x + 2f, r.y + 15f, 180f);
            _kit.Spawn(TraderMossel, r.x + 14f, r.y - 6f, 270f);
            _kit.Spawn(CaptainHale, Mirecross.x - 2f, Mirecross.y + 4f, 200f);
            _kit.Spawn(WardenOstra, EastGate.x - 2f, EastGate.y + 2f, 270f);

            // Levels 10-12: leeches in the pools south of Reedwatch, the rare Old Bloatback among them.
            _kit.Spawn(OldBloatback, LeechPools.x + 22f, LeechPools.y - 30f, 0f, 5f);
            occupied.Add(new Vector2(LeechPools.x + 22f, LeechPools.y - 30f));
            Pack(RotwoodLeech, LeechPools, 70f, 16, 3f, water: true, spacing: 21f);
            Pack(RotwoodLeech, Stillpool + new Vector2(-10f, -18f), 24f, 3, 3f, water: true, spacing: 21f);
            // Levels 11-13: bog spiders in the wet woodland north of Reedwatch, gathered in its clearings.
            // One in the middle of every clearing, where a fight can be seen, and a few more in the woods between them, each
            // farther from the others than a spider notices a player (13 m, more against lower levels): a careful player
            // pulls them one at a time.
            foreach (var clearing in SpiderClearings)
            {
                _kit.Spawn(BogSpider, clearing.x, clearing.y, Range(rng, 0f, 360f), 3f);
                occupied.Add(clearing);
            }
            Pack(BogSpider, SpiderHollow, 85f, 6, 4f, water: false, spacing: 28f);
            // Levels 12-14: the bogbound dead of the Drowned Grove.
            Pack(BogboundDead, DrownedGrove, 65f, 15, 3f, water: true, spacing: 21f);
            // Levels 13-16: the coven, its lieutenant, the troll on the bridge and Mother Rotmaw at the Sunken Coven.
            Pack(CovenAcolyte, CovenShallows, 32f, 8, 4f, water: true);
            Pack(CovenAcolyte, SunkenCoven + new Vector2(-22f, -22f), 14f, 3, 2f, water: true);
            _kit.Spawn(SisterMorrow, CovenShallows.x + 6f, CovenShallows.y - 4f, 225f, 2f);
            _kit.Spawn(Gutrot, TrollBridge.x + 14f, TrollBridge.y + 15f, Face(TrollBridge + new Vector2(14f, 15f), TrollBridge), 3f);
            // On the coven's doorstep (dry ground), facing the way in.
            _kit.Spawn(MotherRotmaw, SunkenCoven.x - 13f, SunkenCoven.y - 13f, 225f, 2f);

            // ---------------------------------------------------------- levels 13-20 (docs/zones/rotwood.md)
            // Mirecross's new people, and Fenhold's.
            var m = Mirecross;
            _kit.Spawn(SergeantCrane, m.x + 6f, m.y - 4f, 250f);
            _kit.Spawn(MenderOsric, m.x - 7f, m.y - 3f, 90f);
            _kit.Spawn(QuartermasterWynn, m.x - 3f, m.y + 10f, 160f);
            var f = Fenhold;
            _kit.Spawn(LieutenantVane, f.x - 2f, f.y + 5f, 180f);
            _kit.Spawn(BrotherHalvard, f.x - 8f, f.y - 3f, 120f);
            _kit.Spawn(CookBarra, f.x + 7f, f.y + 5f, 200f);

            // Levels 13-15: snapjaws along the creek north of the bridge; Old Ironjaw on his bank below Pike's Landing.
            var ironjaw = Ashore(IronjawBank, WaterLevel - 0.3f);
            _kit.Spawn(OldIronjaw, ironjaw.x, ironjaw.y, Face(ironjaw, PikesLanding), 3f);
            occupied.Add(ironjaw);
            bool AwayFromLanding(Vector2 p) => Vector2.Distance(p, PikesLanding) > 24f;
            Pack(Snapjaw, new Vector2(24f, 150f), 30f, 5, 3f, water: true, spacing: 21f, allowed: AwayFromLanding);
            Pack(Snapjaw, new Vector2(8f, 198f), 30f, 5, 3f, water: true, spacing: 21f, allowed: AwayFromLanding);
            Pack(Snapjaw, new Vector2(-14f, 236f), 34f, 3, 3f, water: true, spacing: 21f, allowed: AwayFromLanding);
            // Levels 15-17: the Mudgut trolls round their fires, the bonecasters round the pit, Warchief Hrugg at the wallows' edge
            // (far enough from the rest to be fought alone).
            _kit.Spawn(WarchiefHrugg, HruggsSeat.x, HruggsSeat.y, Face(HruggsSeat, MudgutWallows), 2f);
            occupied.Add(HruggsSeat);
            bool AwayFromHrugg(Vector2 p) => Vector2.Distance(p, HruggsSeat) > 26f;
            Pack(MudgutBonecaster, GorgingPit, 30f, 6, 2f, water: true, spacing: 19f, allowed: AwayFromHrugg);
            Pack(MudgutTroll, MudgutWallows, 58f, 13, 3f, water: true, spacing: 19f, allowed: AwayFromHrugg);
            // Levels 17-20: Blackwater. The Heart on its island, Vessa at the altar, the knights at their posts round the abbey,
            // the rotshards walking the fen (none close enough to the Heart to join its fight).
            _kit.Spawn(BlackwaterHeart, ShardPool.x, ShardPool.y + 3f, 0f, 1.5f);
            _kit.Spawn(Vessa, VessaAltar.x, VessaAltar.y, 0f, 1f);
            occupied.Add(VessaAltar);
            bool AwayFromHeart(Vector2 p) => Vector2.Distance(p, ShardPool) > 30f && Vector2.Distance(p, ShardPoolShore) > 12f;
            Pack(BlackwaterKnight, DrownedAbbey, 48f, 12, 2f, water: true, spacing: 17f, allowed: p => AwayFromHeart(p) && Vector2.Distance(p, AbbeyGate) > 6f);
            Pack(Rotshard, ShardPool, 62f, 8, 4f, water: true, spacing: 21f, allowed: AwayFromHeart);
            Pack(Rotshard, ShardPool + new Vector2(35f, 45f), 36f, 6, 4f, water: true, spacing: 21f, allowed: AwayFromHeart);
        }

        /// <summary>Mossy chests: one of each pool out at a time (Spider Hollow, the Drowned Grove, the Leech Pools).</summary>
        private static void CreateChests()
        {
            Physics.SyncTransforms();
            void Chest(int pool, Vector2 at, Vector2 facing, int chest = MossyChest)
            {
                // The nearest dry spot clear of props (within 40 m).
                var spot = at;
                for (int ring = 0; ring <= 80; ring++)
                {
                    bool found = false;
                    int steps = ring == 0 ? 1 : 8 + ring * 2;
                    for (int i = 0; i < steps && !found; i++)
                    {
                        float a = i * Mathf.PI * 2f / steps;
                        var q = at + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (ring * 0.5f);
                        float ground = _kit.GroundAt(q.x, q.y);
                        if (ground < WaterLevel + 0.2f) continue;
                        bool blocked = false;
                        foreach (var hit in Physics.OverlapBox(new Vector3(q.x, ground + 0.5f, q.y), new Vector3(0.8f, 0.4f, 0.8f)))
                            if (!(hit is TerrainCollider)) blocked = true;
                        if (blocked) continue;
                        spot = q;
                        found = true;
                    }
                    if (found) break;
                    if (ring == 80) Debug.LogWarning($"[RotwoodBuilder] no dry spot for a chest near {at}");
                }
                _kit.ObjectSpawn(chest, spot.x, spot.y, Face(spot, facing), pool);
            }
            Chest(6, SpiderHollow + new Vector2(-24f, 30f), SpiderHollow);
            Chest(6, SpiderHollow + new Vector2(36f, -12f), SpiderHollow);
            Chest(6, SpiderHollow + new Vector2(-8f, -40f), SpiderHollow);
            Chest(7, DrownedGrove + new Vector2(14f, 18f), DrownedGrove);
            Chest(7, DrownedGrove + new Vector2(-26f, -6f), DrownedGrove);
            Chest(7, DrownedGrove + new Vector2(8f, -30f), DrownedGrove);
            Chest(8, LeechPools + new Vector2(-30f, 18f), LeechPools);
            Chest(8, LeechPools + new Vector2(28f, 26f), LeechPools);
            Chest(8, LeechPools + new Vector2(4f, -42f), LeechPools);
            // Levels 13-20: mossy chests up the creek, sunken strongboxes in the wallows and in Blackwater.
            Chest(9, SnapjawCreek + new Vector2(30f, -40f), SnapjawCreek);
            Chest(9, SnapjawCreek + new Vector2(-30f, 10f), SnapjawCreek);
            Chest(9, PikesLanding + new Vector2(10f, 6f), PikesLanding);
            Chest(10, MudgutWallows + new Vector2(-24f, 22f), MudgutWallows, SunkenStrongbox);
            Chest(10, MudgutWallows + new Vector2(30f, -4f), MudgutWallows, SunkenStrongbox);
            Chest(10, MudgutWallows + new Vector2(-6f, -38f), MudgutWallows, SunkenStrongbox);
            Chest(11, DrownedAbbey + new Vector2(0f, 4f), DrownedAbbey, SunkenStrongbox);
            Chest(11, ShardPool + new Vector2(32f, 14f), ShardPool, SunkenStrongbox);
            Chest(11, BlackwaterFen + new Vector2(-10f, 40f), BlackwaterFen, SunkenStrongbox);
        }

        /// <summary>
        /// The rotshard growths round the Gorging Pit ("Crystal in the Stew"): knee-high crystal the trolls dig out of the mud,
        /// gathered by players who still need it, back 40 seconds later.
        /// </summary>
        private static void CreateGrowths(System.Random rng)
        {
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI * 2f / 12f + Range(rng, -0.15f, 0.15f);
                var at = Ashore(GorgingPit + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Range(rng, 10f, 24f), WaterLevel - 0.2f);
                _kit.ObjectSpawn(RotshardGrowth, at.x, at.y, Range(rng, 0f, 360f));
            }
        }

        /// <summary>
        /// Warm light from Reedwatch's and Mirecross's lanterns and fires, so the hubs read as safe at dusk; a sickly green
        /// glow over the coven's cauldrons.
        /// </summary>
        private static void CreateLights()
        {
            var parent = ZoneKit.Group("Lights");
            var warm = new Color(1f, 0.72f, 0.38f);
            var r = Reedwatch;
            _kit.PointLight(parent, r.x, r.y, 1.2f, new Color(1f, 0.6f, 0.25f), 11f, 2.2f);
            foreach (var (x, z) in new[] { (-7f, -7f), (7f, -7f), (-7f, 12f), (7f, 12f) })
                _kit.PointLight(parent, r.x + x, r.y + z, 2.6f, warm, 8f, 1.4f);
            foreach (float angle in new[] { 0f, 90f, 180f, 270f })
            {
                float a = angle * Mathf.Deg2Rad;
                _kit.PointLight(parent, r.x + Mathf.Sin(a) * (ReedwatchRadius + 3f), r.y + Mathf.Cos(a) * (ReedwatchRadius + 3f), 2.6f, warm, 9f, 1.4f);
            }
            _kit.PointLight(parent, Mirecross.x, Mirecross.y, 1.2f, new Color(1f, 0.6f, 0.25f), 10f, 2f);
            _kit.PointLight(parent, EastGate.x - 3f, EastGate.y - 6f, 1.2f, new Color(1f, 0.6f, 0.25f), 9f, 1.8f);
            var rot = new Color(0.55f, 1f, 0.35f);
            _kit.PointLight(parent, CovenShallows.x, CovenShallows.y, 1.4f, rot, 12f, 2f);
            _kit.PointLight(parent, SunkenCoven.x, SunkenCoven.y, 2f, rot, 14f, 2.4f);
            // Fenhold's fire and lanterns, the trolls' fires, the green of the pit, the altar and the Shard Pool.
            _kit.PointLight(parent, Fenhold.x, Fenhold.y, 1.2f, new Color(1f, 0.6f, 0.25f), 10f, 2f);
            foreach (var (x, z) in new[] { (-6f, 15f), (6f, 15f), (14f, -15f), (-15f, -12f) })
                _kit.PointLight(parent, Fenhold.x + x, Fenhold.y + z, 2.6f, warm, 8f, 1.4f);
            foreach (var (x, z) in new[] { (-16f, 6f), (14f, 12f) })
                _kit.PointLight(parent, MudgutWallows.x + x, MudgutWallows.y + z, 1.2f, new Color(1f, 0.55f, 0.22f), 10f, 1.8f);
            _kit.PointLight(parent, HruggsSeat.x - 5f, HruggsSeat.y - 6f, 1.2f, new Color(1f, 0.55f, 0.22f), 9f, 1.6f);
            _kit.PointLight(parent, GorgingPit.x, GorgingPit.y, 1.6f, rot, 16f, 2.2f);
            _kit.PointLight(parent, VessaAltar.x, VessaAltar.y, 1.8f, rot, 12f, 2f);
            _kit.PointLight(parent, ShardPool.x, ShardPool.y, 3f, rot, 26f, 3f);
        }

        private static void CreateMapInfo()
        {
            var info = _kit.CreateMapInfo("Rotwood Marsh", "music_rotwood", "amb_marsh", Reedwatch + new Vector2(0f, -22f), 0f, new[]
            {
                new MapArea { name = "Reedwatch", center = Reedwatch, radius = ReedwatchRadius + 8f, music = "music_mirewatch", ambience = "amb_village", rest = true },
                new MapArea { name = "Mirecross", center = Mirecross, radius = MirecrossRadius + 8f, ambience = "amb_village" },
                new MapArea { name = "Fenhold", center = Fenhold, radius = FenholdRadius + 8f, ambience = "amb_village", rest = true },
                new MapArea { name = "Pike's Landing", center = PikesLanding, radius = 22f },
                new MapArea { name = "The Gorging Pit", center = GorgingPit, radius = 24f, music = "music_drowned" },
                new MapArea { name = "The Drowned Abbey", center = DrownedAbbey, radius = 34f, music = "music_drowned", ambience = "amb_ruins" },
                new MapArea { name = "The Shard Pool", center = ShardPool, radius = 34f, music = "music_drowned", ambience = "amb_ruins" },
                new MapArea { name = "The West Pass", center = WestGate, radius = 30f },
                new MapArea { name = "The East Pass", center = EastGate, radius = 30f },
                new MapArea { name = "Gutrot's Bridge", center = TrollBridge, radius = 22f, music = "music_drowned" },
                new MapArea { name = "The Sunken Coven", center = SunkenCoven, radius = 40f, music = "music_drowned", ambience = "amb_ruins" },
                new MapArea { name = "The Coven Shallows", center = CovenShallows, radius = 55f, music = "music_drowned", ambience = "amb_ruins" },
                new MapArea { name = "The Drowned Grove", center = DrownedGrove, radius = 70f, music = "music_drowned", ambience = "amb_ruins" },
                new MapArea { name = "The Leech Pools", center = LeechPools, radius = 80f },
                new MapArea { name = "Spider Hollow", center = SpiderHollow, radius = 110f, music = "music_greywood", ambience = "amb_forest" },
                new MapArea { name = "Snapjaw Creek", center = SnapjawCreek, radius = 70f },
                new MapArea { name = "The Mudgut Wallows", center = MudgutWallows, radius = 70f, music = "music_greywood" },
                new MapArea { name = "Blackwater Fen", center = BlackwaterFen, radius = 90f, music = "music_drowned", ambience = "amb_ruins" },
            });
            // Green-grey mist on the pools: just over the water, under the causeway (1.35 m up) and the hubs.
            ZoneKit.AddGroundMist(info, WaterLevel + 0.45f, new Color(0.68f, 0.76f, 0.64f, 0.5f));
        }
    }
}
