using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	internal sealed class RationRules
	{
		internal static readonly string[] DefaultFoods =
		{
			"RottenMeat", "NeckTail,RawMeat,DeerMeat,SA_TurtleMeat,SA_SeaTurtleMeat",
			"NeckTailGrilled,CookedMeat,CookedDeerMeat,SA_TurtleMeatCook,SA_SeaTurtleMeatCooked",
			"Sausages,CookedWolfMeat,FishCooked"
		};
		internal static readonly float[] DefaultMultipliers = { 0.8f, 0.9f, 1f, 1.05f };
		internal static readonly RationRules Defaults = new RationRules();
		internal const float DefaultAutoEatThreshold = 0.5f;
		internal readonly float Minimum, Scale, Reference, PerRank, BaseDuration, DurationReduction, BaseCooldown, CooldownReduction;
		internal readonly string[] Foods;
		internal readonly float[] Multipliers;
		private readonly Dictionary<string, int> tiers = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

		internal RationRules(float minimum = 60f, float scale = 100f, float reference = 1000f, float perRank = 0.01f,
			float duration = 30f, float durationReduction = 1f, float cooldown = 30f, float cooldownReduction = 1f,
			string[] foods = null, float[] multipliers = null)
		{
			Minimum = Setting(minimum, 60f, 0f, 1000000f); Scale = Setting(scale, 100f, 0f, 1000000f);
			Reference = Setting(reference, 1000f, 1f, 1000000f); PerRank = Setting(perRank, 0.01f, 0f, 10f);
			BaseDuration = Setting(duration, 30f, 0f, 3600f); DurationReduction = Setting(durationReduction, 1f, 0f, 3600f);
			BaseCooldown = Setting(cooldown, 30f, 0f, 3600f); CooldownReduction = Setting(cooldownReduction, 1f, 0f, 3600f);
			Foods = new string[4]; Multipliers = new float[4];
			for (int i = 0; i < 4; i++)
			{
				string list = foods?[i] ?? DefaultFoods[i];
				Foods[i] = list.Length <= 2048 ? list : DefaultFoods[i];
				Multipliers[i] = Setting(multipliers?[i] ?? DefaultMultipliers[i], DefaultMultipliers[i], 0f, 100f);
				foreach (string part in Foods[i].Split(','))
				{
					string name = part.Trim();
					if (name.Length > 0) tiers[name] = i + 1;
				}
			}
		}

		private static float Setting(float value, float fallback, float min, float max)
			=> float.IsNaN(value) || float.IsInfinity(value) ? fallback : Math.Min(max, Math.Max(min, value));
		private static int Steps(int rank) => Math.Max(1, rank) - 1;
		internal int Tier(string prefab) => prefab != null && tiers.TryGetValue(prefab, out int tier) ? tier : 0;
		internal double RankMultiplier(int rank) => 1d + PerRank * Steps(rank);
		internal float Duration(int rank) => Math.Max(0f, BaseDuration - Steps(rank) * DurationReduction);
		internal float Cooldown(int rank) => Math.Max(0f, BaseCooldown - Steps(rank) * CooldownReduction);
		internal float Healing(float maximum, int tier, int rank)
			=> maximum > 0f && !float.IsInfinity(maximum) && tier >= 1 && tier <= 4
				? (float)Math.Min(float.MaxValue, Math.Max(Minimum, Scale * Math.Sqrt(maximum / (double)Reference)) * Multipliers[tier - 1] * RankMultiplier(rank))
				: 0f;
		internal static float Slice(float remainingHeal, float remainingTime, float elapsed)
			=> remainingTime <= elapsed ? remainingHeal : remainingHeal * (elapsed / remainingTime);
		internal static float Effective(float scheduled, float current, float maximum)
			=> current > 0f && maximum > current ? Math.Max(0f, Math.Min(scheduled, maximum - current)) : 0f;
		internal static float ClockStep(double previous, double now) => now >= previous && now - previous <= 2d ? (float)(now - previous) : 0f;
		internal static bool ShouldAutoEat(float health, float maximum, float threshold)
			=> health > 0f && maximum > health && health < maximum * threshold;
		internal static float AutoEatThreshold(float threshold) => Setting(threshold, DefaultAutoEatThreshold, 0.05f, 0.95f);
		internal static float AutoEatAt(float baseline, int rank) => Math.Min(0.90f, AutoEatThreshold(baseline) + Steps(rank) * 0.05f);
	}
}
