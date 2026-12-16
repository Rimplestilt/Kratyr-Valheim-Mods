using System;
using System.Collections.Generic;
using Kratyr.LegendarySkills;

internal static class ProgressionChecks
{
	private static int Main()
	{
		try
		{
			VerifyProgression();
			VerifyLoss();
			VerifyTieredLoss();
			VerifyGrace();
			VerifyCapsAndFactors();
			VerifyGodRank();
			VerifyLegendaryEffects();
			Console.WriteLine("Legendary Skills progression checks passed.");
			return 0;
		}
		catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
	}

	private static SkillProgression Make(bool cross = true, bool protect = false, bool extendedFactors = false, bool tune = false,
		SkillLossCurve negative = SkillLossCurve.Normal, SkillLossCurve standard = SkillLossCurve.Normal, SkillLossCurve legendary = SkillLossCurve.Normal,
		int grace = 60, bool negativeSkills = true, int maximum = 200, float factorCap = 1.5f, int godLevel = 500,
		PositiveDeathCurve? positiveDeath = null, float? standardLoss = null, float? legendaryLoss = null,float negativeScale=1f)
		=> new SkillProgression(new SkillLimits(-100, maximum), new SkillBand(2f, 1f, 1.5f, 1f, 0.1f, negative),
			new SkillBand(1f, 1f, 1.5f, standardLoss ?? (tune ? 2f : 1f), 0f, standard),
			new SkillBand(tune ? 4f : 1f, 1f, 1.5f, legendaryLoss ?? (tune ? 0.5f : 1f), 0f, legendary),
			cross, protect, true, 1f, negativeScale, extendedFactors, factorCap, 0.25f, 0.25f, 0.25f, 0.25f, "",
			new Dictionary<int, SkillLimits> { { 15003, new SkillLimits(-30, 160) } }, graceMinutes: grace,
			negativeSkills: negativeSkills, godLevel: godLevel, positiveDeath: positiveDeath);

	private static void VerifyProgression()
	{
		var config = Make(tune: true);
		Check(Near(config.Required(0), 1) && Near(config.Required(-0.6f), 1), "vanilla first level and negative recovery curves");
		float level = -0.4f, progress = 0;
		Check(config.Earn(1, ref level, ref progress, 0.75f) && Near(level, 0) && Near(progress, 0.55f),
			"recovery uses its own gain, carries leftover XP, and crosses to exact zero");
		level = 99.5f; progress = config.Required(level) * 0.5f - 1f;
		Check(config.Earn(1, ref level, ref progress, 2f) && Near(level, 100) && Near(progress, 4f),
			"the same XP event uses extended gain after reaching 100");
		level = 100; progress = 0;
		Check(config.Earn(1, ref level, ref progress, 1_000_000f) && Near(level, 200) && progress == 0f,
			"large awards stop exactly at the configured cap");
		level = 2.5f; progress = 1;
		Check(!config.Earn(1, ref level, ref progress, float.NaN) && Near(level, 2.5f) && progress == 1f,
			"nonfinite and negative XP do not alter the record");
		Check(Near(config.ProgressFraction(1, -4.25f, 0f), 0.75f)
			&& Near(config.ProgressFraction(1, -4.25f, config.Required(-4.25f) * 0.1f), 0.85f)
			&& Near(config.ProgressFraction(1, 30.4f, 0f), 0.4f),
			"bars show raw fractional progress plus earned XP in both directions around zero");
		Check(SkillProgression.DisplayLevel(-4.25f) == (-5, 0)
			&& SkillProgression.DisplayLevel(100.99f) == (100, 0) && SkillProgression.DisplayLevel(101f) == (1, 1)
			&& SkillProgression.DisplayLevel(150f) == (50, 1) && SkillProgression.DisplayLevel(200.99f) == (100, 1)
			&& SkillProgression.DisplayLevel(201f) == (1, 2) && SkillProgression.DisplayLevel(250f) == (50, 2)
			&& SkillProgression.DisplayLevel(300f) == (100, 2) && SkillProgression.DisplayLevel(301f) == (1, 3)
			&& SkillProgression.DisplayLevel(350f) == (50, 3) && SkillProgression.DisplayLevel(400f) == (100, 3)
			&& SkillProgression.DisplayLevel(500f) == (100, 4), "the displayed rank resets at each tier and preserves the native level");
		Check(Near(SkillProgression.TierProgress(200f, 400f, 1), 1f) && Near(SkillProgression.TierProgress(201f, 400f, 2), 0.01f)
			&& Near(SkillProgression.TierProgress(350f, 400f, 3), 0.5f)
			&& Near(SkillProgression.TierProgress(225f, 250f, 2), 0.5f), "tier bars reset and respect custom caps");
		var extreme = Make(extendedFactors: true, maximum: 400, factorCap: 4f);
		level = 198f; progress = 0f;
		Check(extreme.Earn(1, ref level, ref progress, 1_000_000f) && level == 400f && Near(extreme.Factor(level), 4f),
			"higher caps train through all tiers and support optional gameplay scaling");
		var full = Make(maximum: 500);
		float standardCost = 0f, totalCost = 0f;
		for (int raw = 0; raw < 500; raw++)
		{
			float cost = full.Required(raw);
			if (raw < 100) standardCost += cost;
			totalCost += cost;
			if (raw > 0) Check(cost > full.Required(raw - 1), "default XP cost rises at every level");
		}
		level = 400f; progress = 0f;
		Check(totalCost > standardCost * 50f && full.Earn(1, ref level, ref progress, 2_000_000f) && level == 500f
			&& full.DisplayLevel(1, level) == (500, 5) && Near(full.Factor(level), 1f),
			"the 500 cap has a long XP curve and leaves default power scaling independent");
	}

