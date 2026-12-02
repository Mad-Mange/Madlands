using System.Text;
using Madlands.Content;
using Madlands.Shared.Game;

namespace Madlands.Server.Quests;

/// <summary>
/// Works out where a quest objective can be done, for the world map: the explore place itself, or circles
/// around the spawn points of the creatures involved (the ones to kill, the ones whose loot drops the item
/// to collect or the objects it grows on, else the vendors selling it or the stations making it, the one to talk to). Spawns close to
/// each other share a circle. Each circle names who or what is in it for the objective (the world map's tooltip).
/// </summary>
public static class QuestAreas
{
    /// <summary>A spawn joins a circle whose center is at most this far away (meters).</summary>
    public const float ClusterRange = 70f;
    /// <summary>Added around the outermost spawn so the circle covers where the creatures roam.</summary>
    public const float Margin = 8f;
    public const float MinRadius = 15f;
    public const float NpcRadius = 10f;

    public static List<QuestArea> For(ContentDatabase content, QuestObjectiveDefinition objective)
    {
        switch (objective.Type)
        {
            case ObjectiveType.Explore:
                return new List<QuestArea> { new QuestArea { Map = (ushort)objective.Map, X = objective.X, Z = objective.Z, Radius = objective.Radius } };
            case ObjectiveType.Kill:
                return Around(content, id => id == objective.Creature, MinRadius);
            case ObjectiveType.Talk:
                return Npc(content, objective.Creature);
            case ObjectiveType.Collect:
                var sources = Around(content, id => content.Creatures.TryGetValue(id, out var creature) && Drops(content, creature, objective.Item), MinRadius,
                    id => content.Objects.TryGetValue(id, out var obj) && obj.Item == objective.Item);
                if (sources.Count > 0) return sources;
                var sellers = Around(content, id => content.Creatures.TryGetValue(id, out var creature) && creature.Vendor.Contains(objective.Item), NpcRadius,
                    source: QuestAreaSource.Vendor);
                if (sellers.Count > 0) return sellers;
                // Made with a recipe: where the station's NPC stands (Dagna's forge for copper bars).
                return Around(content, id => content.Creatures.TryGetValue(id, out var creature) && creature.Crafts.Any(spell =>
                    content.Spells.TryGetValue(spell, out var recipe) && recipe.Creates?.Item == objective.Item), NpcRadius,
                    source: QuestAreaSource.Crafter);
            default:
                return new List<QuestArea>();
        }
    }

    /// <summary>Where an NPC stands: its spawn points (a quest ender, someone to talk to).</summary>
    public static List<QuestArea> Npc(ContentDatabase content, int creature) => Around(content, id => id == creature, NpcRadius);

    /// <summary>Whether the creature's loot table can drop the item.</summary>
    public static bool Drops(ContentDatabase content, CreatureDefinition creature, uint item)
    {
        if (creature.Loot == 0 || !content.LootTables.TryGetValue(creature.Loot, out var table)) return false;
        return table.Items.Any(i => i.Item == item && i.Chance > 0f) || table.Groups.Any(g => g.Chance > 0f && g.Items.Contains(item));
    }

    /// <summary>
    /// Circles around the spawns of the matching creatures on every map, the busiest first. Spawns join the
    /// first circle in range; then circles reaching another one's center merge.
    /// </summary>
    /// <param name="objects">Gatherable objects to circle too, by object id.</param>
    /// <param name="source">What the matching creatures are to the objective (named in each circle).</param>
    private static List<QuestArea> Around(ContentDatabase content, Func<int, bool> matches, float minRadius, Func<int, bool>? objects = null,
        QuestAreaSource source = QuestAreaSource.Spawns)
    {
        var clusters = new List<Cluster>();
        void Add(ushort map, SpawnDefinition spawn, string? creature, string? obj)
        {
            var cluster = clusters.FirstOrDefault(c => c.Map == map && c.DistanceTo(spawn.X, spawn.Z) <= ClusterRange);
            if (cluster == null) clusters.Add(cluster = new Cluster(map));
            cluster.Spawns.Add(spawn);
            if (creature != null) cluster.Creatures.Add(creature);
            if (obj != null) cluster.Objects.Add(obj);
        }
        foreach (var map in content.Maps.Values.OrderBy(m => m.Id))
        {
            foreach (var spawn in map.Spawns)
                if (matches(spawn.Creature))
                    Add(map.Id, spawn, content.Creatures.TryGetValue(spawn.Creature, out var creature) ? creature.Name : null, null);
            if (objects is null) continue;
            foreach (var o in map.Objects)
                if (objects(o.Object))
                    Add(map.Id, new SpawnDefinition { X = o.X, Z = o.Z }, null, content.Objects.TryGetValue(o.Object, out var obj) ? obj.Name : null);
        }
        for (bool merged = true; merged;)
        {
            merged = false;
            for (int i = 0; i < clusters.Count && !merged; i++)
            for (int j = i + 1; j < clusters.Count && !merged; j++)
            {
                if (clusters[i].Map != clusters[j].Map) continue;
                QuestArea a = clusters[i].ToArea(minRadius, source), b = clusters[j].ToArea(minRadius, source);
                float dx = a.X - b.X, dz = a.Z - b.Z;
                if (MathF.Sqrt(dx * dx + dz * dz) >= MathF.Max(a.Radius, b.Radius)) continue;
                clusters[i].Spawns.AddRange(clusters[j].Spawns);
                clusters[i].Creatures.AddRange(clusters[j].Creatures);
                clusters[i].Objects.AddRange(clusters[j].Objects);
                clusters.RemoveAt(j);
                merged = true;
            }
        }
        return clusters
            .OrderByDescending(c => c.Spawns.Count)
            .Take(QuestObjectiveInfo.MaxAreas)
            .Select(c => c.ToArea(minRadius, source))
            .ToList();
    }

    /// <summary>
    /// The names, the most common first, each once, comma-separated: as many as fit in <see cref="QuestArea.MaxNamesBytes"/>.
    /// </summary>
    public static string Names(IEnumerable<string> names)
    {
        var text = new StringBuilder();
        foreach (var name in names.Where(n => n.Length > 0).GroupBy(n => n).OrderByDescending(g => g.Count()).Select(g => g.Key))
        {
            string next = text.Length == 0 ? name : text + ", " + name;
            if (Encoding.UTF8.GetByteCount(next) > QuestArea.MaxNamesBytes) break;
            text.Clear().Append(next);
        }
        return text.ToString();
    }

    private sealed class Cluster
    {
        public Cluster(ushort map) => Map = map;

        public ushort Map { get; }
        public List<SpawnDefinition> Spawns { get; } = new();
        /// <summary>The name of the creature at each creature spawn, and of the object at each object spawn.</summary>
        public List<string> Creatures { get; } = new();
        public List<string> Objects { get; } = new();
        private float CenterX => Spawns.Average(s => s.X);
        private float CenterZ => Spawns.Average(s => s.Z);

        public float DistanceTo(float x, float z) => MathF.Sqrt((x - CenterX) * (x - CenterX) + (z - CenterZ) * (z - CenterZ));

        public QuestArea ToArea(float minRadius, QuestAreaSource source)
        {
            float x = CenterX, z = CenterZ;
            float reach = Spawns.Max(s => MathF.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)) + s.WanderRadius);
            return new QuestArea
            {
                Map = Map, X = x, Z = z, Radius = MathF.Max(minRadius, reach + Margin),
                Creatures = Names(Creatures), Objects = Names(Objects), Source = source,
            };
        }
    }
}
