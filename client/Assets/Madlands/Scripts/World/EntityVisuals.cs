using System.Collections.Generic;
using Madlands.Shared.Game;
using UnityEngine;

namespace Madlands.Client
{
    /// <summary>Size of a display, for nameplates, selection rings and click targets.</summary>
    public struct DisplayShape
    {
        public float Height;
        public float Radius;
        /// <summary>Has hands: shows the weapon and shield its unit holds.</summary>
        public bool Hands;
    }

    /// <summary>
    /// A display built from a Blender model (art/README.md): its animator and clips, the weapon grips,
    /// the gear regions that can be recolored (body materials named Chest, Legs, ...) and the worn gear
    /// pieces the model carries, hidden until shown (meshes named "Gear" + piece: art/blender/gear.py).
    /// A character is several meshes (body, hair, beard, pieces), each in up to three levels of detail
    /// (names ending in _LOD0, _LOD1, _LOD2) that a LOD group switches between.
    /// </summary>
    public sealed class DisplayModel
    {
        public Transform Root;
        public Animator Animator;
        public IReadOnlyDictionary<string, AnimationClip> Clips;
        public bool Humanoid;
        public Transform MainHandGrip;
        public Transform OffHandGrip;
        /// <summary>A humanoid's main hand and its rotation in the rest pose: straight along the forearm.</summary>
        public Transform RightHand;
        public Quaternion RightHandRest;
        public Transform RightLowerArm;
        public Transform LeftUpperArm;
        public Transform RightUpperArm;
        /// <summary>
        /// Degrees a humanoid holds its upper arms away from its sides out of attacks and casts. The motion-captured
        /// clips were made on a slim body: a bulky model's arms (plate, fur, wide sleeves) would hang into its sides
        /// and its weapon into its legs.
        /// </summary>
        public float ArmsOut;
        /// <summary>Weapon rotation relative to each grip: the weapon's +Y points forward in the rest pose.</summary>
        public Quaternion MainHandOffset;
        public Quaternion OffHandOffset;
        /// <summary>Top of the model in the rest pose (meters above its feet).</summary>
        public float Height;
        /// <summary>Ground speeds (m/s) at which the Walk and Run clips play at normal speed.</summary>
        public float WalkSpeed = 1.7f;
        public float RunSpeed = 6.2f;
        /// <summary>Held weapons and shields at this size, on top of the model's own scale (a boss's cleaver).</summary>
        public float WeaponScale = 1f;

        /// <summary>How much darker a region's second tone (its "Trim" material: collars, cuffs, soles) is.</summary>
        private const float TrimShade = 0.62f;
        /// <summary>How much darker a gear piece's "Dark" material (linings, the inside of a hood) is.</summary>
        private const float DarkShade = 0.38f;
        private const string PiecePrefix = "Gear";

        private static readonly Dictionary<(Material, Color), Material> Tinted = new Dictionary<(Material, Color), Material>();
        private static Material _invisible;
        private static bool _invisibleLoaded;
        /// <summary>The meshes that are always shown (body, hair, beard) at every level of detail.</summary>
        private readonly List<BodyPart> _parts = new List<BodyPart>();
        private readonly Dictionary<string, Color?> _tints = new Dictionary<string, Color?>();
        private readonly HashSet<string> _hidden = new HashSet<string>();
        /// <summary>Gear pieces by name ("Hood"), one renderer per level of detail.</summary>
        private readonly Dictionary<string, List<Piece>> _pieces = new Dictionary<string, List<Piece>>();
        private Transform _cloak;
        private Quaternion _cloakRest;
        private Vector3 _cloakRestPosition;
        private Vector3 _cloakAxis;
        private float _cloakAngle;

        /// <summary>A finger joint of a rigged model (art/blender/tripo.py) and its rotation with the hand open and closed.</summary>
        private sealed class FingerJoint
        {
            public Transform Bone;
            public Quaternion Open;
            public Quaternion Closed;
        }

        private static readonly string[] Fingers = { "Index", "Middle", "Ring", "Pinky" };
        /// <summary>Degrees each joint bends in a closed hand, from the knuckle out.</summary>
        private static readonly float[] FingerCurl = { 55f, 75f, 50f };
        private static readonly float[] ThumbCurl = { 20f, 30f, 25f };
        private readonly List<FingerJoint> _leftFingers = new List<FingerJoint>();
        private readonly List<FingerJoint> _rightFingers = new List<FingerJoint>();

        /// <summary>A mesh of the body: its renderer and the model's own materials.</summary>
        private sealed class BodyPart
        {
            public Renderer Renderer;
            public Material[] Materials;
        }

        /// <summary>A gear piece at one level of detail: its renderer, its own materials and how high it reaches in the rest pose.</summary>
        private sealed class Piece
        {
            public Renderer Renderer;
            public Material[] Materials;
            public float Top;
        }

        /// <summary>A mesh's name without its level of detail ("GearHood_LOD1" -> "GearHood").</summary>
        public static string BaseName(string name)
        {
            int i = name.LastIndexOf("_LOD", System.StringComparison.Ordinal);
            return i > 0 && i + 4 < name.Length && char.IsDigit(name[i + 4]) ? name.Substring(0, i) : name;
        }

        /// <summary>The level of detail in a mesh's name (0 without one).</summary>
        public static int LodLevel(string name)
        {
            int i = name.LastIndexOf("_LOD", System.StringComparison.Ordinal);
            return i > 0 && i + 4 < name.Length && int.TryParse(name.Substring(i + 4), out int level) ? level : 0;
        }

        /// <summary>Takes a mesh of the body (body, hair, beard): tints and hidden regions apply to its materials.</summary>
        public void AddBodyPart(Renderer renderer)
        {
            _parts.Add(new BodyPart { Renderer = renderer, Materials = renderer.sharedMaterials });
        }

        public bool HasBody => _parts.Count > 0;

        /// <summary>Carries gear pieces it can show. A painted model has its armor in its textures.</summary>
        public bool HasPieces => _pieces.Count > 0;

        /// <summary>Back to the model's own color for a region (gear taken off).</summary>
        public void ResetTint(string region)
        {
            if (_tints.Remove(region)) ApplyMaterials();
        }

        /// <summary>
        /// Recolors one gear region of this model only: the body materials named <paramref name="region"/>
        /// (and region + "Lower"), its darker "Trim" second tone, and for "Hair" also the beard and brows.
        /// </summary>
        public void Tint(string region, Color color)
        {
            _tints[region] = color;
            ApplyMaterials();
        }

        /// <summary>Hides a region (a body material), like the hair under a helmet, or shows it again.</summary>
        public void SetHidden(string region, bool hidden)
        {
            if (hidden ? _hidden.Add(region) : _hidden.Remove(region)) ApplyMaterials();
        }

        /// <summary>
        /// Takes a gear piece the model carries (art/blender/gear.py) and keeps it hidden until it is worn.
        /// <paramref name="top"/> is how high it reaches in the rest pose.
        /// </summary>
        public void AddPiece(Renderer renderer, float top)
        {
            string name = BaseName(renderer.gameObject.name).Substring(PiecePrefix.Length);
            if (!_pieces.TryGetValue(name, out var lods)) _pieces[name] = lods = new List<Piece>();
            lods.Add(new Piece { Renderer = renderer, Materials = renderer.sharedMaterials, Top = top });
            renderer.gameObject.SetActive(false);
        }

        public static bool IsPiece(Renderer renderer) => renderer.gameObject.name.StartsWith(PiecePrefix, System.StringComparison.Ordinal);

        /// <summary>
        /// Shows a gear piece in a color: its "Gear" materials take the color ("GearTrim" a darker tone,
        /// "GearDark" a much darker one), the rest keep theirs (rivets, bone, a lamp). False if the model
        /// has no such piece.
        /// </summary>
        public bool ShowPiece(string name, Color color)
        {
            if (!_pieces.TryGetValue(name, out var lods)) return false;
            foreach (var piece in lods)
            {
                var shown = new Material[piece.Materials.Length];
                for (int i = 0; i < shown.Length; i++)
                {
                    var source = piece.Materials[i];
                    if (source == null || !source.name.StartsWith(PiecePrefix, System.StringComparison.Ordinal))
                    {
                        shown[i] = source;
                        continue;
                    }
                    float shade = source.name.EndsWith("Trim", System.StringComparison.Ordinal) ? TrimShade
                        : source.name.EndsWith("Dark", System.StringComparison.Ordinal) ? DarkShade : 1f;
                    shown[i] = TintedCopy(source, new Color(color.r * shade, color.g * shade, color.b * shade, 1f));
                }
                piece.Renderer.sharedMaterials = shown;
                piece.Renderer.gameObject.SetActive(true);
                Height = Mathf.Max(Height, piece.Top * Root.localScale.y);
            }
            return true;
        }

        public void HidePieces()
        {
            foreach (var lods in _pieces.Values)
                foreach (var piece in lods)
                    piece.Renderer.gameObject.SetActive(false);
        }