	private static void VerifyGodRank()
	{
		const long time = 1_000_000;
		var full = Make(maximum: 500, grace: 0);
		Check(full.DisplayLevel(1, 499f) == (99, 4) && full.DisplayLevel(1, 500f) == (500, 5),
			"God rank starts at the exact raw milestone");
		Check(full.AfterDeath(1, 500f, 1f, time, 0, out bool graceUsed) == 500f && !graceUsed
			&& full.AfterDeath(1, 499f, 0.05f, time, 0, out _) < 499f, "God protection is independent of grace");
		float level = 198f, progress = 0f;
		var early = Make(maximum: 500, godLevel: 200, extendedFactors: true, factorCap: 5f);
		Check(early.Earn(1, ref level, ref progress, 500_000f) && level == 200f && progress == 0f
			&& early.DisplayLevel(1, level) == (200, 5) && Near(early.Factor(level), 2f),
			"configured God rank stops training and keeps the power of its raw level");
		Check(!early.Earn(1, ref level, ref progress, 50_000f) && level == 200f && progress == 0f
			&& early.AfterDeath(1, level, 0.9f, time, 0, out _) == 200f, "finished skills stay locked");
		Check(!early.IsGodRank(15003, 160f) && early.Limits(15003).Maximum == 160f
			&& Make(maximum: 400).DisplayLevel(1, 400f) == (100, 3),
			"a custom or global cap below the milestone takes precedence");
		var disabled = Make(maximum: 500, godLevel: 0, grace: 0);
		Check(disabled.DisplayLevel(1, 500f) == (100, 4) && disabled.AfterDeath(1, 500f, 0.05f, time, 0, out _) < 500f,
			"disabling God rank keeps ordinary four-star training through 500");
	}

	private static void VerifyLegendaryEffects()
	{
		Check(Near(SkillProgression.ExtendedDamageBonus(1f), 0f) && Near(SkillProgression.ExtendedDamageBonus(2f), 0.6f)
			&& Near(SkillProgression.ExtendedDamageBonus(5f), 2.4f), "legendary damage continues linearly above the vanilla range");
		Check(Near(SkillProgression.RunStaminaMultiplier(1f), 0.5f) && Near(SkillProgression.RunStaminaMultiplier(5f), 0.05f)
			&& Near(SkillProgression.JumpStaminaMultiplier(1f), 1f) && Near(SkillProgression.JumpStaminaMultiplier(5f), 0.1f),
			"running and jumping retain their level-100 costs and decrease to positive floors");
		Check(Near(SkillProgression.CostDiscountFactor(1f, 0.33f), 1f)
			&& Near(1f - 0.33f * SkillProgression.CostDiscountFactor(5f, 0.33f), 0.05f)
			&& Near(1f - 0.5f * SkillProgression.CostDiscountFactor(5f, 0.5f), 0.05f),
			"native attack and building discounts cannot make base costs negative");
		var full = Make(maximum: 500);
		Check(full.LegendaryChance(107, 100.9f, 0.1f) == 0f && Near(full.LegendaryChance(107, 101f, 0.1f), 0.001f)
			&& Near(full.LegendaryChance(107, 200f, 0.1f), 0.1f) && Near(full.LegendaryChance(107, 500f, 0.1f), 0.4f)
			&& Near(Make(maximum: 500, godLevel: 200).LegendaryChance(107, 500f, 0.1f), 0.1f)
			&& full.LegendaryChance(107, 500f, 1f) == 1f,
			"legendary perks use completed raw levels, respect God rank caps, and cannot exceed a guaranteed proc");
	}

