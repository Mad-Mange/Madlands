using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Madlands.ClientCore;
using Madlands.Shared;
using Madlands.Shared.Game;
using UnityEngine;
using UnityEngine.UIElements;

namespace Madlands.Client
{
    /// <summary>
    /// Item icons use their icon ID, or the held model's picture, with initials for other items.
    /// Slots are framed in their quality color.
    /// </summary>
    public static class ItemIcons
    {
        private static readonly Dictionary<uint, string> HeldIcons = new Dictionary<uint, string>
        {
            { ItemVisuals.Shortsword, "ItemShortsword" }, { ItemVisuals.Staff, "ItemStaff" },
            { ItemVisuals.Cudgel, "ItemCudgel" }, { ItemVisuals.Hatchet, "ItemHatchet" },
            { ItemVisuals.Cutlass, "ItemCutlass" }, { ItemVisuals.Buckler, "ItemBuckler" },
            { ItemVisuals.CrystalRod, "ItemCrystalRod" }, { ItemVisuals.OrnateMace, "ItemOrnateMace" },
            { ItemVisuals.GreatAxe, "ItemGreatAxe" }, { ItemVisuals.Cleaver, "ItemCleaver" },
            { ItemVisuals.KnightShield, "ItemKnightShield" }, { ItemVisuals.WardenShield, "ItemWardenShield" },
        };

        public static string QualityName(ItemQuality quality) => quality.ToString().ToLowerInvariant();

        /// <summary>Border class (q-uncommon) for slots.</summary>
        public static string BorderClass(ItemQuality quality) => "q-" + QualityName(quality);

        /// <summary>Text color class (qt-uncommon) for names.</summary>
        public static string TextClass(ItemQuality quality) => "qt-" + QualityName(quality);

        public static readonly string[] BorderClasses = { "q-poor", "q-common", "q-uncommon", "q-rare", "q-epic" };
        public static readonly string[] TextClasses = { "qt-poor", "qt-common", "qt-uncommon", "qt-rare", "qt-epic" };

        public static void SetQuality(VisualElement element, ItemQuality? quality, bool text)
        {
            var classes = text ? TextClasses : BorderClasses;
            foreach (var c in classes) element.RemoveFromClassList(c);
            if (quality != null) element.AddToClassList(text ? TextClass(quality.Value) : BorderClass(quality.Value));
        }

        public static VisualElement Create(ItemInfo item)
        {
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("icon");
            var label = new Label { pickingMode = PickingMode.Ignore };
            label.AddToClassList("icon-letters");
            icon.Add(label);
            Apply(icon, item);
            return icon;
        }

        public static void Apply(VisualElement icon, ItemInfo item)
        {
            var label = icon.Q<Label>();
            Texture2D picture = null;
            var tint = Color.white;
            var catalog = ArtCatalog.Instance;
            if (item != null && catalog != null)
            {
                // Items without their own picture (art/blender/icons.py) fall back to the held model's, and armor
                // to a grey garment in the color it is worn in.
                picture = catalog.GetIcon("ItemIcon" + item.Icon);
                if (picture == null && HeldIcons.TryGetValue(item.DisplayId, out var name)) picture = catalog.GetIcon(name);
                if (picture == null && GearVisuals.TryGetIcon(item, out var gear, out var gearColor))
                {
                    picture = catalog.GetIcon(gear);
                    if (picture != null) tint = gearColor;
                }
            }
            // Slots are reused: clear the previous image and tint and restore the fallback label as needed.
            icon.style.backgroundImage = picture != null ? new StyleBackground(picture) : new StyleBackground(StyleKeyword.None);
            icon.style.unityBackgroundImageTintColor = new StyleColor(tint);
            if (item == null)
            {
                icon.style.backgroundColor = new StyleColor(new Color(0.2f, 0.2f, 0.25f));
                if (label != null) label.text = "?";
                return;
            }
            Color.RGBToHSV(BaseColor(item), out float h, out float s, out float v);
            float shift = ((item.Id * 37) % 11) / 11f - 0.5f;
            // A tinted garment sits on a darker tile, so its color stands out.
            float dim = tint != Color.white ? 0.55f : 1f;
            icon.style.backgroundColor = new StyleColor(Color.HSVToRGB(Mathf.Repeat(h + shift * 0.06f, 1f), s * dim, Mathf.Clamp01(v * dim * (0.9f + 0.2f * shift))));
            if (label != null) label.text = picture != null ? "" : SpellIcons.Initials(item.Name);
        }

