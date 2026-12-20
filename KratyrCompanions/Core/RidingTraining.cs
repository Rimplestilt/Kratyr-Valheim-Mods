using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	public static partial class KratyrTamingIntegration
	{
		// Only the baked prefab multiplier. The live bone already includes growth and size commands.
		public static float MountChassisScaleV1(string prefab)
		{
			foreach (var chassis in ConstructChassis.All)
				if (chassis.Prefab == prefab) return chassis.Scale;
			return 1f;
		}

		public static Dictionary<string,string> MountChassisV1()
		{
			var forms=new Dictionary<string,string>();
			foreach (var chassis in ConstructChassis.All) forms[chassis.Prefab]=chassis.Source;
			return forms;
		}

		// Null means ordinary biology. Empty means a managed body which cannot be ridden.
		public static string MountSourceV1(ZDO data)
		{
			if (data==null) return null;
			if (Construct.IsPrefab(data)) return Construct.Valid(data) ? Construct.ShapeOf(data).Source : "";
			if (!GameAccess.Tamed(data) || !GameAccess.IsSummon(data)) return null;
			return GameAccess.SummonerId(data)!=0 || CompanionState.Read(data,false).Owner!=0
				? GameAccess.Prefab(data)?.name ?? "" : "";
		}

		// Admission is separate from access to bags, equipment and portal recovery.
		public static bool MountAdmissionV1(ZDO data, long actor)
		{
			if (!Plugin.Active || !CompanionNetwork.WeightedFollowers) return true;
			if (data==null || actor==0 || CompanionNetwork.RideLocked(actor)) return false;
			long controller=data.GetLong(CompanionState.ControllerKey);
			if (controller==actor || controller==0 && MountSharingOwnerV1(data)==actor) return true;
			return Rules.SharedMountSlot(controller,data.GetLong(CompanionState.GuestRidingKey),MountSharingOwnerV1(data));
		}

		// -1 reads the synchronized response. Other values request a change through the mount owner.
		internal static Func<Character,int,int> RideResponse;
		internal static Func<MonsterAI,Character,bool> RespondToHit;
		public static Func<MonsterAI,Character,bool> RegisterRideResponseV1(Func<Character,int,int> setting,Func<MonsterAI,Character,bool> respond)
		{
			RideResponse=setting;
			RespondToHit=respond;
			return BehaviorPatches.MayDefend;
		}
		internal static Func<Character,bool?,bool?> GuestRiding;
		public static void RegisterGuestRidingV1(Func<Character,bool?,bool?> access) => GuestRiding=access;
		public static long MountSharingOwnerV1(ZDO data)
		{
			if (data==null || !Plugin.Active || CompanionFading.Blocking(data)) return 0;
			if (Construct.IsPrefab(data)) return Construct.Valid(data) ? Construct.State(data).SharingOwner : 0;
			return GameAccess.Tamed(data) ? CompanionState.Read(data,false).SharingOwner : 0;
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
        internal static Func<Character,Inventory> BagView;
        public static float MountHitV1(Humanoid creature,ZDO data,ItemDrop.ItemData weapon,Attack attack) =>
            CreatureAttackPreview.Mounted(creature,data,weapon,attack);

        public static void RegisterBagViewV1(Func<Character,Inventory> view) => BagView=view;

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
		internal static readonly Dictionary<string,string> AttackSources=new(StringComparer.OrdinalIgnoreCase);
		public static string MountAttackSourceV1(string weapon) => AttackSources.TryGetValue(weapon,out var source)?source:weapon;
		public static float MountRangerSpeedV1(ZDO data) => 1f + .05f * Beastmaster.Ranger(data, mountedOnly: true);
		public static float MountModeSpeedV1(ZDO data) => Construct.Valid(data) ? Construct.MovementFor(data) : 1f;
		public static int RidingRevisionV1(ZDO data) => unchecked((CreatureTraining.Read(data)?.Revision ?? -1)*397 ^
			CreatureTraining.RidingVersion ^ (MountModeSpeedV1(data)-1f).GetHashCode());
		internal static Func<HitData,bool> IsImpact;
		public static void RegisterImpactV1(Func<HitData,bool> check) => IsImpact=check;
		public static void GetImpactEffectsV1(ZDO data,float[] effects) => CreatureTraining.ImpactEffects(data,effects);
		public static void GetRidingEffectsV2(ZDO data,float[] output,List<string> details) => CreatureTraining.RidingEffects(data,output,details);
		public static void GetRidingEffectsV1(ZDO data,float[] output,List<string> details) => CreatureTraining.RidingEffects(data,output,details);
		public static void ReportMountPracticeV1(ZDO data,int jumps,int swimCm)
		{
			if (data?.IsOwner()!=true || CreatureTraining.RidingSetting(2)==0) return;
			CreatureTraining.MountPractice(data,jumps,swimCm);
		}
		public static double RideProgressV1(ZDO data) => CreatureTraining.RideProgress(data);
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
		internal static double RideProgress(ZDO data)
        {
            if(Read(data) is not CreatureTrainingRecord record) return -1;
            var row=record.Attributes[(int)CreatureAttribute.Riding];
            int n=row.Natural;
            return n*RidingSetting(3)+n*(n-1)*.5*RidingSetting(4)+row.XP;
        }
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

		internal static void ImpactEffects(ZDO data,float[] a)
		{
			a[4]=a[5]=1;
			a[6]=.05f*Beastmaster.Ranger(data);
			if (Read(data) is not CreatureTrainingRecord record) return;
			if (Allowed(data))
			{
				float Rank(CreatureAttribute id)
				{
					var row=record.Attributes[(int)id];
					return Math.Min(100,row.Natural+row.Allocated);
				}
				a[0]=Rank(CreatureAttribute.Fortitude);
				a[1]=Rank(CreatureAttribute.Vitality);
				a[2]=Rank(CreatureAttribute.Endurance);
				a[3]=Rank(CreatureAttribute.Strength);
			}
			if (!TraitsEnabled(data) || record.Traits==null) return;
			if (Settings.Expansion && KratyrTamingIntegration.TraitSupport!=null)
			{
				a[4]=1+TraitBonus(data,TraitEffect.Landing);
				a[5]=1+TraitBonus(data,TraitEffect.Carry);
				return;
			}
			int RankOf(CreatureTrait trait)
			{
				int highest=0;
				for (int i=0;i<record.Traits.Length;i++)
					if (record.Traits[i]==trait) highest=Math.Max(highest,record.TraitRank(i));
				return highest;
			}
			if (RankOf(CreatureTrait.SpringLegged)>0) a[4]*=.90f;
			if (RankOf(CreatureTrait.Daredevil)>0) a[4]*=.94f;
			if (RankOf(CreatureTrait.Frail)>0) { a[4]*=1.08f; a[5]*=.90f; }
			a[4]*=RankOf(CreatureTrait.HeavyFooted) switch { 0=>1,1=>1.06f,2=>1.10f,_=>1.15f };
			if (RankOf(CreatureTrait.Powerful)>0) a[5]*=1.12f;
			if (RankOf(CreatureTrait.Hardy)>0) a[5]*=1.06f;
		}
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
				if (e.Length>=15)
				{
					e[13]=CreatureTrainingRecord.Effective(record.Attributes[(int)CreatureAttribute.Endurance],Settings.Overflow,Settings.OverflowFactor);
					e[14]=CreatureTrainingRecord.Effective(record.Attributes[(int)CreatureAttribute.Fortitude],Settings.Overflow,Settings.OverflowFactor);
				}
				if (e.Length>=20)
					e[19]=CreatureTrainingRecord.Effective(record.Attributes[(int)CreatureAttribute.Ingenuity],Settings.Overflow,Settings.OverflowFactor);
				e[4]=Rank(CreatureAttribute.Recovery);
				if (e.Length>=19)
				{
					e[17]=Rank(CreatureAttribute.Focus);
					e[18]=Rank(CreatureAttribute.Discipline);
				}
			}
			if (!TraitsEnabled(data) || record.Traits==null) return;
			var body=BodyTraits(data);
			for(int i=0;i<record.Traits.Length;i++)
			{
				var def=CreatureTraits.Find(record.Traits[i]);
				if (def==null) continue;
				int rank=record.TraitRank(i);
				var effects=CreatureTraits.Live(def,rank,body);
				bool relevant=false;
				foreach (var effect in effects)
				{
					int index=effect.Effect switch {
						TraitEffect.Sprint=>5, TraitEffect.Response=>6, TraitEffect.Turn=>7, TraitEffect.Slope=>8,
						TraitEffect.Steps=>9, TraitEffect.Reach=>10, TraitEffect.Drain=>11, _=>-1 };
					if (index>=0)
					{
						if (index==5 && e.Length>=17)
						{
							if (def.Id==CreatureTrait.FleetFooted) e[15]=.08f;
							if (def.Id==CreatureTrait.HeavyHauler) e[16]=-.04f;
						}
						bool factor=(body&TraitBody.Expansion)!=0 && index is 5 or 6 or 9;
						e[index]=factor?(1+e[index])*(1+effect.Fraction)-1:e[index]+effect.Fraction;
					}
					relevant |= index>=0 || effect.Effect>=TraitEffect.Carry || effect.Effect is TraitEffect.JumpHeight or TraitEffect.SwimSpeed or TraitEffect.SwimAcceleration;
				}
				if (relevant && details!=null) details.Add(def.DisplayName(rank)+"  "+TraitText(def,rank,body));
			}
		}
	}
}
