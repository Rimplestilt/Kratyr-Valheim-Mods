using System;
using System.Collections.Generic;
using System.Globalization;

namespace Kratyr.LegendarySkills
{
	internal enum SkillLossCurve { VeryForgiving, Forgiving, Normal, Harsh, VeryHarsh }

	internal readonly struct PositiveDeathCurve
	{
		internal static readonly PositiveDeathCurve Default = new PositiveDeathCurve(true, 1f, -1f, -1f, false);
		internal readonly bool Tiered, ProtectTiers;
		internal readonly float Exponent, Minimum, Maximum;

		internal PositiveDeathCurve(bool tiered, float exponent, float minimum, float maximum, bool protectTiers)
		{
			Tiered = tiered; Exponent = exponent; Minimum = minimum; Maximum = maximum; ProtectTiers = protectTiers;
		}

		internal (float Minimum, float Maximum) Endpoints(SkillLossCurve difficulty)
		{
			var (minimum, maximum) = difficulty switch
			{
				SkillLossCurve.VeryForgiving => (0.20f, 1f),
				SkillLossCurve.Forgiving => (0.35f, 2f),
				SkillLossCurve.Harsh => (0.75f, 3f),
				SkillLossCurve.VeryHarsh => (1f, 5f),
				_ => (0.50f, 2.5f)
			};
			return (Minimum == -1f ? minimum : Minimum, Maximum == -1f ? maximum : Maximum);
		}

		internal bool Valid(SkillLossCurve standard, SkillLossCurve legendary)
		{
			if (!(Exponent >= 0.5f && Exponent <= 2.5f) || !ValidOverride(Minimum) || !ValidOverride(Maximum)) return false;
			var first = Endpoints(standard);
			var second = Endpoints(legendary);
			return first.Maximum >= first.Minimum && second.Maximum >= second.Minimum;
		}

		private static bool ValidOverride(float value) => value == -1f || value >= 0f && SkillProgression.Finite(value);
	}

	internal readonly struct SkillDeathLoss
	{
		internal readonly float Raw, After, CalculationLevel, Minimum, Maximum, Exponent, BandMultiplier;
		internal readonly double WorldMultiplier, PotentialLoss;
		internal readonly SkillLossCurve Difficulty;
		internal readonly bool Grace, TierProtected, ZeroProtected, God, Vanilla;
		internal double ActualLoss => (double)Raw - After;

		internal SkillDeathLoss(float raw, float after, float calculationLevel, float minimum, float maximum, float exponent,
			float bandMultiplier, double worldMultiplier, double potentialLoss, SkillLossCurve difficulty,
			bool grace = false, bool tierProtected = false, bool zeroProtected = false, bool god = false, bool vanilla = false)
		{
			Raw = raw; After = after; CalculationLevel = calculationLevel; Minimum = minimum; Maximum = maximum;
			Exponent = exponent; BandMultiplier = bandMultiplier; WorldMultiplier = worldMultiplier; PotentialLoss = potentialLoss;
			Difficulty = difficulty; Grace = grace; TierProtected = tierProtected; ZeroProtected = zeroProtected; God = god; Vanilla = vanilla;
		}
	}

	internal readonly struct SkillLimits
	{
		internal readonly float Minimum, Maximum;
		internal SkillLimits(float minimum, float maximum) { Minimum = minimum; Maximum = maximum; }
		internal float Clamp(float level) => SkillProgression.Finite(level) ? Math.Max(Minimum, Math.Min(Maximum, level)) : 0f;
	}

	internal readonly struct SkillBand
	{
		internal readonly float Gain, Cost, Exponent, Loss, MinimumLoss;
		internal readonly SkillLossCurve Curve;
		internal SkillBand(float gain, float cost, float exponent, float loss, float minimumLoss, SkillLossCurve curve = SkillLossCurve.Normal)
		{
			Gain = gain; Cost = cost; Exponent = exponent; Loss = loss; MinimumLoss = minimumLoss;
			Curve = curve;
		}
	}

	internal sealed class SkillProgression
	{
		internal const float AbsoluteLimit = 500f;
		private const int LevelsPerTier = 100;
		internal const float ReferenceDeathFactor = 0.05f;
		internal const float MaximumFactor = AbsoluteLimit / LevelsPerTier;
		internal readonly SkillLimits DefaultLimits;
		internal readonly SkillBand Negative, Standard, Extended;
		internal readonly PositiveDeathCurve PositiveDeath;
		internal readonly bool CrossZero, ProtectZero, NoNegativeCredit, ExtendFactors;
		internal readonly bool VanillaLoss, NegativeSkills;
		internal readonly int GraceMinutes, GodLevel;
		internal readonly float ZeroBand, NegativeEffect, FactorCap, HarvestFloor, FishingFloor, SummonFloor, ShieldFloor;
		internal readonly float CraftingBonusPerLevel, CriticalChancePerLevel, FreeCastChancePerLevel;
		internal readonly string CapOverrides;
		private readonly Dictionary<int, SkillLimits> limits;

