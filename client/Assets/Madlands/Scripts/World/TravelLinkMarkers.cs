using Madlands.ClientCore;
using Madlands.Shared.Game;
using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// Marks the roads out of the current map (travel links, docs/Biomes) from the server's data, so no map scene has to
    /// know about them: an open road gets a gate between two lanterns, a signpost and a low teal pillar of light seen from
    /// afar; a closed road (into a planned region) a fence and a signpost. Everything faces away from the map's middle,
    /// the way the road leads. Built into the map's scene, so it goes when the map is unloaded.
    /// </summary>
    public static class TravelLinkMarkers
    {
        public static void Build(GameClient client, ushort mapId)
        {
            var catalog = ArtCatalog.Instance;
            var terrain = Terrain.activeTerrain;
            if (catalog == null || terrain == null) return;
            foreach (var biome in client.Data.Biomes)
            {
                foreach (var link in biome.Links)
                {
                    if (link.MapId != mapId) continue;
                    var root = new GameObject("TravelLink " + link.Id).transform;
                    float ground = Ground(terrain, link.X, link.Z);
                    root.position = new Vector3(link.X, ground, link.Z);
                    // The road leads outward: away from the middle of the map.
                    var outward = new Vector2(link.X, link.Z);
                    float yaw = outward.sqrMagnitude > 1f ? Mathf.Atan2(outward.x, outward.y) * Mathf.Rad2Deg : 0f;
                    root.rotation = Quaternion.Euler(0f, yaw, 0f);
                    var side = root.right;
                    float half = Mathf.Max(3f, link.Radius);

                    if (link.Open)
                    {
                        Place(catalog, terrain, "Gate", root, Vector3.zero, yaw);
                        Place(catalog, terrain, "LanternPost", root, side * (half + 1.5f), yaw);
                        Place(catalog, terrain, "LanternPost", root, -side * (half + 1.5f), yaw);
                        Place(catalog, terrain, "Signpost", root, side * (half + 3f) - root.forward * 3f, yaw + 200f);
                        ChestBeam.Create(root, ChestBeam.Road(half * 1.4f));
                    }
                    else
                    {
                        Place(catalog, terrain, "Fence", root, side * 1.8f, yaw + 90f);
                        Place(catalog, terrain, "Fence", root, -side * 1.8f, yaw + 90f);
                        Place(catalog, terrain, "Signpost", root, side * (half + 1f) - root.forward * 2f, yaw + 200f);
                    }
                }
            }
        }

        private static float Ground(Terrain terrain, float x, float z) => terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.GetPosition().y;

        private static void Place(ArtCatalog catalog, Terrain terrain, string model, Transform root, Vector3 offset, float yaw)
        {
            var prefab = catalog.GetModel(model);
            if (prefab == null) return;
            var at = root.position + offset;
            var go = Object.Instantiate(prefab, root);
            go.transform.SetPositionAndRotation(new Vector3(at.x, Ground(terrain, at.x, at.z) - 0.1f, at.z),
                Quaternion.Euler(0f, yaw, 0f) * prefab.transform.localRotation);
        }
    }
}
