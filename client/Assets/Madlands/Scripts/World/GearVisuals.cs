using System.Collections.Generic;
using Madlands.Shared.Game;
using UnityEngine;

namespace Madlands.Client
{
    /// <summary>
    /// Worn armor on humanoid models, by the items' display ids (content/items.json): body armor
    /// recolors the gear regions, and the rest shows modeled pieces the race's model carries
    /// (art/blender/gear.py) in the item's color: robes, breastplates, helmets, hoods and hats, shoulder
    /// pads and mantles, cloaks.
    /// </summary>
    public static class GearVisuals
    {
        private struct Look
        {
            /// <summary>The color of the item's gear region.</summary>
            public Color Color;
            /// <summary>Gear pieces shown, each in its color (none: only the region is tinted).</summary>
            public (string Name, Color Color)[] Pieces;

            /// <summary>The region and the pieces in the item's color.</summary>
            public Look(string color, params string[] pieces)
            {
                var c = EntityVisuals.Hex(color);
                Color = c;
                Pieces = System.Array.ConvertAll(pieces, p => (p, c));
            }

            /// <summary>Pieces in a color of their own, like steel greaves over green trousers.</summary>
            public static Look Plated(string color, string pieceColor, params string[] pieces) => new Look(color).And(pieceColor, pieces);

            /// <summary>This look with more pieces in a color of their own, like leather straps over a cloth tunic.</summary>
            public Look And(string pieceColor, params string[] pieces)
            {
                var c = EntityVisuals.Hex(pieceColor);
                var all = new List<(string, Color)>(Pieces);
                foreach (var p in pieces) all.Add((p, c));
                var look = this;
                look.Pieces = all.ToArray();
                return look;
            }
        }

        private static readonly string[] Robe = { "RobeSkirt", "RobeCuffs" };

        private static readonly Dictionary<uint, Look> Looks = new Dictionary<uint, Look>
        {
            // Chest. The classes' first chests show their look (docs/images/phase5-heroes.jpg): the warrior's blue
            // tabard and cowl over a padded tunic, the shardmage's long violet coat, the warden's laced leather
            // jerkin with a fur collar and belt flaps over a teal shirt.
            { 3001, Look.Plated("#6e5a46", "#2c4a8c", "Tabard", "Cowl") }, { 3002, new Look("#4b3480", "Coat", "Cowl") },
            { 3003, new Look("#2f5a58").And("#5e3f26", "Jerkin", "BeltFlaps") },
            { 3004, new Look("#6a5444").And("#4a3424", "Harness") }, { 3005, new Look("#4a3a6a", Robe) }, { 3006, new Look("#4a7a6a") },
            { 3007, new Look("#5a6a7a", Robe) }, { 3008, new Look("#8a96a0", "Breastplate") },
            // Amberfall (20-30): copper plate, amber cloth, highland leather.
            { 3009, Look.Plated("#5a3a24", "#b8763a", "Breastplate") }, { 3010, new Look("#b0782c", Robe) },
            { 3011, new Look("#6a5a3a").And("#8a5a2a", "Jerkin", "BeltFlaps") },
            // Legs
            { 3101, new Look("#5a4a38") }, { 3102, new Look("#6a5a40") }, { 3103, new Look("#4a6a7a") },
            { 3104, Look.Plated("#3d5a35", "#8a9098", "Greaves") }, { 3105, Look.Plated("#4a3a2a", "#b8763a", "Greaves") }, { 3106, new Look("#9a6a2a") },
            // Feet
            { 3201, new Look("#4a3424") }, { 3202, new Look("#5b7a3a") }, { 3203, new Look("#6a4a2a") }, { 3204, new Look("#a0622e") },
            // Hands
            { 3301, new Look("#c8b894") }, { 3302, new Look("#4a6a3a") }, { 3303, new Look("#7a6a5a") }, { 3304, new Look("#6a6a7a") },
            { 3305, new Look("#6a7a8a", "Gauntlets") }, { 3306, new Look("#b8763a", "Gauntlets") },
            // Waist
            { 3401, new Look("#3a2a1a") }, { 3402, new Look("#c8a840", "Sash") }, { 3403, new Look("#8a6a4a") }, { 3404, new Look("#d09a3a", "Sash") },
            // Head
            { 3501, new Look("#3a3a3a", "Hood") }, { 3502, new Look("#d8bf6a", "StrawHat") }, { 3503, new Look("#8a96a0", "Helm") },
            { 3504, new Look("#3d3546", "BoneHood") }, { 3505, new Look("#b8763a", "Helm") }, { 3506, new Look("#a0702a", "Hood") },
            // Shoulders
            { 3601, new Look("#6a5a4a", "LeatherPads") }, { 3602, new Look("#4a3a2c", "FurMantle") }, { 3603, new Look("#5a6a8a", "Pauldrons") },
            { 3604, new Look("#4a4146", "SpikedPauldrons") }, { 3605, new Look("#b8763a", "Pauldrons") },
            // Back
            { 3701, new Look("#4a5a35", "WardenCloak") }, { 3702, new Look("#8a3a2a", "WardenCloak") },
        };