        private static Color BaseColor(ItemInfo item)
        {
            switch (item.Class)
            {
                case ItemClass.Weapon: return new Color(0.36f, 0.42f, 0.55f);
                case ItemClass.Armor: return item.InventoryType == InventoryType.Finger || item.InventoryType == InventoryType.Neck || item.InventoryType == InventoryType.Trinket
                    ? new Color(0.55f, 0.42f, 0.2f) : new Color(0.45f, 0.32f, 0.22f);
                case ItemClass.Consumable: return new Color(0.25f, 0.5f, 0.3f);
                case ItemClass.Container: return new Color(0.55f, 0.45f, 0.3f);
                case ItemClass.Quest: return new Color(0.6f, 0.5f, 0.15f);
                case ItemClass.TradeGoods: return new Color(0.45f, 0.35f, 0.55f);
                default: return new Color(0.3f, 0.3f, 0.32f);
            }
        }
    }

    /// <summary>One item slot: icon, stack count, a cooldown shade, and a placeholder text when empty.</summary>
    public sealed class ItemSlotView
    {
        public readonly VisualElement Root;
        private readonly VisualElement _icon;
        private readonly Label _count;
        private readonly Label _placeholder;
        private readonly VisualElement _shade;

        public ItemSlotView(string placeholder = null, string sizeClass = null)
        {
            Root = new VisualElement { pickingMode = PickingMode.Position };
            Root.AddToClassList("item-slot");
            if (sizeClass != null) Root.AddToClassList(sizeClass);
            _placeholder = new Label(placeholder ?? "") { pickingMode = PickingMode.Ignore };
            _placeholder.AddToClassList("slot-placeholder");
            _icon = ItemIcons.Create(null);
            _icon.style.display = DisplayStyle.None;
            _shade = new VisualElement { pickingMode = PickingMode.Ignore };
            _shade.AddToClassList("item-shade");
            _count = new Label { pickingMode = PickingMode.Ignore };
            _count.AddToClassList("item-count");
            Root.Add(_placeholder);
            Root.Add(_icon);
            Root.Add(_shade);
            Root.Add(_count);
        }

        public ItemInfo Item { get; private set; }
        public int Count { get; private set; }

        public void Set(ItemInfo item, int count)
        {
            Item = item;
            Count = count;
            bool empty = item == null || count <= 0;
            _icon.style.display = empty ? DisplayStyle.None : DisplayStyle.Flex;
            _placeholder.style.display = empty ? DisplayStyle.Flex : DisplayStyle.None;
            _count.text = !empty && count > 1 ? count.ToString(CultureInfo.InvariantCulture) : "";
            ItemIcons.SetQuality(Root, empty ? (ItemQuality?)null : item.Quality, text: false);
            if (!empty) ItemIcons.Apply(_icon, item);
            if (empty) SetCooldown(0f);
        }

        /// <summary>0..1 of the slot shaded (an item's use spell is cooling down).</summary>
        public void SetCooldown(float fraction) => _shade.style.height = Length.Percent(Mathf.Clamp01(fraction) * 100f);
    }

    /// <summary>A window with a title bar and a close button. Content goes into <see cref="Body"/>.</summary>
    public class GameWindow
    {
        public readonly VisualElement Root;
        public readonly VisualElement Body;
        public readonly VisualElement Footer;
        private readonly Label _title;
        private readonly string _kind;

        /// <summary>Any window opened (true) or closed (false), by its kind (the css class): for sounds.</summary>
        public static event Action<string, bool> Toggled;

