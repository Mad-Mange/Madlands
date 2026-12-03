using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Madlands.Client.Editor
{
    /// <summary>The light and air of a zone (docs/Biomes): the sun, the fog and the ambient colors of its scene.</summary>
    public struct ZoneEnvironment
    {
        public Quaternion SunRotation;
        public Color SunColor;
        public float SunIntensity;
        public Color FogColor;
        public float FogStart, FogEnd;
        public Color AmbientSky, AmbientEquator, AmbientGround;
        /// <summary>The zone's own sky (<see cref="ZoneKit.Sky"/>); none keeps the default procedural sky.</summary>
        public Material Skybox;
    }

    /// <summary>
    /// The shared toolkit for building a zone's map from code (docs/Biomes): a square terrain from a height function and
    /// painted ground layers, water wherever the ground dips under the water level, Blender props placed on the ground,
    /// ground cover, creature, object and spawn markers, lighting and fog, the MapInfo, and the save and export into
    /// content/maps/NNNN. One zone builder (RotwoodBuilder, the next biomes) describes its places; this does the rest.
    /// HollowmereBuilder predates it and keeps its own copies, so the starter zone never changes by accident.
    /// </summary>
    public sealed class ZoneKit
    {
        public enum Collide { None, Mesh, Trunk }

        public const string Root = "Assets/Madlands";
        private const string PropDir = Root + "/Art/Props";

        public readonly int MapId;
        public readonly float Size;
        public readonly int Resolution;
        public readonly float MaxHeight;
        public readonly float WaterLevel;
        public readonly string SceneName;
        private readonly Func<float, float, float> _height;

        public Terrain Terrain { get; private set; }

        /// <param name="height">Ground height in meters at (x, z); the terrain is centered on the origin.</param>
        public ZoneKit(int mapId, float size, float maxHeight, float waterLevel, Func<float, float, float> height)
        {
            MapId = mapId;
            Size = size;
            Resolution = Mathf.NextPowerOfTwo(Mathf.CeilToInt(size)) + 1;
            MaxHeight = maxHeight;
            WaterLevel = waterLevel;
            SceneName = "World_" + mapId.ToString("0000");
            _height = height;
        }

        public string ScenePath => $"{Root}/Scenes/{SceneName}.unity";
        private string TerrainDir => $"{Root}/Terrain/{SceneName}";

        public float Height(float x, float z) => _height(x, z);

        // ------------------------------------------------------------------ noise and shapes

        public static float Noise(float x, float z, float frequency, float amplitude, float seed = 0f) =>
            (Mathf.PerlinNoise(x * frequency + 31.7f + seed, z * frequency + 11.3f + seed * 1.7f) - 0.5f) * 2f * amplitude;

        public static float Smooth01(float t) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));

        /// <summary>1 at the center, fading to 0 at <paramref name="radius"/>.</summary>
        public static float Influence(float x, float z, Vector2 center, float radius) =>
            1f - Smooth01(Vector2.Distance(new Vector2(x, z), center) / radius);

        /// <summary>Distance from <paramref name="p"/> to the nearest of the polylines.</summary>
        public static float DistanceToLines(Vector2 p, Vector2[][] lines)
        {
            float best = float.MaxValue;
            foreach (var line in lines)
            {
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    var a = line[i];
                    var ab = line[i + 1] - a;
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
                    best = Mathf.Min(best, Vector2.Distance(p, a + ab * t));
                }
            }
            return best;
        }

        // ------------------------------------------------------------------ scene

        /// <summary>A new scene with the default sun and no camera (camera, UI and networking live in the FrontEnd scene).</summary>
        public UnityEngine.SceneManagement.Scene NewScene()
        {
            EnsureFolder(Root + "/Scenes");
            EnsureFolder(TerrainDir + "/Textures");
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            if (Camera.main != null) Object.DestroyImmediate(Camera.main.gameObject);
            return scene;
        }

        /// <summary>Saves the scene, adds it to the build and writes the server's files (MapExporter).</summary>
        public string SaveAndExport(UnityEngine.SceneManagement.Scene scene)
        {
            EditorSceneManager.SaveScene(scene, ScenePath);
            SceneList.Apply();
            AssetDatabase.SaveAssets();
            return MapExporter.ExportOpenScene();
        }

        // ------------------------------------------------------------------ terrain

        /// <summary>
        /// The terrain from the height function, painted with <paramref name="layers"/>: <paramref name="cover"/> fills the
        /// weights of every layer at a point (x, z, steepness in degrees), and they are normalized to sum to 1.
        /// </summary>
        public Terrain CreateTerrain(TerrainLayer[] layers, Action<float, float, float, float[]> cover)
        {
            var data = new TerrainData { heightmapResolution = Resolution, alphamapResolution = Resolution - 1, baseMapResolution = 1024 };
            data.size = new Vector3(Size, MaxHeight, Size);
            string dataPath = $"{TerrainDir}/{SceneName}_TerrainData.asset";
            AssetDatabase.DeleteAsset(dataPath);
            AssetDatabase.CreateAsset(data, dataPath);

            var heights = new float[Resolution, Resolution];
            float step = Size / (Resolution - 1);
            for (int z = 0; z < Resolution; z++)
                for (int x = 0; x < Resolution; x++)
                    heights[z, x] = Mathf.Clamp(_height(-Size / 2 + x * step, -Size / 2 + z * step), 1f, MaxHeight - 1f) / MaxHeight;
            data.SetHeights(0, 0, heights);

            data.terrainLayers = layers;
            int ar = data.alphamapResolution, n = layers.Length;
            var alpha = new float[ar, ar, n];
            var w = new float[n];
            for (int y = 0; y < ar; y++)
            {
                for (int x = 0; x < ar; x++)
                {
                    float nx = (x + 0.5f) / ar, nz = (y + 0.5f) / ar;
                    Array.Clear(w, 0, n);
                    cover(-Size / 2 + nx * Size, -Size / 2 + nz * Size, data.GetSteepness(nx, nz), w);
                    float sum = 0f;
                    for (int i = 0; i < n; i++) sum += Mathf.Max(0f, w[i]);
                    for (int i = 0; i < n; i++) alpha[y, x, i] = sum > 0f ? Mathf.Max(0f, w[i]) / sum : (i == 0 ? 1f : 0f);
                }
            }
            data.SetAlphamaps(0, 0, alpha);
            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            var go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.position = new Vector3(-Size / 2, 0f, -Size / 2);
            Terrain = go.GetComponent<Terrain>();
            var material = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            string materialPath = $"{TerrainDir}/TerrainLit.mat";
            AssetDatabase.DeleteAsset(materialPath);
            AssetDatabase.CreateAsset(material, materialPath);
            material.EnableKeyword("_NORMALMAP");
            Terrain.materialTemplate = material;
            Terrain.heightmapPixelError = 3f;
            Terrain.basemapDistance = 400f;
            Terrain.drawInstanced = true;
            return Terrain;
        }

        /// <summary>A painted terrain layer stored with this zone (GroundPainter recipes).</summary>
        public TerrainLayer Layer(string name, int seed, float tileSize, float smoothness, float normalScale, Action<GroundPainter.Canvas> paint) =>
            GroundPainter.Layer(TerrainDir, name, seed, tileSize, smoothness, normalScale, paint);

        /// <summary>
        /// The water: a <see cref="WaterSurface"/> builds its mesh wherever the terrain dips under the water level when the
        /// map loads (and here, so the map picture shows it).
        /// </summary>
        public void CreateWater()
        {
            var water = new GameObject("Water");
            water.transform.position = new Vector3(0f, WaterLevel, 0f);
            water.AddComponent<MeshFilter>();
            var renderer = water.AddComponent<MeshRenderer>();
            var material = new Material(Shader.Find("Madlands/Water"));
            string materialPath = $"{TerrainDir}/Water.mat";
            AssetDatabase.DeleteAsset(materialPath);
            AssetDatabase.CreateAsset(material, materialPath);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            water.AddComponent<WaterSurface>().Build();
        }

        public float GroundAt(float x, float z) => Terrain.SampleHeight(new Vector3(x, 0f, z)) + Terrain.GetPosition().y;

        public bool Dry(Vector2 p, float margin = 0.25f) => GroundAt(p.x, p.y) > WaterLevel + margin;

        public float Steepness(Vector2 p)
        {
            var data = Terrain.terrainData;
            return data.GetSteepness((p.x + Size / 2) / Size, (p.y + Size / 2) / Size);
        }

        // ------------------------------------------------------------------ props

        public static Transform Group(string name) => new GameObject(name).transform;

        /// <summary>
        /// Places a Blender prop (Art/Props) on the ground. Yaw 0 faces north (+Z). Mesh colliders block players and line
        /// of sight and become navmesh obstacles; trunks get a capsule.
        /// </summary>
        public GameObject Place(string prop, Transform parent, float x, float z, float yaw, float scale = 1f, Collide collide = Collide.Mesh,
            float sink = 0.1f, float trunkRadius = 0.4f, float? y = null)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropDir}/{prop}.fbx");
            if (prefab == null) throw new InvalidOperationException($"Missing prop {prop}: build it with art/blender/build.py");
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(new Vector3(x, (y ?? GroundAt(x, z)) - sink * scale, z), Quaternion.Euler(0f, yaw, 0f) * prefab.transform.localRotation);
            go.transform.localScale = prefab.transform.localScale * scale;
            switch (collide)
            {
                case Collide.Mesh:
                    foreach (var filter in go.GetComponentsInChildren<MeshFilter>())
                        filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
                    break;
                case Collide.Trunk:
                    AddTrunk(go, trunkRadius);
                    break;
            }
            foreach (var t in go.GetComponentsInChildren<Transform>())
                if (prop != "Campfire" || (t.name != "FlameOuter" && t.name != "FlameCore"))
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
            return go;
        }

        /// <summary>
        /// A 5 m capsule standing up from a prop's foot. The model root keeps Blender's axes (its own Y lies along the
        /// ground), so a capsule along the root's Y would lie flat beside the trunk: an invisible log that blocks the
        /// way while the trunk itself lets players through. The capsule follows whichever of the root's axes points up.
        /// </summary>
        private static void AddTrunk(GameObject go, float radius)
        {
            var capsule = go.AddComponent<CapsuleCollider>();
            var up = go.transform.InverseTransformDirection(Vector3.up);
            int axis = 0;
            for (int i = 1; i < 3; i++)
                if (Mathf.Abs(up[i]) > Mathf.Abs(up[axis])) axis = i;
            capsule.direction = axis;
            capsule.radius = radius;
            capsule.height = 5f;
            var center = Vector3.zero;
            center[axis] = 2.5f * Mathf.Sign(up[axis]);
            capsule.center = center;
        }

        /// <summary>
        /// A ring of palisade around (x, z) with gates (lanterns beside them) at the given compass angles. Each stretch between
        /// two gates gets its own whole segments, spaced to fit it, so the palisade meets the gate posts on both sides. (Segments
        /// on one fixed grid round the ring left up to 2 m open beside a gate that fell between two of them: a way round the
        /// gate, and a gap the camera followed the player through, past the gate's roof.)
        /// </summary>
        public void Palisade(Transform parent, Vector2 center, float radius, float[] gates, float gateScale = 0.85f)
        {
            // The gate's outer posts stand 2.7 m either side of its middle (art/blender/props.py, gate), at scale 1.
            float gateHalf = Mathf.Asin(Mathf.Min(1f, 2.7f * gateScale / radius)) * Mathf.Rad2Deg;
            var sorted = new float[gates.Length];
            for (int i = 0; i < gates.Length; i++) sorted[i] = Mathf.Repeat(gates[i], 360f);
            Array.Sort(sorted);
            for (int i = 0; i < Mathf.Max(1, sorted.Length); i++)
            {
                float from = sorted.Length == 0 ? 0f : sorted[i] + gateHalf;
                float to = sorted.Length == 0 ? 360f : (i + 1 < sorted.Length ? sorted[i + 1] : sorted[0] + 360f) - gateHalf;
                float length = (to - from) * Mathf.Deg2Rad * radius;
                if (length <= 0.5f) continue;
                int segments = Mathf.Max(1, Mathf.RoundToInt(length / 4.1f));
                for (int k = 0; k < segments; k++)
                {
                    float angle = from + (k + 0.5f) * (to - from) / segments;
                    float a = angle * Mathf.Deg2Rad;
                    Place("Palisade", parent, center.x + Mathf.Sin(a) * radius, center.y + Mathf.Cos(a) * radius, angle, length / segments / 4.2f, sink: 0.3f);
                }
            }
            foreach (float angle in gates)
            {
                float a = angle * Mathf.Deg2Rad;
                // Not sunk: its posts reach half a meter into the ground anyway, and the banner then hangs 2.6 m up (at scale
                // 0.85). Sunk 0.3 it hung at 2.4 m, which a 2 m player clears standing but not while the character controller
                // lifts the capsule by its step offset (0.45 m) to move on: the middle of the gate stopped every player.
                Place("Gate", parent, center.x + Mathf.Sin(a) * radius, center.y + Mathf.Cos(a) * radius, angle, gateScale, sink: 0f);
                foreach (float side in new[] { -7f, 7f })
                {
                    float b = (angle + side) * Mathf.Deg2Rad;
                    Place("LanternPost", parent, center.x + Mathf.Sin(b) * (radius + 3f), center.y + Mathf.Cos(b) * (radius + 3f), angle + 180f, 1f, Collide.Trunk, trunkRadius: 0.15f);
                }
            }
        }

        // ------------------------------------------------------------------ markers

        /// <summary>A creature spawn (exported to spawns.json). EditorOnly: not part of player builds.</summary>
        public void Spawn(int creature, float x, float z, float yaw, float wander = 0f, int respawnSeconds = 0)
        {
            var parent = GameObject.Find("CreatureSpawns") ?? new GameObject("CreatureSpawns") { tag = "EditorOnly" };
            var go = new GameObject("Spawn " + creature) { tag = "EditorOnly" };
            go.transform.SetParent(parent.transform);
            go.transform.SetPositionAndRotation(new Vector3(x, GroundAt(x, z), z), Quaternion.Euler(0f, yaw, 0f));
            var marker = go.AddComponent<CreatureSpawnPoint>();
            marker.creatureId = creature;
            marker.wanderRadius = wander;
            marker.respawnSeconds = respawnSeconds;
        }

        /// <summary>A world object (exported to objects.json): a chest of a pool, a gathered plant.</summary>
        public void ObjectSpawn(int objectId, float x, float z, float yaw, int pool = 0)
        {
            var parent = GameObject.Find("ObjectSpawns") ?? new GameObject("ObjectSpawns") { tag = "EditorOnly" };
            var go = new GameObject(pool > 0 ? $"Object {objectId} pool {pool}" : "Object " + objectId) { tag = "EditorOnly" };
            go.transform.SetParent(parent.transform);
            go.transform.SetPositionAndRotation(new Vector3(x, GroundAt(x, z), z), Quaternion.Euler(0f, yaw, 0f));
            var marker = go.AddComponent<ObjectSpawnPoint>();
            marker.objectId = objectId;
            marker.pool = pool;
        }

        // ------------------------------------------------------------------ ground cover

        /// <summary>
        /// Ground cover (Art/Ground prefabs) as terrain details: <paramref name="density"/> gives the pieces per cell of each
        /// prototype at (x, z) from the painted layer weights there. Nothing grows under props, in water or on cliffs.
        /// </summary>
        public void PlantGroundCover(string[] cover, Func<float, float, float[], float[]> density, System.Random rng, float detailDistance = 80f)
        {
            var data = Terrain.terrainData;
            int res = Resolution - 1;
            data.SetDetailResolution(res, 32);
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);
            var prototypes = new DetailPrototype[cover.Length];
            for (int i = 0; i < cover.Length; i++)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/Art/Ground/{cover[i]}.fbx");
                if (prefab == null) throw new InvalidOperationException($"Missing ground cover {cover[i]}: build it with art/blender/build.py");
                bool stones = cover[i] == "Pebbles";
                prototypes[i] = new DetailPrototype
                {
                    prototype = prefab, usePrototypeMesh = true, useInstancing = true, renderMode = DetailRenderMode.VertexLit,
                    minWidth = stones ? 0.6f : 0.8f, maxWidth = stones ? 1.6f : 1.25f, minHeight = 0.8f, maxHeight = stones ? 1.4f : 1.3f,
                    noiseSpread = 0.4f, healthyColor = Color.white, dryColor = Color.white, alignToGround = stones ? 0.6f : 0f,
                };
            }
            data.detailPrototypes = prototypes;

            var blocked = new bool[res, res];
            float cell = Size / res;
            foreach (var collider in Object.FindObjectsByType<Collider>())
            {
                if (collider is TerrainCollider) continue;
                var b = collider.bounds;
                int x0 = Mathf.Max(0, Mathf.FloorToInt((b.min.x + Size / 2) / cell)), x1 = Mathf.Min(res - 1, Mathf.FloorToInt((b.max.x + Size / 2) / cell));
                int z0 = Mathf.Max(0, Mathf.FloorToInt((b.min.z + Size / 2) / cell)), z1 = Mathf.Min(res - 1, Mathf.FloorToInt((b.max.z + Size / 2) / cell));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        blocked[z, x] = true;
            }

            var alpha = data.GetAlphamaps(0, 0, res, res);
            int layerCount = alpha.GetLength(2);
            var weights = new float[layerCount];
            var layers = new int[cover.Length][,];
            for (int i = 0; i < cover.Length; i++) layers[i] = new int[res, res];
            int total = 0;
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    if (blocked[z, x]) continue;
                    float nx = (x + 0.5f) / res, nz = (z + 0.5f) / res;
                    float wx = -Size / 2 + nx * Size, wz = -Size / 2 + nz * Size;
                    if (_height(wx, wz) < WaterLevel + 0.1f || data.GetSteepness(nx, nz) > 34f) continue;
                    for (int i = 0; i < layerCount; i++) weights[i] = alpha[z, x, i];
                    var d = density(wx, wz, weights);
                    for (int i = 0; i < cover.Length && i < d.Length; i++)
                    {
                        int count = Mathf.FloorToInt(d[i]);
                        if (rng.NextDouble() < d[i] - count) count++;
                        layers[i][z, x] = Mathf.Min(count, 12);
                        total += layers[i][z, x];
                    }
                }
            }
            for (int i = 0; i < cover.Length; i++) data.SetDetailLayer(0, 0, i, layers[i]);
            EditorUtility.SetDirty(data);
            Terrain.detailObjectDistance = detailDistance;
            Terrain.detailObjectDensity = 1f;
            Debug.Log($"[ZoneKit] {SceneName} ground cover: {total} pieces");
        }

        // ------------------------------------------------------------------ light and map info

        /// <summary>
        /// A warm (or eerie) point light over the ground at (x, z): lanterns and fires in a hub, so it reads as a safe place
        /// at dusk. No shadows: many small lights stay cheap.
        /// </summary>
        public Light PointLight(Transform parent, float x, float z, float heightAboveGround, Color color, float range, float intensity)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.position = new Vector3(x, GroundAt(x, z) + heightAboveGround, z);
            var light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = color;
            light.range = range;
            light.intensity = intensity;
            light.shadows = LightShadows.None;
            return light;
        }

        /// <summary>Mist lying on the water (<see cref="GroundMist"/>), on the map object so it leaves with the scene.</summary>
        public static GroundMist AddGroundMist(MapInfo map, float height, Color color, float patternMeters = 70f)
        {
            var mist = map.gameObject.AddComponent<GroundMist>();
            mist.height = height;
            mist.color = color;
            mist.patternMeters = patternMeters;
            return mist;
        }

        public static void SetupLighting(ZoneEnvironment env)
        {
            var sun = Object.FindAnyObjectByType<Light>();
            sun.name = "Sun";
            sun.transform.rotation = env.SunRotation;
            sun.color = env.SunColor;
            sun.intensity = env.SunIntensity;
            sun.shadows = LightShadows.Soft;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = env.FogColor;
            RenderSettings.fogStartDistance = env.FogStart;
            RenderSettings.fogEndDistance = env.FogEnd;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = env.AmbientSky;
            RenderSettings.ambientEquatorColor = env.AmbientEquator;
            RenderSettings.ambientGroundColor = env.AmbientGround;
            if (env.Skybox != null) RenderSettings.skybox = env.Skybox;
        }

        /// <summary>
        /// A procedural sky of the zone's own, stored with its terrain: <paramref name="tint"/> colors the air, a thicker
        /// <paramref name="haze"/> (1 is clear) washes the blue out toward the horizon.
        /// </summary>
        public Material Sky(Color tint, Color ground, float haze, float exposure)
        {
            var material = new Material(Shader.Find("Skybox/Procedural"));
            material.SetColor("_SkyTint", tint);
            material.SetColor("_GroundColor", ground);
            material.SetFloat("_AtmosphereThickness", haze);
            material.SetFloat("_Exposure", exposure);
            material.SetFloat("_SunSize", 0.035f);
            string path = $"{TerrainDir}/Sky.mat";
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>The scene's MapInfo: name, water, music and ambience, the spawn point (graveyard) and the named areas.</summary>
        public MapInfo CreateMapInfo(string name, string music, string ambience, Vector2 spawn, float spawnYaw, MapArea[] areas)
        {
            var map = new GameObject("Map");
            var info = map.AddComponent<MapInfo>();
            info.mapId = MapId;
            info.mapName = name;
            info.waterLevel = WaterLevel;
            info.music = music;
            info.ambience = ambience;
            var point = new GameObject("SpawnPoint").transform;
            point.SetParent(map.transform);
            point.SetPositionAndRotation(new Vector3(spawn.x, GroundAt(spawn.x, spawn.y), spawn.y), Quaternion.Euler(0f, spawnYaw, 0f));
            info.spawnPoint = point;
            info.areas = areas;
            return info;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
