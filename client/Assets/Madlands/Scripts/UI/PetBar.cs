using System;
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
    /// The companion's frame and bar (docs/Warlock, Art/UI/Pet_Control_Bar.png as direction). The frame, under the player
    /// frame: its portrait (the icon of the spell that summoned it), level, name, health and power. The bar, above the
    /// action bar: the orders Attack, Follow, Stay and Defend, the reactions Passive, Defensive and Aggressive, its
    /// abilities (click: use on your target; right-click: autocast on or off) and Dismiss, as small buttons named by their
    /// tooltips. Both can be moved and resized in the interface editor (ids "pet" and "petbar"). Everything shown comes from
    /// <see cref="GameClient.Pet"/> and the companion's own unit; the bar only sends pet commands, and the server decides.
    /// </summary>
    public sealed class PetBar
    {
        private enum Glyph { Attack, Follow, Stay, Defend, Passive, Defensive, Aggressive, Dismiss }

        private sealed class CommandButton
        {
            public PetAction Action;
            public GameAction Key;
            public VisualElement Root;
            public Label KeyLabel;
        }

        private sealed class AbilityButton
        {
            public uint SpellId;
            public VisualElement Root;
            public VisualElement Icon;
            public Label Cooldown;
        }

        private static readonly Color Teal = new Color(0.36f, 0.93f, 0.82f);

        private readonly Func<GameClient> _client;
        private readonly Action<string, string, VisualElement> _showTooltip;
        private readonly Action<uint, VisualElement> _showSpellTooltip;
        private readonly Action _hideTooltip;
        private readonly Action<string> _showError;
        private readonly VisualElement _frame, _bar, _portrait, _abilities, _power, _healthFill, _powerFill;
        private readonly Label _name, _level, _healthText, _powerText;
        private readonly List<CommandButton> _commands = new List<CommandButton>();
        private readonly List<AbilityButton> _abilityButtons = new List<AbilityButton>();
        private uint _portraitSpell = uint.MaxValue;
        private string _abilityKey = "";

        public PetBar(VisualElement parent, Func<GameClient> client, Action<string, string, VisualElement> showTooltip,
            Action<uint, VisualElement> showSpellTooltip, Action hideTooltip, Action<string> showError)
        {
            _client = client;
            _showTooltip = showTooltip;
            _showSpellTooltip = showSpellTooltip;
            _hideTooltip = hideTooltip;
            _showError = showError;

            _frame = Box("pet-frame hidden");
            _frame.name = "pet-frame";
            parent.Add(_frame);
            _portrait = Box("pet-portrait");
            _frame.Add(_portrait);
            _level = new Label { pickingMode = PickingMode.Ignore };
            _level.AddToClassList("pet-level");
            _portrait.Add(_level);

            var info = Box("pet-info");
            _frame.Add(info);
            _name = new Label { pickingMode = PickingMode.Ignore };
            _name.AddToClassList("pet-name");
            info.Add(_name);
            info.Add(Bar("health", out _healthFill, out _healthText));
            _power = Bar("power", out _powerFill, out _powerText);
            info.Add(_power);

            _bar = Box("pet-bar hidden");
            _bar.name = "pet-bar";
            parent.Add(_bar);
            AddCommand(_bar, PetAction.Attack, Glyph.Attack, "pet.attack", "pet.attackHint", GameAction.PetAttack);
            AddCommand(_bar, PetAction.Follow, Glyph.Follow, "pet.follow", "pet.followHint", GameAction.PetFollow);
            AddCommand(_bar, PetAction.Stay, Glyph.Stay, "pet.stay", "pet.stayHint", GameAction.PetStay);
            AddCommand(_bar, PetAction.Defend, Glyph.Defend, "pet.defend", "pet.defendHint", GameAction.PetDefend);
            _bar.Add(Box("pet-separator"));
            AddCommand(_bar, PetAction.Passive, Glyph.Passive, "pet.passive", "pet.passiveHint", GameAction.PetPassive);
            AddCommand(_bar, PetAction.Defensive, Glyph.Defensive, "pet.defensive", "pet.defensiveHint", GameAction.PetDefensive);
            AddCommand(_bar, PetAction.Aggressive, Glyph.Aggressive, "pet.aggressive", "pet.aggressiveHint", GameAction.PetAggressive);
            _bar.Add(Box("pet-separator"));
            _abilities = Box("pet-abilities");
            _bar.Add(_abilities);
            _bar.Add(Box("pet-separator"));
            AddCommand(_bar, PetAction.Dismiss, Glyph.Dismiss, "pet.dismiss", "pet.dismissHint", GameAction.PetDismiss);
            RelabelKeys();
        }

        public bool Visible => !_bar.ClassListContains("hidden");

        /// <summary>The companion's unit frame (portrait, name, bars).</summary>
        public VisualElement FrameElement => _frame;

        /// <summary>The order, reaction and ability buttons.</summary>
        public VisualElement BarElement => _bar;

        /// <summary>Key labels follow the bindings.</summary>
        public void RelabelKeys()
        {
            foreach (var c in _commands) c.KeyLabel.text = KeyBindings.ShortcutText(c.Key);
            for (int i = 0; i < _abilityButtons.Count; i++)
                _abilityButtons[i].Root.Q<Label>(className: "pet-key").text = KeyBindings.ShortcutText(GameAction.PetAbility1 + i);
        }

        public void Update(double nowMs)
        {
            var client = _client();
            var pet = client.Pet;
            bool shown = pet.HasPet && client.TryGetUnit(pet.Pet, out var unit) && !unit.Values.IsDead;
            // The bar can vanish under the pointer (the companion died): drop a tooltip it showed.
            if (!shown && Visible) _hideTooltip();
            _frame.EnableInClassList("hidden", !shown);
            _bar.EnableInClassList("hidden", !shown);
            if (!shown) return;
            client.TryGetUnit(pet.Pet, out unit);
            var v = unit.Values;

            client.World.TryGet(pet.Pet, out var entity);
            _name.text = entity != null ? entity.Name : "";
            _level.text = v.Level.ToString(CultureInfo.InvariantCulture);
            if (_portraitSpell != pet.SummonSpellId)
            {
                _portraitSpell = pet.SummonSpellId;
                _portrait.Q(className: "icon")?.RemoveFromHierarchy();
                if (client.Data.TryGetSpell(pet.SummonSpellId, out var summon))
                {
                    var icon = SpellIcons.Create(summon);
                    icon.AddToClassList("pet-portrait-icon");
                    _portrait.Insert(0, icon);
                }
            }
            _healthFill.style.width = Length.Percent(v.HealthFraction * 100f);
            _healthText.text = v.Health + " / " + v.MaxHealth;
            bool power = v.MaxPower > 0;
            _power.EnableInClassList("hidden", !power);
            if (power)
            {
                _powerFill.style.width = Length.Percent(v.PowerFraction * 100f);
                _powerText.text = v.Power + " / " + v.MaxPower;
            }
            _portrait.EnableInClassList("combat", v.Has(UnitFlags.InCombat));

            foreach (var c in _commands)
            {
                bool selected = c.Action switch
                {
                    PetAction.Attack => !v.Target.IsEmpty,
                    PetAction.Follow => pet.Order == PetOrder.Follow,
                    PetAction.Stay => pet.Order == PetOrder.Stay,
                    PetAction.Defend => pet.Order == PetOrder.Defend,
                    PetAction.Passive => pet.Reaction == PetReaction.Passive,
                    PetAction.Defensive => pet.Reaction == PetReaction.Defensive,
                    PetAction.Aggressive => pet.Reaction == PetReaction.Aggressive,
                    _ => false,
                };
                c.Root.EnableInClassList("selected", selected);
            }
            UpdateAbilities(client);
        }

        /// <summary>Pet bar keys (bound in Settings; Attack and Follow have defaults).</summary>
        public void HandleKeys()
        {
            if (!Visible) return;
            foreach (var c in _commands)
                if (KeyBindings.WasPressed(c.Key)) Command(c.Action);
            for (int i = 0; i < _abilityButtons.Count; i++)
                if (KeyBindings.WasPressed(GameAction.PetAbility1 + i)) UseAbility(_abilityButtons[i].SpellId);
        }

        private void UpdateAbilities(GameClient client)
        {
            string key = string.Join(",", client.Pet.Abilities.ConvertAll(a => a.SpellId.ToString(CultureInfo.InvariantCulture)));
            if (key != _abilityKey) RebuildAbilities(client, key);
            for (int i = 0; i < _abilityButtons.Count && i < client.Pet.Abilities.Count; i++)
            {
                var b = _abilityButtons[i];
                var state = client.Pet.Abilities[i];
                b.Root.EnableInClassList("autocast", state.Autocast);
                bool cooling = client.TryGetPetCooldown(b.SpellId, out double remaining);
                b.Root.EnableInClassList("cooldown", cooling);
                b.Cooldown.text = cooling ? Mathf.CeilToInt((float)(remaining / 1000.0)).ToString(CultureInfo.InvariantCulture) : "";
            }
        }

        private void RebuildAbilities(GameClient client, string key)
        {
            _abilityKey = key;
            _abilities.Clear();
            _abilityButtons.Clear();
            foreach (var ability in client.Pet.Abilities)
            {
                uint spellId = ability.SpellId;
                client.Data.TryGetSpell(spellId, out var spell);
                var root = new VisualElement();
                root.AddToClassList("pet-button");
                root.AddToClassList("pet-ability");
                var frame = Box("pet-ability-icon");
                root.Add(frame);
                var icon = SpellIcons.Create(spell);
                frame.Add(icon);
                var cooldown = new Label { pickingMode = PickingMode.Ignore };
                cooldown.AddToClassList("pet-cooldown");
                frame.Add(cooldown);
                var keyLabel = new Label(KeyBindings.ShortcutText(GameAction.PetAbility1 + _abilityButtons.Count)) { pickingMode = PickingMode.Ignore };
                keyLabel.AddToClassList("pet-key");
                root.Add(keyLabel);
                root.RegisterCallback<PointerUpEvent>(e =>
                {
                    if (e.button == 0) UseAbility(spellId);
                    else if (e.button == 1) _client().SendPetCommand(PetAction.ToggleAutocast, default, spellId);
                });
                root.RegisterCallback<PointerEnterEvent>(_ => _showSpellTooltip(spellId, root));
                root.RegisterCallback<PointerLeaveEvent>(_ => _hideTooltip());
                _abilities.Add(root);
                _abilityButtons.Add(new AbilityButton { SpellId = spellId, Root = root, Icon = icon, Cooldown = cooldown });
            }
            _abilities.EnableInClassList("hidden", _abilityButtons.Count == 0);
        }

        private void UseAbility(uint spellId)
        {
            var client = _client();
            if (client.TryGetPetCooldown(spellId, out _)) return;
            client.SendPetCommand(PetAction.Cast, client.Target, spellId);
        }

        private void Command(PetAction action)
        {
            var client = _client();
            if (action == PetAction.Attack)
            {
                if (client.Target.IsEmpty || !client.CanAttack(client.Target))
                {
                    _showError(Loc.T("pet.needTarget"));
                    return;
                }
                client.SendPetCommand(PetAction.Attack, client.Target);
                return;
            }
            client.SendPetCommand(action);
        }

        private void AddCommand(VisualElement parent, PetAction action, Glyph glyph, string nameKey, string hintKey, GameAction key)
        {
            var root = new VisualElement();
            root.AddToClassList("pet-button");
            root.AddToClassList("pet-command");
            var frame = Box("pet-glyph-frame");
            root.Add(frame);
            frame.Add(MakeGlyph(glyph));
            var keyLabel = new Label { pickingMode = PickingMode.Ignore };
            keyLabel.AddToClassList("pet-key");
            root.Add(keyLabel);
            root.RegisterCallback<PointerUpEvent>(e =>
            {
                if (e.button == 0) Command(action);
            });
            root.RegisterCallback<PointerEnterEvent>(_ => _showTooltip(Loc.T(nameKey), Loc.T(hintKey), root));
            root.RegisterCallback<PointerLeaveEvent>(_ => _hideTooltip());
            parent.Add(root);
            _commands.Add(new CommandButton { Action = action, Key = key, Root = root, KeyLabel = keyLabel });
        }

        private static VisualElement Box(string classes)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            foreach (var c in classes.Split(' ')) e.AddToClassList(c);
            return e;
        }

        private static VisualElement Bar(string kind, out VisualElement fill, out Label text)
        {
            var bar = Box("bar " + kind);
            fill = Box("bar-fill");
            bar.Add(fill);
            text = new Label { pickingMode = PickingMode.Ignore };
            text.AddToClassList("bar-text");
            bar.Add(text);
            return bar;
        }

        // ------------------------------------------------------------------ glyphs

        private static VisualElement MakeGlyph(Glyph glyph)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("pet-glyph");
            e.generateVisualContent += ctx => Draw(ctx.painter2D, glyph, e.contentRect.size);
            return e;
        }

        private static void Draw(Painter2D p, Glyph glyph, Vector2 size)
        {
            float s = Mathf.Min(size.x, size.y);
            if (s <= 0f) return;
            p.strokeColor = Teal;
            p.fillColor = Teal;
            p.lineWidth = Mathf.Max(1.5f, s * 0.09f);
            p.lineCap = LineCap.Round;
            p.lineJoin = LineJoin.Round;
            Vector2 P(float x, float y) => new Vector2(x * s, y * s);
            void Line(float x0, float y0, float x1, float y1)
            {
                p.BeginPath();
                p.MoveTo(P(x0, y0));
                p.LineTo(P(x1, y1));
                p.Stroke();
            }
            void Shield(float inset)
            {
                p.BeginPath();
                p.MoveTo(P(0.5f, 0.1f + inset));
                p.LineTo(P(0.84f - inset, 0.22f + inset));
                p.LineTo(P(0.8f - inset, 0.55f));
                p.LineTo(P(0.5f, 0.9f - inset));
                p.LineTo(P(0.2f + inset, 0.55f));
                p.LineTo(P(0.16f + inset, 0.22f + inset));
                p.ClosePath();
                p.Stroke();
            }
            switch (glyph)
            {
                case Glyph.Attack:
                    // Crossed blades with their guards.
                    Line(0.2f, 0.2f, 0.78f, 0.78f);
                    Line(0.8f, 0.2f, 0.22f, 0.78f);
                    Line(0.58f, 0.78f, 0.78f, 0.58f);
                    Line(0.42f, 0.78f, 0.22f, 0.58f);
                    break;
                case Glyph.Follow:
                    // Footsteps forward: two chevrons.
                    Line(0.2f, 0.25f, 0.45f, 0.5f);
                    Line(0.45f, 0.5f, 0.2f, 0.75f);
                    Line(0.5f, 0.25f, 0.75f, 0.5f);
                    Line(0.75f, 0.5f, 0.5f, 0.75f);
                    break;
                case Glyph.Stay:
                    // A raised hand: palm and four fingers.
                    p.BeginPath();
                    p.MoveTo(P(0.3f, 0.55f));
                    p.LineTo(P(0.3f, 0.85f));
                    p.LineTo(P(0.72f, 0.85f));
                    p.LineTo(P(0.72f, 0.55f));
                    p.Stroke();
                    float[] fingers = { 0.33f, 0.45f, 0.57f, 0.69f }, tips = { 0.22f, 0.15f, 0.15f, 0.22f };
                    for (int i = 0; i < fingers.Length; i++) Line(fingers[i], 0.55f, fingers[i], tips[i]);
                    break;
                case Glyph.Defend:
                    Shield(0f);
                    break;
                case Glyph.Passive:
                    // A leaf.
                    p.BeginPath();
                    p.MoveTo(P(0.5f, 0.12f));
                    p.BezierCurveTo(P(0.88f, 0.35f), P(0.8f, 0.75f), P(0.5f, 0.88f));
                    p.BezierCurveTo(P(0.2f, 0.75f), P(0.12f, 0.35f), P(0.5f, 0.12f));
                    p.Stroke();
                    Line(0.5f, 0.25f, 0.5f, 0.88f);
                    break;
                case Glyph.Defensive:
                    Shield(0f);
                    Line(0.5f, 0.32f, 0.5f, 0.66f);
                    Line(0.34f, 0.48f, 0.66f, 0.48f);
                    break;
                case Glyph.Aggressive:
                    // Three claw slashes.
                    Line(0.28f, 0.82f, 0.48f, 0.18f);
                    Line(0.45f, 0.86f, 0.65f, 0.22f);
                    Line(0.62f, 0.9f, 0.82f, 0.26f);
                    break;
                case Glyph.Dismiss:
                    // A spiral back into the void.
                    p.BeginPath();
                    var c = P(0.5f, 0.5f);
                    for (int i = 0; i <= 40; i++)
                    {
                        float t = i / 40f;
                        float angle = t * Mathf.PI * 3.2f;
                        float r = (0.06f + 0.32f * t) * s;
                        var point = c + new Vector2(Mathf.Cos(angle) * r, Mathf.Sin(angle) * r);
                        if (i == 0) p.MoveTo(point);
                        else p.LineTo(point);
                    }
                    p.Stroke();
                    break;
            }
        }
    }
}
