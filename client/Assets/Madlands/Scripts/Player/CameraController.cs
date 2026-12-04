using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Madlands.Client
{
    /// <summary>
    /// WoW-style third-person camera: hold left mouse to orbit freely, hold right mouse to steer
    /// the character, scroll to zoom. When running without a mouse button held the camera swings
    /// back behind the character. Pulls in when terrain or objects are in the way, or stand right beside the camera (a
    /// roof's eave, a wall it slides along), comes forward past what stands just in front of its lens (a gate roof's
    /// corner as the character slips past the gate), and eases back out once the view is clear. Trees, bushes and banners
    /// that would hide the player or the target show only their shadow (<see cref="CameraOccluders"/>).
    /// </summary>
    public sealed class CameraController : MonoBehaviour
    {
        [SerializeField] private float minDistance = 1.5f;
        [SerializeField] private float maxDistance = 30f;
        [SerializeField] private float pivotHeight = 1.7f;
        [SerializeField] private float followSpeedDegrees = 150f;

        private PlayerController _target;
        private float _yaw;
        private float _pitch = 18f;
        private float _distance = 9f;
        private bool _wasDragging;
        private bool _leftInWorld;
        private bool _rightInWorld;
        private Vector2 _grabPosition;

        /// <summary>
        /// How far solid geometry must stay from the camera. A roof or wall right beside it fills the screen even when it is
        /// not between the camera and the character, so the camera comes in until it stands this clear.
        /// </summary>
        private const float Clearance = 0.9f;
        /// <summary>How fast (m/s) the camera goes back out once nothing is in the way; it comes in at once.</summary>
        private const float ReturnSpeed = 7f;
        /// <summary>
        /// The stretch of the view right ahead of the lens that must be clear of buildings and rocks as well, and how wide. A
        /// roof's corner or a palisade a meter or two in front of the camera fills half the screen though it is neither
        /// between the camera and the character nor touching the camera: the camera comes forward past it. Trunks and posts
        /// (capsules) are too thin to fill the view unless they touch the lens, so a wood does not pump the camera in and out.
        /// </summary>
        private const float ViewDepth = 3f;
        private const float ViewRadius = 1.1f;
        /// <summary>
        /// The tested stretch ends this far short of the character's head, so a wall beside the character never pulls the
        /// camera onto its back; when no clear spot lies further out the camera stays where it is.
        /// </summary>
        private const float ViewNearPivot = 3f;
        /// <summary>How fast (m/s) the camera comes forward past something in its view (nothing is in the way, so no cut).</summary>
        private const float ViewPullSpeed = 24f;
        private readonly Collider[] _near = new Collider[32];
        /// <summary>The distance the camera is at now (eased back out after an obstacle); negative until the first frame.</summary>
        private float _shownDistance = -1f;
        private readonly CameraOccluders _occluders = new CameraOccluders();
        /// <summary>The points the camera must see: the player's head and middle, and the target's while there is one.</summary>
        private readonly List<Vector3> _sightPoints = new List<Vector3>(4);
        /// <summary>A target further away than this may hide behind trees like anything else.</summary>
        private const float TargetSightRange = 45f;

        public float YawDegrees => _yaw;
        public bool IsMouseSteering { get; private set; }
        /// <summary>The left/right button is held and the press started in the world (not on a UI button).</summary>
        public bool LeftHeld { get; private set; }
        public bool RightHeld { get; private set; }

        public void SetTarget(PlayerController target)
        {
            _target = target;
            if (target != null) _yaw = target.transform.eulerAngles.y;
        }

        public void AddYaw(float degrees) => _yaw += degrees;

        /// <summary>Overrides the framing (used by command-line screenshot runs).</summary>
        public void Frame(float? pitch, float? distance, float? yawOffset)
        {
            if (pitch.HasValue) _pitch = Mathf.Clamp(pitch.Value, -75f, 80f);
            if (distance.HasValue) _distance = Mathf.Clamp(distance.Value, minDistance, 60f);
            if (yawOffset.HasValue) _yaw += yawOffset.Value;
        }

        private void LateUpdate()
        {
            var mouse = InputGate.Blocked ? null : Mouse.current;
            // A press that starts on a UI button belongs to the UI: locking the cursor for a camera
            // drag would move it away from the button and the click would never land.
            if (mouse != null && mouse.leftButton.wasPressedThisFrame) _leftInWorld = !UiPointer.IsOverInteractive(mouse.position.ReadValue());
            if (mouse != null && mouse.rightButton.wasPressedThisFrame) _rightInWorld = !UiPointer.IsOverInteractive(mouse.position.ReadValue());
            bool lmb = mouse != null && mouse.leftButton.isPressed && _leftInWorld;
            bool rmb = mouse != null && mouse.rightButton.isPressed && _rightInWorld;
            LeftHeld = lmb;
            RightHeld = rmb;
            bool dragging = _target != null && (lmb || rmb);
            IsMouseSteering = _target != null && rmb;

            // The cursor hides while dragging and comes back where the drag started, like in WoW.
            // (A locked cursor sits at the screen center, so other code must not read its position then.)
            if (dragging && !_wasDragging) _grabPosition = mouse.position.ReadValue();
            Cursor.lockState = dragging ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !dragging;
            if (!dragging && _wasDragging && Mouse.current != null) Mouse.current.WarpCursorPosition(_grabPosition);
            _wasDragging = dragging;

            if (_target == null)
            {
                _occluders.ShowAll();
                return;
            }

            if (dragging)
            {
                var delta = mouse.delta.ReadValue();
                float sensitivity = Preferences.MouseSensitivity;
                _yaw += delta.x * sensitivity;
                _pitch = Mathf.Clamp(_pitch - delta.y * sensitivity * (Preferences.InvertMouseY ? -1f : 1f), -75f, 80f);
            }
            else if (_target.IsMovingForward)
            {
                _yaw = Mathf.MoveTowardsAngle(_yaw, _target.transform.eulerAngles.y, followSpeedDegrees * Time.deltaTime);
            }

            // The wheel over a window or the minimap scrolls or zooms that instead.
            if (mouse != null && (dragging || !UiPointer.IsOverInteractive(mouse.position.ReadValue())))
            {
                float scroll = mouse.scroll.ReadValue().y;
                if (scroll != 0f) _distance = Mathf.Clamp(_distance * (scroll > 0 ? 0.88f : 1.12f), minDistance, maxDistance);
            }

            // A rider sits higher: the camera looks at the rider, not at the saddle.
            var pivot = _target.transform.position + Vector3.up * (pivotHeight + (_target.View != null ? _target.View.RideLift : 0f));
            var rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            var back = rotation * Vector3.back;
            float distance = _distance;
            if (Physics.SphereCast(pivot, 0.25f, back, out var hit, _distance, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.gameObject != _target.gameObject)
            {
                distance = Mathf.Max(0.5f, hit.distance);
            }
            // Nothing but the ground right beside the camera either: come in along the same line until it stands clear.
            for (int i = 0; i < 24 && distance > 0.5f && Crowded(pivot + back * distance); i++)
                distance = Mathf.Max(0.5f, distance - Mathf.Max(0.4f, distance * 0.12f));
            // Nor a wall or a roof just in front of the lens: come on past it to the first clear spot, if there is one.
            float view = distance;
            if (ViewBlocked(pivot, back, distance))
            {
                for (float d = distance - Mathf.Max(0.4f, distance * 0.12f); d > ViewNearPivot; d -= Mathf.Max(0.4f, d * 0.12f))
                {
                    if (ViewBlocked(pivot, back, d) || Crowded(pivot + back * d)) continue;
                    view = d;
                    break;
                }
            }
            // In at once past a wall (never through it), quickly past something in view, back out smoothly (no jump when a
            // roof slides out of the way).
            if (_shownDistance < 0f) _shownDistance = view;
            else if (distance < _shownDistance) _shownDistance = distance;
            _shownDistance = Mathf.MoveTowards(_shownDistance, view, (view < _shownDistance ? ViewPullSpeed : ReturnSpeed) * Time.deltaTime);

            var position = pivot + back * _shownDistance;
            float ground = TerrainUtil.GroundHeight(position, position.y - 10f) + 0.3f;
            if (position.y < ground) position.y = ground;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(pivot - position));

            _sightPoints.Clear();
            _sightPoints.Add(pivot);
            _sightPoints.Add(Vector3.Lerp(_target.transform.position, pivot, 0.5f));
            AddTargetPoints();
            _occluders.Update(position, _sightPoints);
        }

        /// <summary>The selected unit's head and middle, while it is near enough to matter (an NPC in a dialog, a foe).</summary>
        private void AddTargetPoints()
        {
            var network = _target.Network;
            var client = network != null ? network.Client : null;
            if (client == null || client.Target.IsEmpty || client.Target == client.LocalGuid || network.WorldView == null) return;
            if (!network.WorldView.TryGetView(client.Target, out var view)) return;
            var feet = view.transform.position;
            if ((feet - _target.transform.position).sqrMagnitude > TargetSightRange * TargetSightRange) return;
            _sightPoints.Add(view.HeadPosition);
            _sightPoints.Add(Vector3.Lerp(feet, view.HeadPosition, 0.5f));
        }

        /// <summary>Solid geometry other than the ground and the character within <see cref="Clearance"/> of a point.</summary>
        private bool Crowded(Vector3 point) => Solid(Physics.OverlapSphereNonAlloc(point, Clearance, _near, ~0, QueryTriggerInteraction.Ignore));

        /// <summary>
        /// A building, a wall or a rock (a mesh collider) within <see cref="ViewRadius"/> of the first <see cref="ViewDepth"/>
        /// meters in front of a camera <paramref name="distance"/> back along <paramref name="back"/>, short of the last
        /// <see cref="ViewNearPivot"/> meters before the pivot.
        /// </summary>
        private bool ViewBlocked(Vector3 pivot, Vector3 back, float distance)
        {
            float depth = Mathf.Min(ViewDepth, distance - ViewNearPivot);
            if (depth <= 0f) return false;
            var point = pivot + back * distance;
            return Solid(Physics.OverlapCapsuleNonAlloc(point, point - back * depth, ViewRadius, _near, ~0, QueryTriggerInteraction.Ignore), meshesOnly: true);
        }

        /// <summary>
        /// Whether any of the first <paramref name="count"/> colliders found is neither the ground nor the character (and, with
        /// <paramref name="meshesOnly"/>, not a trunk's or post's capsule either).
        /// </summary>
        private bool Solid(int count, bool meshesOnly = false)
        {
            for (int i = 0; i < count; i++)
            {
                var other = _near[i];
                if (other is TerrainCollider || other.transform == _target.transform || other.transform.IsChildOf(_target.transform)) continue;
                if (meshesOnly && !(other is MeshCollider)) continue;
                return true;
            }
            return false;
        }
    }
}