	private static void VerifyLoss()
	{
		var config = Make(tune: true, grace: 0);
		Check(Loss(config, -20f) < -20.1f && Loss(config, -20f) > -21f
			&& Near(Loss(config, 100f), 99f)
			&& Near(Loss(config, 120f), 120f - 0.5f * (0.5f + 2f * 20f / 99f)),
			"death uses the band of the pre-death level, including exactly 100");
		Check(Near(Loss(config, 0f), -0.1f)
			&& Near(Loss(Make(cross: false), 0f), 0f)
			&& Near(Loss(Make(protect: true), 0.25f), 0.25f),
			"near-zero crossing and zero-level protection are independent");
		Check(Near(config.AfterDeath(15003, -29f, 0.3f, 0, 0, out _), -30f)
			&& Near(config.AfterDeath(15003, 100f, 0f, 0, 0, out _), 100f), "death respects custom floors and ignores zero-loss events");
		var mild = Make(negative: SkillLossCurve.VeryForgiving);
		var severe = Make(negative: SkillLossCurve.VeryHarsh, legendary: SkillLossCurve.VeryHarsh);
		Check(Loss(mild, -50f) > Loss(severe, -50f) && Loss(mild, 150f) > Loss(severe, 150f)
			&& Near(Loss(mild, 30f), Loss(severe, 30f)), "each band's curve can change independently");

		float Loss(SkillProgression policy, float level) => policy.AfterDeath(1, level, 0.05f, 0, 0, out _);
	}

