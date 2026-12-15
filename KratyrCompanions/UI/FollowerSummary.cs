using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal readonly struct FollowerSummary
	{
		internal const int Bytes = 12;
		internal readonly int Prefab, Stars;
		internal readonly Wellbeing General;
		internal readonly SpecificMood Primary, Secondary;
		internal readonly byte Flags;
		internal readonly long Exceptional;
		internal bool LastKnown => (Flags & 1) != 0;
		internal AssignedOrder Order => (AssignedOrder)((Flags >> 2) & 3);
		internal EpisodeStage Stage => (EpisodeStage)(Flags >> 4);
		internal bool Fading => (Flags & 2) != 0;
		internal FollowerSummary(int prefab, int stars, Wellbeing general, SpecificMood primary, SpecificMood secondary, byte flags, long exceptional = 0)
		{ Prefab=prefab; Stars=stars; General=general; Primary=primary; Secondary=secondary; Flags=flags; Exceptional=exceptional; }
		private sealed class CachedMood { internal ZDOID Id; internal byte[] Bytes; internal MoodView View; internal long Stamp; }
		private static readonly ConditionalWeakTable<ZDO,CachedMood> saved = new();
		internal static FollowerSummary Read(ZDO data, Character creature = null)
		{
			if (data == null) return default;
			var mood = default(MoodView);
			byte flags = CompanionFading.Inspect(data.m_uid).Stage==FadingStage.Fading ? (byte)2 : (byte)0;
			long controller=data.GetLong(CompanionState.ControllerKey);
			bool assigned=controller!=0 || data.GetLong(CompanionState.RevisionKey)==0 && GameAccess.SavedFollow(data).Length!=0;
			var order=LeadershipAbilities.Holding(data) ? AssignedOrder.Hold : assigned ? AssignedOrder.Follow : AssignedOrder.Unknown;
			flags |= (byte)((int)order << 2);
			flags |= (byte)((int)DynamicEpisodes.Stage(data) << 4);
			if (TamedProgression.ShadowEnabled && !Construct.IsPrefab(data))
			{
				if (!TamedProgression.ShadowSample(creature,data,out _,out mood,out _))
				{
					var bytes = ShadowTemperament.Bytes(data);
					if (bytes != null)
					{
						var cache = saved.GetOrCreateValue(data);
						if (cache.Id != data.m_uid || !ReferenceEquals(cache.Bytes,bytes))
						{
							var previous = cache.Id == data.m_uid ? cache.View : default;
							cache.Id=data.m_uid; cache.Bytes=bytes;
							cache.View = ShadowCheckpoint.Read(bytes,out var e,out _,out cache.Stamp)
								? TemperamentRules.Project(e,cache.Stamp,previous) : default;
						}
						mood=cache.View;
						flags |= 1;
					}
				}
			}
			if(OriginRuntime.Enabled)
			{
				if(Construct.IsPrefab(data)) mood=new MoodView(Wellbeing.Unknown,Construct.OperatingCondition(data),0);
				else if((flags & 1)!=0 || mood.Primary==SpecificMood.Unknown || Loyalty.RogueSummon(data))
				{
					var magical=OriginRuntime.Published(data);
					if(magical!=SpecificMood.Unknown) mood=new MoodView(mood.General,magical,0);
				}
			}
			mood=OriginRuntime.WithTiming(data,mood);
			int stars = Math.Max(0,(creature ? creature.GetLevel() : data.GetInt(ZDOVars.s_level,1))-1);
			return new FollowerSummary(data.GetPrefab(),stars,mood.General,mood.Primary,mood.Secondary,flags,CompanionCare.Published(data));
		}
		internal bool Matches(FollowerSummary other) => Prefab==other.Prefab && Stars==other.Stars && Flags==other.Flags && Exceptional==other.Exceptional
			&& General==other.General && Primary==other.Primary && Secondary==other.Secondary;
		internal void Write(ZPackage packet)
		{
			packet.Write(Prefab); packet.Write(Stars); packet.Write((byte)General); packet.Write((byte)Primary); packet.Write((byte)Secondary); packet.Write((byte)(Flags | (Exceptional != 0 ? 128 : 0)));
			if (Exceptional != 0) packet.Write(Exceptional);
		}
		internal static FollowerSummary Decode(ZPackage packet)
		{
			int prefab=packet.ReadInt(), stars=packet.ReadInt(); byte general=packet.ReadByte(), primary=packet.ReadByte(), secondary=packet.ReadByte(), flags=packet.ReadByte();
			if ((flags & 128) != 0 && packet.Size()-packet.GetPos() < sizeof(long)) throw new FormatException("Incomplete exceptional effect.");
			long exceptional = (flags & 128) != 0 ? packet.ReadLong() : 0;
			if ((flags & 128) != 0 && (exceptional <= 0 || CareRules.Duration((ExceptionalState)(exceptional & 15)).Max == 0))
				throw new FormatException("Invalid exceptional effect.");
			flags &= 127;
			if (stars<0 || general>(byte)Wellbeing.Excellent || (flags>>4)>(int)EpisodeStage.Recovery || !TemperamentRules.KnownMood(primary)
				|| !TemperamentRules.KnownMood(secondary)) throw new FormatException("Invalid temperament summary.");
			return new FollowerSummary(prefab,stars,(Wellbeing)general,(SpecificMood)primary,(SpecificMood)secondary,flags,exceptional);
		}
	}
}