        public GameWindow(VisualElement parent, string title, string cssClass)
        {
            _kind = cssClass;
            Root = new VisualElement { pickingMode = PickingMode.Position };
            Root.AddToClassList("window");
            Root.AddToClassList(cssClass);
            Root.AddToClassList("hidden");
            var header = new VisualElement { pickingMode = PickingMode.Position };
            header.AddToClassList("window-header");
            _title = new Label(title) { pickingMode = PickingMode.Ignore };
            _title.AddToClassList("window-title");
            var close = new Button(Close) { text = "X" };
            close.AddToClassList("window-close");
            header.Add(_title);
            header.Add(close);
            Body = new VisualElement { pickingMode = PickingMode.Position };
            Body.AddToClassList("window-body");
            Footer = new VisualElement { pickingMode = PickingMode.Position };
            Footer.AddToClassList("window-footer");
            Footer.style.display = DisplayStyle.None;
            Root.Add(header);
            Root.Add(Body);
            Root.Add(Footer);
            parent.Add(Root);
        }

        public bool IsOpen => !Root.ClassListContains("hidden");
        public string Title { get => _title.text; set => _title.text = value; }

        public event Action Closed;

        public void Open()
        {
            bool was = IsOpen;
            Root.RemoveFromClassList("hidden");
            Root.BringToFront();
            if (!was) Toggled?.Invoke(_kind, true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            Root.AddToClassList("hidden");
            Closed?.Invoke();
            Toggled?.Invoke(_kind, false);
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public Button AddFooterButton(string text, Action onClick, string cssClass = null)
        {
            Footer.style.display = DisplayStyle.Flex;
            var button = new Button(onClick) { text = text };
            button.AddToClassList("button");
            if (cssClass != null) button.AddToClassList(cssClass);
            Footer.Add(button);
            return button;
        }

        public static Label Text(VisualElement parent, string text, string cssClass)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList(cssClass);
            parent.Add(label);
            return label;
        }
    }

    /// <summary>Gold, silver and copper, each in its color.</summary>
    public static class MoneyView
    {
        public static VisualElement Create(long copper, string cssClass = "money")
        {
            var root = new VisualElement { pickingMode = PickingMode.Ignore };
            root.AddToClassList(cssClass);
            Set(root, copper);
            return root;
        }

        public static void Set(VisualElement root, long copper)
        {
            root.Clear();
            long gold = Money.Gold(copper), silver = Money.Silver(copper), cop = Money.Copper(copper);
            if (gold > 0) Coin(root, gold + "g", "gold");
            if (silver > 0) Coin(root, silver + "s", "silver");
            if (cop > 0 || copper <= 0) Coin(root, cop + "c", "copper");
        }

        private static void Coin(VisualElement root, string text, string metal)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("coin");
            label.AddToClassList(metal);
            root.Add(label);
        }
    }

    /// <summary>
    /// The item tooltip: name in its quality color, slot, damage, armor, stats, requirements, use text and price.
    /// For gear that is not worn it also says what equipping it would change (green better, red worse) and shows
    /// the items it would replace beside it ("Currently Equipped"), as in WoW.
    /// </summary>
    public sealed class ItemTooltip
    {
        private const float CardWidth = 300f;
        private const float CardGap = 8f;

        private readonly VisualElement _root;
        private readonly VisualElement _layer;

        public ItemTooltip(VisualElement layer)
        {
            _layer = layer;
            _root = new VisualElement { pickingMode = PickingMode.Ignore };
            _root.AddToClassList("item-tooltip-group");
            _root.AddToClassList("hidden");
            layer.Add(_root);
            // Once laid out, a tall tooltip moves up so that its bottom stays on the screen.
            _root.RegisterCallback<GeometryChangedEvent>(_ => KeepOnScreen());
        }

        public void Hide() => _root.AddToClassList("hidden");

