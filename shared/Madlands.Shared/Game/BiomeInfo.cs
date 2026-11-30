using System.Collections.Generic;
using Madlands.Shared.Net;

namespace Madlands.Shared.Game
{
    /// <summary>
    /// A region of the world for the client (docs/Biomes, content/biomes.json): its name and recommended levels, whether it
    /// can be entered yet, the maps it is made of, its hubs and the roads out of it. Sent in <see cref="GameData"/>.
    /// </summary>
    public sealed class BiomeInfo
    {
        public const int MaxIdBytes = 32;
        public const int MaxNameBytes = 64;
        public const int MaxDescriptionBytes = 320;
        public const int MaxEntries = 64;

        /// <summary>Stable id (discoveries are stored by it).</summary>
        public string Id = "";
        public string Name = "";
        public string Description = "";
        public byte MinLevel;
        public byte MaxLevel;
        /// <summary>False: planned, shown greyed out and never entered.</summary>
        public bool Live;
        public string Next = "";
        public readonly List<ushort> MapIds = new List<ushort>();
        public readonly List<BiomeHubInfo> Hubs = new List<BiomeHubInfo>();
        public readonly List<TravelLinkInfo> Links = new List<TravelLinkInfo>();

        public bool HasMap(ushort mapId) => MapIds.Contains(mapId);

        public void Write(PacketWriter w)
        {
            w.WriteString(Id);
            w.WriteString(Name);
            w.WriteString(Description);
            w.WriteByte(MinLevel);
            w.WriteByte(MaxLevel);
            w.WriteBool(Live);
            w.WriteString(Next);
            w.WriteByte((byte)MapIds.Count);
            foreach (var m in MapIds) w.WriteUShort(m);
            w.WriteByte((byte)Hubs.Count);
            foreach (var h in Hubs)
            {
                w.WriteString(h.Name);
                w.WriteUShort(h.MapId);
                w.WriteFloat(h.X);
                w.WriteFloat(h.Z);
            }
            w.WriteByte((byte)Links.Count);
            foreach (var l in Links)
            {
                w.WriteString(l.Id);
                w.WriteString(l.Name);
                w.WriteUShort(l.MapId);
                w.WriteFloat(l.X);
                w.WriteFloat(l.Z);
                w.WriteFloat(l.Radius);
                w.WriteString(l.ToBiome);
                w.WriteBool(l.Open);
            }
        }

        public static BiomeInfo Read(ref PacketReader r)
        {
            var b = new BiomeInfo
            {
                Id = r.ReadString(MaxIdBytes),
                Name = r.ReadString(MaxNameBytes),
                Description = r.ReadString(MaxDescriptionBytes),
                MinLevel = r.ReadByte(),
                MaxLevel = r.ReadByte(),
                Live = r.ReadBool(),
                Next = r.ReadString(MaxIdBytes),
            };
            int n = Count(ref r);
            for (int i = 0; i < n; i++) b.MapIds.Add(r.ReadUShort());
            n = Count(ref r);
            for (int i = 0; i < n; i++)
                b.Hubs.Add(new BiomeHubInfo { Name = r.ReadString(MaxNameBytes), MapId = r.ReadUShort(), X = r.ReadFloat(), Z = r.ReadFloat() });
            n = Count(ref r);
            for (int i = 0; i < n; i++)
            {
                b.Links.Add(new TravelLinkInfo
                {
                    Id = r.ReadString(MaxIdBytes),
                    Name = r.ReadString(MaxNameBytes),
                    MapId = r.ReadUShort(),
                    X = r.ReadFloat(),
                    Z = r.ReadFloat(),
                    Radius = r.ReadFloat(),
                    ToBiome = r.ReadString(MaxIdBytes),
                    Open = r.ReadBool(),
                });
            }
            return b;
        }

        private static int Count(ref PacketReader r)
        {
            int n = r.ReadByte();
            if (n > MaxEntries) throw new PacketException("Biome list of " + n + " entries is too long.");
            return n;
        }
    }

    public struct BiomeHubInfo
    {
        public string Name;
        public ushort MapId;
        public float X;
        public float Z;
    }

    /// <summary>A road out of a biome: walking into its circle on <see cref="MapId"/> leads to <see cref="ToBiome"/>.</summary>
    public struct TravelLinkInfo
    {
        public string Id;
        public string Name;
        public ushort MapId;
        public float X;
        public float Z;
        public float Radius;
        public string ToBiome;
        /// <summary>False: a closed road into a planned biome.</summary>
        public bool Open;
    }
}
