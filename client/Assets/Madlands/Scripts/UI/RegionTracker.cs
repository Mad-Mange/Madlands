using System;
using System.Collections.Generic;
using Madlands.ClientCore;
using Madlands.Shared.Game;
using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// Tells the player where they are in the world (docs/Biomes): the region's name and levels on arriving in it (or
    /// "Discovered" the first time), a warning when it is far above their level, the road's destination when they come
    /// near a travel link, and that a closed road is not open yet. Everything comes from the server's biome data; the
    /// server alone moves players between maps.
    /// </summary>
    public sealed class RegionTracker
    {
        /// <summary>A road's name shows within this distance; it shows again after going this far plus the margin away.</summary>
        private const float RoadHintRange = 30f, Rearm = 15f;
        /// <summary>More than this many levels below a region's range is dangerous.</summary>
        private const int DangerLevels = 2;

        private readonly Action<string, bool> _notice;
        private readonly Action<string> _warning;
        private readonly HashSet<string> _near = new HashSet<string>();
        private string _shownBiome;
        /// <summary>No road hints until then: the region's own line shows first.</summary>
        private float _quietUntil;
        private string _pendingDiscovery;

        /// <param name="notice">Shows a line in the middle of the screen (true: the smaller one).</param>
        /// <param name="warning">Shows a red warning line.</param>
        public RegionTracker(Action<string, bool> notice, Action<string> warning)
        {
            _notice = notice;
            _warning = warning;
        }

        /// <summary>The server reported a discovery (shown when the map has loaded).</summary>
        public void OnDiscovered(string biomeId)
        {
            if (!string.IsNullOrEmpty(biomeId)) _pendingDiscovery = biomeId;
        }

        /// <summary>Back out of the world (logging out): the next arrival is announced again.</summary>
        public void Reset()
        {
            _shownBiome = null;
            _pendingDiscovery = null;
            _near.Clear();
        }

        /// <summary>A map has loaded and the player stands on it.</summary>
        public void OnEnteredMap(GameClient client)
        {
            _near.Clear();
            _quietUntil = Time.time + 3.5f;
            var biome = client.CurrentBiome;
            if (biome == null) return;
            bool discovered = _pendingDiscovery == biome.Id;
            _pendingDiscovery = null;
            if (!discovered && _shownBiome == biome.Id) return;
            _shownBiome = biome.Id;
            _notice(discovered ? Loc.T("region.discovered", biome.Name) : Loc.T("region.entering", biome.Name, biome.MinLevel, biome.MaxLevel), false);
            if (client.Self.Values.Level < biome.MinLevel - DangerLevels)
                _warning(Loc.T("region.danger", biome.Name, biome.MinLevel, biome.MaxLevel));
        }

        /// <summary>Road hints and closed roads around the player (call every frame while in the world).</summary>
        public void Update(GameClient client, Vector3 position)
        {
            if (Time.time < _quietUntil) return;
            foreach (var biome in client.Data.Biomes)
            {
                foreach (var link in biome.Links)
                {
                    if (link.MapId != client.MapId) continue;
                    float dx = position.x - link.X, dz = position.z - link.Z;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (_near.Contains(link.Id))
                    {
                        if (distance > RoadHintRange + Rearm) _near.Remove(link.Id);
                        continue;
                    }
                    if (distance > RoadHintRange) continue;
                    _near.Add(link.Id);
                    var to = client.Data.GetBiome(link.ToBiome);
                    string name = to != null ? to.Name : link.ToBiome;
                    if (link.Open) _notice(Loc.T("region.road", link.Name, name, to?.MinLevel ?? 0, to?.MaxLevel ?? 0), true);
                    else _notice(Loc.T("region.closedRoad", link.Name, name), true);
                }
            }
        }
    }
}