		internal SkillProgression(SkillLimits defaultLimits, SkillBand negative, SkillBand standard, SkillBand extended,
			bool crossZero, bool protectZero, bool noNegativeCredit, float zeroBand, float negativeEffect,
			bool extendFactors, float factorCap, float harvestFloor, float fishingFloor, float summonFloor, float shieldFloor,
			string capOverrides, Dictionary<int, SkillLimits> limits, bool vanillaLoss = false, int graceMinutes = 60,
			bool negativeSkills = true, int godLevel = (int)AbsoluteLimit, float craftingBonusPerLevel = 0.1f,
			float criticalChancePerLevel = 0.1f, float freeCastChancePerLevel = 0.1f, PositiveDeathCurve? positiveDeath = null)
		{
			NegativeSkills = negativeSkills;
			DefaultLimits = negativeSkills ? defaultLimits : new SkillLimits(0f, defaultLimits.Maximum);
			Negative = negative; Standard = standard; Extended = extended;
			PositiveDeath = positiveDeath ?? PositiveDeathCurve.Default;
			CrossZero = negativeSkills && crossZero; ProtectZero = protectZero; NoNegativeCredit = noNegativeCredit; ZeroBand = zeroBand;
			NegativeEffect = negativeSkills ? negativeEffect : 0f;
			ExtendFactors = extendFactors; FactorCap = factorCap;
			HarvestFloor = harvestFloor; FishingFloor = fishingFloor; SummonFloor = summonFloor; ShieldFloor = shieldFloor;
			CapOverrides = capOverrides; this.limits = limits;
			VanillaLoss = vanillaLoss; GraceMinutes = graceMinutes; GodLevel = godLevel;
			CraftingBonusPerLevel = craftingBonusPerLevel;
			CriticalChancePerLevel = criticalChancePerLevel;
			FreeCastChancePerLevel = freeCastChancePerLevel;
		}

		internal SkillLimits Limits(int id)
		{
			if (!limits.TryGetValue(id, out var bounds)) bounds = DefaultLimits;
			return new SkillLimits(NegativeSkills ? bounds.Minimum : 0f,
				GodLevel > 0 ? Math.Min(GodLevel, bounds.Maximum) : bounds.Maximum);
		}

		internal bool IsGodRank(int id, float rawLevel)
			=> GodLevel > 0 && Finite(rawLevel) && rawLevel >= GodLevel && Limits(id).Maximum == GodLevel;
		internal SkillBand Band(float level) => level < 0f ? Negative : level < 100f ? Standard : Extended;
		internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

		internal float Required(float level)
		{
			var band = Band(level);
			double next = level < 0f ? Math.Ceiling(-level) : Math.Floor(level + 1f);
			return (float)(band.Cost * (0.5d * Math.Pow(Math.Max(1d, next), band.Exponent) + 0.5d));
		}

		private static float NextLevel(float level, SkillLimits limits) => Math.Min(limits.Maximum, (float)Math.Floor(level) + 1f);

		internal float LevelWithProgress(int id, float rawLevel, float progress)
		{
			var limits = Limits(id);
			float level = limits.Clamp(rawLevel);
			if (!(progress > 0f) || !Finite(progress) || level >= limits.Maximum) return level;
			float next = NextLevel(level, limits);
			float estimate = level + progress / Required(level);
			// A legacy accumulator can already cover the rest of a fractional level.
			// Grant an integer rank only through Earn.
			return estimate < next ? estimate : Math.Max(level, next - 0.0001f);
		}

		internal float ProgressFraction(int id, float rawLevel, float progress)
		{
			if (rawLevel >= Limits(id).Maximum) return 1f;
			float level = LevelWithProgress(id, rawLevel, progress);
			return level - (float)Math.Floor(level);
		}

		internal static (int Level, int Stars) DisplayLevel(float rawLevel)
		{
			int whole = (int)Math.Floor(rawLevel);
			if (whole <= LevelsPerTier) return (whole, 0);
			int stars = (whole - 1) / LevelsPerTier;
			return (whole - stars * LevelsPerTier, stars);
		}

