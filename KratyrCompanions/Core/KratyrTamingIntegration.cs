using System;
namespace Kratyr.Companions
{
	public static class KratyrTamingIntegration
	{
		internal static Func<Character, string> SexReader { get; private set; }
		public static void SetSexReader(Func<Character, string> read) => SexReader = read;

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
