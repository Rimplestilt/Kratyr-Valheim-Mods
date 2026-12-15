using System;

namespace Kratyr.Companions
{
	internal struct SummonActionRules
	{
		internal float Eitr, HealFraction, Range, Cooldown, DismissalHold;
		internal static SummonActionRules Default => new SummonActionRules
		{
			Eitr = 25f, HealFraction = 0.08f, Range = 30f, Cooldown = 40f, DismissalHold = 120f
		};
		internal AbilityCost SoulCost(float skill, bool individual)
		{
			var cost = new AbilityCost(Eitr, 0.25f, skill);
			return new AbilityCost(Math.Max(5f, cost.Eitr - (individual ? 5f : 0f)),
				Math.Max(0.05f, cost.Health - (individual ? 0.05f : 0f)));
		}
		internal const float SoulLinkReferenceHP = 1000f;
		internal static float Heal(float current, float maximum, float fraction)
		{
			if (!(current > 0f && maximum > current && fraction > 0f) || !TamedStatRules.Finite(maximum) || !TamedStatRules.Finite(fraction)) return 0f;
			return (float)Math.Min(maximum - current, Math.Sqrt((double)maximum * SoulLinkReferenceHP) * fraction);
		}
		internal static bool MatchesReservation(int prefab, int family, int reservedPrefab, int reservedFamily) =>
			prefab == reservedPrefab && (family == 0 || family == reservedFamily);
	}

	// Implementations persist the creature receipt and a cumulative healing goal.
	// Replaying either grant after interruption must leave the same balance.
	internal interface ISubsumeJournal
	{
		bool Settled { get; }
		bool CreditEssence();
		void GrantHealing();
		void Complete();
	}
	internal static class SubsumeSettlement
	{
		internal static bool Replay<T>(T journal) where T : ISubsumeJournal
		{
			if (journal.Settled) return true;
			if (!journal.CreditEssence()) return false;
			journal.GrantHealing();
			journal.Complete();
			return true;
		}
	}

	internal readonly struct AbilityCost
	{
		internal readonly float Eitr, Health;
		internal AbilityCost(float eitr, float health, float skill = 0f)
		{
			float multiplier = AbilityProgression.CostMultiplier(skill);
			Eitr = eitr * multiplier;
			Health = health * multiplier;
		}
		internal AbilityCost ForTargets(int count) => new AbilityCost(Eitr * count, Health * count);
		internal static float UnusedShare(int paidTargets, int affected)
			=> paidTargets > 0 ? Math.Max(0, paidTargets - Math.Max(0, affected)) / (float)paidTargets : 0f;
	}
}
