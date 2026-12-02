using System;
using System.Collections.Generic;
using Madlands.Shared.Net;

namespace Madlands.Shared.Game
{
    // Quests (Phase 4, ADR 0011). Enum values are stable: append, never renumber.

    public enum ObjectiveType : byte
    {
        /// <summary>Kill a number of creatures of one kind.</summary>
        Kill = 0,
        /// <summary>Have a number of an item in the bags (counted, and taken when the quest is turned in).</summary>
        Collect = 1,
        /// <summary>Speak with an NPC.</summary>
        Talk = 2,
        /// <summary>Reach a place.</summary>
        Explore = 3,
    }

    /// <summary>The mark an NPC shows a player: "!" for a quest to take, "?" for one to turn in.</summary>
    public enum QuestGiverStatus : byte
    {
        None = 0,
        /// <summary>Gray "?": the player is on a quest that ends here, but has not finished it.</summary>
        Incomplete = 1,
        /// <summary>Yellow "!".</summary>
        Available = 2,
        /// <summary>Yellow "?".</summary>
        Reward = 3,
    }

    /// <summary>A quest's state in the player's quest log.</summary>
    public enum QuestLogState : byte
    {
        /// <summary>Left the log (turned in or abandoned).</summary>
        Removed = 0,
        Active = 1,
        /// <summary>All objectives done: ready to turn in.</summary>
        Complete = 2,
    }

    /// <summary>A circle on a map where an objective can be done (meters), and who or what is there for it.</summary>
    public struct QuestArea
    {
        /// <summary>The longest list of names (<see cref="Creatures"/>, <see cref="Objects"/>) in UTF-8 bytes.</summary>
        public const int MaxNamesBytes = 128;

        public ushort Map;
        public float X;
        public float Z;
        public float Radius;
        /// <summary>
        /// The creatures in the circle the objective is about, by name and comma-separated (the world map's tooltip): the
        /// ones to kill, the ones dropping the item to collect, the NPC to talk to or to get the item from (see
        /// <see cref="Source"/>). Empty for a place to explore.
        /// </summary>
        public string Creatures;
        /// <summary>The objects in the circle that give the item to collect ("Copper Deposit"), comma-separated.</summary>
        public string Objects;
        public QuestAreaSource Source;
    }

    /// <summary>Where the item of a collect objective comes from in a <see cref="QuestArea"/>.</summary>
    public enum QuestAreaSource : byte
    {
        /// <summary>From creatures (killed and looted) or objects (gathered); also any other objective.</summary>
        Spawns = 0,
        /// <summary>Bought from the NPCs named.</summary>
        Vendor = 1,
        /// <summary>Made at the station of the NPCs named (crafting).</summary>
        Crafter = 2,
    }

    public struct QuestObjectiveInfo
    {
        public const int MaxAreas = 4;

        public ObjectiveType Type;
        /// <summary>Creature id (kill, talk) or item id (collect); 0 for explore.</summary>
        public uint Target;
        public ushort Count;
        /// <summary>Quest log line, e.g. "Mire Croaker slain" or "Scout the bandit camp".</summary>
        public string Text;
        /// <summary>
        /// Where to go, drawn on the world map: the place to explore, where the creatures to kill live,
        /// where the creatures that drop an item to collect live, or where the NPC to talk to stands.
        /// </summary>
        public List<QuestArea> Areas;
    }

    public struct QuestItemReward
    {
        public uint Item;
        public ushort Count;
    }

    /// <summary>Quest texts, objectives and rewards for dialogs and the quest log. Sent in <see cref="GameData"/>.</summary>
    public sealed class QuestInfo
    {
        public const int MaxTitleBytes = 96;
        public const int MaxTextBytes = 2048;
        public const int MaxObjectives = 4;
        public const int MaxRewards = 6;

        public uint Id;
        public string Title;
        /// <summary>The level the quest is meant for (shown, and colors the title).</summary>
        public byte Level;
        /// <summary>The story told when the quest is offered.</summary>
        public string Details;
        /// <summary>The short summary of what to do.</summary>
        public string Objectives;
        /// <summary>What the quest ender says while the quest is not finished.</summary>
        public string Progress;
        /// <summary>What the quest ender says when the quest is turned in.</summary>
        public string Completion;
        /// <summary>Who to return to (quest log: "Return to ...").</summary>
        public string EnderName;
        /// <summary>Where the quest ender stands (the world map shows the turn-in there once the quest is done).</summary>
        public readonly List<QuestArea> EnderPlaces = new List<QuestArea>();
        public readonly List<QuestObjectiveInfo> ObjectiveList = new List<QuestObjectiveInfo>();
        public int RewardXp;
        public uint RewardMoney;
        /// <summary>Always given.</summary>
        public readonly List<QuestItemReward> RewardItems = new List<QuestItemReward>();
        /// <summary>The player picks one of these.</summary>
        public readonly List<QuestItemReward> RewardChoices = new List<QuestItemReward>();

