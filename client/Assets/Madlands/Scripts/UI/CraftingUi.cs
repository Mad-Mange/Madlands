using System.Collections.Generic;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using Madlands.Shared.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// An NPC's station, like a smith's forge (ADR 0018): its recipes, each with what it makes and the materials it uses up,
    /// red where the bags hold too few. Clicking a recipe casts it with the NPC as the target; the server checks that the
    /// player stands at the station and holds the materials.
    /// </summary>
    public sealed class CraftingUi
    {
        /// <summary>Walking further away than this closes the window (the server checks the real range).</summary>
        private const float CloseDistance = GameConstants.InteractRange + 3f;

        private sealed class Row
        {
            public SpellInfo Recipe;
            public readonly List<Label> Reagents = new List<Label>();
        }

        private readonly GameClient _client;
        private readonly ItemTooltip _tooltip;
        private readonly InventoryUi _inventory;
        private readonly GameWindow _window;
        private readonly VisualElement _list;
        private readonly List<Row> _rows = new List<Row>();
        private EntityGuid _npc;
        private float _nextRefresh;

        public CraftingUi(VisualElement layer, GameClient client, ItemTooltip tooltip, InventoryUi inventory)
        {
            _client = client;
            _tooltip = tooltip;
            _inventory = inventory;
            _window = new GameWindow(layer, Loc.T("window.crafting"), "dialog");
            _list = new VisualElement { pickingMode = PickingMode.Ignore };
            _list.AddToClassList("vendor-grid");
            _window.Body.Add(_list);
            GameWindow.Text(_window.Body, Loc.T("crafting.hint"), "window-hint");
            _window.Closed += () =>
            {
                _npc = EntityGuid.Empty;
                _tooltip.Hide();
            };
        }

        public bool IsOpen => _window.IsOpen;

        public void Close() => _window.Close();

        public void Open(CraftingStation station)
        {
            _npc = station.Npc;
            _window.Title = _client.World.TryGet(station.Npc, out var npc) ? npc.Name : Loc.T("window.crafting");
            _list.Clear();
            _rows.Clear();
            foreach (var id in station.SpellIds)
            {
                if (!_client.Data.TryGetSpell(id, out var recipe) || !recipe.IsRecipe) continue;
                var item = _client.Data.GetItem(recipe.CreatesItem);
                if (item == null) continue;
                int count = Mathf.Max(1, recipe.CreatesCount);
                var element = new VisualElement { pickingMode = PickingMode.Position };
                element.AddToClassList("list-row");
                var view = new ItemSlotView(null, "small");
                view.Set(item, count);
                view.Root.pickingMode = PickingMode.Ignore;
                element.Add(view.Root);
                var column = new VisualElement { pickingMode = PickingMode.Ignore };
                column.style.flexGrow = 1;
                var name = GameWindow.Text(column, ItemTooltip.ItemName(item, count), "list-name");
                ItemIcons.SetQuality(name, item.Quality, text: true);
                var row = new Row { Recipe = recipe };
                foreach (var _ in recipe.Reagents) row.Reagents.Add(GameWindow.Text(column, "", "list-reagent"));
                element.Add(column);
                uint spellId = recipe.Id;
                element.RegisterCallback<ClickEvent>(_ => _client.CastSpell(spellId, _npc));
                element.RegisterCallback<PointerEnterEvent>(_ => _tooltip.Show(item, count, element, _client));
                element.RegisterCallback<PointerLeaveEvent>(_ => _tooltip.Hide());
                _list.Add(element);
                _rows.Add(row);
            }
            Refresh();
            _window.Open();
            _inventory.OpenBags();
        }

        /// <summary>Closes when the player walks away from the station; keeps the material counts up to date.</summary>
        public void Update()
        {
            if (!_window.IsOpen) return;
            if (!_client.TryGetPosition(_npc, out var p) || Vec3.Distance(p, _client.LocalMovement.Position) > CloseDistance)
            {
                Close();
                return;
            }
            if (Time.time >= _nextRefresh) Refresh();
        }

        private void Refresh()
        {
            _nextRefresh = Time.time + 0.25f;
            foreach (var row in _rows)
            {
                for (int i = 0; i < row.Reagents.Count && i < row.Recipe.Reagents.Count; i++)
                {
                    var reagent = row.Recipe.Reagents[i];
                    int have = _client.Inventory.Count(reagent.Item);
                    string name = _client.Data.TryGetItem(reagent.Item, out var item) ? item.Name : Loc.T("tip.unknownItem", reagent.Item);
                    row.Reagents[i].text = Mathf.Min(have, reagent.Count) + "/" + reagent.Count + "  " + name;
                    row.Reagents[i].EnableInClassList("missing", have < reagent.Count);
                }
            }
        }
    }
}
