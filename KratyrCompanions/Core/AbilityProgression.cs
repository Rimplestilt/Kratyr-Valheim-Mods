using System;
using System.Globalization;

namespace Kratyr.Companions
{
	internal static class AbilityProgression
	{
		private const int PointCost = 3;
		private const int MaximumSkillPoints = 500;
		internal const int MaximumBonusPoints = int.MaxValue - MaximumSkillPoints;
		internal static int Price(int slot, int rank) => slot == 0 && rank == 0 || slot == 3 && rank > 0 ? 0 : PointCost;
		internal static long Spent(int slot, int rank) => (long)Math.Max(0, rank - (slot == 0 ? 1 : 0)) * PointCost;
		internal static int BestLevel(int previous, float level) =>
			TamedStatRules.Finite(level) ? Math.Max(previous, (int)Math.Min(MaximumSkillPoints, Math.Max(0f, level))) : previous;
		internal static int Pack(int highest, int first, int second, int third) => highest * 64 + first + 4 * second + 16 * third;
		internal static bool TryUnpack(int packed, out (int Best, int First, int Second, int Third) record, bool legacy = false)
		{
			record = default;
			if ((uint)packed > 32063) return false;
			int best = packed / 64, first = packed & 3, second = packed >> 2 & 3, third = packed >> 4 & 3;
			if (first == 0 && legacy && best == 0) first = 1;
			if (!ValidRanks(best, first, second, third)) return false;
			record = (best, first, second, third);
			return true;
		}
		internal static bool ValidRanks(long budget, int first, int second, int third)
			=> first > 0 && second >= 0 && third >= 0 && Spent(0, first) + Spent(1, second) + Spent(2, third) <= budget;

		internal static bool TryReadBudget(string encoded, out (int Budget, int First, int Second, int Third) ranks)
		{
			ranks = default;
			if (string.IsNullOrEmpty(encoded) || encoded.Length > 43) return false;
			string[] fields = encoded.Split(',');
			if (fields.Length != 4 || !TryReadWhole(fields[0], out int budget) || !TryReadWhole(fields[1], out int first)
				|| !TryReadWhole(fields[2], out int second) || !TryReadWhole(fields[3], out int third)
				|| !ValidRanks(budget, first, second, third)) return false;
			ranks = (budget, first, second, third);
			return true;
		}

		internal static string SaveBranch(int best, int bonus, double xp, int first, int second, int third)
			=> FormattableString.Invariant($"v4:{best},{bonus},{xp:R},{first},{second},{third}");

		internal static bool TryReadBranch(string encoded, out (int Best, int Bonus, double XP, int First, int Second, int Third) ranks, int purchased = 0)
		{
			ranks = default;
			if (string.IsNullOrEmpty(encoded) || encoded.Length > 128 || !encoded.StartsWith("v4:", StringComparison.Ordinal)) return false;
			string[] fields = encoded.Substring(3).Split(',');
			if (fields.Length != 6 || !TryReadWhole(fields[0], out int best) || best > MaximumSkillPoints
				|| !TryReadWhole(fields[1], out int bonus) || bonus > MaximumBonusPoints
				|| !double.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double xp)
				|| double.IsNaN(xp) || xp < 0d || xp >= PracticeXPRequired(bonus)
				|| !TryReadWhole(fields[3], out int first) || !TryReadWhole(fields[4], out int second)
				|| !TryReadWhole(fields[5], out int third) || !ValidRanks((long)best + bonus + purchased, first, second, third)) return false;
			ranks = (best, bonus, xp, first, second, third);
			return true;
		}

		internal static bool TryReadLeadershipRanks(string text, int points, out int hold, out int enrage, out int guardian, out int call)
		{
			hold = enrage = guardian = call = 0;
			if (text == null || text.Length > 32) return false;
			var fields = text.Split(',');
			return fields.Length is 3 or 4 && TryReadWhole(fields[0], out hold) && hold is 0 or 1
				&& TryReadWhole(fields[1], out enrage) && TryReadWhole(fields[2], out guardian)
				&& (fields.Length == 3 || TryReadWhole(fields[3], out call) && call < RecallRules.MaxCallRank)
				&& (long)hold + enrage + guardian + call <= points;
		}

