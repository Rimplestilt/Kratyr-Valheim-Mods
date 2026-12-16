using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	public static partial class KratyrTamingIntegration
	{
		// Null means ordinary biology. Empty means a managed body which cannot be ridden.
		public static string MountSourceV1(ZDO data)
		{
			if (data==null) return null;
			if (Construct.IsPrefab(data)) return Construct.Valid(data) ? Construct.ShapeOf(data).Source : "";
			if (!GameAccess.Tamed(data) || !GameAccess.IsSummon(data)) return null;
			return GameAccess.SummonerId(data)!=0 || CompanionState.Read(data,false).Owner!=0
				? GameAccess.Prefab(data)?.name ?? "" : "";
		}

		public static bool MountHandlerV1(ZDO data,long actor)
		{
			if (actor==0 || CompanionFading.Blocking(data)) return false;
			bool construct=Construct.IsPrefab(data);
			if (construct && !Construct.Valid(data)) return false;
			var state=construct ? Construct.State(data) : CompanionState.Read(data,false);
			if (state.AwaitingSlot || !state.CanControl(actor)) return false;
			if (construct) return state.Handler==actor;
			if (!GameAccess.IsSummon(data)) return true;
			return (state.Handler!=0 ? state.Handler : GameAccess.SummonerId(data))==actor;
		}

		internal static Func<Character,string,List<string[]>> MountRows;
		internal static Func<Character,string,ItemDrop.ItemData,long,string,string> MountAction;
		internal static Func<ZDO,int,int> MountPolicy;

		public static void RegisterMountV1(Func<Character,string,List<string[]>> rows,
			Func<Character,string,ItemDrop.ItemData,long,string,string> action,
			Func<ZDO,int,int> policy,Func<string,bool> traits)
		{
			MountRows=rows;
			MountAction=action;
			MountPolicy=policy;
			CreatureTraits.MountTraits=traits;
		}

		public static float MountRecoveryV1(Sadle saddle,float rate) => SpecializationPatches.ScaleMountRecovery(rate,saddle);
		public static int RidingRevisionV1(ZDO data) => unchecked((CreatureTraining.Read(data)?.Revision ?? -1)*397 ^ CreatureTraining.RidingVersion);
		public static void GetRidingEffectsV1(ZDO data,float[] output,List<string> details) => CreatureTraining.RidingEffects(data,output,details);
		public static void ReportMountPracticeV1(ZDO data,int jumps,int swimCm)
		{
			if (data?.IsOwner()!=true || CreatureTraining.RidingSetting(2)==0) return;
			CreatureTraining.MountPractice(data,jumps,swimCm);
		}
		public static bool ReportRideV1(ZDO data,int cm,bool flush) => CreatureTraining.RideDistance(data,cm,flush);
	}

	internal static partial class CreatureTraining
	{
		internal static int RidingVersion => effectVersion;
		internal static int RidingCap => Math.Min(100, Settings.NaturalCap);
		internal static int RidingSetting(int key) => KratyrTamingIntegration.MountPolicy?.Invoke(null,key) ?? (key==3?20:key==4?2:0);
		internal static bool RidingCandidate(ZDO data) => data!=null && KratyrTamingIntegration.MountPolicy?.Invoke(data,0)==1;
		internal static int RidingCost(int rank) => CreatureTrainingRecord.RidingCost(rank,RidingSetting(3),RidingSetting(4));
		internal static int RidingLevel(CreatureTrainingRecord.Attribute row,int draft=0) => Math.Min(RidingCap,row.Natural+row.Allocated+draft);

		// Same-process callback from the sole active controller and ZDO owner. A dry run asks
		// whether to flush early. No client-supplied distance messages or general XP awards.
		internal static bool RideDistance(ZDO data,int cm,bool flush)
		{
			if (cm<=0 || data?.IsOwner()!=true || !Settings.Natural || RidingSetting(2)==0 || !EarnsExperience(data)
				|| Read(data) is not CreatureTrainingRecord record) return false;
			var row=record.Attributes[(int)CreatureAttribute.Riding];
			if (row.Natural>=RidingCap) return false;
			int metres=RidingSetting(5);
			if (!flush) return row.XP+cm/(100d*metres)>=RidingCost(row.Natural);
			if (!record.AwardRide(cm,metres,RidingSetting(3),RidingSetting(4),RidingCap)) return false;
			Save(data,record);
			return true;
		}

		// Natural practice uses the same learning multipliers and cap checks as other
		// attributes. Neither exercise grants general levels, kills or Riding distance.
		internal static void MountPractice(ZDO data,int jumps,int swimCm)
		{
			if (jumps>0) Award(data,jumps*.2f,TrainingActivity.MountedJump);
			if (swimCm>0) Award(data,swimCm/4000f,TrainingActivity.MountedSwim);
		}
		internal static float JumpAgility(ZDO data) =>
			Allowed(data) && Read(data) is CreatureTrainingRecord record
				? CreatureTrainingRecord.Effective(record.Attributes[(int)CreatureAttribute.Agility],Settings.Overflow,Settings.OverflowFactor)
				: 0f;

		internal static void RidingEffects(ZDO data,float[] e,List<string> details)
		{
			if (Read(data) is not CreatureTrainingRecord record) return;
			float Rank(CreatureAttribute id)
			{
				var row=record.Attributes[(int)id];
				int total=id==CreatureAttribute.Riding ? RidingLevel(row) : Math.Min(100,row.Natural+row.Allocated);
				details?.Add($"{id} {row.Natural}+{row.Allocated} ({total})");
				return total/100f;
			}
			if (Allowed(data))
			{
				e[0]=Rank(CreatureAttribute.Riding);
				e[1]=Rank(CreatureAttribute.Agility);
				if (e.Length>12) e[12]=CreatureTrainingRecord.Effective(record.Attributes[(int)CreatureAttribute.Agility],Settings.Overflow,Settings.OverflowFactor);
				e[2]=Rank(CreatureAttribute.Strength);
				e[3]=Rank(CreatureAttribute.Endurance);
				e[4]=Rank(CreatureAttribute.Recovery);
			}
			if (!TraitsEnabled(data) || record.Traits==null) return;
			for(int i=0;i<record.Traits.Length;i++)
			{
				var def=CreatureTraits.Find(record.Traits[i]);
				if (def==null) continue;
				int rank=record.TraitRank(i);
				var (effects,scale)=def.AtRank(rank);
				bool relevant=false;
				foreach (var effect in effects)
				{
					int index=effect.Effect switch {
						TraitEffect.Sprint=>5, TraitEffect.Response=>6, TraitEffect.Turn=>7, TraitEffect.Slope=>8,
						TraitEffect.Steps=>9, TraitEffect.Reach=>10, TraitEffect.Drain=>11, _=>-1 };
					if (index>=0) e[index]+=effect.Fraction*scale;
					relevant |= index>=0 || effect.Effect is TraitEffect.JumpHeight or TraitEffect.SwimSpeed or TraitEffect.SwimAcceleration;
				}
				if (relevant && details!=null) details.Add(def.DisplayName(rank)+"  "+def.Describe(rank));
			}
		}
	}
}
