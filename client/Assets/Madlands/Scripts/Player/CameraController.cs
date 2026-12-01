using UnityEngine;
using UnityEngine.InputSystem;

namespace Madlands.Client
{
    /// <summary>
    /// WoW-style third-person camera: hold left mouse to orbit freely, hold right mouse to steer
    /// the character, scroll to zoom. When running without a mouse button held the camera swings
    /// back behind the character. Pulls in when terrain or objects are in the way, or stand right beside the camera (a
    /// roof's eave, a wall it slides along), and eases back out once the view is clear.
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
        private readonly Collider[] _near = new Collider[16];
        /// <summary>The distance the camera is at now (eased back out after an obstacle); negative until the first frame.</summary>
        private float _shownDistance = -1f;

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

            if (_target == null) return;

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
            float distance = _distance;
            if (Physics.SphereCast(pivot, 0.25f, rotation * Vector3.back, out var hit, _distance, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.gameObject != _target.gameObject)
            {
                distance = Mathf.Max(0.5f, hit.distance);
            }
            // Nothing but the ground right beside the camera either: come in along the same line until it stands clear.
            for (int i = 0; i < 24 && distance > 0.5f && Crowded(pivot + rotation * Vector3.back * distance); i++)
                distance = Mathf.Max(0.5f, distance - Mathf.Max(0.4f, distance * 0.12f));
            // In at once (never through a wall), back out smoothly (no jump when a roof slides out of the way).
            if (_shownDistance < 0f || distance < _shownDistance) _shownDistance = distance;
            else _shownDistance = Mathf.MoveTowards(_shownDistance, distance, ReturnSpeed * Time.deltaTime);

            var position = pivot + rotation * Vector3.back * _shownDistance;
            float ground = TerrainUtil.GroundHeight(position, position.y - 10f) + 0.3f;
            if (position.y < ground) position.y = ground;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(pivot - position));
        }

        /// <summary>Solid geometry other than the ground and the character within <see cref="Clearance"/> of a point.</summary>
        private bool Crowded(Vector3 point)
        {
            int count = Physics.OverlapSphereNonAlloc(point, Clearance, _near, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = _near[i];
                if (other is TerrainCollider || other.transform == _target.transform || other.transform.IsChildOf(_target.transform)) continue;
                return true;
            }
            return false;
        }
    }
}