	private static void VerifyTieredLoss()
	{
		var policy = Make(standard: SkillLossCurve.Forgiving, legendary: SkillLossCurve.Forgiving, grace: 0, maximum: 500);
		var examples = new (float Level, double Loss)[]
		{
			(15f, 0.60), (30f, 0.85), (45f, 1.10), (60f, 1.35), (75f, 1.60), (90f, 1.85), (98f, 1.983333),
			(99f, 2.0), (99.9f, 2.0), (100f, 0.35), (100.7f, 0.361667), (108f, 0.483333),
			(198f, 1.983333), (200f, 0.35), (200.7f, 0.361667)
		};
		foreach (var (level, loss) in examples)
		{
			var result = policy.DeathLoss(1, level, 0.05f, 0, 0);
			Check(Close(result.PotentialLoss, loss) && Close(result.ActualLoss, loss)
				&& Close(result.CalculationLevel, level % 100f), $"tiered example at {level}");
		}
		float withXp = policy.LevelWithProgress(1, 100f, 0.7f * policy.Required(100f));
		Check(Close(policy.DeathLoss(1, withXp, 0.05f, 0, 0).After, 100.338333), "the formula includes partial skill XP");
		var absolute = Make(standard: SkillLossCurve.Forgiving, legendary: SkillLossCurve.Forgiving, maximum: 500,
			positiveDeath: new PositiveDeathCurve(false, 1f, -1f, -1f, true));
		foreach (float level in new[] { 99f, 99.9f, 100f, 100.7f, 199.99f, 200f, 399f })
		{
			var result = absolute.DeathLoss(1, level, 0.05f, 0, 0);
			Check(Close(result.CalculationLevel, level) && Close(result.ActualLoss, 2d) && !result.TierProtected,
				"absolute calculation caps at 99 and ignores tier protection");
		}

		var presets = new (SkillLossCurve Difficulty, float Minimum, float Maximum)[]
		{
			(SkillLossCurve.VeryForgiving, 0.20f, 1f), (SkillLossCurve.Forgiving, 0.35f, 2f), (SkillLossCurve.Normal, 0.50f, 2.50f),
			(SkillLossCurve.Harsh, 0.75f, 3f), (SkillLossCurve.VeryHarsh, 1f, 5f)
		};
		foreach (var (difficulty, minimum, maximum) in presets)
			foreach (float exponent in new[] { 0.5f, 1f, 2.5f })
			{
				var curve = new PositiveDeathCurve(true, exponent, -1f, -1f, false);
				var selected = Make(standard: difficulty, legendary: difficulty, positiveDeath: curve);
				Check(curve.Endpoints(difficulty) == (minimum, maximum)
					&& Close(selected.DeathLoss(1, 100f, 0.05f, 0, 0).PotentialLoss, minimum)
					&& Close(selected.DeathLoss(1, 49.5f, 0.05f, 0, 0).PotentialLoss, minimum + (maximum - minimum) * Math.Pow(0.5d, exponent))
					&& Close(selected.DeathLoss(1, 99f, 0.05f, 0, 0).PotentialLoss, maximum),
					$"{difficulty} has the configured endpoints and exponent {exponent}");
			}
		var mixed = Make(standard: SkillLossCurve.VeryForgiving, legendary: SkillLossCurve.VeryHarsh, standardLoss: 2f, legendaryLoss: 0.5f);
		var milestone = mixed.DeathLoss(1, 100f, 0.025f, 0, 0);
		var afterMilestone = mixed.DeathLoss(1, 100.0001f, 0.025f, 0, 0);
		Check(milestone.Difficulty == SkillLossCurve.VeryForgiving && Close(milestone.PotentialLoss, 0.2)
			&& afterMilestone.Difficulty == SkillLossCurve.VeryHarsh && Close(afterMilestone.PotentialLoss, 0.25),
			"difficulty keys off the fractional raw level and the world and band scales apply to the endpoints");
		var minOnly = new PositiveDeathCurve(true, 1f, 0f, -1f, false);
		var maxOnly = new PositiveDeathCurve(true, 1f, -1f, 4f, false);
		var flat = new PositiveDeathCurve(true, 1f, 0.75f, 0.75f, false);
		var zero = new PositiveDeathCurve(true, 1f, 0f, 0f, false);
		Check(minOnly.Endpoints(SkillLossCurve.Forgiving) == (0f, 2f) && maxOnly.Endpoints(SkillLossCurve.Forgiving) == (0.35f, 4f)
			&& flat.Valid(SkillLossCurve.Normal, SkillLossCurve.Harsh) && zero.Valid(SkillLossCurve.Normal, SkillLossCurve.Harsh)
			&& Close(Make(positiveDeath: flat).DeathLoss(1, 170f, 0.1f, 0, 0).PotentialLoss, 1.5)
			&& Make(positiveDeath: zero).DeathLoss(1, 0.05f, 0.05f, 0, 0).ActualLoss == 0d, "endpoints override independently and allow constant and zero curves");
		foreach (var invalid in new[]
		{
			new PositiveDeathCurve(true, 0.49f, -1f, -1f, false), new PositiveDeathCurve(true, 2.51f, -1f, -1f, false),
			new PositiveDeathCurve(true, float.NaN, -1f, -1f, false), new PositiveDeathCurve(true, 1f, -0.5f, -1f, false),
			new PositiveDeathCurve(true, 1f, 2f, 1f, false), new PositiveDeathCurve(true, 1f, 1.1f, -1f, false),
			new PositiveDeathCurve(true, 1f, -1f, 0.9f, false), new PositiveDeathCurve(true, 1f, -1f, float.PositiveInfinity, false)
		})
			Check(!invalid.Valid(SkillLossCurve.VeryForgiving, SkillLossCurve.VeryHarsh), "invalid values or unordered resolved bands are rejected");

		var protectedPolicy = Make(maximum: 500, positiveDeath: new PositiveDeathCurve(true, 1f, -1f, -1f, true));
		var atBoundary = protectedPolicy.DeathLoss(1, 100f, 0.05f, 10000, 0);
		var aboveBoundary = protectedPolicy.DeathLoss(1, 200.2f, 0.05f, 10000, 0);
		Check(atBoundary.After == 100f && atBoundary.TierProtected && !atBoundary.Grace
			&& aboveBoundary.After == 200f && aboveBoundary.TierProtected && !aboveBoundary.Grace
			&& policy.DeathLoss(1, 100f, 0.05f, 0, 0).After < 100f, "optional milestone floors apply before grace");
		Check(policy.DeathLoss(1, 0f, 0.05f, 0, 0).PotentialLoss == 0.1f
			&& policy.DeathLoss(1, 120f, 0f, 10000, 0).PotentialLoss == 0d
			&& Make(standardLoss: 0f, legendaryLoss: 0f).DeathLoss(1, 0.09f, 0.05f, 10000, 0).ActualLoss == 0d
			&& protectedPolicy.DeathLoss(15003, -40f, 0.05f, 0, 0).After == -40f,
			"zero preserves only legacy crossing, zero scaling preserves skills, and death cannot lift a skill to its floor");
		var oldNegative = policy.DeathLoss(1, -20f, 0.05f, 0, 0);
		var newNegative = Make(positiveDeath: flat).DeathLoss(1, -20f, 0.05f, 0, 0);
		Check(Close(oldNegative.ActualLoss, Math.Pow(0.2d, 0.95d)) && oldNegative.After == newNegative.After,
			"negative penalties follow the original negative formula and ignore positive overrides");
	}

