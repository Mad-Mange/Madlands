using System.Collections.Generic;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// How units look under auras that change them (<see cref="SpellInfo.AuraDisplayId"/>, set in content): Crystal Prison
    /// (display 1) encases its prisoner in a see-through crystal of the spell school's color, crystals breaking out of the
    /// ground around it; it grows in when the aura comes and shatters when it goes. A display of 100 or more is a mount: the
    /// creature display the unit rides (<see cref="UnitView.SetMount"/>). Owned by <see cref="SpellEffects"/>.
    /// </summary>
    public sealed class AuraLooks
    {
        public const uint Crystal = 1;
        /// <summary>Displays from here on are mounts (creature displays).</summary>
        public const uint FirstMount = 100;

        private const float GrowSeconds = 0.25f;
        /// <summary>How opaque the crystal shell is: the prisoner shows through it.</summary>
        private const float ShellAlpha = 0.38f;

        private sealed class Look
        {
            /// <summary>The crystal; for a mount, the rider's view (it goes when the view does).</summary>
            public Transform Body;
            public UnitView Rider;
            public Transform Shell;
            public Color Color;
            public float Start;
            public float Height;
            public float Radius;
        }

        private readonly Dictionary<(EntityGuid Unit, uint Display), Look> _looks = new Dictionary<(EntityGuid, uint), Look>();
        /// <summary>Units whose auras changed, or whose view had not come yet: looked at again next frame.</summary>
        private readonly HashSet<EntityGuid> _dirty = new HashSet<EntityGuid>();
        private readonly List<EntityGuid> _work = new List<EntityGuid>();
        private readonly Dictionary<uint, SpellSchool> _wanted = new Dictionary<uint, SpellSchool>();
        private readonly List<(EntityGuid, uint)> _gone = new List<(EntityGuid, uint)>();

        public void MarkChanged(EntityGuid unit) => _dirty.Add(unit);

        public void Update(GameClient client, WorldView world)
        {
            if (client == null || world == null) return;
            // A look's body goes with its unit's view (a despawn, a map change): build it again if the aura is still there.
            foreach (var pair in _looks)
                if (pair.Value.Body == null) _dirty.Add(pair.Key.Unit);
            if (_dirty.Count > 0)
            {
                _work.Clear();
                _work.AddRange(_dirty);
                _dirty.Clear();
                foreach (var unit in _work) Refresh(client, world, unit);
            }

            float now = Time.time;
            foreach (var look in _looks.Values)
            {
                if (look.Body == null || look.Rider != null) continue;
                float grow = Mathf.Clamp01((now - look.Start) / GrowSeconds);
                look.Body.localScale = Vector3.one * Mathf.Lerp(0.55f, 1f, 1f - (1f - grow) * (1f - grow));
                // A slow shimmer, so the prison reads as crystal and not as a box of glass.
                var shell = Effects.Light(look.Color);
                shell.a = ShellAlpha + 0.06f * Mathf.Sin(now * 2.4f);
                Effects.SetColor(look.Shell, shell);
            }
        }

        public void Clear()
        {
            foreach (var look in _looks.Values) Take(look, shatter: false);
            _looks.Clear();
            _dirty.Clear();
        }

        private void Refresh(GameClient client, WorldView world, EntityGuid unit)
        {
            _wanted.Clear();
            if (client.TryGetUnit(unit, out var state) && !state.Values.IsDead)
                foreach (var aura in state.Auras)
                    if (client.Data.TryGetSpell(aura.SpellId, out var spell) && spell.AuraDisplayId != 0 && !_wanted.ContainsKey(spell.AuraDisplayId))
                        _wanted.Add(spell.AuraDisplayId, spell.School);

            _gone.Clear();
            foreach (var pair in _looks)
                if (pair.Key.Unit == unit && !_wanted.ContainsKey(pair.Key.Display)) _gone.Add(pair.Key);
            foreach (var key in _gone)
            {
                Take(_looks[key], shatter: true);
                _looks.Remove(key);
            }

            foreach (var want in _wanted)
            {
                if (_looks.TryGetValue((unit, want.Key), out var existing) && existing.Body != null) continue;
                // The aura can arrive before the unit's view (entering the world, a map still loading): try again next frame.
                if (!world.TryGetView(unit, out var view))
                {
                    _dirty.Add(unit);
                    continue;
                }
                var look = Build(view, want.Key, SchoolColors.Get(want.Value));
                if (look != null) _looks[(unit, want.Key)] = look;
            }
        }

        /// <summary>Takes a look away: gets a rider off its mount, or shatters (or just removes) a crystal.</summary>
        private static void Take(Look look, bool shatter)
        {
            if (look.Rider != null)
            {
                look.Rider.SetMount(0);
                return;
            }
            if (look.Body == null) return;
            if (shatter) Shatter(look);
            Object.Destroy(look.Body.gameObject);
        }

        private static Look Build(UnitView view, uint display, Color color)
        {
            if (display >= FirstMount)
            {
                view.SetMount(display);
                return new Look { Body = view.transform, Rider = view, Start = Time.time };
            }
            if (display != Crystal) return null;
            float height = Mathf.Max(1f, view.Shape.Height);
            float radius = Mathf.Max(0.35f, view.Shape.Radius);
            var body = new GameObject("CrystalPrison").transform;
            body.SetParent(view.transform, false);

            // The shell: one big cut crystal (FxShard: a six-sided prism with points, a meter long, 0.17 m round) standing
            // around the whole body. Its prism reaches from the feet to about the head, its point above.
            var shell = Effects.SpawnFading("FxShard", body, new Vector3(0f, height * 0.5f, 0f), 1f, color);
            float across = radius * 1.9f / 0.17f;
            shell.localScale = new Vector3(across, height * 1.7f, across);
            shell.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            // Solid crystals breaking out of the ground around it, leaning outward.
            for (int i = 0; i < 5; i++)
            {
                float angle = (i + Random.Range(0f, 0.5f)) * 360f / 5f;
                var outward = Quaternion.Euler(0f, angle, 0f);
                var spikes = Effects.Spawn("FxSpikes", body, outward * new Vector3(0f, -0.05f, radius * 1.45f), height * Random.Range(0.32f, 0.48f), color);
                spikes.localRotation = outward * Quaternion.Euler(Random.Range(10f, 22f), Random.Range(0f, 360f), 0f);
            }

            return new Look
            {
                Body = body, Shell = shell, Color = color, Start = Time.time, Height = height, Radius = radius,
            };
        }

        /// <summary>The crystal bursts into shards when the prisoner breaks free.</summary>
        private static void Shatter(Look look)
        {
            var burst = Effects.Particles("FxShard", null, look.Body.position + Vector3.up * look.Height * 0.5f, look.Color, 0.12f, 0.3f);
            var main = burst.main;
            main.duration = 0.1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6.5f);
            main.gravityModifier = 1.2f;
            var emission = burst.emission;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 30) });
            var shape = burst.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = look.Radius;
            burst.Play();
            Object.Destroy(burst.gameObject, 1.4f);
        }
    }
}
