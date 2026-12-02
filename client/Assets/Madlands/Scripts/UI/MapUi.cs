using System.Collections.Generic;
using System.Globalization;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// The minimap (top right, north up, mouse wheel zooms) and the world map (M). Both draw the map
    /// image Export Map rendered from above (<see cref="MapInfo.worldMap"/>), the player's arrow,
    /// other players, NPCs with their quest marks, yellow circles where the active quests'
    /// objectives are done (labeled on the world map), a big "?" where finished quests are turned
    /// in, however far away (on the minimap's rim, pointing the way, when it is out of sight), and the
    /// roads out to other regions (docs/Biomes), the one to the next region in gold (also on the minimap's
    /// rim). A right-click on the world map (or scrolling out) shows the whole world: the painted map of the
    /// Madlands with every region's state; a left-click (or scrolling in) goes back. Pointing at a yellow circle on
    /// either map shows a tooltip: the quests and objectives done there, and what to kill or gather for them.
    /// </summary>
    public sealed class MapUi
    {
        private const float MinimapPixels = 200f;
        private const float WorldMapPixels = 800f;
        /// <summary>The whole world's picture: as wide as the zone map and the region list together (4:3).</summary>
        private const float OverviewWidth = 1080f;
        private const float OverviewHeight = 810f;
        private static readonly float[] Zooms = { 50f, 80f, 120f, 180f, 260f };

        private sealed class Marker
        {
            public VisualElement Root;
            public Label Text;
        }

        /// <summary>A road out of this map to another region (docs/Biomes) and its marker on the minimap.</summary>
        private sealed class Exit
        {
            public TravelLinkInfo Link;
            /// <summary>The road on to this region's next one.</summary>
            public bool Next;
            public VisualElement Mini;
            public VisualElement MiniArrow;
            /// <summary>The way the road leaves the map (degrees, clockwise from north).</summary>
            public float Outward;
        }

        /// <summary>Where each region's name is painted on the world picture (Resources/WorldMap/WorldMapLayout.json).</summary>
        [System.Serializable]
        private sealed class WorldLayout
        {
            public List<RegionSpot> regions = new List<RegionSpot>();
        }

        /// <summary>A region's place on the picture: x, y are fractions of its width and height from the top left.</summary>
        [System.Serializable]
        private sealed class RegionSpot
        {
            public string biome;
            public float x;
            public float y;
        }

        private static Texture2D _worldPicture;
        private static Dictionary<string, Vector2> _regionSpots;

        /// <summary>A circle where an active quest objective is done (meters), and its map label.</summary>
        private struct QuestPlace
        {
            public Vector2 Center;
            public float Radius;
            public string Text;
            /// <summary>The quest and the objective's index (0 for a turn-in): the tooltip lists each objective once.</summary>
            public uint Quest;
            public int Objective;
            /// <summary>The tooltip's lines: "[23] Hammer and Anvil", the objective with its progress, what is here for it.</summary>
            public string Heading;
            public string Line;
            public string Sources;
        }

        private enum HoverView
        {
            None,
            Minimap,
            WorldMap,
        }

        private readonly VisualElement _regions;
        private readonly GameClient _client;
        private readonly VisualElement _minimap;
        private readonly VisualElement _miniImage;
        private readonly VisualElement _miniAreaLayer;
        private readonly List<VisualElement> _miniAreas = new List<VisualElement>();
        private readonly VisualElement _miniMarkers;
        private readonly VisualElement _miniArrow;
        private readonly Label _caption;
        private readonly GameWindow _window;
        private readonly VisualElement _worldView;
        private readonly VisualElement _worldImage;
        private readonly VisualElement _worldMarkers;
        private readonly VisualElement _worldAreas;
        private readonly VisualElement _worldArrow;
        private readonly List<Marker> _miniPool = new List<Marker>();
        private readonly List<Marker> _worldPool = new List<Marker>();
        private readonly Texture2D _arrowTexture;
        private MapInfo _map;
        private string _area;
        // GM teleport picking (developer menu): clicks on the world map report world x, z.
        private readonly Label _hint;
        private readonly VisualElement _pickMarker;
        private System.Action<float, float, bool> _pick;

        /// <summary>The player walked into a named place (also when entering the world in one).</summary>
        public event System.Action<string> AreaEntered;
        private int _zoom = 2;
        private readonly List<QuestPlace> _questPlaces = new List<QuestPlace>();
        private readonly List<QuestPlace> _questLabels = new List<QuestPlace>();
        /// <summary>Where finished quests are turned in (Radius unused), labeled with the ender and the quests.</summary>
        private readonly List<QuestPlace> _turnIns = new List<QuestPlace>();
        private readonly VisualElement _miniTurnIns;
        private readonly List<Marker> _miniTurnInPool = new List<Marker>();
        private int _questLogVersion;
        private int _placesForQuestLogVersion = -1;
        private int _placesForLevel = -1;
        private int _placesVersion;
        private int _worldAreasForPlaces = -1;
        private readonly VisualElement _row;
        private readonly VisualElement _overview;
        private readonly VisualElement _overviewBadges;
        private bool _zoomedOut;
        private readonly VisualElement _miniExits;
        private readonly List<Exit> _exits = new List<Exit>();
        // The quest circles under the pointer, shown in the shared tooltip.
        private readonly ItemTooltip _tooltip;
        private HoverView _hoverView;
        /// <summary>The pointer in panel coordinates.</summary>
        private Vector2 _hoverPoint;
        /// <summary>Automation (-maphover): a world point (x, z) stands in for the pointer.</summary>
        private bool _hoverForced;
        private Vector2 _hoverWorld;
        private bool _tooltipShown;
        private int _tooltipKey;
        private readonly List<QuestPlace> _hits = new List<QuestPlace>();
        private readonly List<(string Text, string Classes)> _tipLines = new List<(string Text, string Classes)>();

        public MapUi(VisualElement layer, GameClient client, ItemTooltip tooltip)
        {
            _client = client;
            _tooltip = tooltip;
            _arrowTexture = MakeArrow();

            _minimap = new VisualElement { pickingMode = PickingMode.Position };
            _minimap.AddToClassList("minimap");
            _miniImage = new VisualElement { pickingMode = PickingMode.Ignore };
            _miniImage.AddToClassList("map-image");
            _miniAreaLayer = new VisualElement { pickingMode = PickingMode.Ignore };
            _miniAreaLayer.AddToClassList("layer");
            _miniMarkers = new VisualElement { pickingMode = PickingMode.Ignore };
            _miniMarkers.AddToClassList("layer");
            _miniTurnIns = new VisualElement { pickingMode = PickingMode.Ignore };
            _miniTurnIns.AddToClassList("layer");
            _miniExits = new VisualElement { pickingMode = PickingMode.Ignore };
            _miniExits.AddToClassList("layer");
            _miniArrow = Arrow(_minimap);
            _minimap.Add(_miniImage);
            _minimap.Add(_miniAreaLayer);
            _minimap.Add(_miniMarkers);
            _minimap.Add(_miniExits);
            _minimap.Add(_miniTurnIns);
            _minimap.Add(_miniArrow);
            _minimap.RegisterCallback<WheelEvent>(e =>
            {
                Zoom(e.delta.y > 0 ? 1 : -1);
                e.StopPropagation();
            });
            _minimap.RegisterCallback<ClickEvent>(_ => ToggleWorldMap());
            _minimap.RegisterCallback<PointerMoveEvent>(e => Hover(HoverView.Minimap, e.position));
            _minimap.RegisterCallback<PointerLeaveEvent>(_ => EndHover(HoverView.Minimap));

            var frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.AddToClassList("minimap-frame");
            frame.Add(_minimap);
            var buttons = new VisualElement { pickingMode = PickingMode.Ignore };
            buttons.AddToClassList("minimap-buttons");
            buttons.Add(SmallButton("+", () => Zoom(-1)));
            buttons.Add(SmallButton("-", () => Zoom(1)));
            frame.Add(buttons);
            _caption = new Label { pickingMode = PickingMode.Ignore };
            _caption.AddToClassList("minimap-caption");
            frame.Add(_caption);
            layer.Add(frame);

            _window = new GameWindow(layer, Loc.T("window.map"), "worldmap");
            _worldView = new VisualElement { pickingMode = PickingMode.Position };
            _worldView.AddToClassList("worldmap-view");
            _worldImage = new VisualElement { pickingMode = PickingMode.Ignore };
            _worldImage.AddToClassList("map-image");
            _worldAreas = new VisualElement { pickingMode = PickingMode.Ignore };
            _worldAreas.AddToClassList("layer");
            _worldMarkers = new VisualElement { pickingMode = PickingMode.Ignore };
            _worldMarkers.AddToClassList("layer");
            _worldView.Add(_worldImage);
            _worldView.Add(_worldAreas);
            _worldView.Add(_worldMarkers);
            _worldArrow = Arrow(_worldView);
            _worldView.Add(_worldArrow);
            _pickMarker = new VisualElement { pickingMode = PickingMode.Ignore };
            _pickMarker.AddToClassList("map-pick");
            _pickMarker.AddToClassList("hidden");
            _worldView.Add(_pickMarker);
            _worldView.RegisterCallback<ClickEvent>(OnWorldClick);
            _worldView.RegisterCallback<PointerMoveEvent>(e => Hover(HoverView.WorldMap, e.position));
            _worldView.RegisterCallback<PointerLeaveEvent>(_ => EndHover(HoverView.WorldMap));
            // Right-click or scroll out: the whole world.
            _worldView.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 1 || _pick != null) return;
                ZoomOut();
                e.StopPropagation();
            });
            _worldView.RegisterCallback<WheelEvent>(e =>
            {
                if (e.delta.y <= 0f || _pick != null) return;
                ZoomOut();
                e.StopPropagation();
            });
            // The map beside the list of the world's regions (docs/Biomes).
            _row = new VisualElement { pickingMode = PickingMode.Ignore };
            _row.AddToClassList("worldmap-row");
            _row.Add(_worldView);
            _regions = new VisualElement { pickingMode = PickingMode.Ignore };
            _regions.AddToClassList("worldmap-regions");
            _row.Add(_regions);
            _window.Body.Add(_row);
            // The whole world in its place, until a left-click or scrolling in brings the zone back.
            _overview = new VisualElement { pickingMode = PickingMode.Position };
            _overview.AddToClassList("worldmap-overview");
            _overview.AddToClassList("hidden");
            _overviewBadges = new VisualElement { pickingMode = PickingMode.Ignore };
            _overviewBadges.AddToClassList("layer");
            _overview.Add(_overviewBadges);
            _overview.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                ZoomIn();
                e.StopPropagation();
            });
            _overview.RegisterCallback<WheelEvent>(e =>
            {
                if (e.delta.y >= 0f) return;
                ZoomIn();
                e.StopPropagation();
            });
            _window.Body.Add(_overview);
            client.DiscoveriesChanged += _ =>
            {
                if (!_window.IsOpen) return;
                RefreshRegions();
                if (_zoomedOut) RefreshOverview();
            };
            _hint = GameWindow.Text(_window.Body, Loc.T("map.hint"), "window-hint");

            client.QuestLogChanged += () => _questLogVersion++;
        }

        public bool WorldMapOpen => _window.IsOpen;

        /// <summary>The map scene that was loaded (null hides the minimap).</summary>
        public void SetMap(MapInfo map)
        {
            _map = map;
            bool has = map != null && map.worldMap != null && map.worldMapSize > 0f;
            _minimap.parent.style.display = has ? DisplayStyle.Flex : DisplayStyle.None;
            if (!has) return;
            var image = new StyleBackground(map.worldMap);
            _miniImage.style.backgroundImage = image;
            _worldImage.style.backgroundImage = image;
            _worldImage.style.width = WorldMapPixels;
            _worldImage.style.height = WorldMapPixels;
            _worldImage.style.left = 0;
            _worldImage.style.top = 0;
            _window.Title = map.mapName;
            _placesForQuestLogVersion = -1;
            _area = null;
            ZoomIn();
            RebuildExits();
        }

        public void ToggleWorldMap()
        {
            if (_map == null || _map.worldMap == null) return;
            if (!_window.IsOpen) ZoomIn(); // opens on the zone you are in
            _window.Toggle();
            _worldAreasForPlaces = -1;
            if (_window.IsOpen) RefreshRegions();
        }

        public bool ZoomedOut => _zoomedOut;

        /// <summary>The whole world (a right-click on the zone map): the painted map of the Madlands, every region's state.</summary>
        public void ZoomOut()
        {
            if (_zoomedOut || !LoadWorldPicture()) return;
            _zoomedOut = true;
            _row.AddToClassList("hidden");
            _overview.RemoveFromClassList("hidden");
            _overview.style.backgroundImage = new StyleBackground(_worldPicture);
            _window.Title = Loc.T("map.worldTitle");
            _hint.text = OverviewHint;
            RefreshOverview();
        }

        /// <summary>Back to the zone you are in.</summary>
        public void ZoomIn()
        {
            if (!_zoomedOut) return;
            _zoomedOut = false;
            _overview.AddToClassList("hidden");
            _row.RemoveFromClassList("hidden");
            if (_map != null) _window.Title = _map.mapName;
            _hint.text = Loc.T(_pick != null ? "map.pickHint" : "map.hint");
        }

        private string OverviewHint => Loc.T("map.overviewHint", _map != null ? _map.mapName : "");

        /// <summary>The world picture and where its regions are painted, loaded once (false if the client has none).</summary>
        private static bool LoadWorldPicture()
        {
            if (_regionSpots != null) return _worldPicture != null;
            _regionSpots = new Dictionary<string, Vector2>();
            _worldPicture = Resources.Load<Texture2D>("WorldMap/WorldMap");
            var json = Resources.Load<TextAsset>("WorldMap/WorldMapLayout");
            if (json != null)
                foreach (var spot in JsonUtility.FromJson<WorldLayout>(json.text).regions)
                    if (!string.IsNullOrEmpty(spot.biome)) _regionSpots[spot.biome] = new Vector2(spot.x, spot.y);
            if (_worldPicture == null) Debug.LogWarning("[MapUi] No world map picture in Resources/WorldMap.");
            return _worldPicture != null;
        }

        private string RegionState(BiomeInfo biome, BiomeInfo here) =>
            biome == here ? "here" : !biome.Live ? "planned" : _client.DiscoveredBiomes.Contains(biome.Id) ? "known" : "unknown";

        /// <summary>
        /// A badge under every region's painted name: where you are (with your arrow), discovered, not discovered yet, or not
        /// open yet. Pointing at one tells what the region is.
        /// </summary>
        private void RefreshOverview()
        {
            _overviewBadges.Clear();
            var here = _client.CurrentBiome;
            foreach (var biome in _client.Data.Biomes)
            {
                if (!_regionSpots.TryGetValue(biome.Id, out var spot))
                {
                    Debug.LogWarning("[MapUi] Region '" + biome.Id + "' has no place on the world picture (WorldMapLayout.json).");
                    continue;
                }
                string state = RegionState(biome, here);
                var badge = new VisualElement { pickingMode = PickingMode.Position };
                badge.AddToClassList("overview-badge");
                badge.AddToClassList("region-" + state);
                if (state == "here") badge.Add(Arrow(badge));
                GameWindow.Text(badge, Loc.T("map.overview." + state), "overview-state").pickingMode = PickingMode.Ignore;
                badge.style.left = spot.x * OverviewWidth;
                badge.style.top = spot.y * OverviewHeight + 2f;
                var about = Loc.T("map.regionAbout", biome.Name, biome.MinLevel, biome.MaxLevel, biome.Description);
                badge.RegisterCallback<PointerEnterEvent>(_ => _hint.text = about);
                badge.RegisterCallback<PointerLeaveEvent>(_ => _hint.text = OverviewHint);
                _overviewBadges.Add(badge);
            }
        }

        // ------------------------------------------------------------------ roads out to other regions

        /// <summary>The roads that leave this map (from the server's biome data), with their minimap markers.</summary>
        private void RebuildExits()
        {
            _exits.Clear();
            _miniExits.Clear();
            if (_map == null) return;
            ushort mapId = (ushort)_map.mapId;
            var here = _client.Data.BiomeOfMap(mapId);
            float cx = _map.worldMapMin.x + _map.worldMapSize * 0.5f, cz = _map.worldMapMin.y + _map.worldMapSize * 0.5f;
            foreach (var biome in _client.Data.Biomes)
            {
                foreach (var link in biome.Links)
                {
                    if (link.MapId != mapId) continue;
                    var exit = new Exit
                    {
                        Link = link,
                        Next = here != null && link.ToBiome == here.Next,
                        Outward = Mathf.Atan2(link.X - cx, link.Z - cz) * Mathf.Rad2Deg,
                    };
                    exit.Mini = ExitMarker(exit, out exit.MiniArrow);
                    _miniExits.Add(exit.Mini);
                    _exits.Add(exit);
                }
            }
        }

        /// <summary>A round sign with an arrow pointing the way the road leaves: gold to the next region, teal to others, grey while closed.</summary>
        private VisualElement ExitMarker(Exit exit, out VisualElement arrow)
        {
            var mark = new VisualElement { pickingMode = PickingMode.Ignore };
            mark.AddToClassList("map-exit");
            mark.AddToClassList(exit.Link.Open ? "open" : "closed");
            if (exit.Next) mark.AddToClassList("next");
            arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("map-exit-arrow");
            arrow.style.backgroundImage = new StyleBackground(_arrowTexture);
            arrow.style.rotate = new Rotate(new Angle(exit.Outward, AngleUnit.Degree));
            mark.Add(arrow);
            return mark;
        }

        /// <summary>"The East Pass / To Rotwood Marsh (10-20)", headed "Next region" on the road onward.</summary>
        private string ExitText(Exit exit)
        {
            var to = _client.Data.GetBiome(exit.Link.ToBiome);
            string name = to != null ? to.Name : exit.Link.ToBiome;
            string text = exit.Link.Name + "\n" + Loc.T(exit.Link.Open ? "map.exitTo" : "map.exitClosed", name, to?.MinLevel ?? 0, to?.MaxLevel ?? 0);
            return exit.Next ? Loc.T("map.exitNext") + "\n" + text : text;
        }

        /// <summary>
        /// Every region in the order of the journey: where you are, the ones you have been to, the ones still to find, and
        /// the planned ones that cannot be entered yet, each with its recommended levels.
        /// </summary>
        private void RefreshRegions()
        {
            _regions.Clear();
            var biomes = _client.Data.Biomes;
            _regions.EnableInClassList("hidden", biomes.Count == 0);
            if (biomes.Count == 0) return;
            GameWindow.Text(_regions, Loc.T("map.regions"), "worldmap-regions-title");
            var here = _client.CurrentBiome;
            foreach (var b in biomes)
            {
                var entry = new VisualElement { pickingMode = PickingMode.Ignore };
                entry.AddToClassList("region-entry");
                string state = RegionState(b, here);
                entry.AddToClassList("region-" + state);
                var top = new VisualElement { pickingMode = PickingMode.Ignore };
                top.AddToClassList("region-top");
                GameWindow.Text(top, b.Name, "region-name");
                GameWindow.Text(top, Loc.T("map.regionLevels", b.MinLevel, b.MaxLevel), "region-levels");
                entry.Add(top);
                GameWindow.Text(entry, Loc.T("map.region." + state), "region-state");
                _regions.Add(entry);
            }
        }

        public void Close() => _window.Close();

        /// <summary>
        /// GM teleport (developer menu): opens the world map in picking mode until it closes. A click reports
        /// the world x, z under the mouse (double-click: true, meaning "go there now").
        /// </summary>
        public bool BeginPick(System.Action<float, float, bool> picked)
        {
            if (_map == null || _map.worldMap == null || _map.worldMapSize <= 0f) return false;
            _pick = picked;
            if (!_window.IsOpen) ToggleWorldMap();
            ZoomIn();
            _hint.text = Loc.T("map.pickHint");
            _hint.AddToClassList("map-pick-hint");
            return true;
        }

        public bool IsPicking => _pick != null;

        private void EndPick()
        {
            _pick = null;
            _hint.text = Loc.T("map.hint");
            _hint.RemoveFromClassList("map-pick-hint");
            _pickMarker.AddToClassList("hidden");
        }

        private float ImagePixels => _worldImage.layout.width > 0f ? _worldImage.layout.width : WorldMapPixels;

        private void OnWorldClick(ClickEvent e)
        {
            if (_pick == null || _map == null || _zoomedOut) return;
            var local = _worldImage.WorldToLocal(e.position);
            float ppm = ImagePixels / _map.worldMapSize;
            float x = _map.worldMapMin.x + local.x / ppm;
            float z = _map.worldMapMin.y + (ImagePixels - local.y) / ppm;
            Place(_pickMarker, local.x, local.y);
            _pickMarker.RemoveFromClassList("hidden");
            _pick(x, z, e.clickCount >= 2);
            e.StopPropagation();
        }

        /// <summary>Where a world position is on the open world map, in panel coordinates (automation).</summary>
        public bool TryWorldMapPoint(float x, float z, out Vector2 panelPoint)
        {
            panelPoint = default;
            if (!_window.IsOpen || _zoomedOut || _map == null || _map.worldMapSize <= 0f) return false;
            float ppm = ImagePixels / _map.worldMapSize;
            panelPoint = _worldImage.LocalToWorld(new Vector2((x - _map.worldMapMin.x) * ppm, ImagePixels - (z - _map.worldMapMin.y) * ppm));
            return true;
        }

        /// <summary>A point of the whole world's picture (u, v: fractions from its top left) in panel coordinates (automation).</summary>
        public bool TryOverviewPoint(float u, float v, out Vector2 panelPoint)
        {
            panelPoint = default;
            if (!_window.IsOpen || !_zoomedOut) return false;
            panelPoint = _overview.LocalToWorld(new Vector2(u * OverviewWidth, v * OverviewHeight));
            return true;
        }

        public bool HandleEscape()
        {
            if (!_window.IsOpen) return false;
            _window.Close();
            return true;
        }

        private void Zoom(int step) => _zoom = Mathf.Clamp(_zoom + step, 0, Zooms.Length - 1);

        // ------------------------------------------------------------------ per frame

        public void Update()
        {
            if (_pick != null && !_window.IsOpen) EndPick();
            if (_map == null || _map.worldMap == null || _map.worldMapSize <= 0f)
            {
                HideHover();
                return;
            }
            var me = _client.LocalMovement;
            string area = _map.AreaAt(me.Position.X, me.Position.Z);
            if (area != _area)
            {
                _area = area;
                if (area != null) AreaEntered?.Invoke(area);
            }
            _caption.text = (area ?? _map.mapName) + "   " + Mathf.RoundToInt(me.Position.X).ToString(CultureInfo.InvariantCulture)
                            + ", " + Mathf.RoundToInt(me.Position.Z).ToString(CultureInfo.InvariantCulture);
            RefreshQuestPlaces();
            UpdateMinimap(me.Position, me.Yaw);
            if (_window.IsOpen) UpdateWorldMap(me.Position, me.Yaw);
            UpdateHover(me.Position);
        }

        // ------------------------------------------------------------------ quest circles under the pointer

        private void Hover(HoverView view, Vector2 panelPoint)
        {
            _hoverView = view;
            _hoverPoint = panelPoint;
            _hoverForced = false;
        }

        private void EndHover(HoverView view)
        {
            if (_hoverView != view) return;
            _hoverView = HoverView.None;
            _hoverForced = false;
            // At once, not next frame: what the pointer moved onto may show its own tooltip in this one.
            HideHover();
        }

        /// <summary>
        /// Points at a world position (x, z) as if the pointer were there: on the world map when it is open, else on
        /// the minimap (automation, -maphover).
        /// </summary>
        public void HoverAt(float x, float z)
        {
            _hoverView = _window.IsOpen && !_zoomedOut ? HoverView.WorldMap : HoverView.Minimap;
            _hoverWorld = new Vector2(x, z);
            _hoverForced = true;
        }

        private void HideHover()
        {
            if (!_tooltipShown) return;
            _tooltipShown = false;
            _tooltip.Hide();
        }

        /// <summary>
        /// The tooltip of the quest circles under the pointer: the place's name, then per quest its title and each
        /// objective done there, with who or what is in the circle for it.
        /// </summary>
        private void UpdateHover(Vec3 me)
        {
            if (_hoverView == HoverView.WorldMap && (!_window.IsOpen || _zoomedOut || _pick != null)) _hoverView = HoverView.None;
            _hits.Clear();
            Vector2 world = default;
            if (_hoverView != HoverView.None && TryHoverWorld(me, out world, out float minMeters))
                foreach (var place in _questPlaces)
                    if (Vector2.Distance(place.Center, world) <= Mathf.Max(place.Radius, minMeters)) _hits.Add(place);
            if (_hits.Count == 0)
            {
                HideHover();
                return;
            }

            var near = new Rect(_hoverPoint.x - 12f, _hoverPoint.y - 12f, 24f, 24f);
            string title = _map.AreaAt(world.x, world.y) ?? _map.mapName;
            int key = _placesVersion * 31 + title.GetHashCode();
            foreach (var hit in _hits) key = key * 31 + (int)hit.Quest * 8 + hit.Objective;
            if (_tooltipShown && key == _tooltipKey)
            {
                _tooltip.MoveTo(near);
                return;
            }

            _tipLines.Clear();
            uint quest = 0;
            for (int i = 0; i < _hits.Count; i++)
            {
                var hit = _hits[i];
                bool listed = false;
                for (int j = 0; j < i && !listed; j++) listed = _hits[j].Quest == hit.Quest && _hits[j].Objective == hit.Objective;
                if (listed) continue;
                if (hit.Quest != quest)
                {
                    quest = hit.Quest;
                    _tipLines.Add((hit.Heading, "tip-line map-quest"));
                }
                _tipLines.Add((hit.Line, "tip-line map-objective"));
                if (!string.IsNullOrEmpty(hit.Sources)) _tipLines.Add((hit.Sources, "tip-line map-source"));
            }
            _tooltip.ShowLines(title, "tip-title map-place", _tipLines, near);
            _tooltipShown = true;
            _tooltipKey = key;
        }

        /// <summary>The world point (x, z) under the pointer, and the smallest circle drawn there (meters).</summary>
        private bool TryHoverWorld(Vec3 me, out Vector2 world, out float minMeters)
        {
            world = default;
            minMeters = 0f;
            if (_hoverView == HoverView.Minimap)
            {
                float ppm = MinimapPixels / Zooms[_zoom];
                float half = MinimapPixels * 0.5f;
                if (_hoverForced)
                    _hoverPoint = _minimap.LocalToWorld(new Vector2(half + (_hoverWorld.x - me.X) * ppm, half - (_hoverWorld.y - me.Z) * ppm));
                var local = _minimap.WorldToLocal(_hoverPoint) - new Vector2(half, half);
                // The minimap is round.
                if (local.sqrMagnitude > half * half) return false;
                world = new Vector2(me.X + local.x / ppm, me.Z - local.y / ppm);
                minMeters = 4f / ppm;
                return true;
            }
            float pixels = ImagePixels;
            float imagePpm = pixels / _map.worldMapSize;
            if (_hoverForced)
                _hoverPoint = _worldImage.LocalToWorld(new Vector2((_hoverWorld.x - _map.worldMapMin.x) * imagePpm,
                    pixels - (_hoverWorld.y - _map.worldMapMin.y) * imagePpm));
            var p = _worldImage.WorldToLocal(_hoverPoint);
            world = new Vector2(_map.worldMapMin.x + p.x / imagePpm, _map.worldMapMin.y + (pixels - p.y) / imagePpm);
            minMeters = 6f / (WorldMapPixels / _map.worldMapSize);
            return true;
        }

        /// <summary>Who or what is in a quest circle for its objective, one line each ("Kill: Copper Crawler").</summary>
        private static string Sources(QuestObjectiveInfo objective, QuestArea area)
        {
            bool creatures = !string.IsNullOrEmpty(area.Creatures);
            switch (objective.Type)
            {
                case ObjectiveType.Kill:
                    return creatures ? Loc.T("map.kill", area.Creatures) : null;
                case ObjectiveType.Talk:
                    return creatures ? Loc.T("map.talkTo", area.Creatures) : null;
                case ObjectiveType.Collect:
                    string from = !creatures ? null
                        : Loc.T(area.Source == QuestAreaSource.Vendor ? "map.soldBy" : area.Source == QuestAreaSource.Crafter ? "map.madeAt" : "map.droppedBy", area.Creatures);
                    string gather = string.IsNullOrEmpty(area.Objects) ? null : Loc.T("map.gatherFrom", area.Objects);
                    return from != null && gather != null ? from + "\n" + gather : from ?? gather;
                default:
                    return null;
            }
        }

        private void UpdateMinimap(Vec3 me, float yaw)
        {
            float meters = Zooms[_zoom];
            float ppm = MinimapPixels / meters;
            float half = MinimapPixels * 0.5f;
            float size = _map.worldMapSize * ppm;
            _miniImage.style.width = size;
            _miniImage.style.height = size;
            _miniImage.style.left = half + (_map.worldMapMin.x - me.X) * ppm;
            _miniImage.style.top = half - (_map.worldMapMin.y + _map.worldMapSize - me.Z) * ppm;
            Place(_miniArrow, half, half);
            _miniArrow.style.rotate = new Rotate(new Angle(yaw * Mathf.Rad2Deg, AngleUnit.Degree));

            float radius = meters * 0.5f;
            int shown = 0;
            foreach (var place in _questPlaces)
            {
                float ax = place.Center.x - me.X, az = place.Center.y - me.Z;
                float reach = radius + place.Radius;
                if (ax * ax + az * az > reach * reach) continue;
                if (shown == _miniAreas.Count)
                {
                    var circle = new VisualElement { pickingMode = PickingMode.Ignore };
                    circle.AddToClassList("map-area");
                    _miniAreaLayer.Add(circle);
                    _miniAreas.Add(circle);
                }
                _miniAreas[shown].style.display = DisplayStyle.Flex;
                SetCircle(_miniAreas[shown++], half + ax * ppm, half - az * ppm, Mathf.Max(4f, place.Radius * ppm));
            }
            for (int i = shown; i < _miniAreas.Count; i++) _miniAreas[i].style.display = DisplayStyle.None;

            int used = 0;
            foreach (var entity in _client.World.Entities)
            {
                if (!MarkerFor(entity, out string text, out string css, out var icon)) continue;
                var p = entity.Movement.Sample(_client.RenderTimeMs).Position;
                float dx = p.X - me.X, dz = p.Z - me.Z;
                if (dx * dx + dz * dz > radius * radius * 0.92f || ShownAsTurnIn(entity, p)) continue;
                var marker = Take(_miniPool, _miniMarkers, used++);
                SetMarker(marker, text, css, icon);
                Place(marker.Root, half + dx * ppm, half - dz * ppm);
            }
            Hide(_miniPool, used);

            // Turn-ins out of sight sit on the rim, in their direction.
            float rim = half - 13f;
            for (int i = 0; i < _turnIns.Count; i++)
            {
                var offset = new Vector2(_turnIns[i].Center.x - me.X, _turnIns[i].Center.y - me.Z) * ppm;
                bool inside = offset.magnitude <= rim;
                if (!inside) offset = offset.normalized * rim;
                var marker = Take(_miniTurnInPool, _miniTurnIns, i);
                SetMarker(marker, "?", inside ? "quest turnin" : "quest turnin edge", null);
                Place(marker.Root, half + offset.x, half - offset.y);
            }
            Hide(_miniTurnInPool, _turnIns.Count);

            // Roads out of the map in sight; the one to the next region also from afar, on the rim, pointing the way.
            float exitRim = half - 12f;
            foreach (var exit in _exits)
            {
                var offset = new Vector2(exit.Link.X - me.X, exit.Link.Z - me.Z) * ppm;
                bool inside = offset.magnitude <= exitRim;
                if (!inside && !exit.Next)
                {
                    exit.Mini.style.display = DisplayStyle.None;
                    continue;
                }
                exit.Mini.style.display = DisplayStyle.Flex;
                exit.Mini.EnableInClassList("edge", !inside);
                float angle = inside ? exit.Outward : Mathf.Atan2(offset.x, offset.y) * Mathf.Rad2Deg;
                exit.MiniArrow.style.rotate = new Rotate(new Angle(angle, AngleUnit.Degree));
                if (!inside) offset = offset.normalized * exitRim;
                Place(exit.Mini, half + offset.x, half - offset.y);
            }
        }

        /// <summary>An NPC's own "?" is left out where the turn-in mark already stands.</summary>
        private bool ShownAsTurnIn(RemoteEntity entity, Vec3 position)
        {
            if (_client.GetQuestGiverStatus(entity.Guid) != QuestGiverStatus.Reward) return false;
            foreach (var turnIn in _turnIns)
                if (Vector2.Distance(turnIn.Center, new Vector2(position.X, position.Z)) < TurnInMergeMeters) return true;
            return false;
        }

        private void UpdateWorldMap(Vec3 me, float yaw)
        {
            float ppm = WorldMapPixels / _map.worldMapSize;
            Vector2 ToView(float x, float z) => new Vector2((x - _map.worldMapMin.x) * ppm, WorldMapPixels - (z - _map.worldMapMin.y) * ppm);

            var arrow = ToView(me.X, me.Z);
            Place(_worldArrow, arrow.x, arrow.y);
            _worldArrow.style.rotate = new Rotate(new Angle(yaw * Mathf.Rad2Deg, AngleUnit.Degree));

            int used = 0;
            foreach (var entity in _client.World.Entities)
            {
                if (!MarkerFor(entity, out string text, out string css, out var icon)) continue;
                var p = entity.Movement.Sample(_client.RenderTimeMs).Position;
                if (ShownAsTurnIn(entity, p)) continue;
                var marker = Take(_worldPool, _worldMarkers, used++);
                SetMarker(marker, text, css, icon);
                var v = ToView(p.X, p.Z);
                Place(marker.Root, v.x, v.y);
            }
            Hide(_worldPool, used);

            if (_worldAreasForPlaces == _placesVersion) return;
            _worldAreasForPlaces = _placesVersion;
            _worldAreas.Clear();
            foreach (var place in _questPlaces)
            {
                var center = ToView(place.Center.x, place.Center.y);
                var area = new VisualElement { pickingMode = PickingMode.Ignore };
                area.AddToClassList("map-area");
                SetCircle(area, center.x, center.y, Mathf.Max(6f, place.Radius * ppm));
                _worldAreas.Add(area);
            }
            foreach (var place in _questLabels)
            {
                var center = ToView(place.Center.x, place.Center.y);
                var label = new Label(place.Text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("map-area-label");
                label.style.left = center.x - 100f;
                label.style.top = center.y + Mathf.Max(6f, place.Radius * ppm) + 2f;
                _worldAreas.Add(label);
            }
            foreach (var turnIn in _turnIns)
            {
                var center = ToView(turnIn.Center.x, turnIn.Center.y);
                var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                mark.Add(new Label("?") { pickingMode = PickingMode.Ignore });
                foreach (var css in new[] { "map-marker", "quest", "turnin" }) mark.AddToClassList(css);
                Place(mark, center.x, center.y);
                _worldAreas.Add(mark);
                var label = new Label(turnIn.Text) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("map-area-label");
                label.AddToClassList("turnin");
                label.style.left = center.x - 100f;
                label.style.top = center.y + 18f;
                _worldAreas.Add(label);
            }
            // The roads out, labeled with where they go; kept inside the map at its edges.
            foreach (var exit in _exits)
            {
                var center = ToView(exit.Link.X, exit.Link.Z);
                var mark = ExitMarker(exit, out _);
                Place(mark, center.x, center.y);
                _worldAreas.Add(mark);
                var label = new Label(ExitText(exit)) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("map-area-label");
                label.AddToClassList("map-exit-label");
                if (exit.Next) label.AddToClassList("next");
                if (!exit.Link.Open) label.AddToClassList("closed");
                label.style.left = Mathf.Clamp(center.x - 100f, 2f, WorldMapPixels - 202f);
                label.style.top = center.y > WorldMapPixels - 90f ? center.y - 82f : center.y + 20f;
                _worldAreas.Add(label);
            }
        }

        /// <summary>
        /// Collects the circles where the active quests' unfinished objectives are done on this map (meters),
        /// when the quest log changed. One label per objective, on its busiest circle (the first); objectives
        /// sharing a circle share a label.
        /// </summary>
        private void RefreshQuestPlaces()
        {
            // The quests' level tags change color when the player levels up.
            int level = _client.Self.Values.Level;
            if (_placesForQuestLogVersion == _questLogVersion && _placesForLevel == level) return;
            _placesForQuestLogVersion = _questLogVersion;
            _placesForLevel = level;
            _placesVersion++;
            _questPlaces.Clear();
            _questLabels.Clear();
            _turnIns.Clear();
            foreach (var quest in _client.Quests.Active)
            {
                var info = _client.Data.GetQuest(quest.QuestId);
                if (info == null) continue;
                if (quest.IsComplete || info.ObjectiveList.Count == 0)
                {
                    foreach (var place in info.EnderPlaces)
                        if (place.Map == _map.mapId) AddTurnIn(new Vector2(place.X, place.Z), info);
                    continue;
                }
                for (int i = 0; i < info.ObjectiveList.Count; i++)
                {
                    var o = info.ObjectiveList[i];
                    int done = i < quest.Progress.Length ? quest.Progress[i] : 0;
                    if (done >= o.Count || o.Areas == null) continue;
                    string heading = QuestUi.LevelTag(info.Level, level) + " " + info.Title;
                    string line = QuestUi.ObjectiveLine(o, done);
                    string text = QuestUi.LevelTag(info.Level, level) + " " + line;
                    bool labeled = false;
                    foreach (var area in o.Areas)
                    {
                        if (area.Map != _map.mapId) continue;
                        var place = new QuestPlace
                        {
                            Center = new Vector2(area.X, area.Z), Radius = area.Radius, Text = text,
                            Quest = info.Id, Objective = i, Heading = heading, Line = line, Sources = Sources(o, area),
                        };
                        _questPlaces.Add(place);
                        if (labeled) continue;
                        labeled = true;
                        int same = _questLabels.FindIndex(l => Vector2.Distance(l.Center, place.Center) < Mathf.Max(l.Radius, place.Radius) * 0.5f);
                        if (same < 0)
                        {
                            _questLabels.Add(place);
                        }
                        else
                        {
                            var shared = _questLabels[same];
                            shared.Radius = Mathf.Max(shared.Radius, place.Radius);
                            shared.Text += "\n" + text;
                            _questLabels[same] = shared;
                        }
                    }
                }
            }
        }

        /// <summary>Turn-ins this close together (meters) share a mark: the same NPC.</summary>
        private const float TurnInMergeMeters = 6f;

        /// <summary>A "?" where the quest is turned in, labeled with the ender; quests ending at the same NPC share it.</summary>
        private void AddTurnIn(Vector2 position, QuestInfo info)
        {
            string title = QuestUi.LevelTag(info.Level, _client.Self.Values.Level) + " " + info.Title;
            int same = _turnIns.FindIndex(t => Vector2.Distance(t.Center, position) < TurnInMergeMeters);
            if (same < 0)
            {
                _turnIns.Add(new QuestPlace { Center = position, Text = Loc.T("map.turnIn", info.EnderName) + "\n" + title });
                return;
            }
            var shared = _turnIns[same];
            shared.Text += "\n" + title;
            _turnIns[same] = shared;
        }

        /// <summary>Sizes a round element to radius <paramref name="r"/> around a point of its parent (pixels).</summary>
        private static void SetCircle(VisualElement circle, float x, float y, float r)
        {
            circle.style.left = x - r;
            circle.style.top = y - r;
            circle.style.width = r * 2f;
            circle.style.height = r * 2f;
            circle.style.borderTopLeftRadius = circle.style.borderTopRightRadius = circle.style.borderBottomLeftRadius = circle.style.borderBottomRightRadius = r;
        }

        /// <summary>
        /// What an entity looks like on the maps: players as blue dots, NPCs as their quest mark, else the symbol of
        /// what they are (a vendor), else green dots.
        /// </summary>
        private bool MarkerFor(RemoteEntity entity, out string text, out string css, out Texture2D icon)
        {
            text = "";
            css = null;
            icon = null;
            if (entity.Unit == null || entity.Unit.Values.IsDead) return false;
            if (entity.Guid.Type == EntityType.Player)
            {
                css = "player";
                return true;
            }
            if (entity.Unit.Values.NpcFlags == NpcFlags.None || _client.GetReaction(entity.Guid) != Reaction.Friendly) return false;
            switch (_client.GetQuestGiverStatus(entity.Guid))
            {
                case QuestGiverStatus.Available: text = "!"; css = "quest"; break;
                case QuestGiverStatus.Reward: text = "?"; css = "quest"; break;
                case QuestGiverStatus.Incomplete: text = "?"; css = "quest incomplete"; break;
                default:
                    icon = NpcRoleUi.Icon(entity.Unit.Values.NpcRole);
                    css = icon != null ? "role" : "npc";
                    break;
            }
            return true;
        }

        // ------------------------------------------------------------------ helpers

        private static Marker Take(List<Marker> pool, VisualElement parent, int index)
        {
            if (index < pool.Count)
            {
                pool[index].Root.style.display = DisplayStyle.Flex;
                return pool[index];
            }
            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            var text = new Label { pickingMode = PickingMode.Ignore };
            root.Add(text);
            parent.Add(root);
            var marker = new Marker { Root = root, Text = text };
            pool.Add(marker);
            return marker;
        }

        private static void SetMarker(Marker marker, string text, string css, Texture2D icon)
        {
            marker.Root.ClearClassList();
            marker.Root.AddToClassList("map-marker");
            foreach (var c in css.Split(' ')) marker.Root.AddToClassList(c);
            marker.Root.style.backgroundImage = icon != null ? new StyleBackground(icon) : new StyleBackground(StyleKeyword.Null);
            marker.Text.text = text;
        }

        private static void Hide(List<Marker> pool, int used)
        {
            for (int i = used; i < pool.Count; i++) pool[i].Root.style.display = DisplayStyle.None;
        }

        /// <summary>Puts an element on a point of its parent (USS centers it there with negative margins).</summary>
        private static void Place(VisualElement element, float x, float y)
        {
            element.style.left = x;
            element.style.top = y;
        }

        private VisualElement Arrow(VisualElement parent)
        {
            var arrow = new VisualElement { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("map-arrow");
            arrow.style.backgroundImage = new StyleBackground(_arrowTexture);
            return arrow;
        }

        private static Button SmallButton(string text, System.Action onClick)
        {
            var button = new Button(onClick) { text = text };
            button.AddToClassList("minimap-button");
            return button;
        }

        /// <summary>A gold arrowhead pointing up (north = the player's facing at rotation 0), drawn once.</summary>
        private static Texture2D MakeArrow()
        {
            const int n = 32;
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var fill = new Color(1f, 0.84f, 0.3f, 1f);
            var edge = new Color(0.15f, 0.08f, 0f, 1f);
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    // Texture rows go bottom-up: the tip is at the top row. A notch at the bottom makes it an arrowhead.
                    float v = (float)y / (n - 1), u = (float)x / (n - 1) - 0.5f;
                    float halfWidth = (1f - v) * 0.45f;
                    float notch = Mathf.Max(0f, 0.25f - Mathf.Abs(u)) * 0.9f;
                    bool inside = Mathf.Abs(u) <= halfWidth && v >= notch;
                    bool border = inside && (Mathf.Abs(u) > halfWidth - 0.07f || v < notch + 0.07f);
                    tex.SetPixel(x, y, inside ? (border ? edge : fill) : Color.clear);
                }
            }
            tex.Apply();
            return tex;
        }
    }
}
