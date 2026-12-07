using System;

namespace Kratyr.Companions
{
	internal enum SpecializationActivity { Combat, Travel, MountedTravel, Feeding, Healing, Reassurance, Breeding, Disobedience }
	internal enum SpecializationScaling { Capped, Diminishing, Linear }
	internal enum HandlingEffect
	{
		BondGain, TrainingXp, CommandRange, PortalRange, TrustLossReduction, DisobedienceReduction,
		Recovery, RecallCooldownReduction, MountCapacity, MountRecovery, MountCostReduction,
		HungerReduction, OffspringTrust, Reassurance, MoodRecovery, PanicRecovery, GuardHold,
		Count
	}

	internal static class SpecializationRules
	{
		internal const int LivingKindCount = 3, KindCount = 4;
		internal const int ActivityCount = 8;
		internal const float ClassBonus = 0.10f;

		internal static float ClassExperienceMultiplier(CompanionKind? selected, CompanionKind earned)
			=> selected == earned ? 1f + ClassBonus : 1f;

		internal static float GroupMultiplier(int count, float perFollower, float maximum)
			=> count <= 0 ? 0f : 1f + Math.Min(maximum, (count - 1) * perFollower);

		internal static float EffectScale(float level, SpecializationScaling mode, float ceiling)
		{
			if (float.IsNaN(level) || float.IsInfinity(level) || level <= 0f) return 0f;
			if (level <= 100f || mode == SpecializationScaling.Linear) return level / 100f;
			return mode == SpecializationScaling.Capped ? 1f : 1f + (ceiling - 1f) * ((level - 100f) / level);
		}

		internal static float ResolveEffect(float value, float scale, float cap) => Math.Min(cap, value * scale);

		internal static int ScaledDuration(int seconds, float recovery) =>
			seconds <= 0 ? 0 : Math.Max(1, (int)Math.Ceiling(seconds / (1d + recovery)));

		internal static int TraitCount(float[] weights, double roll)
		{
			double total = 0d;
			foreach (float weight in weights) total += weight;
			if (total <= 0d) return 0;
			double remaining = roll * total;
			for (int count = 0; count < weights.Length - 1; count++)
				if ((remaining -= weights[count]) < 0d) return count;
			return weights.Length - 1;
		}

		internal static long HandlingActor(CompanionState state, long station)
		{
			if (state.Lost || state.AwaitingSlot) return 0L;
			long actor = state.Controller != 0L ? state.Controller : station != 0L ? station
				: state.Borrower != 0L ? state.Borrower : state.Owner;
			return Authorizes(state, actor) ? actor : 0L;
		}

		internal static CompanionKind ClassifyTame(bool natural, CompanionKind fallback, CompanionKind? configured)
			=> configured.HasValue && configured.Value != CompanionKind.Construct && (!natural || configured.Value != CompanionKind.Summon) ? configured.Value : fallback;

		internal static long Handler(CompanionState state, long station, long rider, SpecializationActivity activity)
		{
			if (state.Lost || state.AwaitingSlot) return 0L;
			if (activity == SpecializationActivity.MountedTravel)
				return Authorizes(state, rider) ? rider : 0L;
			if (activity == SpecializationActivity.Travel && rider != 0L) return 0L;
			long actor = state.Controller;
			if (actor == 0L && activity != SpecializationActivity.Travel) actor = station;
			if (actor == 0L && activity != SpecializationActivity.Travel && activity != SpecializationActivity.Combat)
				actor = state.Borrower != 0L ? state.Borrower : state.Owner;
			return Authorizes(state, actor) ? actor : 0L;
		}

		private static bool Authorizes(CompanionState state, long actor) =>
			actor != 0L && (state.Borrower != 0L ? state.Borrower == actor
				: state.Owner != 0L ? state.Owner == actor : state.Controller == actor);

		internal static float CombatShare(float pool, float amount, float enemyHealth, float qualifyingDamage) =>
			pool > 0f && amount > 0f && enemyHealth > 0f ? pool * (amount / Math.Max(enemyHealth, qualifyingDamage)) : 0f;
	}
}
