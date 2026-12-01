using System.Collections.Generic;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// Screen-space elements that follow units: nameplates (name, health, cast) and floating combat
    /// text (damage, heals, misses, experience). Positions are projected from the unit views each frame.
    /// Nameplates can be clicked like the unit itself (left: select, right: select and use).
    /// </summary>
    public sealed class WorldOverlay
    {
        private const float NameplateRange = 45f;
        private const float TextSeconds = 1.4f;
        private const float TextRisePixels = 70f;
        /// <summary>About the height of one line of floating combat text (24 px bold, a crit's 36 px reaches a little higher).</summary>
        private const float TextHeight = 32f;
        /// <summary>How far beside your own character your own numbers start (pixels): clear of a nameplate's name above you.</summary>
        private const float SelfLaneMin = 90f;

        private sealed class Nameplate
        {
            public VisualElement Root;
            public VisualElement Symbols;
            public Label Mark;
            public VisualElement Icon;
            public VisualElement HomeIcon;
            public Label Name;
            public Label Title;
            public NpcRole Role;
            /// <summary>The companion's owner shown in the title; empty for everything else.</summary>
            public EntityGuid Owner;
            public VisualElement Fill;
            public VisualElement Cast;
            public VisualElement CastFill;
            public bool Seen;
            /// <summary>This frame's place on the panel (before stacking) and its distance from the camera.</summary>
            public float X, Top, Distance;
            public bool Targeted;
        }

        private sealed class FloatingText
        {
            public Label Label;
            public EntityGuid Anchor;
            public Vector3 LastWorld;
            public float Start;
            public float OffsetX;
        }

        private readonly VisualElement _nameplateLayer;
        private readonly VisualElement _textLayer;
        private readonly Dictionary<EntityGuid, Nameplate> _nameplates = new Dictionary<EntityGuid, Nameplate>();
        private readonly List<Nameplate> _visible = new List<Nameplate>();
        private readonly List<EntityGuid> _stale = new List<EntityGuid>();
        private readonly List<FloatingText> _texts = new List<FloatingText>();
        private EntityGuid _local;

        /// <summary>A nameplate was clicked: the unit, and whether it was the right button.</summary>
        public event System.Action<EntityGuid, bool> Clicked;

        public WorldOverlay(VisualElement nameplateLayer, VisualElement textLayer)
        {
            _nameplateLayer = nameplateLayer;
            _textLayer = textLayer;
        }

        public void Clear()
        {
            _nameplateLayer.Clear();
            _textLayer.Clear();
            _nameplates.Clear();
            _texts.Clear();
        }

        // ------------------------------------------------------------------ floating combat text

        public void Show(EntityGuid anchor, string text, string cssClass)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("fct");
            if (cssClass != null) foreach (var c in cssClass.Split(' ')) label.AddToClassList(c);
            _textLayer.Add(label);
            // Numbers on yourself go in lanes beside your character: straight up they would cross the nameplate of the foe
            // in front of you, which stands right above your head on the screen.
            float offset = anchor == _local && !_local.IsEmpty
                ? (Random.value < 0.5f ? -1f : 1f) * Random.Range(SelfLaneMin, SelfLaneMin + 40f)
                : Random.Range(-40f, 40f);
            _texts.Add(new FloatingText { Label = label, Anchor = anchor, Start = Time.time, OffsetX = offset });
        }

        // ------------------------------------------------------------------ per frame

        public void Update(GameClient client, WorldView world, Camera cam, IPanel panel)
        {
            _local = client.LocalGuid;
            if (cam == null || panel == null) return;
            UpdateNameplates(client, world, cam, panel);
            UpdateTexts(world, cam, panel);
        }

        private static string OwnerName(GameClient client, EntityGuid owner) =>
            owner == client.LocalGuid ? client.LocalName : client.World.TryGet(owner, out var entity) ? entity.Name : "?";

        /// <summary>
        /// Keeps nameplates from covering each other when units stand nearly in line (a pack in the forest): the target
        /// and then the nearest keep their places, and each farther plate that would overlap one already placed moves up
        /// above it.
        /// </summary>
        private void Stack()
        {
            _visible.Sort((a, b) => a.Targeted != b.Targeted ? (a.Targeted ? -1 : 1) : a.Distance.CompareTo(b.Distance));
            for (int i = 0; i < _visible.Count; i++)
            {
                var plate = _visible[i];
                float width = Mathf.Max(60f, plate.Name.layout.width) + 8f;
                float height = Mathf.Max(24f, plate.Root.layout.height);
                for (int pass = 0; pass < 6; pass++)
                {
                    bool moved = false;
                    for (int j = 0; j < i; j++)
                    {
                        var other = _visible[j];
                        float otherWidth = Mathf.Max(60f, other.Name.layout.width) + 8f;
                        if (Mathf.Abs(plate.X - other.X) * 2f >= width + otherWidth) continue;
                        if (plate.Top >= other.Top + Mathf.Max(24f, other.Root.layout.height) || plate.Top + height <= other.Top) continue;
                        plate.Top = other.Top - height - 2f;
                        moved = true;
                    }
                    if (!moved) break;
                }
                plate.Root.style.left = plate.X;
                plate.Root.style.top = plate.Top;
            }
            _visible.Clear();
        }

        private void UpdateNameplates(GameClient client, WorldView world, Camera cam, IPanel panel)
        {
            foreach (var plate in _nameplates.Values) plate.Seen = false;
            var camPos = cam.transform.position;
            double now = client.LocalTimeMs;
            foreach (var entity in world.Remote)
            {
                if (entity.Unit == null || !world.TryGetView(entity.Guid, out var view)) continue;
                // A dead creature's plate goes (its body stays to be looted): in a fight it crowds the living foes' plates.
                if (entity.Unit.Values.IsDead && entity.Guid.Type != EntityType.Player) continue;
                var head = view.HeadPosition;
                if ((head - camPos).sqrMagnitude > NameplateRange * NameplateRange) continue;
                var viewport = cam.WorldToViewportPoint(head);
                if (viewport.z <= 0f) continue;

                if (!_nameplates.TryGetValue(entity.Guid, out var plate))
                {
                    plate = CreateNameplate(entity.Guid, entity.Name);
                    _nameplates.Add(entity.Guid, plate);
                }
                plate.Seen = true;
                var values = entity.Unit.Values;
                var reaction = client.GetReaction(entity.Guid);
                bool isPlayer = entity.Guid.Type == EntityType.Player;
                plate.Root.EnableInClassList("hostile", reaction == Reaction.Hostile);
                plate.Root.EnableInClassList("neutral", reaction == Reaction.Neutral);
                plate.Root.EnableInClassList("player", isPlayer && reaction == Reaction.Friendly);
                plate.Root.EnableInClassList("targeted", entity.Guid == client.Target);
                // While you have a target, the other foes' plates step back so the one you fight stands out among them.
                plate.Root.EnableInClassList("other", reaction != Reaction.Friendly && !client.Target.IsEmpty && entity.Guid != client.Target);
                plate.Root.EnableInClassList("dead", values.IsDead);
                plate.Root.EnableInClassList("npc", values.NpcFlags != NpcFlags.None && reaction == Reaction.Friendly);
                var status = values.IsDead ? QuestGiverStatus.None : client.GetQuestGiverStatus(entity.Guid);
                plate.Mark.text = status == QuestGiverStatus.Available ? "!" : status == QuestGiverStatus.None ? "" : "?";
                plate.Mark.EnableInClassList("incomplete", status == QuestGiverStatus.Incomplete);
                plate.Mark.style.display = status == QuestGiverStatus.None ? DisplayStyle.None : DisplayStyle.Flex;
                // What the NPC is: its symbol (unless a quest mark is shown) and its title under the name.
                var role = reaction == Reaction.Friendly ? values.NpcRole : NpcRole.None;
                if (role != plate.Role)
                {
                    plate.Role = role;
                    var icon = NpcRoleUi.Icon(role);
                    plate.Icon.style.backgroundImage = icon != null ? new StyleBackground(icon) : new StyleBackground(StyleKeyword.None);
                    plate.Title.text = NpcRoleUi.Title(role) ?? "";
                }
                bool showIcon = status == QuestGiverStatus.None && role != NpcRole.None && !values.IsDead;
                // The bind service is independent of quest status and the vendor's role icon.
                bool showHome = reaction == Reaction.Friendly && !values.IsDead && (values.NpcFlags & NpcFlags.Innkeeper) != 0;
                // A companion's title names its owner ("<Morwen's companion>").
                if (values.Owner != plate.Owner)
                {
                    plate.Owner = values.Owner;
                    if (!values.Owner.IsEmpty) plate.Title.text = Loc.T("nameplate.companion", OwnerName(client, values.Owner));
                    else if (role == NpcRole.None) plate.Title.text = "";
                }
                bool showTitle = role != NpcRole.None || !values.Owner.IsEmpty;
                plate.Icon.style.display = showIcon ? DisplayStyle.Flex : DisplayStyle.None;
                plate.HomeIcon.style.display = showHome ? DisplayStyle.Flex : DisplayStyle.None;
                plate.Symbols.style.display = status != QuestGiverStatus.None || showIcon || showHome ? DisplayStyle.Flex : DisplayStyle.None;
                plate.Title.style.display = showTitle ? DisplayStyle.Flex : DisplayStyle.None;
                plate.Name.text = values.Level > 0 && !isPlayer ? entity.Name + "  " + values.Level : entity.Name;
                plate.Fill.style.width = Length.Percent(values.HealthFraction * 100f);

                var cast = entity.Unit.Cast;
                plate.Cast.style.display = cast != null ? DisplayStyle.Flex : DisplayStyle.None;
                if (cast != null) plate.CastFill.style.width = Length.Percent(cast.Progress(now) * 100f);

                var p = RuntimePanelUtils.CameraTransformWorldToPanel(panel, head, cam);
                plate.X = p.x;
                plate.Top = p.y - 33f - (showTitle ? 17f : 0f) - (status != QuestGiverStatus.None ? 42f : showIcon || showHome ? 34f : 0f);
                plate.Distance = (head - camPos).sqrMagnitude;
                plate.Targeted = entity.Guid == client.Target;
                plate.Root.style.display = DisplayStyle.Flex;
                _visible.Add(plate);
            }
            Stack();

            _stale.Clear();
            foreach (var (guid, plate) in _nameplates)
            {
                if (plate.Seen) continue;
                if (world.TryGetView(guid, out _)) plate.Root.style.display = DisplayStyle.None;
                else _stale.Add(guid);
            }
            foreach (var guid in _stale)
            {
                _nameplates[guid].Root.RemoveFromHierarchy();
                _nameplates.Remove(guid);
            }
        }

        private Nameplate CreateNameplate(EntityGuid guid, string name)
        {
            var root = new VisualElement { pickingMode = PickingMode.Position };
            root.AddToClassList("nameplate");
            root.RegisterCallback<PointerDownEvent>(e => e.StopPropagation());
            root.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button == 0 || e.button == 1) Clicked?.Invoke(guid, e.button == 1);
                e.StopPropagation();
            });
            var symbols = new VisualElement { pickingMode = PickingMode.Ignore };
            symbols.AddToClassList("nameplate-symbols");
            root.Add(symbols);
            var mark = new Label { pickingMode = PickingMode.Ignore };
            mark.AddToClassList("quest-mark");
            mark.style.display = DisplayStyle.None;
            symbols.Add(mark);
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("nameplate-icon");
            icon.style.display = DisplayStyle.None;
            symbols.Add(icon);
            var homeIcon = new VisualElement { pickingMode = PickingMode.Ignore };
            homeIcon.AddToClassList("nameplate-icon");
            homeIcon.AddToClassList("nameplate-home-icon");
            var homePicture = ArtCatalog.Instance != null ? ArtCatalog.Instance.GetIcon("ItemIcon" + HomeStone.ItemId) : null;
            if (homePicture != null) homeIcon.style.backgroundImage = new StyleBackground(homePicture);
            homeIcon.style.display = DisplayStyle.None;
            symbols.Add(homeIcon);
            var label = new Label(name) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("nameplate-name");
            var title = new Label { pickingMode = PickingMode.Ignore };
            title.AddToClassList("nameplate-title");
            title.style.display = DisplayStyle.None;
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("nameplate-bar");
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("bar-fill");
            bar.Add(fill);
            var cast = new VisualElement { pickingMode = PickingMode.Ignore };
            cast.AddToClassList("nameplate-cast");
            var castFill = new VisualElement { pickingMode = PickingMode.Ignore };
            castFill.AddToClassList("bar-fill");
            cast.Add(castFill);
            root.Add(label);
            root.Add(title);
            root.Add(bar);
            root.Add(cast);
            _nameplateLayer.Add(root);
            return new Nameplate { Root = root, Symbols = symbols, Mark = mark, Icon = icon, HomeIcon = homeIcon, Name = label, Title = title, Fill = fill, Cast = cast, CastFill = castFill };
        }

        private void UpdateTexts(WorldView world, Camera cam, IPanel panel)
        {
            float now = Time.time;
            for (int i = _texts.Count - 1; i >= 0; i--)
            {
                var t = _texts[i];
                float age = (now - t.Start) / TextSeconds;
                if (age >= 1f)
                {
                    t.Label.RemoveFromHierarchy();
                    _texts.RemoveAt(i);
                    continue;
                }
                if (world.TryGetView(t.Anchor, out var view)) t.LastWorld = view.HeadPosition;
                else if (t.LastWorld == Vector3.zero) continue;
                var viewport = cam.WorldToViewportPoint(t.LastWorld);
                if (viewport.z <= 0f)
                {
                    t.Label.style.display = DisplayStyle.None;
                    continue;
                }
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(panel, t.LastWorld, cam);
                t.Label.style.display = DisplayStyle.Flex;
                t.Label.style.left = p.x + t.OffsetX;
                // Over the unit's nameplate when it shows one (a foe's name and bar sit right over its head), so the
                // numbers rise above the name instead of through it.
                float start = p.y - 50f;
                if (_nameplates.TryGetValue(t.Anchor, out var plate) && plate.Seen && plate.Root.resolvedStyle.display != DisplayStyle.None)
                    start = Mathf.Min(start, plate.Top - TextHeight);
                t.Label.style.top = start - age * TextRisePixels;
                t.Label.style.opacity = age < 0.6f ? 1f : 1f - (age - 0.6f) / 0.4f;
            }
        }
    }
}