		internal static bool TryReadWhole(string text, out int value)
			=> int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);

		internal static bool ReconcilePurchase(int purchased, int acknowledged, int granted, out int total)
		{
			total = purchased;
			if (acknowledged < 0 || granted <= acknowledged) return false;
			total = (int)Math.Min(MaximumBonusPoints, (long)purchased + granted - acknowledged);
			return true;
		}

		internal static double PracticeXPRequired(int points) => 1000d + 100d * points;
		internal static void AdvancePractice(ref int points, ref double progress, float earned)
		{
			progress += earned;
			double next = PracticeXPRequired(points);
			if (progress < next) return;
			int low = 0, high = MaximumBonusPoints - points;
			while (low < high)
			{
				int count = low + (high - low + 1) / 2;
				if (TotalCost(count) <= progress) low = count;
				else high = count - 1;
			}
			progress = points + low == MaximumBonusPoints ? 0d : Math.Max(0d, progress - TotalCost(low));
			points += low;

			double TotalCost(int count) => count * (next + 50d * (count - 1));
		}

		internal static int RecallPercent(int rank) => 89 + Math.Min(11, Math.Max(1, rank));
		internal static int RecallAward(int eligible, int rank) => (int)((long)Math.Max(0, eligible) * RecallPercent(rank) / 100);
		internal static int ForageSlots(int rank) => rank <= 0 ? 0 : 2 + Math.Min(10, rank);
		internal static int ForageRadius(int rank) => rank <= 0 ? 0 : 13 + Math.Min(10, rank);

		private static int Steps(int rank) => Math.Max(1, rank) - 1;
		private static float DiminishingSteps(int rank, float limit)
		{
			int steps = Steps(rank);
			if (steps <= 2) return steps;
			float extra = steps - 2;
			return 2f + limit * extra / (limit + extra);
		}
		internal static float BindMultiplier(int rank) => 1f + 0.05f * Steps(rank);
		internal static int BindCooldown(int rank) => Math.Max(0, 60 - Steps(rank));
		internal static float SoulFraction(float baseline, int rank) => Math.Min(1f, baseline + 0.005f * DiminishingSteps(rank, 18f));
		internal static float SoulCooldown(float baseline, int rank) => Math.Max(5f, baseline * (1f - 0.0125f * DiminishingSteps(rank, 18f)));
		internal static float WardFraction(int rank) => 0.10f + 0.02f * Steps(rank);
		internal static long WardDuration(int rank) => 20L + Steps(rank);
		internal static int SubsumeCooldown(int rank) => Math.Max(0, 60 - Steps(rank));
		internal static float SubsumeFraction(int rank) => Math.Min(1f, 0.10f + 0.01f * Steps(rank));
		internal static float CostMultiplier(float skill) => 1f - 0.0016f * Math.Min(500f, Math.Max(0f, skill));
		internal static float WorkMultiplier(int rank) => 1f + 0.25f * Steps(rank);
		internal const int MaxWorkTargets = 8;
		internal static int WorkTargets(int rank) => Math.Min(MaxWorkTargets, Math.Max(1, rank));
		internal const int StaffObjectMarks = 3;
		internal static int StaffWorkTargets(int rank) => Math.Min(StaffObjectMarks, WorkTargets(rank));

		// A busy section is a fallback, never exclusive. Prefer a free surface
		// within a short walk over crowding the first worker.
		internal static float WorkSectionCost(float distanceSquared, bool busy)
			=> distanceSquared + (busy ? 16f : 0f);
		internal static int WorkDuration(int rank) => (int)Math.Min(180L, 20L + 5L * Steps(rank));
		internal static float TrailSpeedBonus(int rank) => 0.12f + 0.04f * DiminishingSteps(rank, 11f);
		internal static float TrailStaminaSavings(int rank) => 0.15f + 0.05f * DiminishingSteps(rank, 11f);
		internal static float PackFollowupBonus(int rank) => 0.25f + 0.10f * Steps(rank);
		internal const int MaximumCargoSlots = 32;
		internal static int HaulCapacity(int rank) => 3 + Math.Min(MaximumCargoSlots - 3, Steps(rank));
		internal static long HaulDuration(int rank) => 5L;
		internal static float HaulWeight(int rank, float industrialist) => (300f + 50f * Steps(rank)) * (1f + .2f * industrialist);
		internal static float RallyRadius(int rank) => 10f + .5f * Steps(rank);
		internal static long RallyDuration(int rank) => 60L + 5L * Steps(rank);
		internal static int RallyCooldown(int rank) => (int)Math.Max(60L, 300L - 5L * Steps(rank));
		internal static float RallyResistance(int rank, bool construct = false) => (.15f + .01f * Steps(rank)) * (construct ? 1.5f : 1f);
		internal static float RallyRecovery(int rank) => .25f + .02f * Steps(rank);
		internal static float RallyDiscipline(int rank) => .20f + .01f * Steps(rank);
		internal static float ConditioningBonus(int rank) => (5 + Math.Min(5, Math.Max(1, rank) / 2)) / 100f;
		internal static long ConditioningDuration(int rank) => 600L + 30L * Steps(rank);
		internal static float CrippleMovementSlow(int rank, float hunt) => Math.Min(1f, (.40f + .01f * Steps(rank)) * hunt);
		internal static long CrippleDuration(int rank) => 6L + 2L * Steps(rank);
		internal static long BloodScentDuration(int rank) => 30L + 5L * Steps(rank);
		internal static float BloodScentBonus(int rank) => .20f + .01f * Steps(rank);
		internal static int ConditioningCooldown(int rank) => (int)Math.Max(60L, 1800L - 15L * Steps(rank));
		internal static int CrippleCooldown(int rank) => (int)Math.Max(60L, 240L - 15L * Steps(rank));
		internal static int BloodScentCooldown(int rank) => (int)Math.Max(60L, 300L - 10L * Steps(rank));
		internal static int HuntCooldown(int seconds, int floor, float huntmaster)
			=> huntmaster > 0f ? Math.Max(floor, (int)Math.Round(seconds * (1d - .05d * huntmaster), MidpointRounding.AwayFromZero)) : seconds;

		internal static long BeastUtilityDuration(int rank) => 30L + 5L * Steps(rank);
		internal static int BeastUtilityCooldown(int rank) => (int)Math.Max(0L, 180L - 5L * Steps(rank));
		internal static float TreasureRange(int rank) => Steps(rank) <= 4 ? 0.8f + 0.05f * Steps(rank)
			: 1f + 0.5f * (Steps(rank) - 4f) / (20f + Steps(rank) - 4f);
		internal static float FearRange(int rank) => 6f + DiminishingSteps(rank, 10f);
		internal static int FearDuration(int rank) => (int)Math.Ceiling(3f + DiminishingSteps(rank, 10f));
		internal static float FearHealthRatio(int rank) => Math.Min(1f, 0.7f + 0.1f * DiminishingSteps(rank, 10f));
		// Host settings snapshot. Percent values are percentage points, not fractions.
		internal static float RestBaseRate=.5f, RestRateStep=.1f;
		internal static int RestBaseTime=12, RestTimeStep=2, RestBaseCooldown=120, RestCooldownStep=3, RestFloor=5;
		internal static int EssenceBase=80, EssenceStep=1, EssenceCap=95;
		internal static long RestDuration(int rank)=>RestBaseTime+(long)RestTimeStep*Steps(rank);
		internal static int RestCooldown(int rank)=>(int)Math.Max(RestFloor,RestBaseCooldown-(long)RestCooldownStep*Steps(rank));
		internal static float RestHealRate(int rank)=>(RestBaseRate+RestRateStep*Steps(rank))/100f;
		internal static int EssencePercent(int rank)=>(int)Math.Min(EssenceCap,EssenceBase+(long)EssenceStep*Steps(rank));
		internal static int SubsumeAward(int amount,int rank)=>(int)((long)Math.Max(0,amount)*EssencePercent(rank)/100);

		internal static float RestBondMultiplier(float bond) => 1f + Math.Max(0f, Math.Min(100f, bond)) * 0.001f;
		internal static float RestHeal(float current, float maximum, int rank, float recovery = 1f)
			=> Math.Max(0f, Math.Min(maximum - current, maximum * RestHealRate(rank) * recovery));
	}
}
