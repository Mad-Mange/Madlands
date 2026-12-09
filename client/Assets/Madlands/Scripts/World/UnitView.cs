using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Movement;
using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// The visible body of a unit (remote or local): its model from the displayId, a trigger collider
    /// for mouse selection, and its animations (movement, attacks, casts, hits, death). Displays without
    /// a model fall back to small procedural reactions (hit punch, melee lunge, falling over). Pure
    /// presentation: all state comes from ClientCore.
    /// </summary>
    public sealed class UnitView : MonoBehaviour
    {
        private const float HitPunchSeconds = 0.18f;
        private const float LungeSeconds = 0.25f;
        /// <summary>How far the body turns toward a diagonal run (WoW turns the legs, we turn the model).</summary>
        private const float DiagonalTurn = 40f;
        private const float ConversationTurnSpeed = 270f;
        /// <summary>
        /// A staff out of a cast or swing stands like a walking staff, whatever the clip does with the hand: its top
        /// leans this far forward and out to the side, clear of the arm (degrees), and it is held this far up its
        /// length (meters).
        /// </summary>
        private const float StaffForward = 8f;
        private const float StaffOut = 10f;
        private const float StaffSlide = 0.4f;
        /// <summary>A held weapon out of attacks points forward and this far out to its hand's side (degrees), clear of the legs.</summary>
        private const float WeaponOut = 22f;
        /// <summary>How often a corpse's click box follows its body while the death plays out (seconds).</summary>
        private const float CorpseFitSeconds = 0.2f;

        private float _bareHand;
        private float _weaponForward;
        private float _armsOut;
        private Transform _visual;
        private DisplayModel _model;
        private UnitAnimator _animator;
        private CastGlow _castGlow;
        private DangerTelegraph _danger;
        private float _dangerRadius;
        private Transform _mainHand;
        private Transform _offHand;
        private LootSparkle _sparkle;
        private CapsuleCollider _pick;
        private BoxCollider _corpsePick;
        private Transform[] _bones;
        private Renderer[] _meshes;
        private float _nextCorpseFit;
        private uint _mainDisplay;
        private uint _offDisplay;
        private float _hitAt = -10f;
        private float _lungeAt = -10f;
        private bool _dead;
        private bool _deadKnown;
        private float _deadBlend;
        private bool _casting;
        private bool _airborne;
        private bool _sitting;
        private float _turn;
        private float _turnTarget;
        private float _speed;
        private bool _moving;
        private bool _runningForward;
        private float _runWeaponStability;
        private float _stepTimer;
        private readonly uint[] _gear = new uint[VisibleGear.Count];
        private bool _backward;
        private float _staffUpright;
        private Transform _conversationTarget;
        private float _conversationTurn;
        private bool _conversationMovement;
        // Riding (SetMount): the mount's model and clips, the bone the rider sits on, and how high that lifts the rider.
        private Transform _mount;
        private DisplayModel _mountModel;
        private UnitAnimator _mountAnimator;
        private Transform _saddle;
        private Transform _hips;
        private uint _mountDisplay;
        private float _lift;

        public EntityGuid Guid { get; private set; }
        public uint DisplayId { get; private set; }
        public DisplayShape Shape { get; private set; }
        public bool IsLocal { get; private set; }
        public bool Dead => _dead;
        /// <summary>The click box around a corpse's fallen body (FitCorpseBox); null while the unit lives.</summary>
        public BoxCollider CorpseBox => _dead && _corpsePick != null && _corpsePick.enabled ? _corpsePick : null;
        public Vector3 HeadPosition => transform.position + Vector3.up * (Shape.Height + 0.35f + _lift);
        public Vector3 ChestPosition => transform.position + Vector3.up * (Shape.Height * (_dead ? 0.2f : 0.6f) + _lift);
        public bool Mounted => _mount != null;
        /// <summary>How far a rider sits above where it would stand (0 on foot): nameplates and the camera rise with it.</summary>
        public float RideLift => _lift;

        /// <summary>Visually faces the local player while this NPC's dialog is open; null restores its server facing.</summary>
        public void SetConversationTarget(Transform target) => _conversationTarget = IsLocal ? null : target;

        public static UnitView Attach(GameObject go, EntityGuid guid, uint displayId, bool isLocal)
        {
            var view = go.AddComponent<UnitView>();
            view.Guid = guid;
            view.DisplayId = displayId;
            view.IsLocal = isLocal;
            view._visual = new GameObject("Visual").transform;
            view._visual.SetParent(go.transform, false);
            view.Shape = EntityVisuals.Create(view._visual, displayId, out view._model);
            if (view._model != null && view._model.Animator != null && view._model.Clips.Count > 0)
                view._animator = new UnitAnimator(view._model.Animator, view._model.Clips, view._model.Humanoid, view._model.WalkSpeed, view._model.RunSpeed);

            // Click target for selection, a bit larger than the body so units are easy to hit.
            // A trigger: never blocks movement or the camera. A corpse is clicked by its fallen body instead.
            var collider = go.AddComponent<CapsuleCollider>();
            collider.isTrigger = true;
            collider.radius = Mathf.Max(0.55f, view.Shape.Radius * 1.15f + 0.1f);
            collider.height = Mathf.Max(view.Shape.Height + 0.35f, 1.3f, collider.radius * 2f);
            collider.center = Vector3.up * (collider.height * 0.5f - 0.1f);
            view._pick = collider;
            return view;
        }

        private void OnDestroy()
        {
            _animator?.Destroy();
            _mountAnimator?.Destroy();
        }

        /// <summary>
        /// Seats the unit on a mount (a creature display with a Saddle bone, AuraLooks) or, with 0, gets it off. The mount
        /// walks and gallops with the unit's movement; the rider plays Ride with its hips on the saddle.
        /// </summary>
        public void SetMount(uint displayId)
        {
            if (displayId == _mountDisplay) return;
            if (_mount != null)
            {
                _mountAnimator?.Destroy();
                Destroy(_mount.gameObject);
                _mount = null;
                _mountModel = null;
                _mountAnimator = null;
                _saddle = null;
            }
            _mountDisplay = displayId;
            _lift = 0f;
            _visual.localPosition = Vector3.zero;
            if (displayId == 0) return;
            _mount = new GameObject("Mount").transform;
            _mount.SetParent(transform, false);
            EntityVisuals.Create(_mount, displayId, out _mountModel);
            if (_mountModel != null && _mountModel.Animator != null && _mountModel.Clips.Count > 0)
                _mountAnimator = new UnitAnimator(_mountModel.Animator, _mountModel.Clips, false, _mountModel.WalkSpeed, _mountModel.RunSpeed);
            _saddle = _mountModel?.Bone("Saddle");
            if (_hips == null && _model != null) _hips = _model.Bone("Hips");
        }

        /// <summary>Puts the rider's hips on the saddle, wherever the mount's stride has carried it this frame.</summary>
        private void SeatRider()
        {
            _mount.localRotation = _visual.localRotation;
            _visual.localPosition = Vector3.zero;
            if (_saddle == null || _hips == null)
            {
                _lift = 0f;
                return;
            }
            _visual.position += _saddle.position - _hips.position;
            _lift = _visual.localPosition.y;
        }

        public void PlayHit()
        {
            _hitAt = Time.time;
            // A flinch never cuts off a swing or a cast.
            if (_animator != null && !_animator.ActionPlaying && !_dead) _animator.PlayAction("Hit");
        }

        /// <summary>A melee swing: the attack animation for what the unit holds.</summary>
        public void PlayLunge()
        {
            _lungeAt = Time.time;
            _sitting = false;
            if (_animator == null || _dead) return;
            string clip = !_animator.Humanoid ? "Attack"
                : _mainDisplay == 0 ? "AttackUnarmed"
                : ItemVisuals.IsTwoHanded(_mainDisplay) ? "Attack2H"
                : "Attack1H";
            _animator.PlayAction(clip);
        }

        /// <summary>A spell leaves the caster's hands.</summary>
        public void PlayCastRelease()
        {
            _sitting = false;
            if (_animator != null && !_dead) _animator.PlayAction("CastRelease");
        }

        /// <summary>Sits down (eating and drinking) until the unit moves or acts.</summary>
        public void SitDown() => _sitting = true;

        public void SetDead(bool dead)
        {
            if (_deadKnown && dead == _dead) return;
            bool first = !_deadKnown;
            _deadKnown = true;
            _dead = dead;
            _pick.enabled = !dead;
            if (dead)
            {
                _bones = null;
                _nextCorpseFit = 0f;
            }
            else if (_corpsePick != null) _corpsePick.enabled = false;
            if (_animator == null) return;
            if (dead) _animator.PlayDeath(instantly: first);
            else _animator.StopDeath();
            _sitting = false;
        }

        /// <summary>Picks the movement animation from the unit's (interpolated) movement state.</summary>
        public void SetMovement(MovementFlags flags, Vec3 velocity)
        {
            bool airborne = (flags & MovementFlags.Airborne) != 0;
            _conversationMovement = airborne || (flags & MovementFlags.MoveMask) != 0 || velocity.HorizontalLengthSquared > 0.04f;
            if (airborne && !_airborne && velocity.Y > 0f && !_dead) _animator?.PlayJump();
            else if (!airborne && _airborne) _animator?.StopJump();
            _airborne = airborne;
            if (_animator == null) return;

            bool forward = (flags & MovementFlags.Forward) != 0;
            bool backward = (flags & MovementFlags.Backward) != 0;
            bool left = (flags & MovementFlags.StrafeLeft) != 0;
            bool right = (flags & MovementFlags.StrafeRight) != 0;
            if (forward && backward) forward = backward = false;
            if (left && right) left = right = false;
            bool walking = (flags & MovementFlags.Walking) != 0;
            float speed = new Vector2(velocity.X, velocity.Z).magnitude;
            if (forward || backward || left || right) _sitting = false;
            _moving = !airborne && (forward || backward || left || right) && speed > 0.5f;
            _runningForward = _moving && forward && !walking;
            _speed = speed;
            _backward = backward;

            Locomotion loco;
            _turnTarget = 0f;
            if (airborne) loco = Locomotion.Fall;
            else if (forward)
            {
                loco = walking ? Locomotion.Walk : Locomotion.Run;
                _turnTarget = left ? -DiagonalTurn : right ? DiagonalTurn : 0f;
            }
            else if (backward)
            {
                loco = Locomotion.RunBack;
                _turnTarget = left ? DiagonalTurn : right ? -DiagonalTurn : 0f;
            }
            else if (left) loco = walking ? Locomotion.Walk : Locomotion.StrafeLeft;
            else if (right) loco = walking ? Locomotion.Walk : Locomotion.StrafeRight;
            else loco = _sitting ? Locomotion.Sit : Locomotion.Idle;
            if (_mount != null)
            {
                // The mount does the moving (it has no backward or sideways gaits: it walks them); the rider sits.
                var gait = loco is Locomotion.RunBack or Locomotion.StrafeLeft or Locomotion.StrafeRight ? Locomotion.Walk
                    : loco == Locomotion.Sit ? Locomotion.Idle : loco;
                _mountAnimator?.SetLocomotion(gait, speed);
                if (!_dead) loco = Locomotion.Ride;
            }
            _animator.SetLocomotion(loco, speed);
        }

        /// <summary>Shows the held weapon and shield (display ids from the unit's values).</summary>
        public void SetEquipment(uint mainHand, uint offHand)
        {
            if (!Shape.Hands) return;
            if (mainHand != _mainDisplay) Hold(ref _mainHand, _mainDisplay = mainHand, right: true);
            if (offHand != _offDisplay) Hold(ref _offHand, _offDisplay = offHand, right: false);
        }

        private void Hold(ref Transform hand, uint displayId, bool right)
        {
            if (hand != null) Destroy(hand.gameObject);
            hand = null;
            _model?.CloseHand(right, displayId != 0);
            if (displayId == 0) return;
            hand = new GameObject(right ? "MainHand" : "OffHand").transform;
            var grip = _model == null ? null : right ? _model.MainHandGrip : _model.OffHandGrip;
            if (grip != null)
            {
                // In the fist: follows every swing of the animation.
                hand.SetParent(grip, false);
                hand.localRotation = right ? _model.MainHandOffset : _model.OffHandOffset;
                hand.localScale = Vector3.one * _model.WeaponScale;
            }
            else
            {
                // Inside the visual, so the weapon falls over with the body.
                hand.SetParent(_visual, false);
                hand.localPosition = new Vector3(right ? Shape.Radius + 0.08f : -(Shape.Radius + 0.08f), 0.95f, 0.12f);
                hand.localRotation = Quaternion.Euler(right ? 20f : 0f, 0f, 0f);
            }
            // The painted warrior's left-hand rig is mirrored relative to the scripted races' grip.
            bool flipShield = !right && DisplayId == EntityVisuals.WarriorDisplay && ItemVisuals.IsShield(displayId);
            ItemVisuals.Create(hand, displayId, flipShield);
        }

        /// <summary>Stands a held staff upright, and brings it into the hands' line for casts and swings.</summary>
        private void HoldStaff()
        {
            if (_mainHand == null || _model?.MainHandGrip == null || !ItemVisuals.IsStaff(_mainDisplay)) return;
            bool upright = !_dead && !_animator.ActionPlaying;
            _staffUpright = Mathf.MoveTowards(_staffUpright, upright ? 1f : 0f, Time.deltaTime * 5f);
            float t = Mathf.SmoothStep(0f, 1f, _staffUpright);
            _mainHand.localRotation = _model.MainHandOffset;
            _mainHand.localPosition = Vector3.zero;
            if (t <= 0f) return;
            // The weapon's +Y runs along it.
            var along = Quaternion.AngleAxis(StaffForward, _visual.right) * Quaternion.AngleAxis(-StaffOut, _visual.forward) * _visual.up;
            var standing = Quaternion.LookRotation(Vector3.ProjectOnPlane(_visual.forward, along), along);
            _mainHand.rotation = Quaternion.Slerp(_mainHand.rotation, standing, t);
            _mainHand.position += _mainHand.rotation * Vector3.down * (StaffSlide * t * _mainHand.lossyScale.y);
        }

        /// <summary>
        /// Holds a bulky model's upper arms out from its sides (DisplayModel.ArmsOut) while it stands, walks or runs, each
        /// turned about the body's forward line. Attacks, casts and sitting play as the clip has them.
        /// </summary>
        private void HoldArmsOut()
        {
            if (_model.ArmsOut <= 0f) return;
            bool holding = !_dead && !_sitting && _mount == null && !_animator.ActionPlaying;
            _armsOut = Mathf.MoveTowards(_armsOut, holding ? 1f : 0f, Time.deltaTime * 5f);
            if (_armsOut <= 0f) return;
            float angle = _model.ArmsOut * Mathf.SmoothStep(0f, 1f, _armsOut);
            // A positive turn about forward lifts the right (+X) hand outward; the left arm turns the other way.
            var forward = _visual.forward;
            if (_model.RightUpperArm != null) _model.RightUpperArm.rotation = Quaternion.AngleAxis(angle, forward) * _model.RightUpperArm.rotation;
            if (_model.LeftUpperArm != null) _model.LeftUpperArm.rotation = Quaternion.AngleAxis(-angle, forward) * _model.LeftUpperArm.rotation;
        }

        /// <summary>
        /// The motion-captured clips (art/blender/motions.py) hold the main hand as if it were empty, palm to the thigh,
        /// so a held weapon would point back past the hip. Out of an attack or a cast the forearm turns about its own
        /// line until the weapon points forward and a little out (WeaponOut); the scripted clips bend the wrist for it already, leaving little to turn.
        /// </summary>
        private void TurnWeaponForward()
        {
            var hand = _model.RightHand;
            var forearm = _model.RightLowerArm;
            bool armed = _mainHand != null && _mainDisplay != 0 && !ItemVisuals.IsStaff(_mainDisplay) && hand != null && forearm != null;
            _weaponForward = Mathf.MoveTowards(_weaponForward, armed && !_dead && !_animator.ActionPlaying ? 1f : 0f, Time.deltaTime * 5f);
            if (!armed || _weaponForward <= 0f) return;
            var axis = (hand.position - forearm.position).normalized;
            var blade = Vector3.ProjectOnPlane(_mainHand.rotation * Vector3.up, axis);
            var wanted = Vector3.ProjectOnPlane(Quaternion.AngleAxis(WeaponOut, _visual.up) * _visual.forward, axis);
            if (blade.sqrMagnitude < 1e-4f || wanted.sqrMagnitude < 1e-4f) return;
            float angle = Vector3.SignedAngle(blade, wanted, axis) * Mathf.SmoothStep(0f, 1f, _weaponForward);
            forearm.rotation = Quaternion.AngleAxis(angle, axis) * forearm.rotation;
        }

        /// <summary>Keep a one-handed sword steadier while the warrior runs, without overriding attacks or casts.</summary>
        private void SteadyWarriorWeapon()
        {
            bool sword = _mainDisplay == ItemVisuals.Shortsword || _mainDisplay == ItemVisuals.Cutlass;
            bool supported = DisplayId == EntityVisuals.WarriorDisplay && sword && _mainHand != null && _model.RightHand != null;
            bool steady = supported && _runningForward && !_dead && !_sitting && !_animator.ActionPlaying;
            _runWeaponStability = Mathf.MoveTowards(_runWeaponStability, steady ? 1f : 0f, Time.deltaTime * 8f);
            if (!supported || _dead || _sitting || _animator.ActionPlaying || _runWeaponStability <= 0f) return;
            // Rotate the hand with the weapon around the grip; the arm still follows the running animation.
            var direction = (Quaternion.AngleAxis(WeaponOut, _visual.up) * _visual.forward + Vector3.down * 0.2f).normalized;
            var correction = Quaternion.FromToRotation(_mainHand.up, direction);
            _model.RightHand.rotation = Quaternion.Slerp(Quaternion.identity, correction, 0.65f * _runWeaponStability) * _model.RightHand.rotation;
        }

        /// <summary>
        /// The clips bend the main hand's wrist for a held weapon (grip in humanoid.py). A bare hand hangs straight, like
        /// the other one, until an attack or a cast takes over.
        /// </summary>
        private void RelaxBareHand()
        {
            if (_model.RightHand == null) return;
            bool relaxed = _mainDisplay == 0 && !_dead && !_animator.ActionPlaying;
            _bareHand = Mathf.MoveTowards(_bareHand, relaxed ? 1f : 0f, Time.deltaTime * 5f);
            if (_bareHand > 0f)
                _model.RightHand.localRotation = Quaternion.Slerp(_model.RightHand.localRotation, _model.RightHandRest, Mathf.SmoothStep(0f, 1f, _bareHand));
        }

        /// <summary>Shows the worn armor others can see (humanoid models only).</summary>
        public void SetGear(uint[] gear)
        {
            if (_model == null || !_model.Humanoid) return;
            bool changed = false;
            for (int i = 0; i < VisibleGear.Count; i++)
            {
                if (_gear[i] == gear[i]) continue;
                _gear[i] = gear[i];
                changed = true;
            }
            if (changed) GearVisuals.Apply(_model, _gear);
        }

        /// <summary>A golden halo, sparkles and a gem over a corpse the local player may loot.</summary>
        public void SetLootable(bool lootable)
        {
            if (lootable == (_sparkle != null)) return;
            if (!lootable)
            {
                Destroy(_sparkle.gameObject);
                _sparkle = null;
                return;
            }
            _sparkle = LootSparkle.Create(transform, Shape);
        }

        /// <summary>The pointer rests on this lootable corpse: its sparkle brightens (TargetingController).</summary>
        public void SetLootHover(bool hovered)
        {
            if (_sparkle != null) _sparkle.Hovered = hovered;
        }

        /// <summary>
        /// A corpse is clicked where it lies: a box around its fallen body (the bones of its skinned meshes, the bounds of
        /// its other meshes) and the ring where it stood, refitted while the death plays out. The standing capsule only
        /// covered the ring and the air above it, and missed a body that fell beside it.
        /// </summary>
        private void FitCorpseBox()
        {
            if (Time.time < _nextCorpseFit) return;
            _nextCorpseFit = Time.time + CorpseFitSeconds;
            if (_corpsePick == null)
            {
                var go = new GameObject("CorpsePick");
                go.transform.SetParent(transform, false);
                _corpsePick = go.AddComponent<BoxCollider>();
                _corpsePick.isTrigger = true;
            }
            if (_bones == null) CollectBody();

            float ring = LootSparkle.HaloRadius(Shape);
            var box = new Bounds(new Vector3(0f, 0.2f, 0f), new Vector3(ring * 2f, 0.6f, ring * 2f));
            foreach (var bone in _bones)
                if (bone != null) box.Encapsulate(transform.InverseTransformPoint(bone.position));
            foreach (var mesh in _meshes)
            {
                if (mesh == null || !mesh.enabled || !mesh.gameObject.activeInHierarchy) continue;
                var b = mesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                    box.Encapsulate(transform.InverseTransformPoint(corner));
                }
            }
            // Bones are joints: the body reaches a little past them.
            float margin = Mathf.Max(0.2f, Shape.Radius * 0.4f);
            box.Expand(new Vector3(margin * 2f, margin, margin * 2f));
            _corpsePick.center = box.center;
            _corpsePick.size = box.size;
            _corpsePick.enabled = true;
        }

        /// <summary>The bones of the skinned meshes (shared by the levels of detail) and the other meshes of the body.</summary>
        private void CollectBody()
        {
            var bones = new System.Collections.Generic.HashSet<Transform>();
            var meshes = new System.Collections.Generic.List<Renderer>();
            foreach (var renderer in _visual.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is SkinnedMeshRenderer skin)
                {
                    foreach (var bone in skin.bones)
                        if (bone != null) bones.Add(bone);
                }
                else if (renderer is MeshRenderer) meshes.Add(renderer);
            }
            _bones = new Transform[bones.Count];
            bones.CopyTo(_bones);
            _meshes = meshes.ToArray();
        }

        /// <summary>Shows (school given) or hides the glow of a cast in the school's color (CastGlow).</summary>
        public void SetCasting(SpellSchool? school)
        {
            bool casting = school != null;
            if (casting != _casting && _animator != null)
            {
                if (casting) _animator.PlayAction("CastLoop", loop: true);
                else _animator.StopAction("CastLoop");
            }
            if (casting) _sitting = false;
            _casting = casting;
            if (school == null)
            {
                if (_castGlow != null) Destroy(_castGlow.gameObject);
                _castGlow = null;
                return;
            }
            if (_castGlow != null) return;
            _castGlow = CastGlow.Create(transform, _model, Shape, school.Value);
        }

        /// <summary>Marks the current Cinder Quake cast; the server remains authoritative for hits.</summary>
        /// <summary>A warning ring of <paramref name="radius"/> meters while a dodgeable area cast winds up (0: none).</summary>
        public void SetTelegraph(float radius, float progress)
        {
            if (radius <= 0f || _dangerRadius != radius)
            {
                if (_danger != null) Destroy(_danger.gameObject);
                _danger = null;
                _dangerRadius = 0f;
                if (radius <= 0f) return;
            }
            if (_danger == null)
            {
                _danger = DangerTelegraph.Create(transform, radius);
                _dangerRadius = radius;
            }
            _danger.SetProgress(progress);
        }

        /// <summary>A step every stride: grass, wood (docks, floors) or a splash in water.</summary>
        private void Footsteps()
        {
            _stepTimer -= Time.deltaTime;
            if (_stepTimer > 0f) return;
            _stepTimer = Mathf.Clamp(1.2f * Mathf.Max(Shape.Height, 1f) / 1.9f / Mathf.Max(_speed, 0.1f), 0.22f, 0.8f);
            var p = transform.position;
            var map = MapInfo.Current;
            string sound = map != null && p.y < map.waterLevel + 0.15f ? "splash"
                : p.y > TerrainUtil.GroundHeight(p, p.y - 2f) + 0.2f ? "step_wood"
                : "step_grass";
            float volume = (IsLocal ? 0.45f : 0.3f) * Mathf.Clamp(Shape.Height / 1.9f, 0.5f, 1.6f);
            SoundSystem.Instance.PlayAt(sound, p, volume, 0.08f);
        }

        private void LateUpdate()
        {
            if (_dead) FitCorpseBox();

            if (_moving && !_dead) Footsteps();
            UpdateConversationTurn(Time.deltaTime);

            if (_animator != null)
            {
                _animator.Update(Time.deltaTime);
                _turn = Mathf.MoveTowards(_turn, _dead ? 0f : _turnTarget, Time.deltaTime * 240f);
                _visual.localRotation = Quaternion.Euler(0f, _turn + _conversationTurn, 0f);
                if (_mount != null)
                {
                    _mountAnimator?.Update(Time.deltaTime);
                    SeatRider();
                }
                HoldArmsOut();
                TurnWeaponForward();
                SteadyWarriorWeapon();
                HoldStaff();
                RelaxBareHand();
                // A cloak trails behind a running unit (less when it backs up), airborne too.
                float drift = _dead ? 0f : _airborne ? 4f : _moving ? (_backward ? 1.5f : _speed) : 0f;
                _model.SwayCloak(Time.deltaTime, drift, _sitting && !_moving && !_dead);
                return;
            }

            // No model: squash on hits, lunge on swings, fall over when dead.
            float hit = Mathf.Clamp01((Time.time - _hitAt) / HitPunchSeconds);
            float punch = hit < 1f ? Mathf.Sin(hit * Mathf.PI) * 0.12f : 0f;
            float lunge = Mathf.Clamp01((Time.time - _lungeAt) / LungeSeconds);
            float forward = lunge < 1f ? Mathf.Sin(lunge * Mathf.PI) * 0.35f : 0f;

            _deadBlend = Mathf.MoveTowards(_deadBlend, _dead ? 1f : 0f, Time.deltaTime * 3f);
            _visual.localScale = new Vector3(1f + punch, 1f - punch * 0.5f, 1f + punch);
            _visual.localPosition = new Vector3(0f, -_deadBlend * Shape.Radius * 0.3f, forward);
            _visual.localRotation = Quaternion.Euler(0f, _conversationTurn, _deadBlend * 90f);
        }

        private void UpdateConversationTurn(float deltaTime)
        {
            // Combat, movement and death keep their normal orientation and animations.
            if (_dead || _casting || _conversationMovement || (_animator != null && _animator.ActionPlaying))
            {
                _conversationTurn = 0f;
                return;
            }
            float target = 0f;
            if (_conversationTarget != null)
            {
                var direction = _conversationTarget.position - transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0001f)
                    target = Mathf.DeltaAngle(transform.eulerAngles.y, Quaternion.LookRotation(direction).eulerAngles.y);
            }
            _conversationTurn = Mathf.MoveTowardsAngle(_conversationTurn, target, ConversationTurnSpeed * deltaTime);
        }
    }
}