        /// <param name="price">Shown as the vendor price (buying), else the sell price is shown.</param>
        /// <param name="compare">Compare with the worn gear (off for items that are worn).</param>
        public void Show(ItemInfo item, int count, VisualElement anchor, GameClient client, long? price = null, bool compare = true)
        {
            if (item == null)
            {
                Hide();
                return;
            }
            _root.Clear();
            var replaced = compare ? ItemComparison.Replaced(item, client.Inventory, client.Data) : new List<ItemInfo>();
            var main = Card();
            Describe(main, item, count, client, price);
            if (replaced.Count > 0) Comparison(main, item, replaced);
            var worn = new List<VisualElement>();
            foreach (var other in replaced)
            {
                var card = Card();
                Line(card, Loc.T("tip.equipped"), "tip-line equipped-header");
                Describe(card, other, 1, client, null);
                worn.Add(card);
            }

            // The new item next to the anchor, the worn ones further out.
            bool right = anchor.worldBound.center.x < _layer.layout.width * 0.5f;
            if (right) _root.Add(main);
            foreach (var card in worn) _root.Add(card);
            if (!right) _root.Add(main);
            _root.RemoveFromClassList("hidden");
            Place(anchor.worldBound, 1 + worn.Count);
        }

        /// <summary>A plain text tooltip (quest rewards of money, buttons).</summary>
        public void ShowText(string title, string body, VisualElement anchor)
        {
            _root.Clear();
            var card = Card();
            Line(card, title, "tip-title");
            if (!string.IsNullOrEmpty(body)) Line(card, body, "tip-line dim");
            _root.Add(card);
            _root.RemoveFromClassList("hidden");
            Place(anchor.worldBound, 1);
        }

        /// <summary>
        /// A tooltip of lines (text and style classes, e.g. "tip-line dim") beside a spot of the screen in panel
        /// coordinates: the maps' quest areas under the pointer. <see cref="MoveTo"/> follows the pointer.
        /// </summary>
        public void ShowLines(string title, string titleClasses, IReadOnlyList<(string Text, string Classes)> lines, Rect near)
        {
            _root.Clear();
            var card = Card();
            Line(card, title, titleClasses);
            foreach (var (text, classes) in lines) Line(card, text, classes);
            _root.Add(card);
            _root.RemoveFromClassList("hidden");
            Place(near, 1);
        }

        public void MoveTo(Rect near) => Place(near, 1);

        private void Describe(VisualElement card, ItemInfo item, int count, GameClient client, long? price)
        {
            var title = Line(card, ItemName(item, count), "tip-title");
            ItemIcons.SetQuality(title, item.Quality, text: true);

            // "Two-Hand ... Staff": the slot on the left, what the item is on the right.
            string slot = SlotName(item);
            if (item.Kind != ItemKind.None)
            {
                var row = Row(card);
                Line(row, slot, "tip-line");
                Line(row, Loc.T("itemKind." + item.Kind), "tip-line");
            }
            else if (slot.Length > 0) Line(card, slot, "tip-line");
            if (item.IsWeapon)
            {
                var row = Row(card);
                Line(row, Loc.T("tip.damage", item.MinDamage, item.MaxDamage), "tip-line");
                Line(row, Loc.T("tip.speed", (item.SpeedMs / 1000f).ToString("0.00", CultureInfo.InvariantCulture)), "tip-line");
                Line(card, Loc.T("tip.dps", item.Dps.ToString("0.0", CultureInfo.InvariantCulture)), "tip-line");
            }
            int armor = item.GetStat(StatType.Armor);
            if (armor > 0) Line(card, Loc.T("tip.armor", armor), "tip-line");
            foreach (var stat in item.Stats)
                if (stat.Stat != StatType.Armor) Line(card, (stat.Value > 0 ? "+" : "") + stat.Value + " " + StatName(stat.Stat), "tip-line stat");
            if (item.BagSlots > 0) Line(card, Loc.T("tip.bagSlots", item.BagSlots), "tip-line");

            var self = client.Self.Values;
            if (item.RequiredLevel > 1)
                Line(card, Loc.T("tip.requiresLevel", item.RequiredLevel), self.Level < item.RequiredLevel ? "tip-line red" : "tip-line");
            if (item.AllowedClasses.Length > 0)
            {
                var names = new List<string>();
                foreach (var c in item.AllowedClasses) names.Add(client.Data.ClassName(c));
                Line(card, Loc.T("tip.classes", string.Join(", ", names)), item.AllowsClass(self.ClassId) ? "tip-line" : "tip-line red");
            }
            if (!string.IsNullOrEmpty(item.Description))
            {
                bool use = item.Description.StartsWith("Use:", StringComparison.Ordinal);
                Line(card, use ? item.Description : "\"" + item.Description + "\"", use ? "tip-line use" : "tip-line flavor");
            }
            if (item.Class == ItemClass.Quest) Line(card, Loc.T("tip.questItem"), "tip-line dim");
            if (price != null) PriceLine(card, Loc.T("tip.price"), price.Value);
            else if (item.SellPrice > 0) PriceLine(card, Loc.T("tip.sellPrice"), (long)item.SellPrice * Math.Max(1, count));
        }