        /// <summary>
        /// Groups the model's renderers by their level of detail (names ending in _LODn) into a LOD group:
        /// full detail up close, the coarser meshes further away. Models without levels are left alone.
        /// </summary>
        public void SetUpLods(IEnumerable<Renderer> renderers)
        {
            var byLevel = new SortedDictionary<int, List<Renderer>>();
            foreach (var r in renderers)
            {
                int level = LodLevel(r.gameObject.name);
                if (!byLevel.TryGetValue(level, out var list)) byLevel[level] = list = new List<Renderer>();
                list.Add(r);
            }
            if (byLevel.Count < 2) return;
            // Screen heights (of the model's height) below which the next level takes over; the last culls.
            float[] below = { 0.14f, 0.045f, 0.004f };
            var lods = new List<LOD>();
            int k = 0;
            foreach (var pair in byLevel)
            {
                lods.Add(new LOD(below[Mathf.Min(k, below.Length - 1)], pair.Value.ToArray()));
                k++;
            }
            var group = Root.GetComponent<LODGroup>();
            if (group == null) group = Root.gameObject.AddComponent<LODGroup>();
            group.SetLODs(lods.ToArray());
            group.localReferencePoint = new Vector3(0f, Height * 0.5f / Mathf.Max(Root.lossyScale.y, 1e-4f), 0f);
            group.size = Mathf.Max(Height, 0.5f) / Mathf.Max(Root.lossyScale.y, 1e-4f);
        }

        /// <summary>
        /// Swings a cloak's hem (the Cloak bone) back with the speed the unit runs at, and out behind it
        /// while it sits; called after the animation each frame.
        /// </summary>
        public void SwayCloak(float dt, float speed, bool sitting)
        {
            if (_cloak == null) return;
            float target = sitting ? 55f : Mathf.Clamp(speed * 5.5f, 0f, 36f);
            target += speed > 0.5f ? Mathf.Sin(Time.time * 9f) * 3f : Mathf.Sin(Time.time * 1.3f) * 1.5f;
            _cloakAngle = Mathf.Lerp(_cloakAngle, target, 1f - Mathf.Exp(-dt * 6f));
            _cloak.localPosition = _cloakRestPosition;
            _cloak.localRotation = _cloakRest * Quaternion.AngleAxis(_cloakAngle, _cloakAxis);
        }

        /// <summary>Remembers the Cloak bone's rest pose (call with the rest pose captured).</summary>
        public void FindCloak()
        {
            _cloak = Bone("Cloak");
            if (_cloak == null || !_restFromModel.TryGetValue(_cloak.name, out var fromModel)) return;
            _cloakRest = _cloak.localRotation;
            _cloakRestPosition = _cloak.localPosition;
            // The model's right (+X): turning about it by a positive angle moves the hem back (-Z).
            _cloakAxis = fromModel.MultiplyVector(Vector3.right).normalized;
        }

        /// <summary>The material a body material is shown with: tinted by its region's color, or the model's own.</summary>
        private Material Shown(Material source)
        {
            if (source == null) return null;
            string name = source.name;
            foreach (var pair in _tints)
            {
                if (!pair.Value.HasValue) continue;
                string region = pair.Key;
                float shade;
                if (name == region || name == region + "Lower" || (region == "Hair" && name == "Beard")) shade = 1f;
                else if (name == region + "Trim") shade = TrimShade;
                else continue;
                var c = pair.Value.Value;
                return TintedCopy(source, new Color(c.r * shade, c.g * shade, c.b * shade, 1f));
            }
            return source;
        }

        private static Material TintedCopy(Material source, Color color)
        {
            if (!Tinted.TryGetValue((source, color), out var tinted))
            {
                tinted = new Material(source) { name = source.name + " (tinted)" };
                if (source.IsKeywordEnabled("_EMISSION"))
                {
                    // A glowing part (eyes, crystals) gets its light from the emission, as ArtImporter sets it up: a dark base
                    // and the new color as the glow, or it would keep shining in its old color.
                    tinted.SetColor("_BaseColor", color * 0.25f);
                    tinted.SetColor("_EmissionColor", color * 1.1f);
                }
                else tinted.SetColor("_BaseColor", color);
                Tinted.Add((source, color), tinted);
            }
            return tinted;
        }

        private void ApplyMaterials()
        {
            foreach (var part in _parts)
            {
                var materials = new Material[part.Materials.Length];
                for (int i = 0; i < materials.Length; i++)
                {
                    var source = part.Materials[i];
                    materials[i] = source != null && _hidden.Contains(source.name) && Invisible != null ? Invisible : Shown(source);
                }
                part.Renderer.sharedMaterials = materials;
            }
        }

        private static Material Invisible
        {
            get
            {
                if (!_invisibleLoaded)
                {
                    _invisibleLoaded = true;
                    var shader = Resources.Load<Shader>("Invisible");
                    if (shader != null) _invisible = new Material(shader) { name = "Invisible" };
                    else Debug.LogWarning("[EntityVisuals] Resources/Invisible shader missing: hidden regions stay visible");
                }
                return _invisible;
            }
        }

        /// <summary>The bone transform with this name (null if the model has none).</summary>
        public Transform Bone(string name) => Find(Root, name);

        private static Transform Find(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var found = Find(t.GetChild(i), name);
                if (found != null) return found;
            }
            return null;
        }

        /// <summary>Model space (the holder's space, +Z forward) to each bone's space, in the rest pose.</summary>
        private readonly Dictionary<string, Matrix4x4> _restFromModel = new Dictionary<string, Matrix4x4>();

        /// <summary>Remembers the rest pose; called before anything animates the model.</summary>
        public void CaptureRestPose()
        {
            var holder = Root.parent;
            foreach (var t in Root.GetComponentsInChildren<Transform>())
                _restFromModel[t.name] = t.worldToLocalMatrix * holder.localToWorldMatrix;
        }

        /// <summary>
        /// Remembers how a rigged model's hands close (call with the rest pose captured). No clip moves the fingers, so
        /// they stay as <see cref="CloseHand"/> leaves them. Models without finger bones have nothing to close.
        /// </summary>
        public void FindFingers()
        {
            FindFingers("Left", _leftFingers);
            FindFingers("Right", _rightFingers);
        }

        private void FindFingers(string side, List<FingerJoint> joints)
        {
            string hand = side + "Hand";
            if (Bone(hand + "Middle1") == null || Bone(hand + "Index1") == null || Bone(hand + "Pinky1") == null) return;
            var along = (RestPosition(hand + "Middle1") - RestPosition(hand)).normalized;
            var across = RestPosition(hand + "Pinky1") - RestPosition(hand + "Index1");
            var palm = Vector3.Cross(along, across).normalized;
            if (palm.y > 0f) palm = -palm; // the palm faces down in the T-pose
            foreach (var finger in Fingers) AddFinger(joints, hand + finger, palm, FingerCurl);
            AddFinger(joints, hand + "Thumb", (palm + along).normalized, ThumbCurl);
        }

        /// <summary>The joints of one finger, each turning about the axis that takes it towards <paramref name="toward"/>.</summary>
        private void AddFinger(List<FingerJoint> joints, string finger, Vector3 toward, float[] curl)
        {
            var direction = Vector3.zero;
            for (int joint = 1; joint <= curl.Length; joint++)
            {
                var bone = Bone(finger + joint);
                if (bone == null) return;
                if (Bone(finger + (joint + 1)) != null) direction = RestPosition(finger + (joint + 1)) - RestPosition(finger + joint);
                var axis = _restFromModel[bone.name].MultiplyVector(Vector3.Cross(direction, toward)).normalized;
                joints.Add(new FingerJoint { Bone = bone, Open = bone.localRotation, Closed = bone.localRotation * Quaternion.AngleAxis(curl[joint - 1], axis) });
            }
        }

        /// <summary>Closes a hand around what it holds, or opens it.</summary>
        public void CloseHand(bool right, bool closed)
        {
            foreach (var joint in right ? _rightFingers : _leftFingers)
                joint.Bone.localRotation = closed ? joint.Closed : joint.Open;
        }

        /// <summary>Where a bone sits in model space in the rest pose (zero if there is no such bone).</summary>
        public Vector3 RestPosition(string bone) =>
            _restFromModel.TryGetValue(bone, out var m) ? m.inverse.MultiplyPoint3x4(Vector3.zero) : Vector3.zero;

