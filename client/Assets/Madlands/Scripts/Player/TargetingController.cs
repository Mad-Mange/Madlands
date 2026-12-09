using System.Collections.Generic;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// WoW-style targeting: left-click a unit to select it, right-click to select and attack (or talk
    /// to a friendly NPC, or loot a corpse; shift-right-click takes everything), Tab cycles through
    /// enemies in front of you. A click is a short press without dragging (dragging
    /// turns the camera). The camera locks the cursor at the screen center while a button is held,
    /// so the click is judged by how far the mouse moved and picked where the press started.
    /// A ring under the target shows its reaction color. A corpse is clicked by where its body lies, and
    /// the sparkle of a lootable one brightens under the pointer.
    /// </summary>
    public sealed class TargetingController : MonoBehaviour
    {
        /// <summary>How far (reference pixels at 1080p) the mouse may move during a click before it counts as turning the camera.</summary>
        private const float ClickMaxPixels = 10f;
        private const float ClickMaxSeconds = 0.35f;
        private const float TabRange = 45f;
        private const float PickRange = 300f;
        /// <summary>How far (reference pixels at 1080p) a click may miss a unit's outline and still select it.</summary>
        private const float ClickSlackPixels = 28f;
        private const float HoverSeconds = 0.1f;

        [SerializeField] private NetworkController network;

        private Vector2 _pressPosition;
        private float _pressTime;
        private float _movedPixels;
        private bool _pressing;
        private UnitView _hovered;
        private float _nextHoverAt;
        private Transform _ring;
        private Color _ringColor;
        private readonly List<EntityGuid> _tabOrder = new List<EntityGuid>();
        private int _tabIndex;

        private GameClient Client => network.Client;

        private void Awake()
        {
            if (network == null) network = GetComponent<NetworkController>();
        }

        private void Update()
        {
            if (!network.InWorld || InputGate.Blocked)
            {
                _pressing = false;
                Hover(null);
                return;
            }

            var mouse = Mouse.current;
            if (mouse != null)
            {
                HandleMouse(mouse);
                UpdateHover(mouse);
            }
            if (!InputGate.KeyboardBlocked && KeyBindings.WasPressed(GameAction.TargetNextEnemy)) CycleEnemies();
        }

        private void HandleMouse(Mouse mouse)
        {
            bool down = mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame;
            if (down && !_pressing)
            {
                _pressing = true;
                _pressPosition = mouse.position.ReadValue();
                _pressTime = Time.unscaledTime;
                _movedPixels = 0f;
            }
            else if (_pressing)
            {
                _movedPixels += mouse.delta.ReadValue().magnitude;
            }
            bool leftUp = mouse.leftButton.wasReleasedThisFrame;
            bool rightUp = mouse.rightButton.wasReleasedThisFrame;
            if (!_pressing || !(leftUp || rightUp)) return;
            if (mouse.leftButton.isPressed || mouse.rightButton.isPressed) return; // wait for both buttons
            _pressing = false;

            bool click = _movedPixels <= ClickMaxPixels * Mathf.Max(1f, Screen.height / 1080f) && Time.unscaledTime - _pressTime <= ClickMaxSeconds;
            if (!click || UiPointer.IsOverInteractive(_pressPosition)) return;

            // Right-click on something to gather (mushrooms: the server says whether a quest needs it) or a chest to open.
            if (rightUp && PickObject(_pressPosition) is { } obj)
            {
                Client.Interact(obj.Guid);
                if (obj.IsChest) TakeAllIfShift();
                return;
            }
            var unit = PickUnit(_pressPosition);
            if (unit == null) return;
            Select(unit.Guid, use: rightUp);
        }

        /// <summary>Targets a unit; <paramref name="use"/> (right-click) also attacks, talks or loots.</summary>
        public void Select(EntityGuid guid, bool use)
        {
            Client.SetTarget(guid);
            if (use) Use(guid);
        }

        /// <summary>Right-click on a unit: loot a corpse, attack an enemy, or talk to an NPC.</summary>
        private void Use(EntityGuid guid)
        {
            if (!Client.TryGetUnit(guid, out var unit) || guid == Client.LocalGuid) return;
            if (unit.Values.IsDead)
            {
                if (!Client.IsLootable(guid)) return;
                Client.OpenLoot(guid);
                TakeAllIfShift();
                return;
            }
            if (Client.CanAttack(guid)) Attack(guid);
            else if (unit.Values.NpcFlags != NpcFlags.None) Client.Interact(guid);
        }

        /// <summary>Shift-right-click on loot takes everything at once (the server handles the open first).</summary>
        private void TakeAllIfShift()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.shiftKey.isPressed) Client.TakeLoot(Shared.Net.LootTake.AllSlots);
        }

        /// <summary>Starts auto-attack on <paramref name="guid"/> (the Attack spell).</summary>
        public void Attack(EntityGuid guid)
        {
            foreach (var id in Client.KnownSpells)
            {
                if (!Client.Data.TryGetSpell(id, out var spell) || !spell.IsAutoAttack) continue;
                if (!Client.Self.Values.Has(UnitFlags.AutoAttacking)) Client.CastSpell(id, guid);
                return;
            }
        }

        /// <summary>
        /// The unit under the cursor. Your own character never hides what is behind it; terrain and
        /// buildings do. A corpse you cannot loot does not hide a living unit behind it either. A click
        /// that just misses a unit still selects the one drawn closest to it.
        /// </summary>
        private UnitView PickUnit(Vector2 screenPosition)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            var self = network.LocalPlayer != null ? network.LocalPlayer.transform : null;
            var ray = cam.ScreenPointToRay(screenPosition);
            var hits = Physics.RaycastAll(ray, PickRange, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            UnitView mine = null;
            UnitView fallen = null;
            foreach (var hit in hits)
            {
                var unit = hit.collider.GetComponentInParent<UnitView>();
                if (self != null && hit.collider.transform.IsChildOf(self))
                {
                    mine = unit ?? mine;
                    continue;
                }
                if (unit != null)
                {
                    if (!unit.Dead || Client.IsLootable(unit.Guid)) return unit;
                    if (fallen == null) fallen = unit;
                    continue;
                }
                if (!hit.collider.isTrigger) break; // terrain, a wall, a tree: nothing behind it counts
            }
            return fallen ?? NearestOnScreen(cam, screenPosition, self) ?? mine;
        }

        /// <summary>Brightens the sparkle of the lootable corpse under the pointer, so a player sees the click will loot.</summary>
        private void UpdateHover(Mouse mouse)
        {
            // While a button is held the camera turns and the cursor is locked at the screen center.
            if (mouse.leftButton.isPressed || mouse.rightButton.isPressed || Time.unscaledTime < _nextHoverAt) return;
            _nextHoverAt = Time.unscaledTime + HoverSeconds;
            var position = mouse.position.ReadValue();
            var unit = UiPointer.IsOverInteractive(position) ? null : PickUnit(position);
            Hover(unit != null && unit.Dead && Client.IsLootable(unit.Guid) ? unit : null);
        }

        private void Hover(UnitView corpse)
        {
            if (corpse == _hovered) return;
            if (_hovered != null) _hovered.SetLootHover(false);
            _hovered = corpse;
            if (corpse != null) corpse.SetLootHover(true);
        }

        /// <summary>The gatherable object under the cursor, unless something solid is in front of it.</summary>
        private ObjectView PickObject(Vector2 screenPosition)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            var self = network.LocalPlayer != null ? network.LocalPlayer.transform : null;
            var hits = Physics.RaycastAll(cam.ScreenPointToRay(screenPosition), PickRange, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (self != null && hit.collider.transform.IsChildOf(self)) continue;
                var obj = hit.collider.GetComponent<ObjectView>();
                if (obj != null) return obj;
                if (!hit.collider.isTrigger) break;
            }
            return null;
        }

        private UnitView NearestOnScreen(Camera cam, Vector2 click, Transform self)
        {
            float slack = ClickSlackPixels * Screen.height / 1080f;
            var ray = cam.ScreenPointToRay(click);
            UnitView best = null;
            float bestScore = float.MaxValue;
            foreach (var entity in Client.World.Entities)
            {
                if (!network.WorldView.TryGetView(entity.Guid, out var view)) continue;
                float miss, reach, depth;
                if (view.CorpseBox is { } box)
                {
                    miss = CorpseMiss(cam, ray, box, out depth);
                    if (depth <= 0f) continue;
                    reach = slack;
                }
                else
                {
                    var feet = view.transform.position;
                    var head = feet + Vector3.up * view.Shape.Height;
                    var a = cam.WorldToScreenPoint(feet);
                    var b = cam.WorldToScreenPoint(head);
                    if (a.z <= 0f || b.z <= 0f) continue;
                    // The unit's outline on screen: a stroke from feet to head, as wide as the unit.
                    float pixelsPerMeter = Vector2.Distance(a, b) / Mathf.Max(view.Shape.Height, 0.1f);
                    reach = view.Shape.Radius * pixelsPerMeter + slack;
                    miss = DistanceToSegment(click, a, b);
                    depth = a.z;
                }
                if (miss > reach || depth > PickRange) continue;
                float score = miss / reach + depth * 0.002f;
                // Living units and your loot come before corpses you can no longer loot.
                if (view.Dead && !Client.IsLootable(view.Guid)) score += 1f;
                if (score >= bestScore || Hidden(cam, view, self)) continue;
                best = view;
                bestScore = score;
            }
            return best;
        }

        /// <summary>
        /// How many pixels the click's ray passes from a corpse's body box (0 through it), measured where the ray comes
        /// nearest the box's center, and how far away the box is.
        /// </summary>
        private static float CorpseMiss(Camera cam, Ray ray, BoxCollider box, out float depth)
        {
            var t = box.transform;
            var bounds = new Bounds(box.center, box.size);
            depth = cam.WorldToScreenPoint(t.TransformPoint(bounds.center)).z;
            var local = new Ray(t.InverseTransformPoint(ray.origin), t.InverseTransformDirection(ray.direction));
            if (bounds.IntersectRay(local)) return 0f;
            var nearest = local.GetPoint(Mathf.Max(0f, Vector3.Dot(bounds.center - local.origin, local.direction)));
            float pixelsPerMeter = cam.pixelHeight / (2f * Mathf.Max(depth, 0.1f) * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad));
            return Mathf.Sqrt(bounds.SqrDistance(nearest)) * pixelsPerMeter;
        }

        /// <summary>Something solid (not your own character) between the camera and the unit's chest (a corpse's body).</summary>
        private static bool Hidden(Camera cam, UnitView view, Transform self)
        {
            var from = cam.transform.position;
            var to = view.CorpseBox is { } box ? box.bounds.center + Vector3.up * box.bounds.extents.y * 0.5f : view.ChestPosition;
            var hits = Physics.RaycastAll(from, to - from, Vector3.Distance(from, to), ~0, QueryTriggerInteraction.Ignore);
            foreach (var hit in hits)
                if (self == null || !hit.collider.transform.IsChildOf(self)) return true;
            return false;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float t = ab.sqrMagnitude > 0f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Nearest living enemies in front of the camera, closest first; each press moves to the next.</summary>
        private void CycleEnemies()
        {
            var cam = Camera.main;
            if (cam == null || network.LocalPlayer == null) return;
            var origin = network.LocalPlayer.transform.position;
            var candidates = new List<(EntityGuid Guid, float Distance)>();
            foreach (var entity in Client.World.Entities)
            {
                if (entity.Unit == null || !Client.CanAttack(entity.Guid) || !(entity.View is GameObject go)) continue;
                var p = go.transform.position;
                float distance = Vector3.Distance(origin, p);
                if (distance > TabRange) continue;
                var viewport = cam.WorldToViewportPoint(p + Vector3.up);
                if (viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f) continue;
                candidates.Add((entity.Guid, distance));
            }
            if (candidates.Count == 0) return;
            candidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));

            bool sameSet = candidates.Count == _tabOrder.Count;
            for (int i = 0; sameSet && i < candidates.Count; i++) sameSet = _tabOrder.Contains(candidates[i].Guid);
            if (!sameSet)
            {
                _tabOrder.Clear();
                foreach (var c in candidates) _tabOrder.Add(c.Guid);
                _tabIndex = _tabOrder[0] == Client.Target && _tabOrder.Count > 1 ? 1 : 0;
            }
            else
            {
                _tabIndex = (_tabOrder.IndexOf(Client.Target) + 1) % _tabOrder.Count;
            }
            Client.SetTarget(_tabOrder[_tabIndex]);
        }

        private void LateUpdate()
        {
            UnitView view = null;
            bool show = network.InWorld && !Client.Target.IsEmpty && network.WorldView.TryGetView(Client.Target, out view);
            if (!show)
            {
                if (_ring != null) _ring.gameObject.SetActive(false);
                return;
            }
            var reaction = view.Guid == Client.LocalGuid ? Reaction.Friendly : Client.GetReaction(view.Guid);
            var color = reaction == Reaction.Hostile ? new Color(0.95f, 0.2f, 0.15f)
                : reaction == Reaction.Neutral ? new Color(1f, 0.85f, 0.2f)
                : new Color(0.3f, 0.95f, 0.35f);
            if (_ring == null || color != _ringColor)
            {
                if (_ring != null) Destroy(_ring.gameObject);
                _ring = Effects.Spawn("FxTargetRing", null, Vector3.zero, 1f, color);
                _ringColor = color;
            }
            _ring.gameObject.SetActive(true);
            // Four arcs with arrowheads pointing in at the target, turning slowly.
            _ring.localScale = Vector3.one * (view.Shape.Radius * 1.3f + 0.2f);
            _ring.SetPositionAndRotation(view.transform.position + Vector3.up * 0.04f, Quaternion.Euler(0f, Time.time * 25f, 0f));
        }
    }
}
