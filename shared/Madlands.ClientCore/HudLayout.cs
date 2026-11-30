using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Madlands.ClientCore
{
    /// <summary>Which edge (or the middle) of the screen a HUD frame keeps its distance to, on one axis.</summary>
    public enum HudAnchor : byte
    {
        Start,
        Center,
        End,
    }

    /// <summary>
    /// Where the player put one HUD frame and how big it is. On each axis the frame keeps its distance to the nearest
    /// edge of the screen, or to the middle: <see cref="HudAnchor.Start"/> = from the left (top) edge to the frame's
    /// left (top) edge, <see cref="HudAnchor.End"/> = from the right (bottom) edge to the frame's right (bottom) edge,
    /// <see cref="HudAnchor.Center"/> = from the screen's middle to the frame's middle. So a frame stays in its corner when
    /// the window size changes, and a frame that grows (the chat, the quest tracker) grows away from that edge. Distances
    /// are in interface pixels and measure the frame as drawn, at its scale.
    /// </summary>
    public struct HudPlacement : IEquatable<HudPlacement>
    {
        public HudAnchor AnchorX;
        public HudAnchor AnchorY;
        public float X;
        public float Y;
        public float Scale;

        public HudPlacement(HudAnchor anchorX, float x, HudAnchor anchorY, float y, float scale)
        {
            AnchorX = anchorX;
            X = x;
            AnchorY = anchorY;
            Y = y;
            Scale = scale;
        }

        public bool Equals(HudPlacement other) =>
            AnchorX == other.AnchorX && AnchorY == other.AnchorY && X == other.X && Y == other.Y && Scale == other.Scale;

        public override bool Equals(object obj) => obj is HudPlacement other && Equals(other);

        public override int GetHashCode() => ((int)AnchorX * 3 + (int)AnchorY) ^ X.GetHashCode() ^ (Y.GetHashCode() << 3) ^ (Scale.GetHashCode() << 7);

        public override string ToString() => HudLayout.Format(this);
    }

    /// <summary>
    /// The player's arrangement of the HUD (the interface editor): a placement per frame id. Frames without one stay where
    /// the style sheet puts them. Saved as text on this machine ("player=s,18,s,18,1;petbar=c,-200,e,180,0.8").
    /// </summary>
    public sealed class HudLayout
    {
        public const float MinScale = 0.5f;
        public const float MaxScale = 1.5f;

        private readonly Dictionary<string, HudPlacement> _placements = new Dictionary<string, HudPlacement>(StringComparer.Ordinal);

        public int Count => _placements.Count;

        public IEnumerable<string> Ids => _placements.Keys;

        public bool TryGet(string id, out HudPlacement placement) => _placements.TryGetValue(id ?? "", out placement);

        public void Set(string id, HudPlacement placement)
        {
            if (!ValidId(id)) throw new ArgumentException("HUD frame ids are lowercase letters, digits and dashes: " + id, nameof(id));
            placement.Scale = ClampScale(placement.Scale);
            _placements[id] = placement;
        }

        /// <summary>Puts a frame back where the style sheet has it.</summary>
        public bool Reset(string id) => _placements.Remove(id ?? "");

        public void Clear() => _placements.Clear();

        public static float ClampScale(float scale) => float.IsNaN(scale) ? 1f : Math.Max(MinScale, Math.Min(MaxScale, scale));

        public static bool ValidId(string id)
        {
            if (string.IsNullOrEmpty(id) || id.Length > 32) return false;
            foreach (char c in id)
                if (!(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '-')) return false;
            return true;
        }

        // ------------------------------------------------------------------ geometry

        /// <summary>
        /// The placement of a frame drawn at (<paramref name="left"/>, <paramref name="top"/>) with the drawn size
        /// <paramref name="width"/> x <paramref name="height"/> on a screen of <paramref name="screenWidth"/> x
        /// <paramref name="screenHeight"/>. Each axis is anchored to the third of the screen the frame's middle is in.
        /// </summary>
        public static HudPlacement Place(float left, float top, float width, float height, float screenWidth, float screenHeight, float scale)
        {
            var (ax, x) = Axis(left, width, screenWidth);
            var (ay, y) = Axis(top, height, screenHeight);
            return new HudPlacement(ax, x, ay, y, ClampScale(scale));
        }

        private static (HudAnchor, float) Axis(float start, float size, float screen)
        {
            float middle = start + size * 0.5f;
            if (middle < screen / 3f) return (HudAnchor.Start, start);
            if (middle > screen * 2f / 3f) return (HudAnchor.End, screen - (start + size));
            return (HudAnchor.Center, middle - screen * 0.5f);
        }

        /// <summary>Where a frame of the drawn size <paramref name="size"/> starts (its left or top edge) on one axis.</summary>
        public static float Resolve(HudAnchor anchor, float offset, float size, float screen)
        {
            switch (anchor)
            {
                case HudAnchor.End: return screen - offset - size;
                case HudAnchor.Center: return screen * 0.5f + offset - size * 0.5f;
                default: return offset;
            }
        }

        /// <summary>The placement moved just enough to keep a frame of the drawn size fully on the screen.</summary>
        public static HudPlacement Clamp(HudPlacement p, float width, float height, float screenWidth, float screenHeight)
        {
            p.X = ClampAxis(p.AnchorX, p.X, width, screenWidth);
            p.Y = ClampAxis(p.AnchorY, p.Y, height, screenHeight);
            return p;
        }

        private static float ClampAxis(HudAnchor anchor, float offset, float size, float screen)
        {
            float room = Math.Max(0f, screen - size);
            if (anchor == HudAnchor.Center) return Math.Max(-room * 0.5f, Math.Min(room * 0.5f, offset));
            return Math.Max(0f, Math.Min(room, offset));
        }

        /// <summary>
        /// Rounds the distances to the grid, and a frame close to the screen's middle line onto it (the action bar and
        /// the cast bar line up again after a drag).
        /// </summary>
        public static HudPlacement Snap(HudPlacement p, float grid, float centerPull)
        {
            p.X = SnapAxis(p.AnchorX, p.X, grid, centerPull);
            p.Y = SnapAxis(p.AnchorY, p.Y, grid, centerPull);
            return p;
        }

        private static float SnapAxis(HudAnchor anchor, float offset, float grid, float centerPull)
        {
            if (anchor == HudAnchor.Center && Math.Abs(offset) <= centerPull) return 0f;
            return grid > 0f ? (float)Math.Round(offset / grid) * grid : offset;
        }

        // ------------------------------------------------------------------ text

        public string Save()
        {
            var ids = new List<string>(_placements.Keys);
            ids.Sort(StringComparer.Ordinal);
            var sb = new StringBuilder();
            foreach (var id in ids)
            {
                if (sb.Length > 0) sb.Append(';');
                sb.Append(id).Append('=').Append(Format(_placements[id]));
            }
            return sb.ToString();
        }

        /// <summary>Reads a saved layout; entries it cannot read are left out (those frames go back to their places).</summary>
        public static HudLayout Load(string text)
        {
            var layout = new HudLayout();
            if (string.IsNullOrEmpty(text)) return layout;
            foreach (var entry in text.Split(';'))
            {
                int eq = entry.IndexOf('=');
                if (eq <= 0) continue;
                string id = entry.Substring(0, eq);
                if (ValidId(id) && TryParse(entry.Substring(eq + 1), out var placement)) layout._placements[id] = placement;
            }
            return layout;
        }

        internal static string Format(HudPlacement p) =>
            Letter(p.AnchorX) + "," + Number(p.X) + "," + Letter(p.AnchorY) + "," + Number(p.Y) + "," + Number(p.Scale);

        private static bool TryParse(string text, out HudPlacement placement)
        {
            placement = default;
            var parts = text.Split(',');
            if (parts.Length != 5) return false;
            if (!TryAnchor(parts[0], out var ax) || !TryAnchor(parts[2], out var ay)) return false;
            if (!TryNumber(parts[1], out float x) || !TryNumber(parts[3], out float y) || !TryNumber(parts[4], out float scale)) return false;
            placement = new HudPlacement(ax, x, ay, y, ClampScale(scale));
            return true;
        }

        private static string Letter(HudAnchor anchor) => anchor == HudAnchor.Center ? "c" : anchor == HudAnchor.End ? "e" : "s";

        private static bool TryAnchor(string text, out HudAnchor anchor)
        {
            switch (text)
            {
                case "s": anchor = HudAnchor.Start; return true;
                case "c": anchor = HudAnchor.Center; return true;
                case "e": anchor = HudAnchor.End; return true;
                default: anchor = HudAnchor.Start; return false;
            }
        }

        private static string Number(float value) => Math.Round(value, 2).ToString("0.##", CultureInfo.InvariantCulture);

        private static bool TryNumber(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value)
            && Math.Abs(value) < 100000f;
    }
}