		internal (int Level, int Stars) DisplayLevel(int id, float rawLevel)
			=> IsGodRank(id, rawLevel) ? (GodLevel, 5) : DisplayLevel(rawLevel);

		internal static float TierProgress(float rawLevel, float maximum, int stars)
		{
			float start = stars * LevelsPerTier;
			float span = Math.Min(LevelsPerTier, maximum - start);
			return span > 0f ? Math.Max(0f, Math.Min(1f, (rawLevel - start) / span)) : 0f;
		}

		internal bool Earn(int id, ref float level, ref float progress, float xp)
		{
			if (!(xp > 0f) || !Finite(xp)) return false;
			var limits = Limits(id);
			float bounded = limits.Clamp(level);
			if (bounded != level) progress = 0f;
			level = bounded;
			if (level >= limits.Maximum)
			{
				progress = 0f;
				return false;
			}
			double credit = Finite(progress) ? Math.Max(0f, progress) : 0d;
			double remaining = xp;
			bool raised = false;
			while (level < limits.Maximum)
			{
				float rate = Band(level).Gain;
				if (!(rate > 0f)) break;
				float next = NextLevel(level, limits);
				float cost = Required(level) * (next - level);
				if (credit > cost)
				{
					remaining += (credit - cost) / rate;
					credit = cost;
				}
				double needed = Math.Max(0d, cost - credit) / rate;
				if (remaining < needed)
				{
					credit += remaining * rate;
					break;
				}

				remaining -= needed;
				credit = 0d;
				level = next;
				raised = true;
				if (remaining <= 0d) break;
			}
			progress = level >= limits.Maximum ? 0f : (float)credit;
			return raised;
		}

		internal float AfterDeath(int id, float currentLevel, float factor, long now, long lastGrace, out bool protectedLevel)
		{
			var result = DeathLoss(id, currentLevel, factor, now, lastGrace);
			protectedLevel = result.Grace;
			return result.After;
		}

		internal SkillDeathLoss DeathLoss(int id, float level, float factor, long now, long lastGrace)
		{
			var band = level == 100f ? Standard : Band(level);
			bool positive = level > 0f;
			float calculationLevel = positive && PositiveDeath.Tiered ? level % LevelsPerTier : level;
			var (minimum, maximum) = positive ? PositiveDeath.Endpoints(band.Curve) : (band.MinimumLoss, float.NaN);
			double world = factor > 0f && Finite(factor) ? (double)factor / ReferenceDeathFactor : 0d;
			double loss = PotentialDeathLoss(level, calculationLevel, minimum, maximum, band, factor, world);
			bool god = IsGodRank(id, level);
			bool zeroProtected = ProtectZero && level >= 0f && level < 1f && loss > 0d;
			float after = level;
			bool tierProtected = false, grace = false;
			if (!god && !zeroProtected && loss > 0d)
			{
				var limits = Limits(id);
				double next = level - loss;
				if (!CrossZero && level >= 0f) next = Math.Max(0d, next);
				if (positive && PositiveDeath.Tiered && PositiveDeath.ProtectTiers)
				{
					float boundary = (float)Math.Floor((double)level / LevelsPerTier) * LevelsPerTier;
					tierProtected = next < boundary;
					next = Math.Max(boundary, next);
				}
				after = Math.Min(level, (float)Math.Max(limits.Minimum, Math.Min(limits.Maximum, next)));
			}
			float wholeLevel = (float)Math.Floor(level);
			if (after < wholeLevel && GraceMinutes > 0 && now > 0
				&& (lastGrace <= 0 || now >= lastGrace && now - lastGrace >= GraceMinutes * 60L))
			{
				grace = true;
				after = wholeLevel;
			}
			return new SkillDeathLoss(level, after, calculationLevel, minimum, maximum, positive ? PositiveDeath.Exponent : float.NaN,
				band.Loss, world, loss, band.Curve, grace, tierProtected, zeroProtected, god);
		}

		private double PotentialDeathLoss(float level, float calculationLevel, float minimum, float maximum, SkillBand band, float factor, double world)
		{
			if (world == 0d || !Finite(level)) return 0d;
			float scaled = factor * band.Loss;
			double loss;
			if (level > 0f)
			{
				double x = Math.Min(1d, (double)calculationLevel / (LevelsPerTier - 1));
				double reference = minimum + ((double)maximum - minimum) * Math.Pow(x, PositiveDeath.Exponent);
				loss = reference * world * band.Loss;
			}
			else
				loss = Math.Max(Math.Abs(level) * scaled * NegativeLossWeight(level, band.Curve), band.MinimumLoss);
			if (CrossZero && level >= 0f && level <= ZeroBand && scaled > 0f && (level == 0f || loss > 0d))
				loss = Math.Max(loss, Math.Max(Negative.MinimumLoss, ZeroBand * scaled));
			return loss;
		}

