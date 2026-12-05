using System;
using System.Collections.Generic;
using System.Globalization;
using Madlands.ClientCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// Movable HUD frames and the interface editor (Esc menu, Edit interface). While editing, every registered frame is
    /// covered by a handle: drag it anywhere (it snaps to a small grid and onto the screen's middle line; Shift places it
    /// freely), drag the grip in its corner or scroll over it to make it smaller or larger (50-150%: the frame grows from
    /// the side it is anchored to, so the grip sits in the corner away from it), and the panel resets one frame or all of
    /// them. Frames that
    /// are hidden right now (the target, the companion, the cast bar) show while editing, over a grid with the middle
    /// lines. The arrangement (<see cref="HudLayout"/>) is saved on this machine; frames without a placement stay where
    /// the style sheet puts them. A new HUD frame only needs a <see cref="Register"/> call with a stable id.
    /// </summary>
    public sealed class HudLayoutEditor
    {
        private const float Grid = 4f, CenterPull = 12f, ScaleStep = 0.05f;
        private const float MinHandleWidth = 90f, MinHandleHeight = 28f;
        private const float GridLines = 40f;
        private const float GripSize = 16f;

        private sealed class Frame
        {
            public string Id;
            public string NameKey;
            public VisualElement Element;
            public VisualElement Handle;
            public Label Label;
            /// <summary>The corner the frame is resized by.</summary>
            public VisualElement Grip;
        }

        private readonly VisualElement _hud, _layer, _panel, _selectedRow;
        private readonly Label _selectedName, _selectedScale, _selectHint;
        private readonly List<Frame> _frames = new List<Frame>();
        private readonly HudLayout _layout;
        private Frame _selected, _dragging, _resizing;
        private Vector2 _grab;
        /// <summary>While resizing: the point that stays put (the frame's anchor), and the scale and the pointer's distance from it at the start.</summary>
        private Vector2 _pivot;
        private float _startScale, _startDistance;
        private bool _panelMoved;
        private readonly bool _forRunOnly;

        /// <param name="hud">The full-screen HUD the frames live in (directly or in its full-screen layers).</param>
        /// <param name="layer">A full-screen layer above every frame for the handles and the editor's panel.</param>
        /// <param name="runLayout">An arrangement for this run only (-hudlayout): used instead of the saved one, and not saved.</param>
        public HudLayoutEditor(VisualElement hud, VisualElement layer, string runLayout = null)
        {
            _hud = hud;
            _layer = layer;
            _layer.AddToClassList("hidden");
            _forRunOnly = runLayout != null;
            _layout = HudLayout.Load(runLayout ?? Preferences.HudLayout);

            var grid = new VisualElement { pickingMode = PickingMode.Ignore };
            grid.AddToClassList("layer");
            grid.AddToClassList("layout-grid");
            grid.generateVisualContent += ctx => DrawGrid(ctx.painter2D, grid.contentRect.size);
            _layer.Add(grid);

            var panel = _panel = new VisualElement();
            panel.AddToClassList("layout-panel");
            var title = new Label(Loc.T("layout.title")) { pickingMode = PickingMode.Position };
            title.AddToClassList("layout-title");
            panel.Add(title);
            var hint = new Label(Loc.T("layout.hint")) { pickingMode = PickingMode.Ignore };
            hint.AddToClassList("layout-hint");
            panel.Add(hint);

            _selectHint = new Label(Loc.T("layout.select")) { pickingMode = PickingMode.Ignore };
            _selectHint.AddToClassList("layout-selected-hint");
            panel.Add(_selectHint);
            _selectedRow = new VisualElement { pickingMode = PickingMode.Ignore };
            _selectedRow.AddToClassList("layout-selected");
            _selectedName = new Label { pickingMode = PickingMode.Ignore };
            _selectedName.AddToClassList("layout-selected-name");
            _selectedRow.Add(_selectedName);
            _selectedRow.Add(SmallButton("-", () => ScaleSelected(-ScaleStep)));
            _selectedScale = new Label { pickingMode = PickingMode.Ignore };
            _selectedScale.AddToClassList("layout-selected-scale");
            _selectedRow.Add(_selectedScale);
            _selectedRow.Add(SmallButton("+", () => ScaleSelected(ScaleStep)));
            var reset = new Button(() => { if (_selected != null) ResetFrame(_selected); }) { text = Loc.T("layout.reset") };
            reset.AddToClassList("button");
            reset.AddToClassList("layout-reset");
            _selectedRow.Add(reset);
            panel.Add(_selectedRow);

            var buttons = new VisualElement { pickingMode = PickingMode.Ignore };
            buttons.AddToClassList("button-row");
            buttons.AddToClassList("layout-buttons");
            var resetAll = new Button(ResetAll) { text = Loc.T("layout.resetAll") };
            resetAll.AddToClassList("button");
            buttons.Add(resetAll);
            var done = new Button(End) { text = Loc.T("layout.done") };
            done.AddToClassList("button");
            done.AddToClassList("primary");
            buttons.Add(done);
            panel.Add(buttons);
            _layer.Add(panel);
            // The panel moves by its title, out of the way of the frames under it.
            Draggable.Make(title, panel, _ => _panelMoved = true);

            // A new window size or interface scale: keep every placed frame on the screen.
            _hud.RegisterCallback<GeometryChangedEvent>(_ => ApplyAll());
            ShowSelected();
        }

        public bool IsEditing { get; private set; }

        /// <summary>Makes <paramref name="element"/> movable under <paramref name="id"/> (stable: it is the saved key).</summary>
        public void Register(string id, string nameKey, VisualElement element)
        {
            if (element == null)
            {
                Debug.LogWarning("[HudLayout] no element for " + id);
                return;
            }
            element.AddToClassList("hud-frame");
            var frame = new Frame { Id = id, NameKey = nameKey, Element = element };
            frame.Handle = new VisualElement { pickingMode = PickingMode.Position };
            frame.Handle.AddToClassList("layout-handle");
            frame.Label = new Label(Loc.T(nameKey)) { pickingMode = PickingMode.Ignore };
            frame.Label.AddToClassList("layout-handle-label");
            frame.Handle.Add(frame.Label);
            frame.Grip = new VisualElement { pickingMode = PickingMode.Position };
            frame.Grip.AddToClassList("layout-grip");
            frame.Handle.Add(frame.Grip);
            // Under the panel: the panel stays clickable over a frame.
            _layer.Insert(1, frame.Handle);
            RegisterDrag(frame);
            RegisterResize(frame);
            _frames.Add(frame);
            Apply(frame);
        }

        public void Begin()
        {
            if (IsEditing) return;
            IsEditing = true;
            _hud.AddToClassList("hud-editing");
            _layer.RemoveFromClassList("hidden");
            Select(null);
            Update();
        }

        public void End()
        {
            if (!IsEditing) return;
            IsEditing = false;
            _dragging = null;
            _resizing = null;
            _hud.RemoveFromClassList("hud-editing");
            _layer.AddToClassList("hidden");
            Save();
            ApplyAll();
        }

        public void Toggle()
        {
            if (IsEditing) End();
            else Begin();
        }

        /// <summary>Keeps every handle over its frame (frames move and change size while editing: the chat, the auras).</summary>
        public void Update()
        {
            if (!IsEditing) return;
            // The panel sits at the top middle until the player moves it (it is measured once shown).
            if (!_panelMoved && _panel.layout.width > 0f)
            {
                float left = Mathf.Round(Mathf.Max(0f, (ScreenSize().x - _panel.layout.width) * 0.5f));
                if (Mathf.Abs(_panel.layout.x - left) > 0.5f) _panel.style.left = left;
            }
            foreach (var f in _frames)
            {
                var rect = Drawn(f);
                bool shown = f.Element.resolvedStyle.display != DisplayStyle.None && !float.IsNaN(rect.x) && !float.IsNaN(rect.width);
                f.Handle.EnableInClassList("hidden", !shown);
                if (!shown) continue;
                float w = Mathf.Max(rect.width, MinHandleWidth), h = Mathf.Max(rect.height, MinHandleHeight);
                f.Handle.style.left = rect.center.x - w * 0.5f;
                f.Handle.style.top = rect.center.y - h * 0.5f;
                f.Handle.style.width = w;
                f.Handle.style.height = h;
                // The grip in the corner away from the anchor (right and bottom for a centered axis).
                var p = PlacementOf(f, rect);
                f.Grip.style.left = p.AnchorX == HudAnchor.End ? -GripSize * 0.5f : w - GripSize * 0.5f;
                f.Grip.style.top = p.AnchorY == HudAnchor.End ? -GripSize * 0.5f : h - GripSize * 0.5f;
            }
        }

        // ------------------------------------------------------------------ dragging and scaling

        private void RegisterDrag(Frame f)
        {
            var handle = f.Handle;
            handle.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                Select(f);
                var rect = Drawn(f);
                _dragging = f;
                _grab = Local(e.position) - rect.position;
                handle.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            handle.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_dragging != f || !handle.HasPointerCapture(e.pointerId)) return;
                MoveTo(f, Local(e.position) - _grab, snap: !e.shiftKey);
            });
            handle.RegisterCallback<PointerUpEvent>(e =>
            {
                if (_dragging != f) return;
                _dragging = null;
                handle.ReleasePointer(e.pointerId);
                Save();
            });
            handle.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                if (_dragging == f) _dragging = null;
            });
            handle.RegisterCallback<WheelEvent>(e =>
            {
                Select(f);
                ScaleSelected(e.delta.y > 0 ? -ScaleStep : ScaleStep);
                e.StopPropagation();
            });
        }

        /// <summary>Puts the frame's drawn top-left corner at <paramref name="topLeft"/> (HUD coordinates).</summary>
        private void MoveTo(Frame f, Vector2 topLeft, bool snap)
        {
            var size = Drawn(f).size;
            var screen = ScreenSize();
            topLeft.x = Mathf.Clamp(topLeft.x, 0f, Mathf.Max(0f, screen.x - size.x));
            topLeft.y = Mathf.Clamp(topLeft.y, 0f, Mathf.Max(0f, screen.y - size.y));
            var p = HudLayout.Place(topLeft.x, topLeft.y, size.x, size.y, screen.x, screen.y, ScaleOf(f));
            if (snap) p = HudLayout.Snap(p, Grid, CenterPull);
            Place(f, HudLayout.Clamp(p, size.x, size.y, screen.x, screen.y));
        }

        /// <summary>
        /// The grip scales the frame by how far the pointer is from the frame's anchor, compared with where the drag began:
        /// the grip's corner follows the pointer, in the same 5% steps as the wheel.
        /// </summary>
        private void RegisterResize(Frame f)
        {
            var grip = f.Grip;
            grip.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0) return;
                Select(f);
                var rect = Drawn(f);
                var p = PlacementOf(f, rect);
                _pivot = new Vector2(rect.x + rect.width * Origin(p.AnchorX) / 100f, rect.y + rect.height * Origin(p.AnchorY) / 100f);
                _startScale = ScaleOf(f);
                _startDistance = Mathf.Max(8f, Vector2.Distance(Local(e.position), _pivot));
                _resizing = f;
                grip.CapturePointer(e.pointerId);
                // Not the handle's move.
                e.StopPropagation();
            });
            grip.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (_resizing != f || !grip.HasPointerCapture(e.pointerId)) return;
                SetScale(f, _startScale * Vector2.Distance(Local(e.position), _pivot) / _startDistance);
            });
            grip.RegisterCallback<PointerUpEvent>(e =>
            {
                if (_resizing != f) return;
                _resizing = null;
                grip.ReleasePointer(e.pointerId);
                Save();
                e.StopPropagation();
            });
            grip.RegisterCallback<PointerCaptureOutEvent>(_ =>
            {
                if (_resizing == f) _resizing = null;
            });
        }

        private void ScaleSelected(float step)
        {
            if (_selected == null) return;
            SetScale(_selected, ScaleOf(_selected) + step);
            Save();
        }

        /// <summary>Scales a frame (in 5% steps, 50-150%) around its anchor, kept on the screen.</summary>
        private void SetScale(Frame f, float scale)
        {
            float old = ScaleOf(f);
            scale = HudLayout.ClampScale(Mathf.Round(scale * 20f) / 20f);
            if (Mathf.Approximately(scale, old)) return;
            var rect = Drawn(f);
            var screen = ScreenSize();
            var p = PlacementOf(f, rect);
            p.Scale = scale;
            float grow = old > 0f ? scale / old : 1f;
            Place(f, HudLayout.Clamp(p, rect.width * grow, rect.height * grow, screen.x, screen.y));
        }

        /// <summary>The frame's placement: the saved one, or where the style sheet put it (anchored to the nearest sides).</summary>
        private HudPlacement PlacementOf(Frame f, Rect rect)
        {
            if (_layout.TryGet(f.Id, out var p)) return p;
            var screen = ScreenSize();
            return HudLayout.Place(rect.x, rect.y, rect.width, rect.height, screen.x, screen.y, 1f);
        }

        private void ResetFrame(Frame f)
        {
            _layout.Reset(f.Id);
            ClearStyles(f.Element);
            Save();
            ShowSelected();
        }

        private void ResetAll()
        {
            _layout.Clear();
            foreach (var f in _frames) ClearStyles(f.Element);
            Save();
            ShowSelected();
        }

        private void Select(Frame f)
        {
            _selected = f;
            foreach (var other in _frames) other.Handle.EnableInClassList("selected", other == f);
            ShowSelected();
        }

        private void ShowSelected()
        {
            bool any = _selected != null;
            _selectedRow.EnableInClassList("hidden", !any);
            _selectHint.EnableInClassList("hidden", any);
            if (!any) return;
            _selectedName.text = Loc.T(_selected.NameKey);
            _selectedScale.text = Mathf.RoundToInt(ScaleOf(_selected) * 100f).ToString(CultureInfo.InvariantCulture) + "%";
        }

        // ------------------------------------------------------------------ placement

        private void Place(Frame f, HudPlacement p)
        {
            _layout.Set(f.Id, p);
            SetStyles(f.Element, p);
            if (f == _selected) ShowSelected();
        }

        private void ApplyAll()
        {
            foreach (var f in _frames) Apply(f);
        }

        /// <summary>Puts a frame where the layout has it, kept on the screen at its current size.</summary>
        private void Apply(Frame f)
        {
            if (!_layout.TryGet(f.Id, out var p))
            {
                ClearStyles(f.Element);
                return;
            }
            var size = Drawn(f).size;
            var screen = ScreenSize();
            bool measured = f.Element.resolvedStyle.display != DisplayStyle.None && size.x > 0f && !float.IsNaN(size.x);
            if (screen.x > 0f && measured)
            {
                var kept = HudLayout.Clamp(p, size.x, size.y, screen.x, screen.y);
                if (!kept.Equals(p)) _layout.Set(f.Id, p = kept);
            }
            SetStyles(f.Element, p);
        }

        /// <summary>
        /// Inline styles that override the style sheet's place: on each axis the anchored edge (or the middle) sits at the
        /// saved distance, and the frame scales around it, so a scaled frame keeps that distance.
        /// </summary>
        private static void SetStyles(VisualElement e, HudPlacement p)
        {
            var s = e.style;
            s.position = Position.Absolute;
            s.scale = new Scale(new Vector3(p.Scale, p.Scale, 1f));
            s.transformOrigin = new TransformOrigin(Length.Percent(Origin(p.AnchorX)), Length.Percent(Origin(p.AnchorY)), 0f);
            s.translate = new Translate(Length.Percent(p.AnchorX == HudAnchor.Center ? -50f : 0f), Length.Percent(p.AnchorY == HudAnchor.Center ? -50f : 0f));
            switch (p.AnchorX)
            {
                case HudAnchor.Start:
                    s.left = p.X;
                    s.right = StyleKeyword.Auto;
                    s.marginLeft = 0f;
                    break;
                case HudAnchor.End:
                    s.left = StyleKeyword.Auto;
                    s.right = p.X;
                    s.marginLeft = 0f;
                    break;
                default:
                    s.left = Length.Percent(50f);
                    s.right = StyleKeyword.Auto;
                    s.marginLeft = p.X;
                    break;
            }
            s.marginRight = 0f;
            switch (p.AnchorY)
            {
                case HudAnchor.Start:
                    s.top = p.Y;
                    s.bottom = StyleKeyword.Auto;
                    s.marginTop = 0f;
                    break;
                case HudAnchor.End:
                    s.top = StyleKeyword.Auto;
                    s.bottom = p.Y;
                    s.marginTop = 0f;
                    break;
                default:
                    s.top = Length.Percent(50f);
                    s.bottom = StyleKeyword.Auto;
                    s.marginTop = p.Y;
                    break;
            }
            s.marginBottom = 0f;
        }

        private static void ClearStyles(VisualElement e)
        {
            var s = e.style;
            s.position = StyleKeyword.Null;
            s.scale = StyleKeyword.Null;
            s.transformOrigin = StyleKeyword.Null;
            s.translate = StyleKeyword.Null;
            s.left = StyleKeyword.Null;
            s.right = StyleKeyword.Null;
            s.top = StyleKeyword.Null;
            s.bottom = StyleKeyword.Null;
            s.marginLeft = StyleKeyword.Null;
            s.marginRight = StyleKeyword.Null;
            s.marginTop = StyleKeyword.Null;
            s.marginBottom = StyleKeyword.Null;
        }

        private static float Origin(HudAnchor anchor) => anchor == HudAnchor.Start ? 0f : anchor == HudAnchor.End ? 100f : 50f;

        private float ScaleOf(Frame f) => _layout.TryGet(f.Id, out var p) ? p.Scale : 1f;

        /// <summary>The frame as drawn (moved and scaled), in HUD coordinates.</summary>
        private Rect Drawn(Frame f) => _hud.WorldToLocal(f.Element.worldBound);

        private Vector2 Local(Vector3 panelPosition) => _hud.WorldToLocal((Vector2)panelPosition);

        private Vector2 ScreenSize() => new Vector2(_hud.layout.width, _hud.layout.height);

        private void Save()
        {
            if (!_forRunOnly) Preferences.SetHudLayout(_layout.Save());
        }

        private static Button SmallButton(string text, Action onClick)
        {
            var b = new Button(onClick) { text = text };
            b.AddToClassList("layout-step");
            return b;
        }

        private static void DrawGrid(Painter2D p, Vector2 size)
        {
            if (size.x <= 0f || size.y <= 0f) return;
            p.lineWidth = 1f;
            p.strokeColor = new Color(1f, 1f, 1f, 0.07f);
            p.BeginPath();
            for (float x = size.x * 0.5f % GridLines; x < size.x; x += GridLines)
            {
                p.MoveTo(new Vector2(x, 0f));
                p.LineTo(new Vector2(x, size.y));
            }
            for (float y = size.y * 0.5f % GridLines; y < size.y; y += GridLines)
            {
                p.MoveTo(new Vector2(0f, y));
                p.LineTo(new Vector2(size.x, y));
            }
            p.Stroke();
            p.lineWidth = 2f;
            p.strokeColor = new Color(0.36f, 0.93f, 0.82f, 0.35f);
            p.BeginPath();
            p.MoveTo(new Vector2(size.x * 0.5f, 0f));
            p.LineTo(new Vector2(size.x * 0.5f, size.y));
            p.MoveTo(new Vector2(0f, size.y * 0.5f));
            p.LineTo(new Vector2(size.x, size.y * 0.5f));
            p.Stroke();
        }
    }
}