        /// <summary>The gear icon (art/blender/icons.py, GearX) of a modeled piece.</summary>
        private static readonly Dictionary<string, string> PieceIcons = new Dictionary<string, string>
        {
            { "Tabard", "GearTabard" }, { "Coat", "GearCoat" }, { "Jerkin", "GearJerkin" }, { "Harness", "GearHarness" },
            { "RobeSkirt", "GearRobe" }, { "Breastplate", "GearBreastplate" }, { "Greaves", "GearGreaves" },
            { "Gauntlets", "GearGauntlets" }, { "Sash", "GearSash" }, { "Hood", "GearHood" }, { "BoneHood", "GearHood" },
            { "StrawHat", "GearHat" }, { "Helm", "GearHelm" }, { "HornedHelm", "GearHelm" }, { "LeatherPads", "GearPads" },
            { "FurMantle", "GearMantle" }, { "Pauldrons", "GearPauldrons" }, { "SpikedPauldrons", "GearSpikedPauldrons" },
            { "WardenCloak", "GearCloak" },
        };

        /// <summary>The garment a slot's icon shows when the item has no modeled piece (only its color).</summary>
        private static string SlotIcon(InventoryType slot)
        {
            switch (slot)
            {
                case InventoryType.Chest: return "GearTunic";
                case InventoryType.Legs: return "GearTrousers";
                case InventoryType.Feet: return "GearBoots";
                case InventoryType.Hands: return "GearGloves";
                case InventoryType.Waist: return "GearBelt";
                case InventoryType.Wrists: return "GearBracers";
                case InventoryType.Head: return "GearHood";
                case InventoryType.Shoulders: return "GearPads";
                case InventoryType.Back: return "GearCloak";
                default: return null;
            }
        }

        /// <summary>
        /// The bag icon of a piece of armor without a picture of its own: a grey garment (its first modeled piece, or
        /// its slot's) to tint with the color it is worn in, so bags show at a glance what each piece is and looks like.
        /// </summary>
        public static bool TryGetIcon(ItemInfo item, out string icon, out Color color)
        {
            icon = null;
            color = Color.white;
            if (item == null || item.Class != ItemClass.Armor || !Looks.TryGetValue(item.DisplayId, out var look)) return false;
            if (look.Pieces.Length > 0 && PieceIcons.TryGetValue(look.Pieces[0].Name, out var piece))
            {
                icon = piece;
                color = look.Pieces[0].Color;
            }
            else
            {
                icon = SlotIcon(item.InventoryType);
                color = look.Color;
            }
            // Brighten dark cloth so the piece reads on the dark slot; the hue stays.
            Color.RGBToHSV(color, out float h, out float s, out float v);
            color = Color.HSVToRGB(h, s * 0.9f, Mathf.Max(v, 0.78f));
            return icon != null;
        }

        /// <summary>Head pieces the hair would poke through.</summary>
        private static readonly HashSet<string> HidesHair = new HashSet<string> { "Hood", "BoneHood", "Helm", "HornedHelm", "MinerHelm", "OilskinHat" };

        private static readonly string[] TintedRegions = { "Chest", "Arms", "Hands", "Waist", "Legs", "Feet" };

        /// <summary>Slots whose item colors one gear region of the body.</summary>
        private static readonly (EquipSlot Slot, string Region)[] RegionSlots =
        {
            (EquipSlot.Legs, "Legs"), (EquipSlot.Feet, "Feet"), (EquipSlot.Hands, "Hands"), (EquipSlot.Waist, "Waist"),
        };

        private static int SlotOf(EquipSlot slot) => System.Array.IndexOf(VisibleGear.Slots, slot);

        /// <summary>
        /// Dresses a humanoid in <paramref name="gear"/> (VisibleGear order) from scratch: regions back to
        /// the model's colors, pieces taken off, then every worn item applied.
        /// </summary>
        public static void Apply(DisplayModel model, uint[] gear)
        {
            // A painted model (art/blender/tripo.py) has its armor in its textures: nothing to recolor or put on.
            if (!model.HasPieces) return;
            model.HidePieces();
            foreach (var region in TintedRegions) model.ResetTint(region);
            model.SetHidden("Hair", false);
            model.SetHidden("Legs", false);

            foreach (var (slot, region) in RegionSlots)
            {
                if (!Looks.TryGetValue(gear[SlotOf(slot)], out var look)) continue;
                model.Tint(region, look.Color);
                foreach (var (piece, color) in look.Pieces) Wear(model, piece, color);
            }
            if (Looks.TryGetValue(gear[SlotOf(EquipSlot.Chest)], out var chest))
            {
                // Under a breastplate the shirt is a darker padding.
                var cloth = chest.Pieces.Length > 0 && chest.Pieces[0].Name == "Breastplate" ? chest.Color * 0.6f : chest.Color;
                model.Tint("Chest", cloth);
                model.Tint("Arms", cloth * 0.92f);
                foreach (var (piece, color) in chest.Pieces) Wear(model, piece, color);
            }
            foreach (var slot in new[] { EquipSlot.Head, EquipSlot.Shoulders, EquipSlot.Back })
                if (Looks.TryGetValue(gear[SlotOf(slot)], out var look))
                    foreach (var (piece, color) in look.Pieces) Wear(model, piece, color);
        }

        /// <summary>
        /// Shows a gear piece and hides what it covers: the hair under helmets and hoods, the hips and thighs
        /// under a robe's skirt (it moves with them; the shins stay).
        /// </summary>
        public static void Wear(DisplayModel model, string piece, Color color)
        {
            if (!model.ShowPiece(piece, color))
            {
                Debug.LogWarning($"[GearVisuals] {model.Root.name} has no gear piece {piece}");
                return;
            }
            if (HidesHair.Contains(piece)) model.SetHidden("Hair", true);
            if (piece == "RobeSkirt" || piece == "Rags" || piece == "Coat") model.SetHidden("Legs", true);
        }
    }
}
