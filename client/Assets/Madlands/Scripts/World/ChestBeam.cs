using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// A pillar of light (<see cref="Style"/>): golden over a chest, seen from far across the valley (as far as the chest
    /// itself is sent, about 150 m), so finding one is worth the run; teal over a road into another region (docs/Biomes).
    /// Two soft vertical strips that always face the camera (a wide glow and a bright core) fade out upward and breathe
    /// slowly. They widen with the distance, so the pillar keeps about the same width on screen; up close it fades away
    /// so it never hides what it marks.
    /// </summary>
    public sealed class ChestBeam : MonoBehaviour
    {
        public const float Height = 55f;
        /// <summary>Width of the glow: this share of the distance to the camera, within the style's limits (meters).</summary>
        private const float WidthPerMeter = 0.05f, CoreShare = 0.3f;
        /// <summary>The pillar is gone closer than this and whole from <see cref="FullFrom"/> on (meters to the camera).</summary>
        private const float GoneWithin = 5f, FullFrom = 14f;

        /// <summary>The look of a pillar: its colors, height and how wide it may grow.</summary>
        public readonly struct Style
        {
            public readonly Color Glow, Core;
            public readonly float Height, MinWidth, MaxWidth;

            public Style(Color glow, Color core, float height, float minWidth, float maxWidth)
            {
                Glow = glow;
                Core = core;
                Height = height;
                MinWidth = minWidth;
                MaxWidth = maxWidth;
            }
        }

        /// <summary>A chest's golden pillar.</summary>
        public static readonly Style Treasure = new Style(new Color(1f, 0.72f, 0.2f), new Color(1f, 0.93f, 0.66f), Height, 2.4f, 9f);

        /// <summary>A road to another region: lower and teal, about as wide as the way through.</summary>
        public static Style Road(float width) => new Style(new Color(0.3f, 0.95f, 0.85f), new Color(0.82f, 1f, 0.96f), 16f, width, width * 1.6f);

        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static Material _glow, _core;
        private static Mesh _quad;

        private Renderer _glowRenderer, _coreRenderer;
        private MaterialPropertyBlock _block;
        private float _phase;
        private Style _style;

        /// <summary>Puts a golden pillar on <paramref name="chest"/>; destroy the returned object to remove it.</summary>
        public static ChestBeam Create(Transform chest) => Create(chest, Treasure);

        /// <summary>Puts a pillar of the given <paramref name="style"/> on <paramref name="parent"/>.</summary>
        public static ChestBeam Create(Transform parent, Style style)
        {
            var go = new GameObject("ChestBeam");
            go.transform.SetParent(parent, false);
            var beam = go.AddComponent<ChestBeam>();
            beam._style = style;
            beam._phase = Random.value * 10f;
            beam._block = new MaterialPropertyBlock();
            beam._glowRenderer = Strip(go.transform, "Glow", style.MinWidth, style.Height, GlowMaterial);
            beam._coreRenderer = Strip(go.transform, "Core", style.MinWidth * CoreShare, style.Height, CoreMaterial);
            return beam;
        }

        private static Renderer Strip(Transform parent, string name, float width, float height, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localScale = new Vector3(width, height, 1f);
            go.AddComponent<MeshFilter>().sharedMesh = Quad;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            // Turn about the vertical only: the pillar stays upright and always shows its face.
            var toCamera = cam.transform.position - transform.position;
            toCamera.y = 0f;
            if (toCamera.sqrMagnitude > 0.0001f) transform.rotation = Quaternion.LookRotation(-toCamera.normalized, Vector3.up);

            float distance = toCamera.magnitude;
            float width = Mathf.Clamp(distance * WidthPerMeter, _style.MinWidth, _style.MaxWidth);
            _glowRenderer.transform.localScale = new Vector3(width, _style.Height, 1f);
            _coreRenderer.transform.localScale = new Vector3(width * CoreShare, _style.Height, 1f);

            float near = Mathf.InverseLerp(GoneWithin, FullFrom, distance);
            float breathe = 0.85f + 0.15f * Mathf.Sin((Time.time + _phase) * 1.7f);
            SetAlpha(_glowRenderer, _style.Glow, 0.8f * breathe * near);
            SetAlpha(_coreRenderer, _style.Core, 1f * breathe * near);
        }

        private void SetAlpha(Renderer renderer, Color color, float alpha)
        {
            renderer.enabled = alpha > 0.01f;
            color.a = alpha;
            _block.SetColor(BaseColor, color);
            renderer.SetPropertyBlock(_block);
        }

        // ------------------------------------------------------------------ shared mesh and materials

        /// <summary>A unit quad standing on its bottom edge: x -0.5..0.5, y 0..1, facing +Z, uv across and up.</summary>
        private static Mesh Quad
        {
            get
            {
                if (_quad != null) return _quad;
                _quad = new Mesh { name = "ChestBeamQuad" };
                _quad.vertices = new[] { new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f) };
                _quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
                _quad.triangles = new[] { 0, 2, 1, 2, 3, 1 };
                _quad.RecalculateNormals();
                // Never culled for being outside a tiny box: the pillar is tall.
                _quad.bounds = new Bounds(new Vector3(0f, 0.5f, 0f), new Vector3(1f, 1f, 1f));
                return _quad;
            }
        }

        // White shapes: each pillar's colors come per renderer (a property block), so every style shares two materials.
        private static Material GlowMaterial => _glow != null ? _glow : _glow = Make(Profile(sharpness: 2.2f));
        private static Material CoreMaterial => _core != null ? _core : _core = Make(Profile(sharpness: 5f));

        /// <summary>The effects' transparent unlit material with a texture that gives the strip its shape.</summary>
        private static Material Make(Texture2D shape)
        {
            var material = new Material(Effects.FadeMaterial) { name = "ChestBeam" };
            material.SetTexture("_BaseMap", shape);
            material.mainTexture = shape;
            material.SetColor(BaseColor, Color.white);
            return material;
        }

        /// <summary>
        /// White, with alpha soft across the strip (brightest in the middle) and fading up the pillar: a short rise from the
        /// ground, then thinning out toward the top.
        /// </summary>
        private static Texture2D Profile(float sharpness)
        {
            const int w = 32, h = 128;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "ChestBeamProfile" };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = y / (h - 1f);
                float vertical = Mathf.SmoothStep(0f, 1f, v / 0.04f) * Mathf.Pow(1f - v, 1.6f);
                for (int x = 0; x < w; x++)
                {
                    float u = Mathf.Abs(x / (w - 1f) * 2f - 1f);
                    float across = Mathf.Exp(-u * u * sharpness * sharpness * 0.5f) * (1f - u);
                    pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255f * across * vertical));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return texture;
        }
    }
}