		internal SkillDeathLoss VanillaDeathLoss(int id, float level, float progress, float factor)
		{
			float raw = LevelWithProgress(id, level, progress);
			bool god = IsGodRank(id, level);
			double world = factor > 0f && Finite(factor) ? (double)factor / ReferenceDeathFactor : 0d;
			float after = world > 0d && !god ? Math.Min(level, level - level * factor) : raw;
			if (!NegativeSkills && world > 0d && !god) after = Math.Min(raw, Limits(id).Clamp(after));
			return new SkillDeathLoss(raw, Math.Min(raw, after), level, float.NaN, float.NaN, float.NaN, 1f, world,
				world > 0d ? Math.Max(0d, (double)raw - Math.Min(level, level - level * factor)) : 0d, default, god: god, vanilla: true);
		}

		private static float NegativeLossWeight(float level, SkillLossCurve curve)
		{
			var (severity, exponent) = curve switch
			{
				SkillLossCurve.VeryForgiving => (0.4d, 1.3d),
				SkillLossCurve.Forgiving => (0.7d, 1.1d),
				SkillLossCurve.Harsh => (1.25d, 0.5d),
				SkillLossCurve.VeryHarsh => (1.55d, 0.2d),
				_ => (1d, 0.95d)
			};
			double depth = Math.Abs(level) / 100d;
			if (depth > 1d) depth = 1d + 0.18d * (1d - 1d / depth);
			return (float)(severity * Math.Pow(depth, exponent));
		}

		internal (float Mastery,float Jog,float Run,float Accel,float Response) RidingScales(float level)
		{
			float factor=Factor(level);
			float loss=Math.Min(1f,Math.Max(0f,-factor));
			return (Math.Min(1f,Math.Max(0f,factor)),1f-.10f*loss,1f-.16f*loss,1f-.12f*loss,1f-.08f*loss);
		}

		internal float Factor(float level)
		{
			if (!Finite(level)) return 0f;
			if (level < 0f) return Math.Max(-1f, level * (NegativeEffect / 100f));
			return Math.Min(ExtendFactors ? FactorCap : 1f, level / 100f);
		}

		internal static float ExtendedFraction(float factor)
			=> Math.Max(0f, Math.Min(1f, (factor - 1f) / (MaximumFactor - 1f)));

		internal static float ExtendedDamageBonus(float factor) => 2.4f * ExtendedFraction(factor);

		internal static float RunStaminaMultiplier(float factor)
			=> factor <= 1f ? 1f - 0.5f * factor : 0.5f - 0.45f * ExtendedFraction(factor);

		internal static float JumpStaminaMultiplier(float factor) => 1f - 0.9f * ExtendedFraction(factor);

		internal static float CostDiscountFactor(float factor, float vanillaDiscount)
			=> factor <= 1f ? factor : 1f + (0.95f / vanillaDiscount - 1f) * ExtendedFraction(factor);

		internal float LegendaryChance(int id, float rawLevel, float percentagePointsPerLevel)
		{
			double extraLevels = Math.Max(0d, Math.Floor(Limits(id).Clamp(rawLevel)) - LevelsPerTier);
			return (float)Math.Min(1d, extraLevels * percentagePointsPerLevel / 100d);
		}

		internal static bool TryParseLimits(string text, Func<string, int?> parseId, out Dictionary<int, SkillLimits> parsed)
		{
			parsed = new Dictionary<int, SkillLimits>();
			if (string.IsNullOrWhiteSpace(text)) return true;
			if (text.Length > 4096) return false;
			foreach (var entry in text.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
			{
				int split = entry.IndexOf('=');
				if (split <= 0) return false;
				var id = parseId(entry.Substring(0, split).Trim());
				var bounds = entry.Substring(split + 1).Split(',');
				if (!id.HasValue || id.Value <= 0 || parsed.ContainsKey(id.Value) || bounds.Length != 2 || parsed.Count >= 128
					|| !float.TryParse(bounds[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float minimum)
					|| !float.TryParse(bounds[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float maximum)
					|| !(minimum >= -AbsoluteLimit && minimum <= 0f && maximum >= 1f && maximum <= AbsoluteLimit)) return false;
				parsed.Add(id.Value, new SkillLimits(minimum, maximum));
			}
			return true;
		}
	}
}
