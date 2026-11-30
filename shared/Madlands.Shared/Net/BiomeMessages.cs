using System.Collections.Generic;
using Madlands.Shared.Game;

namespace Madlands.Shared.Net
{
    /// <summary>
    /// Server -> client: the biomes this character has set foot in (stable ids, docs/Biomes), sent when it enters a map
    /// and after a discovery; <see cref="NewBiome"/> names the biome just discovered (empty otherwise).
    /// </summary>
    public sealed class Discoveries : IMessage
    {
        public readonly List<string> Biomes = new List<string>();
        public string NewBiome = "";

        public Opcode Opcode => Opcode.Discoveries;

        public void Write(PacketWriter w)
        {
            w.WriteByte((byte)Biomes.Count);
            foreach (var id in Biomes) w.WriteString(id);
            w.WriteString(NewBiome);
        }

        public void Read(ref PacketReader r)
        {
            Biomes.Clear();
            int n = r.ReadByte();
            if (n > BiomeInfo.MaxEntries) throw new PacketException("Discoveries of " + n + " biomes.");
            for (int i = 0; i < n; i++) Biomes.Add(r.ReadString(BiomeInfo.MaxIdBytes));
            NewBiome = r.ReadString(BiomeInfo.MaxIdBytes);
        }
    }
}
