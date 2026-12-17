using System;
namespace Kratyr.Companions
{
	public static partial class KratyrTamingIntegration
	{
		// 0 = normal AI, 1 = manual waiting for explicit orders, 2 = rider steering.
		internal static Func<MonsterAI,int> RiderControl { get; private set; }
		public static void SetRiderControl(Func<MonsterAI,int> control) => RiderControl=control;
		internal static Func<MonsterAI,bool,bool> RiderAutomatic { get; private set; }
		public static void SetRiderAutomatic(Func<MonsterAI,bool,bool> activate) => RiderAutomatic=activate;
		internal static Func<MonsterAI,bool,bool,bool> RiderRebellion { get; private set; }
		private static Func<MonsterAI,Player> outburst;
		public static void SetRiderRebellion(Func<MonsterAI,bool,bool,bool> react,Func<MonsterAI,Player> victim)
		{
			RiderRebellion=react;
			outburst=victim;
		}
		internal static Player Outburst(MonsterAI ai,ZDO data) =>
			data!=null && data.GetLong(ZDOVars.s_user)!=0 && (CombatMode)data.GetLong(CompanionState.CombatKey)==CombatMode.Aggressive
			&& !CompanionFading.Blocking(data) && !LeadershipAbilities.Holding(data) && !LeadershipAbilities.HasDirective(data)
			&& !CompanionNetwork.StaffGroundActive(data) ? outburst?.Invoke(ai) : null;
		public static bool MountStaff(Character mount,bool toggle) => CommandStaff.MountedSelection(mount,toggle);

		// KT registers its authority check only after binding the complete v1 contract.
		internal static Func<Character,bool> MobilityOwner { get; private set; }
		public static void SetMobilityOwnerV1(Func<Character,bool> owns) => MobilityOwner=owns;
		public static (float Height,float Swim,float Speed,float Reach) MobilityBaseV1(string species)
		{
			var profile=CreatureTraining.MountedSpecies(species);
			var settings=CreatureTraining.Settings;
			return (settings.MountJump ? profile.JumpHeight : 0f,settings.MountSwim ? profile.SwimSpeed : 0f,
				profile.JumpSpeed,profile.JumpReach);
		}
		public static (float Bonus,float Bond,float Cap) JumpModifiersV1(ZDO data,long rider) =>
			(CreatureTraining.MountJump(data),CompanionBond.Value(data,rider),CreatureTraining.Settings.JumpBond);
		public static (float Speed,float Acceleration,float TraitSpeed,float TraitAcceleration) SwimModifiersV1(ZDO data)
			=> CreatureTraining.RiddenSwimModifiers(data);
		public static float MountCostV1(Sadle saddle,float amount) => SpecializationPatches.EffectiveMountCost(saddle,amount);
		public static bool SprintPressedV1() => CreatureTraining.Config.MountSprint.Value.IsDown();

		internal static Type PassiveAnimalType { get; private set; }
		public static void SetPassiveAnimalType(Type type)
		{
			if (type != null && type.IsSubclassOf(typeof(MonsterAI))) PassiveAnimalType = type;
		}

		internal static Func<Character, string> SexReader { get; private set; }
		public static void SetSexReader(Func<Character, string> read) => SexReader = read;

		internal static Func<Character,string> BreedingStatus;
		public static void SetBreedingStatus(Func<Character,string> status) => BreedingStatus=status;
		public static float PregnancyRate(ZDO d) => Plugin.Active ? 1f+.1f*Beastmaster.Raised(d) : 1f;
		public static string BiologyClass(ZDO d) => Plugin.Active ? Specializations.Classify(d).ToString() : "unknown";
		public static float TamingTrainer(ZDO d) => Plugin.Active ? Beastmaster.Strength(TamingExperience.Feeder(d),Subclass.Trainer) : 0;
		public static bool CanStartBreeding(ZDO d) => !Plugin.Active || (Specializations.BreedingAllowed(d) &&
			!GameAccess.IsPlayerSummon(d) && !Construct.IsPrefab(d) && Specializations.Classify(d)==CompanionKind.Beast);
		public static bool BreedingPaused(ZDO beast) => Plugin.Active && Beastmaster.BreedingPaused(beast);

		public static string CaptureParentTraits(ZDO mother, ZDO father)
		{
			if (!TamedProgression.CanTrackOffspring) return "";
			var traits = new System.Collections.Generic.HashSet<CreatureTrait>(CreatureTraining.ParentTraits(mother));
			traits.UnionWith(CreatureTraining.ParentTraits(father));
			return CreatureTraits.EncodeCandidates(traits);
		}

		public static int OffspringLevel(Character mother, Character father)
		{
			var stars = CompanionNetwork.OffspringStars;
			if (!stars.Enabled) return 1;
			var breeding = mother.GetComponent<Procreation>();
			return stars.RollLevel(mother.GetLevel(), father.GetLevel(), breeding ? breeding.m_minOffspringLevel : 1,
				UnityEngine.Random.value, UnityEngine.Random.value);
		}

		// Called on a fresh server-owned result before an instance can generate its own KC state.
		public static void PrepareOffspring(ZDO source, ZDO target, string traits, bool growth)
		{
			if (!target.IsOwner()) return;
			if (TamedProgression.CanTrackOffspring) target.Set("KratyrCompanions.DomesticOrigin", (int)DomesticOrigin.Offspring);
			CreatureTraining.SetParentTraits(target, traits);
			if (!growth) return;
			Chronicle.Grow(source, target);
			CreatureHistory.CopyGrowth(source,target);
			CreatureTraining.TransferGrowth(CreatureTraining.SnapshotForGrowth(source), target);
			long recovered = source.GetLong(CreatureTraining.RecoveredXpKey);
			if (recovered != 0) target.Set(CreatureTraining.RecoveredXpKey, recovered);
			CompanionBond.Copy(source, target);
			Loyalty.TransferGrowth(Loyalty.GrowthSnapshot(source), target);
			RecallNetwork.TransferCallCooldown(source, target);
			long owner = source.GetLong(CompanionState.OwnerKey);
			if (owner != 0)
			{
				var previous = CompanionState.Read(source);
				var next = CompanionState.Read(target);
				next.Owner = owner; next.OwnerName = previous.OwnerName; next.Revision++; next.Write(target);
				if (TamedProgression.Origin(target) == DomesticOrigin.Offspring) Chronicle.Witness(target, owner, ChronicleFact.Owned);
			}
			var identity = TemperamentStorage.Read(source);
			if (TemperamentStorage.StoreIfMissing(target, identity))
			{
				var checkpoint = source.GetByteArray(TemperamentStorage.EmotionKey, (byte[])null);
				if (checkpoint != null) target.Set(TemperamentStorage.EmotionKey, checkpoint);
				long history = source.GetLong(TemperamentStorage.HistoryKey);
				if (history != 0) target.Set(TemperamentStorage.HistoryKey, history);
			}
		}

		internal static Func<Player, float> ExternalLevel { get; private set; }

		// KT calls this after registering the existing Kratyr fallback ID. KC still
		// owns care and trainer progression, but KT owns skill observations here.
		public static bool UseFallbackSkill(int apiVersion, int skillId, Func<Player, float> readLevel)
		{
			if (apiVersion != 1 || skillId != 532355178 || readLevel == null ||
				TamingExperience.Provider != 0 || ExternalLevel != null) return false;
			ExternalLevel = readLevel;
			return true;
		}
	}
}