	private static void VerifyGrace()
	{
		var fixedLoss = new PositiveDeathCurve(true, 1f, 0.5f, 0.5f, false);
		var policy = Make(positiveDeath: fixedLoss);
		const long first = 1000000;
		float after = policy.AfterDeath(1, 30.9f, 0.05f, first, 0, out bool within);
		Check(Math.Abs(after - 30.4f) < 0.02f && !within, "ordinary fractional loss leaves grace available");
		Check(Near(policy.AfterDeath(1, 30.2f, 0.05f, first, 0, out bool used), 30f) && used,
			"the first crossing stops at the existing rank");
		Check(Near(policy.AfterDeath(1, 30.1f, 0f, first + 480, first, out bool noDrain), 30.1f) && !noDrain,
			"no skill drain never consumes or restarts grace");
		after = policy.AfterDeath(1, 30.2f, 0.05f, first + 720, first, out bool cooling);
		Check(Math.Abs(after - 29.7f) < 0.03f && !cooling, "the same skill takes the full loss while grace cools down");
		Check(Near(policy.AfterDeath(2, 30.2f, 0.05f, first + 720, 0, out bool different), 30f) && different,
			"another skill can use its own grace during that cooldown");
		Check(Near(policy.AfterDeath(1, 30.2f, 0.05f, first + 3600, first, out bool ready), 30f) && ready,
			"grace refreshes when the configured hour expires");
		Check(Near(Make(grace: 30, positiveDeath: fixedLoss).AfterDeath(1, 30.2f, 0.05f, first + 1800, first, out bool shorter), 30f) && shorter,
			"the grace duration is configurable");
	}

	private static void VerifyCapsAndFactors()
	{
		var config = Make();
		float level = 158f, progress = 0f;
		Check(config.Earn(15003, ref level, ref progress, 10_000f) && Near(level, 160f), "custom caps use the native numeric ID");
		Check(Near(config.RidingScales(-25).Run,.96f) && Near(config.RidingScales(-1).Run,.9984f) &&
			Near(config.RidingScales(-100).Jog,.90f) && Near(config.RidingScales(-50).Accel,.94f) &&
			Near(config.RidingScales(-100).Response,.92f) && Near(config.RidingScales(200).Mastery,1f) &&
			Near(Make(negativeScale:0).RidingScales(-25).Run,1f) && Near(Make(negativeScale:2).RidingScales(-25).Run,.92f) &&
			Near(Make(negativeSkills:false).RidingScales(-25).Run,1f),"signed Riding scales respect policy once");
		Check(Near(config.Factor(-50), -0.5f) && Near(config.Factor(175), 1f)
			&& Near(Make(extendedFactors: true).Factor(175), 1.5f), "real signed factors and opt-in extended effects");
		Check(SkillProgression.TryParseLimits("Run=-40,220;15003=-25,150", Parse, out var parsed)
			&& parsed.Count == 2 && parsed[15003].Maximum == 150
			&& !SkillProgression.TryParseLimits("Run=-40,220;102=-25,150", Parse, out _)
			&& !SkillProgression.TryParseLimits("15003=NaN,150", Parse, out _),
			"cap overrides validate aliases, duplicates, and finite bounds");
		var noNegative = Make(negativeSkills: false);
		Check(noNegative.DefaultLimits.Minimum == 0f && noNegative.Limits(15003).Minimum == 0f && noNegative.Limits(15003).Maximum == 160f
			&& noNegative.Factor(-40f) == 0f && noNegative.Limits(15003).Clamp(150f) == 150f
			&& noNegative.AfterDeath(15003, 0f, 0.15f, 1000, 0, out bool used) == 0f && !used,
			"the opt-out disables negative levels and penalties, leaving legendary caps and grace on positive levels");
		level = -5f; progress = 3f;
		Check(!noNegative.Earn(15003, ref level, ref progress, 0.25f) && level == 0f && Near(progress, 0.25f),
			"resetting an old negative level leaves ordinary XP from the new award");
	}

	private static int? Parse(string text) => text == "Run" ? 102 : int.TryParse(text, out int id) ? id : (int?)null;
	private static bool Near(float actual, float expected) => Math.Abs(actual - expected) < 0.001f;
	private static bool Close(double actual, double expected) => Math.Abs(actual - expected) < 0.00004d;
	private static void Check(bool valid, string message) { if (!valid) throw new Exception(message); }
}
