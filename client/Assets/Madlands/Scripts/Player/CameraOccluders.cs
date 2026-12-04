using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Madlands.Client
{
    /// <summary>
    /// Keeps trees, bushes and banners from hiding the player or the selected unit. Their crowns and cloth have no colliders
    /// (a trunk or a pole is a thin capsule that creatures walk round), so the camera's pull-in never sees them. Every frame,
    /// one that a sight line from the camera crosses (to the player's head and middle, and to the target's while there is
    /// one), or that stands within reach of the lens, draws only its shadow, and comes back a moment after the view is clear.
    /// The shape tested is the renderer's whole box, which holds all of its geometry: a banner's cloth hangs in a corner of
    /// it, a crown spreads widest at the top. (The meshes are not readable at run time, and static batching merges them.)
    /// A tree whose box a sight line only grazes may go too; it is near the line anyway, and back in a moment.
    /// </summary>
    public sealed class CameraOccluders
    {
        /// <summary>How long a hidden prop stays hidden once the view is clear (no flicker as a sight line grazes it).</summary>
        private const float KeepHiddenSeconds = 0.35f;
        /// <summary>A crown or a banner this close to the lens fills the screen even when it hides neither unit.</summary>
        private const float NearCamera = 1.2f;
        /// <summary>The props tested, by the name of their model (the prop root, or a parent up to two levels up).</summary>
        private static readonly string[] Names = { "Tree", "Bush", "BannerPole" };

        private sealed class Occluder
        {
            public Renderer Renderer;
            public ShadowCastingMode Original;
            public Bounds Box;
            public bool Hidden;
            public float ShowAt;
        }

        private readonly List<Occluder> _occluders = new List<Occluder>();
        private MapInfo _scannedMap;

        /// <summary>Hides what stands between the camera and the given points, or right in front of the camera; shows the rest.</summary>
        public void Update(Vector3 camera, IReadOnlyList<Vector3> points)
        {
            Rescan();
            if (_occluders.Count == 0) return;

            // One box round the camera and every sight line: most of the forest fails this single test.
            var area = new Bounds(camera, Vector3.one * (NearCamera * 2f));
            for (int i = 0; i < points.Count; i++) area.Encapsulate(points[i]);

            float now = Time.unscaledTime;
            foreach (var o in _occluders)
            {
                if (o.Renderer == null) continue;
                bool near = area.Intersects(o.Box);
                if (!near && !o.Hidden) continue;
                if (near && Blocks(o.Box, camera, points))
                {
                    o.ShowAt = now + KeepHiddenSeconds;
                    if (!o.Hidden) Hide(o);
                }
                else if (o.Hidden && now >= o.ShowAt)
                {
                    Show(o);
                }
            }
        }

        /// <summary>Shows everything again (the camera lost its target, or another map loads).</summary>
        public void ShowAll()
        {
            foreach (var o in _occluders)
                if (o.Hidden && o.Renderer != null) Show(o);
        }

        private static bool Blocks(Bounds box, Vector3 camera, IReadOnlyList<Vector3> points)
        {
            if (box.SqrDistance(camera) < NearCamera * NearCamera) return true;
            for (int i = 0; i < points.Count; i++)
                if (SegmentCrosses(box, camera, points[i])) return true;
            return false;
        }

        /// <summary>Whether the segment from <paramref name="from"/> to <paramref name="to"/> passes through the box (slab test).</summary>
        private static bool SegmentCrosses(Bounds box, Vector3 from, Vector3 to)
        {
            var min = box.min;
            var max = box.max;
            var d = to - from;
            float enter = 0f, exit = 1f;
            for (int axis = 0; axis < 3; axis++)
            {
                if (Mathf.Abs(d[axis]) < 1e-6f)
                {
                    if (from[axis] < min[axis] || from[axis] > max[axis]) return false;
                    continue;
                }
                float t0 = (min[axis] - from[axis]) / d[axis];
                float t1 = (max[axis] - from[axis]) / d[axis];
                if (t0 > t1) (t0, t1) = (t1, t0);
                enter = Mathf.Max(enter, t0);
                exit = Mathf.Min(exit, t1);
                if (enter > exit) return false;
            }
            return true;
        }

        private static void Hide(Occluder o)
        {
            o.Hidden = true;
            o.Original = o.Renderer.shadowCastingMode;
            o.Renderer.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
        }

        private static void Show(Occluder o)
        {
            o.Hidden = false;
            o.Renderer.shadowCastingMode = o.Original;
        }

        /// <summary>Collects the tree, bush and banner renderers of the loaded map (again when another map loads).</summary>
        private void Rescan()
        {
            var map = MapInfo.Current;
            if (map == _scannedMap) return;
            ShowAll();
            _occluders.Clear();
            _scannedMap = map;
            if (map == null) return;
            var scene = map.gameObject.scene;
            foreach (var renderer in Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (renderer.gameObject.scene != scene || !IsOccluder(renderer.transform)) continue;
                _occluders.Add(new Occluder { Renderer = renderer, Box = renderer.bounds });
            }
        }

        private static bool IsOccluder(Transform t)
        {
            for (int depth = 0; t != null && depth < 3; depth++, t = t.parent)
                foreach (var name in Names)
                    if (IsModel(t.name, name)) return true;
            return false;
        }

        /// <summary>"TreeMarsh1", "TreeDead" or "Bush2" for "Tree" and "Bush", but not a group such as "Trees".</summary>
        private static bool IsModel(string name, string model) =>
            name.StartsWith(model, StringComparison.Ordinal)
            && (name.Length == model.Length || char.IsUpper(name[model.Length]) || char.IsDigit(name[model.Length]));
    }
}