        public void Write(PacketWriter w)
        {
            w.WriteUInt(Id);
            w.WriteString(Title);
            w.WriteByte(Level);
            w.WriteString(Details);
            w.WriteString(Objectives);
            w.WriteString(Progress);
            w.WriteString(Completion);
            w.WriteString(EnderName);
            WriteAreas(w, EnderPlaces);
            w.WriteByte((byte)ObjectiveList.Count);
            foreach (var o in ObjectiveList)
            {
                w.WriteByte((byte)o.Type);
                w.WriteUInt(o.Target);
                w.WriteUShort(o.Count);
                w.WriteString(o.Text);
                WriteAreas(w, o.Areas);
            }
            w.WriteInt(RewardXp);
            w.WriteUInt(RewardMoney);
            WriteRewards(w, RewardItems);
            WriteRewards(w, RewardChoices);
        }

        public static QuestInfo Read(ref PacketReader r)
        {
            var q = new QuestInfo();
            q.Id = r.ReadUInt();
            q.Title = r.ReadString(MaxTitleBytes);
            q.Level = r.ReadByte();
            q.Details = r.ReadString(MaxTextBytes);
            q.Objectives = r.ReadString(MaxTextBytes);
            q.Progress = r.ReadString(MaxTextBytes);
            q.Completion = r.ReadString(MaxTextBytes);
            q.EnderName = r.ReadString(Hello.MaxNameBytes);
            ReadAreas(ref r, q.EnderPlaces);
            int objectives = r.ReadByte();
            if (objectives > MaxObjectives) throw new PacketException("Quest with " + objectives + " objectives.");
            for (int i = 0; i < objectives; i++)
            {
                QuestObjectiveInfo o;
                o.Type = (ObjectiveType)r.ReadByte();
                o.Target = r.ReadUInt();
                o.Count = r.ReadUShort();
                o.Text = r.ReadString(MaxTitleBytes);
                o.Areas = new List<QuestArea>();
                ReadAreas(ref r, o.Areas);
                q.ObjectiveList.Add(o);
            }
            q.RewardXp = r.ReadInt();
            q.RewardMoney = r.ReadUInt();
            ReadRewards(ref r, q.RewardItems);
            ReadRewards(ref r, q.RewardChoices);
            return q;
        }

        /// <summary>Up to <see cref="QuestObjectiveInfo.MaxAreas"/> places (more are left out).</summary>
        private static void WriteAreas(PacketWriter w, List<QuestArea> areas)
        {
            int count = areas == null ? 0 : Math.Min(areas.Count, QuestObjectiveInfo.MaxAreas);
            w.WriteByte((byte)count);
            for (int a = 0; a < count; a++)
            {
                w.WriteUShort(areas[a].Map);
                w.WriteFloat(areas[a].X);
                w.WriteFloat(areas[a].Z);
                w.WriteFloat(areas[a].Radius);
                w.WriteString(areas[a].Creatures);
                w.WriteString(areas[a].Objects);
                w.WriteByte((byte)areas[a].Source);
            }
        }

        private static void ReadAreas(ref PacketReader r, List<QuestArea> areas)
        {
            int count = r.ReadByte();
            if (count > QuestObjectiveInfo.MaxAreas) throw new PacketException("Quest with " + count + " places.");
            for (int a = 0; a < count; a++)
            {
                QuestArea area;
                area.Map = r.ReadUShort();
                area.X = r.ReadFloat();
                area.Z = r.ReadFloat();
                area.Radius = r.ReadFloat();
                area.Creatures = r.ReadString(QuestArea.MaxNamesBytes);
                area.Objects = r.ReadString(QuestArea.MaxNamesBytes);
                area.Source = (QuestAreaSource)r.ReadByte();
                if (!float.IsFinite(area.X) || !float.IsFinite(area.Z) || !float.IsFinite(area.Radius)) throw new PacketException("Bad quest area.");
                areas.Add(area);
            }
        }

        private static void WriteRewards(PacketWriter w, List<QuestItemReward> rewards)
        {
            w.WriteByte((byte)rewards.Count);
            foreach (var reward in rewards)
            {
                w.WriteUInt(reward.Item);
                w.WriteUShort(reward.Count);
            }
        }

        private static void ReadRewards(ref PacketReader r, List<QuestItemReward> rewards)
        {
            int count = r.ReadByte();
            if (count > MaxRewards) throw new PacketException("Quest with " + count + " rewards.");
            for (int i = 0; i < count; i++) rewards.Add(new QuestItemReward { Item = r.ReadUInt(), Count = r.ReadUShort() });
        }
    }
}