        /// <summary>"If you equip this item:" and a line per number that changes.</summary>
        private void Comparison(VisualElement card, ItemInfo item, List<ItemInfo> replaced)
        {
            Line(card, Loc.T("tip.compareHeader"), "tip-line compare-header");
            var changes = ItemComparison.Changes(item, replaced);
            if (changes.Count == 0) Line(card, Loc.T("tip.compareSame"), "tip-line dim");
            foreach (var change in changes)
            {
                string sign = change.Delta > 0 ? "+" : "";
                string text = change.Stat == null
                    ? Loc.T("tip.compareDps", sign + change.Delta.ToString("0.0", CultureInfo.InvariantCulture))
                    : change.Stat == StatType.Armor
                        ? Loc.T("tip.armor", sign + change.Delta.ToString("0", CultureInfo.InvariantCulture))
                        : sign + change.Delta.ToString("0", CultureInfo.InvariantCulture) + " " + StatName(change.Stat.Value);
                Line(card, text, change.Delta > 0 ? "tip-line better" : "tip-line worse");
            }
        }

        private void Place(Rect bound, int cards)
        {
            // Away from the screen edge: right of things on the left half, left of things on the right half.
            var layer = _layer.layout;
            float width = cards * CardWidth + (cards - 1) * CardGap;
            float left = bound.center.x < layer.width * 0.5f ? bound.xMax + 8f : bound.x - 8f - width;
            _root.style.left = Mathf.Clamp(left, 4f, Mathf.Max(4f, layer.width - width - 4f));
            _root.style.top = Mathf.Max(4f, bound.y);
            KeepOnScreen();
        }

        private void KeepOnScreen()
        {
            float bottom = _layer.layout.height - 4f;
            var box = _root.layout;
            if (box.height > 0f && box.yMax > bottom) _root.style.top = Mathf.Max(4f, bottom - box.height);
        }

        private VisualElement Card()
        {
            var card = new VisualElement { pickingMode = PickingMode.Ignore };
            card.AddToClassList("item-tooltip");
            return card;
        }

        private void PriceLine(VisualElement card, string label, long copper)
        {
            var row = Row(card);
            Line(row, label, "tip-line dim");
            row.Add(MoneyView.Create(copper, "list-price"));
        }

        private static VisualElement Row(VisualElement parent)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("tip-row");
            parent.Add(row);
            return row;
        }

        private static Label Line(VisualElement parent, string text, string classes)
        {
            var label = new Label(text) { pickingMode = PickingMode.Ignore };
            foreach (var c in classes.Split(' ')) label.AddToClassList(c);
            parent.Add(label);
            return label;
        }

        public static string ItemName(ItemInfo item, int count) => count > 1 ? item.Name + " x" + count : item.Name;

        public static string SlotName(ItemInfo item)
        {
            if (item.InventoryType != InventoryType.None) return Loc.T("slot." + item.InventoryType);
            return item.Class == ItemClass.Consumable ? Loc.T("itemClass.consumable") : item.Class == ItemClass.TradeGoods ? Loc.T("itemClass.tradeGoods")
                : item.Class == ItemClass.Mount ? Loc.T("itemClass.mount") : "";
        }

        public static string StatName(StatType stat)
        {
            return Loc.T("stat." + stat);
        }

        /// <summary>"Croaker Bone Charm x2" style chat text with the item's name.</summary>
        public static string Describe(ClientGameData data, uint itemId, int count)
        {
            var item = data.GetItem(itemId);
            var sb = new StringBuilder();
            sb.Append('[').Append(item != null ? item.Name : Loc.T("tip.unknownItem", itemId)).Append(']');
            if (count > 1) sb.Append(" x").Append(count);
            return sb.ToString();
        }
    }
}