        /// <summary>
        /// Hangs a part (an effect model, Effects.Spawn) on a bone. Position and rotation are in model space
        /// for the rest pose (meters, +Z forward), so attachments are placed the way the model was made,
        /// whatever pose the model is in now; the part keeps its own scale.
        /// </summary>
        public Transform Attach(string bone, Transform part, Vector3 position, Vector3 euler = default)
        {
            var parent = Bone(bone) ?? Root;
            part.SetParent(parent, false);
            var m = _restFromModel.TryGetValue(parent.name, out var found) ? found : Matrix4x4.identity;
            part.localPosition = m.MultiplyPoint3x4(position);
            part.localRotation = m.rotation * Quaternion.Euler(euler);
            return part;
        }
    }

    /// <summary>
    /// Art by the server's displayId (the server never names assets): Blender models from the
    /// <see cref="ArtCatalog"/>, recolored and dressed per display, and primitive placeholders for
    /// displays without a model yet. Later this becomes data (Addressables); the ids stay the same.
    /// </summary>
    public static class EntityVisuals
    {
        public const uint PlayerDisplay = 1;
        public const uint KorrinDisplay = 2;
        public const uint WarriorDisplay = 3;
        public const uint ShardmageDisplay = 4;
        public const uint KorrinWardenDisplay = 5;
        public const uint WarlockDisplay = 6;
        public const uint FrogDisplay = 101;
        public const uint WolfDisplay = 102;
        public const uint BanditDisplay = 103;
        public const uint ShardcasterDisplay = 104;
        public const uint DummyDisplay = 105;
        public const uint CaptainDisplay = 110;
        public const uint HerbalistDisplay = 111;
        public const uint QuartermasterDisplay = 112;
        public const uint InnkeeperDisplay = 113;
        public const uint FarmerDisplay = 114;
        public const uint ProspectorDisplay = 115;
        public const uint ScoutDisplay = 116;
        public const uint FishermanDisplay = 117;
        public const uint PriestDisplay = 118;
        public const uint SmithDisplay = 119;
        public const uint MirelingDisplay = 120;
        public const uint MirelingOracleDisplay = 121;
        public const uint DrownedDisplay = 122;
        public const uint LieutenantDisplay = 123;
        public const uint GloomjawDisplay = 124;
        public const uint SnapperDisplay = 125;
        public const uint BoarDisplay = 126;
        public const uint SpiderDisplay = 127;
        public const uint BearDisplay = 128;
        public const uint ShardlingDisplay = 129;
        public const uint SlagbornDisplay = 130;
        public const uint EmberImpDisplay = 131;
        // Rotwood Marsh (docs/zones/rotwood.md): its foes and people.
        public const uint LeechDisplay = 140;
        public const uint BogSpiderDisplay = 141;
        public const uint BogboundDisplay = 142;
        public const uint CovenAcolyteDisplay = 143;
        public const uint SisterMorrowDisplay = 144;
        public const uint SwampTrollDisplay = 145;
        public const uint BloatbackDisplay = 146;
        public const uint RotmawDisplay = 147;
        public const uint MarshWardenDisplay = 150;
        public const uint MarshHerbalistDisplay = 151;
        public const uint MarshInnkeeperDisplay = 152;
        public const uint MarshTraderDisplay = 153;
        public const uint MirecrossCaptainDisplay = 154;
        public const uint CausewayWardenDisplay = 155;
        // Rotwood Marsh, levels 13-20: Mirecross's new people, Fenhold's, and the foes of Snapjaw Creek, the Mudgut Wallows and
        // Blackwater Fen.
        public const uint SergeantDisplay = 156;
        public const uint MirecrossMenderDisplay = 157;
        public const uint MirecrossQuartermasterDisplay = 158;
        public const uint FenholdLieutenantDisplay = 159;
        public const uint DrownedOrderPriestDisplay = 160;
        public const uint FenholdCookDisplay = 161;
        public const uint SnapjawDisplay = 162;
        public const uint IronjawDisplay = 163;
        public const uint MudgutTrollDisplay = 164;
        public const uint MudgutBonecasterDisplay = 165;
        public const uint WarchiefHruggDisplay = 166;
        public const uint RotshardDisplay = 167;
        public const uint BlackwaterKnightDisplay = 168;
        public const uint VessaDisplay = 169;
        public const uint BlackwaterHeartDisplay = 170;
        // Amberfall Highlands (docs/zones/amberfall.md): Coppergate's and Amberwatch's people, the beasts of the Amber Woods, the
        // crawlers of the mine, the Splitrock orcs and the walking stone.
        public const uint ForemanDisplay = 171;
        public const uint HuntmasterDisplay = 172;
        public const uint CoppergateSmithDisplay = 173;
        public const uint CoppergateInnkeeperDisplay = 174;
        public const uint HighlandTraderDisplay = 175;
        public const uint AmberwatchCaptainDisplay = 176;
        public const uint LorekeeperDisplay = 177;
        public const uint AmberwatchQuartermasterDisplay = 178;
        public const uint AmberwatchCookDisplay = 179;
        public const uint AmberwoodBoarDisplay = 180;
        public const uint CragBearDisplay = 181;
        public const uint RustbristleDisplay = 182;
        public const uint CopperbackCrawlerDisplay = 183;
        public const uint BroodmotherDisplay = 184;
        public const uint SplitrockRaiderDisplay = 185;
        public const uint SplitrockShamanDisplay = 186;
        public const uint GrukkaDisplay = 187;
        public const uint SlateboundDisplay = 188;
        public const uint ColossusDisplay = 189;
        public const uint DeepstoneGolemDisplay = 190;
        public const uint IronguardDisplay = 191;
        public const uint KraggDisplay = 192;
        /// <summary>The Coppergate pit pony: the mount (an aura's displayId) and the ponies in the stable.</summary>
        public const uint PitPonyDisplay = 193;
        public const uint OstlerDisplay = 194;

        /// <summary>The model file whose clips every humanoid race plays (retargeted by Unity).</summary>
        public const string HumanoidClips = "HumanoidAnimations";
        /// <summary>
        /// Motion-captured clips (art/blender/motions.py, Quaternius's library) that humanoids play instead of the
        /// scripted ones of <see cref="HumanoidClips"/> where there is one.
        /// </summary>
        public const string HumanoidMotions = "HumanoidMotions";
        /// <summary>Ground speed (m/s) at which the motion-captured Run looks right (motions.RUN_SPEED).</summary>
        private const float MotionRunSpeed = 5.36f;

        private static IReadOnlyDictionary<string, AnimationClip> _humanoidClips;

        private static readonly Dictionary<Color, Material> LitMaterials = new Dictionary<Color, Material>();
        private static readonly Dictionary<Color, Material> GlowMaterials = new Dictionary<Color, Material>();
        private static Material _litTemplate;
        private static Material _unlitTemplate;

        public static Color Hex(string hex) => ColorUtility.TryParseHtmlString(hex, out var c) ? c : Color.magenta;

        /// <summary>
        /// Builds the visual for a display under <paramref name="parent"/> (no colliders).
        /// <paramref name="model"/> is set when the display is an animated model.
        /// </summary>
        public static DisplayShape Create(Transform parent, uint displayId, out DisplayModel model)
        {
            var shape = Build(parent, displayId, out model);
            // Hats and helmets make a head taller (nameplates, click targets).
            if (model != null) shape.Height = Mathf.Max(shape.Height, model.Height);
            return shape;
        }

        private static DisplayShape Build(Transform parent, uint displayId, out DisplayModel model)
        {
            model = null;
            DisplayShape shape;
            switch (displayId)
            {
                case PlayerDisplay:
                    return Humanoid(parent, "BrightvaleHuman", out model);
                case KorrinDisplay:
                    return Humanoid(parent, "Korrin", out model);
                // The classes' looks: painted models with their armor in the textures (art/blender/tripo.py). Bulkier
                // than the body the clips were captured on, so they hold their arms out from their sides.
                case WarriorDisplay:
                    return ArmsOut(Humanoid(parent, "Warrior", out model), model, 14f);
                case ShardmageDisplay:
                    return ArmsOut(Humanoid(parent, "Shardmage", out model), model, 9f);
                case KorrinWardenDisplay:
                    return ArmsOut(Humanoid(parent, "KorrinWarden", out model), model, 16f);
                case WarlockDisplay:
                {
                    // Placeholder until the Voidweaver model is imported (docs/Warlock): the shardmage's model with a
                    // teal void light over the left hand.
                    shape = ArmsOut(Humanoid(parent, "Shardmage", out model), model, 9f);
                    if (model != null) model.Attach("LeftHand", Effects.Spawn("FxOrb", null, Vector3.zero, 0.12f, Hex("#2fe0c8")), model.RestPosition("LeftHand") + new Vector3(0f, 0.08f, 0.05f));
                    return shape;
                }
                // The bandits of Shardscar and Mirewatch's folk: painted models (art/blender/tripo.py, rigged in AccuRIG).
                case BanditDisplay:
                    // Red rags, a dark hood and a stolen shard on a cord.
                    return ArmsOut(Humanoid(parent, "ShardBandit", out model), model, 8f);
                case ShardcasterDisplay:
                {
                    // A violet coat with crystals on the sleeves, and a crystal turning over the head.
                    shape = ArmsOut(Humanoid(parent, "BanditShardcaster", out model), model, 8f);
                    if (model == null) return shape;
                    var crystal = Effects.Spawn("FxShard", parent, new Vector3(0f, shape.Height + 0.45f, 0f), 0.5f, new Color(0.45f, 1f, 1f));
                    crystal.gameObject.AddComponent<Spinner>();
                    shape.Height += 0.6f;
                    return shape;
                }
                case CaptainDisplay:
                    // Gilded steel with Mirewatch's star, a helmet and a blue tabard and cape: the outpost's commander.
                    return ArmsOut(Humanoid(parent, "CaptainEddaBrand", out model), model, 12f);
                case HerbalistDisplay:
                    // Gray hair, a purple coat, an apron full of herbs and a tall wide-brimmed hat with mushrooms on it.
                    return ArmsOut(Humanoid(parent, "OldTamsin", out model), model, 10f);
                case FrogDisplay:
                    // The frog-folk of the mere: their own textures, nothing to recolor (art/blender/tripo.py).
                    return Humanoid(parent, "MireCroaker", out model);
                case WolfDisplay:
                    return Creature(parent, displayId, "Wolf", 0.7f, walkSpeed: 1.3f, runSpeed: 4.2f, out model);
                case DummyDisplay:
                    return Creature(parent, displayId, "TrainingDummy", 0.55f, walkSpeed: 1f, runSpeed: 1f, out model);
                case QuartermasterDisplay:
                    // A broad Korrin in brown with a leather apron.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    model.Tint("Chest", Hex("#7a5636"));
                    model.Tint("Arms", Hex("#7a5636"));
                    model.Tint("Hair", Hex("#6b6158"));
                    Wear(model, "#a88a62", "Apron");
                    return shape;
                case InnkeeperDisplay:
                    // Marla Fenn of the Muddy Boot: a wine-red dress and a white apron.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#7a3242", arms: "#7a3242", legs: "#5a2a36", hair: "#a3602a");
                    Wear(model, "#7a3242", "RobeSkirt");
                    Wear(model, "#e8e2d0", "Apron");
                    return shape;
                case FarmerDisplay:
                    // Wil Tenney: work clothes and a straw hat.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#6b7a48", arms: "#6b7a48", legs: "#5a4a35", hair: "#8a7d6c");
                    Wear(model, "#d8bf6a", "StrawHat");
                    return shape;
                case ProspectorDisplay:
                    // Brannoc Ironvein: mail, a miner's helmet with a lamp.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5c616b", arms: "#5c616b", legs: "#4a3a2a", hair: "#3a2a1e");
                    Wear(model, "#7d8490", "MinerHelm");
                    return shape;
                case ScoutDisplay:
                    // Rennick: forest greens and a hood.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#3d5a35", arms: "#3d5a35", legs: "#3a3428", hair: "#2a2420");
                    Wear(model, "#2f4a2a", "Hood", "Cloak");
                    return shape;
                case FishermanDisplay:
                    // Old Pell: a Korrin in a blue jacket and an oilskin hat.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#4a6a8a", arms: "#4a6a8a", legs: "#4a4438", hair: "#d0ccc4");
                    Wear(model, "#c9a640", "OilskinHat");
                    return shape;
                case PriestDisplay:
                    // Brother Aldous: a white robe with a gold sash.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#ddd5bd", arms: "#ddd5bd", legs: "#cfc6ac", hair: "#7a6a5a", waist: "#c9a23e");
                    Wear(model, "#ddd5bd", "RobeSkirt", "RobeCuffs");
                    return shape;
                case SmithDisplay:
                    // Gerta Hask: bare arms, a leather apron, her hair in a topknot (and no beard).
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    model.SetHidden("Beard", true);
                    model.SetHidden("BeardMetal", true);
                    Dress(model, chest: "#6a4a3a", arms: "#d49a78", legs: "#4a3a2a", hair: "#c86a30");
                    Wear(model, "#5a3a22", "Apron");
                    return shape;
                case EmberImpDisplay:
                {
                    // Placeholder until the Ember Imp model is imported (docs/Warlock): a small mireling with an ember
                    // burning over its head.
                    shape = ArmsOut(Humanoid(parent, "ReedfenMireling", out model), model, 4f);
                    if (model == null) return shape;
                    model.Attach("Head", Effects.Spawn("FxOrb", null, Vector3.zero, 0.14f, Hex("#ff7a2e")), model.RestPosition("Head") + new Vector3(0f, 0.35f, 0f));
                    return Scaled(shape, model, 0.55f);
                }
                case MirelingDisplay:
                case MirelingOracleDisplay:
                {
                    // Fish-folk with a fin crest and a straw kilt, built with a human's hips and scaled down, so their
                    // short legs take short strides. The oracles' scales are blue and violet, and they carry a light.
                    bool oracle = displayId == MirelingOracleDisplay;
                    shape = ArmsOut(Humanoid(parent, oracle ? "ReedfenOracle" : "ReedfenMireling", out model), model, 4f);
                    if (model == null) return shape;
                    if (oracle) model.Attach("Chest", Effects.Spawn("FxOrb", null, Vector3.zero, 0.1f, Hex("#c8f0ff")), new Vector3(0f, 1.32f, 0.29f));
                    return Scaled(shape, model, 0.85f);
                }
                case DrownedDisplay:
                    // The drowned dead of old Hollowmere: gray-green skin, rotten clothes, glowing eyes.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#3a4038", arms: "#8a9a8a", legs: "#2f352f", hair: "#2a3a2a", skin: "#8a9a8a", hands: "#8a9a8a", feet: "#2a2a2a");
                    Wear(model, "#4a4a3a", "Rags");
                    foreach (var x in new[] { -0.044f, 0.044f })
                    {
                        var eye = Effects.Spawn("FxOrb", null, Vector3.zero, 1f, Hex("#7ff2ff"));
                        eye.localScale = new Vector3(0.038f, 0.022f, 0.014f);
                        model.Attach("Head", eye, new Vector3(x, 1.706f, 0.121f));
                    }
                    return shape;
                case LieutenantDisplay:
                    // Lieutenant Vorn: spiked black armor and red rags, a horned helmet, a head taller than his bandits
                    // (built with a human's hips, so his strides grow with him).
                    return Scaled(ArmsOut(Humanoid(parent, "LieutenantVorn", out model), model, 16f), model, 1.17f);
                case GloomjawDisplay:
                    // The world boss from Tripo on the beasts' skeleton (art/blender/tripo.py logs its clips' speeds).
                    return Scaled(Creature(parent, displayId, "Gloomjaw", 1.0f, walkSpeed: 0.8f, runSpeed: 1.9f, out model), model, 3f);
                case SnapperDisplay:
                    return Scaled(Creature(parent, displayId, "Crocodile", 1.0f, walkSpeed: 1f, runSpeed: 3f, out model), model, 1.2f);
                case BoarDisplay:
                    return Creature(parent, displayId, "Boar", 0.7f, walkSpeed: 1.1f, runSpeed: 3.8f, out model);
                case PitPonyDisplay:
                    // Saddled, its gallop timed for a rider's mounted speed (UnitView.SetMount puts the rider on its Saddle bone).
                    return Creature(parent, displayId, "Pony", 0.6f, walkSpeed: 1.8f, runSpeed: 11f, out model);
                case SpiderDisplay:
                    return Scaled(Creature(parent, displayId, "Spider", 0.8f, walkSpeed: 1.2f, runSpeed: 3.5f, out model), model, 1.3f);
                case BearDisplay:
                    return Creature(parent, displayId, "Bear", 1.0f, walkSpeed: 1.4f, runSpeed: 4.5f, out model);
                case ShardlingDisplay:
                    return Creature(parent, displayId, "Shardling", 0.7f, walkSpeed: 1.5f, runSpeed: 4f, out model);
                case SlagbornDisplay:
                {
                    // Ruukhar the Slagborn: the one-eyed brute of the Cinder Cut (art/blender/tripo.py), built with a
                    // human's hips and scaled up here, so the shared clips' strides grow with him. His cleaver too.
                    shape = Humanoid(parent, "Ruukhar", out model);
                    if (model == null) return shape;
                    // Cinder Quake's wind-up raises the cleaver over his head (the scripted cast): the quest warns of it.
                    model.Clips = WithScriptedClips(model.Clips, "CastLoop", "CastRelease");
                    shape.Radius = 0.6f;
                    model.WeaponScale = 1.5f;
                    return Scaled(shape, model, 1.3f);
                }
                // ---------------------------------------------------------- Rotwood Marsh
                case LeechDisplay:
                    // Big enough to read above the shallows they lie in.
                    return Scaled(Creature(parent, displayId, "Leech", 0.6f, walkSpeed: 0.9f, runSpeed: 2.6f, out model), model, 1.5f);
                case BloatbackDisplay:
                {
                    // The rare: an old, swollen leech, brown with a yellow stripe, twice the size of the others.
                    shape = Scaled(Creature(parent, displayId, "Leech", 0.6f, walkSpeed: 0.9f, runSpeed: 2.6f, out model), model, 2.1f);
                    if (model == null) return shape;
                    model.Tint("LeechSkin", Hex("#3d3122"));
                    model.Tint("LeechStripe", Hex("#d8b048"));
                    return shape;
                }
                case BogSpiderDisplay:
                {
                    // The forest spider grown in the marsh: moss-green chitin, sickly yellow markings, green eyes.
                    shape = Scaled(Creature(parent, displayId, "Spider", 0.8f, walkSpeed: 1.2f, runSpeed: 3.5f, out model), model, 1.45f);
                    if (model == null) return shape;
                    model.Tint("Chitin", Hex("#2f3a24"));
                    model.Tint("ChitinLight", Hex("#58693a"));
                    model.Tint("Marking", Hex("#a8b040"));
                    model.Tint("EyesGlow", Hex("#b8ff5a"));
                    return shape;
                }
                case BogboundDisplay:
                    // The marsh's drowned: moss-green skin, weed-hung rags, green eyes.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#2f3a24", arms: "#7a8a5a", legs: "#2a3020", hair: "#3a4a2a", skin: "#7a8a5a", hands: "#7a8a5a", feet: "#2a2a1e");
                    Wear(model, "#4a5a2a", "Rags");
                    foreach (var x in new[] { -0.044f, 0.044f })
                    {
                        var eye = Effects.Spawn("FxOrb", null, Vector3.zero, 1f, Hex("#a8ff7a"));
                        eye.localScale = new Vector3(0.038f, 0.022f, 0.014f);
                        model.Attach("Head", eye, new Vector3(x, 1.706f, 0.121f));
                    }
                    return shape;
                case CovenAcolyteDisplay:
                case SisterMorrowDisplay:
                case RotmawDisplay:
                {
                    // The coven: hooded robes and a ball of green rot over the hand; Sister Morrow in black and violet, Mother
                    // Rotmaw half again as tall, with rot burning in both hands.
                    shape = ArmsOut(Humanoid(parent, "BrightvaleHuman", out model), model, 8f);
                    if (model == null) return shape;
                    bool sister = displayId == SisterMorrowDisplay, mother = displayId == RotmawDisplay;
                    string robe = mother ? "#1f2a1a" : sister ? "#2a2030" : "#2f3a28";
                    Dress(model, chest: robe, arms: robe, legs: robe, hair: mother ? "#c8c8b8" : "#2a2420", skin: mother ? "#9aa88a" : "#c8b8a0");
                    Wear(model, robe, "RobeSkirt", "RobeCuffs", "Hood");
                    var hands = mother ? new[] { "LeftHand", "RightHand" } : new[] { "LeftHand" };
                    foreach (var hand in hands)
                        model.Attach(hand, Effects.Spawn("FxOrb", null, Vector3.zero, mother ? 0.16f : 0.11f, Hex("#7fff4a")),
                            model.RestPosition(hand) + new Vector3(0f, 0.08f, 0.05f));
                    return mother ? Scaled(shape, model, 1.45f) : sister ? Scaled(shape, model, 1.06f) : shape;
                }
                case SwampTrollDisplay:
                    // Gutrot: a hulking troll of the marsh, green-skinned and hung with weed, a head and a half taller than you.
                    shape = ArmsOut(Humanoid(parent, "BrightvaleHuman", out model), model, 16f);
                    if (model == null) return shape;
                    Dress(model, chest: "#4a5a2a", arms: "#5f7a3a", legs: "#3a3422", hair: "#2a3a1a", skin: "#5f7a3a", hands: "#5f7a3a", feet: "#4a5a2a");
                    Wear(model, "#3a4a22", "Rags");
                    shape.Radius = 0.7f;
                    return Scaled(shape, model, 1.6f);
                case MarshWardenDisplay:
                    // Warden Ysolde Marsh: marsh greens, a cloak and hood against the damp.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#4a5a3a", arms: "#4a5a3a", legs: "#3a3428", hair: "#8a5a30");
                    Wear(model, "#33452a", "Cloak", "Hood");
                    return shape;
                case MarshHerbalistDisplay:
                    // Herbalist Brin: a Korrin in a stained green coat and an apron full of jars.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5a6a3a", arms: "#5a6a3a", legs: "#4a3a2a", hair: "#a8a090");
                    Wear(model, "#a88a62", "Apron");
                    return shape;
                case MarshInnkeeperDisplay:
                    // Dorrit Pike of the Dry Boot: a brown dress and a white apron.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5a4a2a", arms: "#5a4a2a", legs: "#4a3a22", hair: "#3a2a1e");
                    Wear(model, "#5a4a2a", "RobeSkirt");
                    Wear(model, "#e8e2d0", "Apron");
                    return shape;
                case MarshTraderDisplay:
                    // Trader Mossel: a Korrin in oilskins.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#6a5a3a", arms: "#6a5a3a", legs: "#4a4438", hair: "#5a4a3a");
                    Wear(model, "#c9a640", "OilskinHat");
                    Wear(model, "#a88a62", "Apron");
                    return shape;
                case MirecrossCaptainDisplay:
                    // Captain Hale Varro: mail under a blue cloak, a soldier's hood.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5c616b", arms: "#5c616b", legs: "#3a3a3a", hair: "#2a2420");
                    Wear(model, "#2f4a6a", "Cloak");
                    return shape;
                case CausewayWardenDisplay:
                    // Causeway Warden Ostra: a Korrin in mail with a green cloak.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5c616b", arms: "#5c616b", legs: "#4a3a2a", hair: "#c8c0b0");
                    Wear(model, "#3a4a2a", "Cloak");
                    return shape;
                // ---------------------------------------------------------- Rotwood Marsh, levels 13-20
                case SergeantDisplay:
                    // Sergeant Dalla Crane: mail under Mirecross's blue tabard, steel on the shoulders.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5c616b", arms: "#5c616b", legs: "#3a3a3a", hair: "#8a3a20");
                    Wear(model, "#2f4a6a", "Tabard");
                    Wear(model, "#7a828c", "Pauldrons");
                    return shape;
                case MirecrossMenderDisplay:
                    // Mender Osric Vell: a pale healer's robe under a green apron stained with marsh water.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#c8c4b0", arms: "#c8c4b0", legs: "#b8b4a0", hair: "#6a6a6a");
                    Wear(model, "#c8c4b0", "RobeSkirt", "RobeCuffs");
                    Wear(model, "#5a6a3a", "Apron");
                    return shape;
                case MirecrossQuartermasterDisplay:
                    // Quartermaster Wynn Harrow: a Korrin in a soldier's brown with a leather apron, her hair in a topknot.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    model.SetHidden("Beard", true);
                    model.SetHidden("BeardMetal", true);
                    Dress(model, chest: "#5a4a3a", arms: "#5a4a3a", legs: "#3a3428", hair: "#3a2a1e");
                    Wear(model, "#a88a62", "Apron");
                    return shape;
                case FenholdLieutenantDisplay:
                    // Lieutenant Corra Vane: mail and steel shoulders, a dark green cloak against the damp.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5c616b", arms: "#5c616b", legs: "#3a3a3a", hair: "#c8a060");
                    Wear(model, "#7a828c", "Pauldrons");
                    Wear(model, "#2f4a2a", "Cloak");
                    return shape;
                case DrownedOrderPriestDisplay:
                    // Brother Halvard of the Drowned Order: an old man in a gray robe and cowl, the order's teal sash.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#7a7a6e", arms: "#7a7a6e", legs: "#6a6a5e", hair: "#dcdcd4", waist: "#2a5a5a");
                    Wear(model, "#7a7a6e", "RobeSkirt", "RobeCuffs");
                    Wear(model, "#2a5a5a", "Sash");
                    return shape;
                case FenholdCookDisplay:
                    // Barra Tull, Fenhold's cook: a Korrin in shirtsleeves and a white apron.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#7a5a3a", arms: "#d49a78", legs: "#4a3a2a", hair: "#8a4a2a");
                    Wear(model, "#e8e2d0", "Apron");
                    return shape;
                case SnapjawDisplay:
                case IronjawDisplay:
                {
                    // The creek's crocodiles: olive hide with dark bands; Old Ironjaw gray with age and as long as a boat.
                    bool old = displayId == IronjawDisplay;
                    shape = Scaled(Creature(parent, displayId, "Crocodile", 1.0f, walkSpeed: 1f, runSpeed: 3f, out model), model, old ? 1.9f : 1.15f);
                    if (model == null) return shape;
                    model.Tint("Fur", Hex(old ? "#4e4e44" : "#3a4a2a"));
                    model.Tint("FurLight", Hex(old ? "#a09c88" : "#8a8a5a"));
                    model.Tint("Band", Hex(old ? "#34342c" : "#26301c"));
                    model.Tint("Dark", Hex(old ? "#24241e" : "#1a2014"));
                    return shape;
                }
                case MudgutTrollDisplay:
                case MudgutBonecasterDisplay:
                case WarchiefHruggDisplay:
                {
                    // The Mudgut trolls of the wallows, Gutrot's kin: mud-brown skin hung with weed; the bonecasters in bone hoods with
                    // the green crystal burning in a hand; Warchief Hrugg a head taller than Gutrot, in a horned helm and a fur mantle.
                    bool caster = displayId == MudgutBonecasterDisplay, chief = displayId == WarchiefHruggDisplay;
                    shape = ArmsOut(Humanoid(parent, "BrightvaleHuman", out model), model, 16f);
                    if (model == null) return shape;
                    string skin = chief ? "#4f5a2e" : caster ? "#6a7048" : "#6a6a3a";
                    Dress(model, chest: "#4a4228", arms: skin, legs: "#3a3422", hair: "#2a2a1a", skin: skin, hands: skin, feet: skin);
                    Wear(model, "#4a4a2a", "Rags");
                    if (caster)
                    {
                        Wear(model, "#d8d0b8", "BoneHood");
                        model.Attach("LeftHand", Effects.Spawn("FxOrb", null, Vector3.zero, 0.11f, Hex("#7fff4a")), model.RestPosition("LeftHand") + new Vector3(0f, 0.08f, 0.05f));
                    }
                    if (chief)
                    {
                        Wear(model, "#5a5048", "HornedHelm");
                        Wear(model, "#3a2a1c", "FurMantle");
                    }
                    shape.Radius = chief ? 0.8f : 0.6f;
                    return Scaled(shape, model, chief ? 1.75f : caster ? 1.25f : 1.35f);
                }
                case RotshardDisplay:
                case BlackwaterHeartDisplay:
                {
                    // Crystal walking out of Blackwater: the shardling's body grown green from the rot-shard; the Heart three times
                    // their size, nearly black, with the light of the shard burning in its middle.
                    bool heart = displayId == BlackwaterHeartDisplay;
                    shape = Scaled(Creature(parent, displayId, "Shardling", 0.7f, walkSpeed: 1.5f, runSpeed: 4f, out model), model, heart ? 3.2f : 1.15f);
                    if (model == null) return shape;
                    model.Tint("StoneDark", Hex(heart ? "#141a14" : "#2f3a2a"));
                    model.Tint("Stone", Hex(heart ? "#26301f" : "#4a5a3a"));
                    model.Tint("CrystalGlow", Hex(heart ? "#3ad02a" : "#4fd23a"));
                    model.Tint("CoreGlow", Hex(heart ? "#eaffa0" : "#d2ff7a"));
                    return shape;
                }
                case BlackwaterKnightDisplay:
                {
                    // The knights of the Drowned Order, a hundred years under the water: corroded plate over a teal tabard, pale
                    // drowned skin, green light where the eyes were.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#4a5048", arms: "#4a5048", legs: "#2f352f", hair: "#2a2a2a", skin: "#7a8a7a", hands: "#7a8a7a", feet: "#2a2a2a");
                    Wear(model, "#5a6458", "Breastplate", "Helm", "Pauldrons", "Gauntlets", "Greaves");
                    Wear(model, "#2a4a44", "Tabard");
                    foreach (var x in new[] { -0.044f, 0.044f })
                    {
                        var eye = Effects.Spawn("FxOrb", null, Vector3.zero, 1f, Hex("#a8ff7a"));
                        eye.localScale = new Vector3(0.038f, 0.022f, 0.014f);
                        model.Attach("Head", eye, new Vector3(x, 1.706f, 0.121f));
                    }
                    return shape;
                }
                case VessaDisplay:
                {
                    // Vessa, Mother Rotmaw's eldest: the coven's hooded robe in black and teal, rot burning in both hands and a sliver
                    // of the green shard turning over her head.
                    shape = ArmsOut(Humanoid(parent, "BrightvaleHuman", out model), model, 8f);
                    if (model == null) return shape;
                    Dress(model, chest: "#16262a", arms: "#16262a", legs: "#16262a", hair: "#d8d8c8", skin: "#a8b49a");
                    Wear(model, "#16262a", "RobeSkirt", "RobeCuffs", "Hood");
                    foreach (var hand in new[] { "LeftHand", "RightHand" })
                        model.Attach(hand, Effects.Spawn("FxOrb", null, Vector3.zero, 0.12f, Hex("#7fff4a")), model.RestPosition(hand) + new Vector3(0f, 0.08f, 0.05f));
                    var shard = Effects.Spawn("FxShard", parent, new Vector3(0f, shape.Height + 0.4f, 0f), 0.45f, Hex("#7fff4a"));
                    shard.gameObject.AddComponent<Spinner>();
                    shape.Height += 0.5f;
                    return Scaled(shape, model, 1.1f);
                }
                // ---------------------------------------------------------- Amberfall Highlands, levels 20-30
                case ForemanDisplay:
                    // Foreman Hadda Brask: a Korrin miner in leather with a lamp on her helmet, her braids under it.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    model.SetHidden("Beard", true);
                    model.SetHidden("BeardMetal", true);
                    Dress(model, chest: "#6a4a2a", arms: "#6a4a2a", legs: "#3a3024", hair: "#8a4a2a");
                    Wear(model, "#9a7a4a", "Apron");
                    Wear(model, "#b8763a", "MinerHelm");
                    return shape;
                case HuntmasterDisplay:
                    // Huntmaster Corwin Bale: hunting leathers the color of the amber woods, a cloak over them.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5a4a2a", arms: "#5a4a2a", legs: "#3a3224", hair: "#6a4a2a");
                    Wear(model, "#8a5a2a", "Jerkin", "BeltFlaps");
                    Wear(model, "#9a5a24", "Cloak");
                    return shape;
                case CoppergateSmithDisplay:
                    // Smith Dagna Copperhand: a Korrin smith in a scorched leather apron, sleeves rolled, her red hair tied up.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    model.SetHidden("Beard", true);
                    model.SetHidden("BeardMetal", true);
                    Dress(model, chest: "#4a3a2a", arms: "#d09a78", legs: "#3a2e22", hair: "#b8461e");
                    Wear(model, "#5a3a22", "Apron");
                    return shape;
                case CoppergateInnkeeperDisplay:
                    // Mabli Stout of the Copper Kettle: a Korrin in a green dress and a white apron.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    model.SetHidden("Beard", true);
                    model.SetHidden("BeardMetal", true);
                    Dress(model, chest: "#4a6a3a", arms: "#4a6a3a", legs: "#3a4a2a", hair: "#d8c89a");
                    Wear(model, "#e8e2d0", "Apron");
                    return shape;
                case OstlerDisplay:
                    // Ostler Bryn Halloway: a Korrin stable hand in a leather jerkin and a straw hat.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#6a4a2e", arms: "#6a4a2e", legs: "#3e3226", hair: "#8a5a2a");
                    Wear(model, "#7a5634", "Jerkin", "BeltFlaps");
                    Wear(model, "#c9a640", "StrawHat");
                    return shape;
                case HighlandTraderDisplay:
                    // Trader Ottis Varn: a long maroon coat for the road and a broad hat.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#6a2a24", arms: "#6a2a24", legs: "#3a3024", hair: "#4a3a2a");
                    Wear(model, "#7a3a2a", "Coat");
                    Wear(model, "#c9a640", "OilskinHat");
                    return shape;
                case AmberwatchCaptainDisplay:
                    // Captain Rhosyn Ashford: plate over Amberwatch's amber tabard, a red cloak.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5c616b", arms: "#5c616b", legs: "#3a3a3a", hair: "#2a1a12");
                    Wear(model, "#8a96a0", "Breastplate", "Pauldrons", "Gauntlets");
                    Wear(model, "#c08a2a", "Tabard");
                    Wear(model, "#8a2a22", "Cloak");
                    return shape;
                case LorekeeperDisplay:
                    // Lorekeeper Anselm Hart: an old scholar in a slate-blue robe with an amber sash.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#4a5a6a", arms: "#4a5a6a", legs: "#3a4a5a", hair: "#e0e0d8", waist: "#c08a2a");
                    Wear(model, "#4a5a6a", "RobeSkirt", "RobeCuffs");
                    Wear(model, "#c08a2a", "Sash");
                    return shape;
                case AmberwatchQuartermasterDisplay:
                    // Quartermaster Ivo Brandt: a Korrin in a soldier's brown with a ledger-keeper's apron.
                    shape = Humanoid(parent, "Korrin", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#5a4a3a", arms: "#5a4a3a", legs: "#3a3428", hair: "#5a3a22");
                    Wear(model, "#a88a62", "Apron");
                    return shape;
                case AmberwatchCookDisplay:
                    // Hetta Lark, Amberwatch's cook: shirtsleeves and a white apron by the mess fire.
                    shape = Humanoid(parent, "BrightvaleHuman", out model);
                    if (model == null) return shape;
                    Dress(model, chest: "#7a5a3a", arms: "#e0b896", legs: "#4a3a2a", hair: "#a05a2a");
                    Wear(model, "#e8e2d0", "Apron");
                    return shape;
                case AmberwoodBoarDisplay:
                case RustbristleDisplay:
                {
                    // The boars of the Amber Woods in russet and amber; Old Rustbristle rust-red and the size of an ore cart.
                    bool old = displayId == RustbristleDisplay;
                    shape = Scaled(Creature(parent, displayId, "Boar", 0.7f, walkSpeed: 1.1f, runSpeed: 3.8f, out model), model, old ? 2.0f : 1.1f);
                    if (model == null) return shape;
                    model.Tint("Fur", Hex(old ? "#8a3a1e" : "#8a5a2a"));
                    model.Tint("FurLight", Hex(old ? "#c06a3a" : "#c08a4a"));
                    model.Tint("Dark", Hex(old ? "#2a160e" : "#3a2416"));
                    return shape;
                }
                case CragBearDisplay:
                    // Crag bears, come down from the crags: slate gray with pale muzzles.
                    shape = Scaled(Creature(parent, displayId, "Bear", 1.0f, walkSpeed: 1.4f, runSpeed: 4.5f, out model), model, 1.15f);
                    if (model == null) return shape;
                    model.Tint("Fur", Hex("#4a4a50"));
                    model.Tint("FurLight", Hex("#8a8a8e"));
                    model.Tint("Dark", Hex("#202024"));
                    return shape;
                case CopperbackCrawlerDisplay:
                case BroodmotherDisplay:
                {
                    // The crawlers of Copperdeep: copper backs gone green with verdigris, eyes like lamps; the Broodmother huge.
                    bool mother = displayId == BroodmotherDisplay;
                    shape = Scaled(Creature(parent, displayId, "Spider", 0.8f, walkSpeed: 1.2f, runSpeed: 3.5f, out model), model, mother ? 2.4f : 1.35f);
                    if (model == null) return shape;
                    model.Tint("Chitin", Hex("#6a3a1e"));
                    model.Tint("ChitinLight", Hex("#c8743a"));
                    model.Tint("Marking", Hex("#5aa58a"));
                    model.Tint("EyesGlow", Hex("#ffb060"));
                    return shape;
                }
                case SplitrockRaiderDisplay:
                case SplitrockShamanDisplay:
                case GrukkaDisplay:
                case IronguardDisplay:
                case KraggDisplay:
                {
                    // The Splitrock orcs: gray-green skin, fur and spiked pads; shamans in bone hoods with lightning in a hand; the
                    // Ironguard in plate; Grukka and Kragg in horned helms, Kragg twice a man's height.
                    bool shaman = displayId == SplitrockShamanDisplay, guard = displayId == IronguardDisplay;
                    bool grukka = displayId == GrukkaDisplay, kragg = displayId == KraggDisplay;
                    shape = ArmsOut(Humanoid(parent, "BrightvaleHuman", out model), model, 14f);
                    if (model == null) return shape;
                    string skin = kragg ? "#4a5a44" : "#5e6e52";
                    Dress(model, chest: "#4a3a2a", arms: skin, legs: "#3a2e22", hair: "#1a1a14", skin: skin, hands: skin, feet: "#2a2018");
                    if (shaman)
                    {
                        Wear(model, "#4a3a2a", "Rags");
                        Wear(model, "#d8d0b8", "BoneHood");
                        model.Attach("LeftHand", Effects.Spawn("FxOrb", null, Vector3.zero, 0.11f, Hex("#9ad0ff")), model.RestPosition("LeftHand") + new Vector3(0f, 0.08f, 0.05f));
                    }
                    else if (guard || kragg)
                    {
                        Wear(model, "#4a4a4e", "Breastplate", "Gauntlets", "Greaves");
                        Wear(model, "#4a4146", "SpikedPauldrons");
                        Wear(model, "#4a4a4e", kragg ? "HornedHelm" : "Helm");
                        if (kragg) Wear(model, "#2a2018", "FurMantle");
                    }
                    else
                    {
                        Wear(model, "#5a4a3a", "Harness");
                        Wear(model, "#4a4146", "SpikedPauldrons");
                        if (grukka) Wear(model, "#5a5048", "HornedHelm");
                    }
                    shape.Radius = kragg ? 0.9f : grukka ? 0.75f : 0.6f;
                    return Scaled(shape, model, kragg ? 1.9f : grukka ? 1.5f : guard ? 1.3f : shaman ? 1.15f : 1.2f);
                }
                case SlateboundDisplay:
                case ColossusDisplay:
                case DeepstoneGolemDisplay:
                {
                    // The mountain's stone, awake: the shardling's body of slate with copper burning in its cracks; the deepstone
                    // darker and larger; the Colossus three times their size.
                    bool colossus = displayId == ColossusDisplay, deep = displayId == DeepstoneGolemDisplay;
                    shape = Scaled(Creature(parent, displayId, "Shardling", 0.7f, walkSpeed: 1.5f, runSpeed: 4f, out model), model,
                        colossus ? 3.0f : deep ? 1.7f : 1.3f);
                    if (model == null) return shape;
                    model.Tint("StoneDark", Hex(deep ? "#24262c" : "#3a3d44"));
                    model.Tint("Stone", Hex(deep ? "#3e4148" : "#5e626a"));
                    // A glow's tint is its light as it is (no gamma), so it shows far paler than its hex: #d0581a came out
                    // peach (243, 166, 98). These show as copper, about (205, 92, 26) and the Colossus' (228, 108, 30).
                    model.Tint("CrystalGlow", Hex(colossus ? "#b42303" : "#8e1902"));
                    model.Tint("CoreGlow", Hex("#e84707"));
                    return shape;
                }
                default:
                    return Placeholder(parent, displayId);
            }
        }

        /// <summary>Gear pieces in one color (GearVisuals.Wear).</summary>
        private static void Wear(DisplayModel model, string color, params string[] pieces)
        {
            foreach (var piece in pieces) GearVisuals.Wear(model, piece, Hex(color));
        }

        /// <summary>Recolors the gear regions of a humanoid (null keeps the model's color).</summary>
        private static void Dress(DisplayModel model, string chest = null, string arms = null, string legs = null, string hair = null,
            string waist = null, string skin = null, string hands = null, string feet = null)
        {
            if (chest != null) model.Tint("Chest", Hex(chest));
            if (arms != null) model.Tint("Arms", Hex(arms));
            if (legs != null) model.Tint("Legs", Hex(legs));
            if (hair != null) model.Tint("Hair", Hex(hair));
            if (waist != null) model.Tint("Waist", Hex(waist));
            if (skin != null) model.Tint("Skin", Hex(skin));
            if (hands != null) model.Tint("Hands", Hex(hands));
            if (feet != null) model.Tint("Feet", Hex(feet));
        }

        /// <summary>Holds a humanoid's arms this many degrees out from its sides (DisplayModel.ArmsOut).</summary>
        private static DisplayShape ArmsOut(DisplayShape shape, DisplayModel model, float degrees)
        {
            if (model != null) model.ArmsOut = degrees;
            return shape;
        }

        /// <summary>Scales a model (after its attachments are placed); bigger strides play slower.</summary>
        private static DisplayShape Scaled(DisplayShape shape, DisplayModel model, float scale)
        {
            if (model == null) return shape;
            model.Root.localScale *= scale;
            model.Height *= scale;
            model.WalkSpeed *= scale;
            model.RunSpeed *= scale;
            shape.Height *= scale;
            shape.Radius *= scale;
            return shape;
        }

        /// <summary>A humanoid race with the shared humanoid clips (a placeholder if the art is missing).</summary>
        private static DisplayShape Humanoid(Transform parent, string modelName, out DisplayModel model)
        {
            model = Instantiate(parent, modelName, HumanoidClips, humanoid: true);
            if (model == null) return Placeholder(parent, PlayerDisplay);
            model.Clips = HumanoidClipSet(out bool motionRun);
            if (motionRun) model.RunSpeed = MotionRunSpeed;
            return new DisplayShape { Height = model.Height, Radius = 0.45f, Hands = model.MainHandGrip != null };
        }

        /// <summary>The scripted humanoid clips, each replaced by its motion-captured one where there is one.</summary>
        private static IReadOnlyDictionary<string, AnimationClip> HumanoidClipSet(out bool motionRun)
        {
            var catalog = ArtCatalog.Instance;
            var motions = catalog.GetClips(HumanoidMotions);
            motionRun = motions.ContainsKey("Run");
            if (_humanoidClips != null) return _humanoidClips;
            var clips = new Dictionary<string, AnimationClip>();
            foreach (var pair in catalog.GetClips(HumanoidClips)) clips[pair.Key] = pair.Value;
            foreach (var pair in motions) clips[pair.Key] = pair.Value;
            return _humanoidClips = clips;
        }

        /// <summary>A humanoid clip set with these clips from the scripted ones (<see cref="HumanoidClips"/>).</summary>
        private static IReadOnlyDictionary<string, AnimationClip> WithScriptedClips(IReadOnlyDictionary<string, AnimationClip> clips, params string[] names)
        {
            var scripted = ArtCatalog.Instance.GetClips(HumanoidClips);
            var mixed = new Dictionary<string, AnimationClip>();
            foreach (var pair in clips) mixed[pair.Key] = pair.Value;
            foreach (var name in names)
                if (scripted.TryGetValue(name, out var clip)) mixed[name] = clip;
            return mixed;
        }

        /// <summary>A creature model with its own clips (a placeholder if the art is missing).</summary>
        private static DisplayShape Creature(Transform parent, uint displayId, string modelName, float radius, float walkSpeed, float runSpeed, out DisplayModel model)
        {
            model = Instantiate(parent, modelName, modelName, humanoid: false);
            if (model == null) return Placeholder(parent, displayId);
            model.WalkSpeed = walkSpeed;
            model.RunSpeed = runSpeed;
            return new DisplayShape { Height = model.Height, Radius = radius };
        }

        private static DisplayModel Instantiate(Transform parent, string modelName, string clipSet, bool humanoid)
        {
            var catalog = ArtCatalog.Instance;
            var prefab = catalog != null ? catalog.GetModel(modelName) : null;
            if (prefab == null) return null;
            var root = Object.Instantiate(prefab, parent, false).transform;
            root.name = modelName;
            var model = new DisplayModel
            {
                Root = root,
                Animator = root.GetComponent<Animator>(),
                Clips = catalog.GetClips(clipSet),
                Humanoid = humanoid,
            };
            if (model.Animator != null) model.Animator.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
            model.CaptureRestPose();
            if (humanoid)
            {
                model.RightHand = model.Bone("RightHand");
                model.RightLowerArm = model.Bone("RightLowerArm");
                model.LeftUpperArm = model.Bone("LeftUpperArm");
                model.RightUpperArm = model.Bone("RightUpperArm");
                if (model.RightHand != null) model.RightHandRest = model.RightHand.localRotation;
                model.FindFingers();
            }
            var renderers = root.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
            {
                float top = r.bounds.max.y - root.position.y;
                if (r is SkinnedMeshRenderer skinned)
                {
                    // The bounds come from the rest pose; lying dead, swinging arms or a cloak reach further.
                    var bounds = skinned.localBounds;
                    bounds.Expand(1f);
                    skinned.localBounds = bounds;
                }
                if (DisplayModel.IsPiece(r))
                {
                    model.AddPiece(r, top);
                    continue;
                }
                if (r is SkinnedMeshRenderer) model.AddBodyPart(r);
                model.Height = Mathf.Max(model.Height, top);
            }
            model.SetUpLods(renderers);
            model.FindCloak();
            // Grips in the rest pose: a weapon's +Y points forward, its +X up (blade edge up).
            model.MainHandGrip = model.Bone("MainHandGrip");
            model.OffHandGrip = model.Bone("OffHandGrip");
            var toModel = Quaternion.Inverse(parent.rotation);
            if (model.MainHandGrip != null)
                model.MainHandOffset = Quaternion.Inverse(toModel * model.MainHandGrip.rotation) * Quaternion.LookRotation(Vector3.right, Vector3.forward);
            if (model.OffHandGrip != null)
                model.OffHandOffset = Quaternion.Inverse(toModel * model.OffHandGrip.rotation) * Quaternion.LookRotation(Vector3.down, Vector3.forward);
            return model;
        }

        /// <summary>Primitive art for displays without a model yet.</summary>
        private static DisplayShape Placeholder(Transform parent, uint displayId)
        {
            switch (displayId)
            {
                case WolfDisplay:
                {
                    var fur = new Color(0.4f, 0.4f, 0.45f);
                    var body = Part(PrimitiveType.Capsule, parent, new Vector3(0f, 0.75f, -0.1f), new Vector3(0.6f, 0.75f, 0.6f), fur);
                    body.localRotation = Quaternion.Euler(90f, 0f, 0f);
                    Part(PrimitiveType.Sphere, parent, new Vector3(0f, 1.0f, 0.75f), new Vector3(0.45f, 0.42f, 0.55f), fur * 0.9f);
                    Part(PrimitiveType.Cube, parent, new Vector3(0f, 0.92f, 1.05f), new Vector3(0.2f, 0.16f, 0.3f), fur * 0.7f);
                    Part(PrimitiveType.Cube, parent, new Vector3(-0.13f, 1.25f, 0.7f), new Vector3(0.08f, 0.18f, 0.06f), fur * 0.7f);
                    Part(PrimitiveType.Cube, parent, new Vector3(0.13f, 1.25f, 0.7f), new Vector3(0.08f, 0.18f, 0.06f), fur * 0.7f);
                    var tail = Part(PrimitiveType.Cylinder, parent, new Vector3(0f, 0.85f, -0.95f), new Vector3(0.1f, 0.3f, 0.1f), fur * 0.8f);
                    tail.localRotation = Quaternion.Euler(-60f, 0f, 0f);
                    foreach (var x in new[] { -0.2f, 0.2f })
                        foreach (var z in new[] { -0.45f, 0.35f })
                            Part(PrimitiveType.Cylinder, parent, new Vector3(x, 0.25f, z), new Vector3(0.12f, 0.25f, 0.12f), fur * 0.75f);
                    return new DisplayShape { Height = 1.3f, Radius = 0.8f };
                }
                case DummyDisplay:
                {
                    var wood = new Color(0.45f, 0.31f, 0.18f);
                    Part(PrimitiveType.Cylinder, parent, new Vector3(0f, 0.05f, 0f), new Vector3(0.9f, 0.05f, 0.9f), wood * 0.8f);
                    Part(PrimitiveType.Cylinder, parent, new Vector3(0f, 1.0f, 0f), new Vector3(0.16f, 1.0f, 0.16f), wood);
                    Part(PrimitiveType.Cube, parent, new Vector3(0f, 1.45f, 0f), new Vector3(1.3f, 0.12f, 0.12f), wood);
                    Part(PrimitiveType.Capsule, parent, new Vector3(0f, 1.35f, 0f), new Vector3(0.6f, 0.45f, 0.45f), new Color(0.82f, 0.72f, 0.42f));
                    Part(PrimitiveType.Sphere, parent, new Vector3(0f, 2.0f, 0f), Vector3.one * 0.45f, new Color(0.86f, 0.78f, 0.5f));
                    return new DisplayShape { Height = 2.2f, Radius = 0.55f };
                }
                default:
                    // The Phase 1 capsule with a "nose" that shows the facing.
                    Part(PrimitiveType.Capsule, parent, new Vector3(0f, 1f, 0f), new Vector3(0.8f, 1f, 0.8f), Color.gray);
                    Part(PrimitiveType.Cube, parent, new Vector3(0f, 1.55f, 0.38f), new Vector3(0.25f, 0.15f, 0.3f), Color.gray * 0.5f);
                    return new DisplayShape { Height = 2.0f, Radius = 0.45f, Hands = true };
            }
        }

        public static Transform Part(PrimitiveType type, Transform parent, Vector3 position, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = LitMaterial(color);
            return go.transform;
        }

        /// <summary>A self-lit part (crystals, projectiles): stays bright in shadow.</summary>
        public static Transform Glow(Transform parent, Vector3 position, Vector3 scale, Color color, PrimitiveType type = PrimitiveType.Cube)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<Renderer>();
            renderer.sharedMaterial = GlowMaterial(color);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go.transform;
        }

        public static Material LitMaterial(Color color)
        {
            // A URP material from Resources/ is guaranteed to be in player builds; the primitives'
            // built-in default material is not URP-compatible there.
            if (_litTemplate == null) _litTemplate = Resources.Load<Material>("EntityPlaceholder");
            if (!LitMaterials.TryGetValue(color, out var material))
            {
                material = new Material(_litTemplate) { color = color };
                LitMaterials.Add(color, material);
            }
            return material;
        }

        public static Material GlowMaterial(Color color)
        {
            if (_unlitTemplate == null) _unlitTemplate = Resources.Load<Material>("Unlit");
            if (!GlowMaterials.TryGetValue(color, out var material))
            {
                material = new Material(_unlitTemplate != null ? _unlitTemplate : LitMaterial(color)) { color = color };
                GlowMaterials.Add(color, material);
            }
            return material;
        }
    }

    /// <summary>Colors per spell school: icons, projectiles, cast glows.</summary>
    public static class SchoolColors
    {
        public static Color Get(SpellSchool school)
        {
            switch (school)
            {
                case SpellSchool.Arcane: return new Color(0.72f, 0.45f, 1f);
                case SpellSchool.Fire: return new Color(1f, 0.5f, 0.15f);
                case SpellSchool.Frost: return new Color(0.45f, 0.8f, 1f);
                case SpellSchool.Nature: return new Color(0.4f, 0.88f, 0.35f);
                case SpellSchool.Holy: return new Color(1f, 0.9f, 0.45f);
                case SpellSchool.Shadow: return new Color(0.55f, 0.3f, 0.7f);
                default: return new Color(0.8f, 0.72f, 0.6f);
            }
        }
    }

    /// <summary>Slowly turns floating crystals.</summary>
    public sealed class Spinner : MonoBehaviour
    {
        private void Update()
        {
            transform.Rotate(0f, 90f * Time.deltaTime, 0f, Space.World);
            var p = transform.localPosition;
            p.y += Mathf.Sin(Time.time * 2f) * 0.002f;
            transform.localPosition = p;
        }
    }
}
