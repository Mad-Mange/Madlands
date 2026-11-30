using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// Low mist lying on the water of a marsh (docs/Biomes: a zone builder adds it to its map's scene, Rotwood Marsh's
    /// RotwoodBuilder). Two thin sheets of drifting cloud just above the water follow the camera: patchy, fading out toward
    /// their edges and close around the camera, so the view stays clear near you and thickens into haze across the pools.
    /// The causeway, the hubs and every hummock rise through it, because the terrain hides what lies under the ground.
    /// </summary>
    public sealed class GroundMist : MonoBehaviour
    {
        [Tooltip("World height of the lower sheet (meters).")]
        public float height = 21.5f;
        [Tooltip("Height of the upper sheet over the lower one.")]
        public float layerGap = 0.7f;
        public Color color = new Color(0.68f, 0.76f, 0.64f, 0.5f);
        [Tooltip("How far around the camera the mist reaches (meters).")]
        public float radius = 170f;
        [Tooltip("The size of one patch pattern on the ground (meters).")]
        public float patternMeters = 70f;
        [Tooltip("How fast the patches drift (meters per second).")]
        public Vector2 drift = new Vector2(0.35f, 0.18f);

        private const int Cells = 24;
        private static readonly int BaseMapSt = Shader.PropertyToID("_BaseMap_ST");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static Texture2D _pattern;
        private static Mesh _mesh;
        private static Material _material;

        private Transform[] _sheets;
        private MaterialPropertyBlock _block;

        private void Start()
        {
            _block = new MaterialPropertyBlock();
            _sheets = new Transform[2];
            for (int i = 0; i < _sheets.Length; i++)
            {
                var go = new GameObject("GroundMist" + i);
                go.transform.SetParent(transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = Mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                go.transform.localScale = new Vector3(radius, 1f, radius);
                _sheets[i] = go.transform;
            }
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || _sheets == null) return;
            var c = cam.transform.position;
            float breathe = 0.9f + 0.1f * Mathf.Sin(Time.time * 0.21f);
            for (int i = 0; i < _sheets.Length; i++)
            {
                // Snapped to whole meters so the pattern does not swim as the camera moves; it drifts on its own.
                var origin = new Vector3(Mathf.Round(c.x), height + layerGap * i, Mathf.Round(c.z));
                var sheet = _sheets[i];
                sheet.position = origin;
                sheet.localScale = new Vector3(radius, 1f, radius);
                float t = Time.time * (i == 0 ? 1f : 0.65f);
                var flow = i == 0 ? drift : new Vector2(-drift.y, drift.x);
                float scale = 2f * radius / patternMeters * (i == 0 ? 1f : 0.7f);
                var st = new Vector4(scale, scale,
                    ((origin.x - radius) / patternMeters + flow.x * t / patternMeters) * (i == 0 ? 1f : 0.7f) + i * 0.37f,
                    ((origin.z - radius) / patternMeters + flow.y * t / patternMeters) * (i == 0 ? 1f : 0.7f) + i * 0.61f);
                var tint = color;
                tint.a *= breathe * (i == 0 ? 1f : 0.6f);
                var renderer = sheet.GetComponent<MeshRenderer>();
                renderer.GetPropertyBlock(_block);
                _block.SetVector(BaseMapSt, st);
                _block.SetColor(BaseColor, tint);
                renderer.SetPropertyBlock(_block);
            }
        }

        // ------------------------------------------------------------------ shared mesh, pattern and material

        /// <summary>
        /// A flat square grid from -1 to 1 (scaled to the radius), UV 0-1 across; vertex alpha fades out toward the rim
        /// and close to the middle, where the camera is.
        /// </summary>
        private static Mesh Mesh
        {
            get
            {
                if (_mesh != null) return _mesh;
                int n = Cells + 1;
                var vertices = new Vector3[n * n];
                var uv = new Vector2[n * n];
                var colors = new Color[n * n];
                for (int z = 0; z < n; z++)
                {
                    for (int x = 0; x < n; x++)
                    {
                        float u = x / (float)Cells, v = z / (float)Cells;
                        var p = new Vector2(u * 2f - 1f, v * 2f - 1f);
                        float r = p.magnitude;
                        float a = (1f - Mathf.SmoothStep(0f, 1f, (r - 0.55f) / 0.45f)) * Mathf.SmoothStep(0f, 1f, (r - 0.05f) / 0.12f);
                        vertices[z * n + x] = new Vector3(p.x, 0f, p.y);
                        uv[z * n + x] = new Vector2(u, v);
                        colors[z * n + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(a));
                    }
                }
                var triangles = new int[Cells * Cells * 6];
                int k = 0;
                for (int z = 0; z < Cells; z++)
                    for (int x = 0; x < Cells; x++)
                    {
                        int i = z * n + x;
                        triangles[k++] = i; triangles[k++] = i + n; triangles[k++] = i + 1;
                        triangles[k++] = i + 1; triangles[k++] = i + n; triangles[k++] = i + n + 1;
                    }
                _mesh = new Mesh { name = "GroundMist", vertices = vertices, uv = uv, colors = colors, triangles = triangles };
                _mesh.RecalculateNormals();
                _mesh.bounds = new Bounds(Vector3.zero, new Vector3(2f, 2f, 2f));
                return _mesh;
            }
        }

        private static Material Material
        {
            get
            {
                if (_material != null) return _material;
                _material = new Material(Effects.FadeMaterial) { name = "GroundMist" };
                _material.SetTexture("_BaseMap", Pattern);
                _material.mainTexture = Pattern;
                return _material;
            }
        }

        /// <summary>Tileable patches of cloud: white, with alpha from periodic value noise in three octaves.</summary>
        private static Texture2D Pattern
        {
            get
            {
                if (_pattern != null) return _pattern;
                const int size = 128;
                var pixels = new Color32[size * size];
                var rng = new System.Random(71);
                var lattices = new[] { 4, 8, 16 };
                var values = new float[lattices.Length][];
                for (int o = 0; o < lattices.Length; o++)
                {
                    values[o] = new float[lattices[o] * lattices[o]];
                    for (int i = 0; i < values[o].Length; i++) values[o][i] = (float)rng.NextDouble();
                }
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        float n = 0f, weight = 0f, w = 1f;
                        for (int o = 0; o < lattices.Length; o++)
                        {
                            n += w * Periodic(values[o], lattices[o], x / (float)size, y / (float)size);
                            weight += w;
                            w *= 0.5f;
                        }
                        n /= weight;
                        float a = Mathf.SmoothStep(0f, 1f, (n - 0.35f) / 0.4f);
                        pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * a));
                    }
                }
                _pattern = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, name = "GroundMistPattern" };
                _pattern.SetPixels32(pixels);
                _pattern.Apply(true, true);
                return _pattern;
            }
        }

        /// <summary>Smoothly interpolated value noise on an n x n lattice that wraps around (0-1 in, 0-1 out).</summary>
        private static float Periodic(float[] values, int n, float u, float v)
        {
            float fx = u * n, fy = v * n;
            int x0 = Mathf.FloorToInt(fx), y0 = Mathf.FloorToInt(fy);
            float tx = Mathf.SmoothStep(0f, 1f, fx - x0), ty = Mathf.SmoothStep(0f, 1f, fy - y0);
            float At(int x, int y) => values[((y % n + n) % n) * n + ((x % n + n) % n)];
            return Mathf.Lerp(Mathf.Lerp(At(x0, y0), At(x0 + 1, y0), tx), Mathf.Lerp(At(x0, y0 + 1), At(x0 + 1, y0 + 1), tx), ty);
        }
    }
}
