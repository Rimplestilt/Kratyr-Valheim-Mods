using System;

namespace Kratyr.Companions
{
	internal enum FadingStage { None, Fading, Restoring, Cooldown, Lost }

	internal sealed class FadingRules
	{
		internal float BaseSeconds = 120f, SkillSecondsPerLevel = 3f, MaxSkillSeconds = 900f;
		internal float BondSecondsPerLevel = 3f, MaxBondSeconds = 300f;
		internal float InitialHealth = 0.20f, HealthPerLevel = 0.005f, MinHealth = 0.05f, MaxHealth = 1f;
		internal float HoldSeconds = 3f, Range = 3f;
		internal float SummonerCost = 0.20f, BeastmasterCost = 0.10f, WardenCost = 0.10f;
		internal float BaseCooldown = 1800f, CooldownPerLevel = 6f, MinCooldown = 300f;
		internal bool FadeWhileOffline = true;

		internal FadingParameters Resolve(float rawLevel, float bond, CompanionKind kind)
		{
			float skill = SummonLifetimeRules.PositiveLevel(rawLevel);
			float baseWindow = Math.Min(MaxSkillSeconds, BaseSeconds);
			float skillWindow = Math.Min(MaxSkillSeconds, BaseSeconds + skill * SkillSecondsPerLevel);
			return new FadingParameters
			{
				Base = baseWindow, Skill = skillWindow - baseWindow,
				Bond = Math.Min(MaxBondSeconds, Math.Max(0f, Math.Min(100f, bond)) * BondSecondsPerLevel),
				HealthStart = Math.Max(MinHealth, Math.Min(MaxHealth, InitialHealth + skill * HealthPerLevel)),
				HealthEnd = MinHealth, Cost = kind == CompanionKind.Summon ? SummonerCost : kind == CompanionKind.Beast ? BeastmasterCost : WardenCost,
				Cooldown = Math.Max(MinCooldown, BaseCooldown - CooldownPerLevel * skill), Hold = HoldSeconds, Range = Range,
				FadeOffline = FadeWhileOffline
			};
		}

		// Positive clearance is above the surface. Only water can lift a submerged Drake.
		internal static float DrakeVerticalSpeed(float clearance, bool water)
		{
			if (float.IsNaN(clearance) || Math.Abs(clearance) <= 0.04f) return 0f;
			return Math.Max(-2f, Math.Min(water ? 1.5f : 0f, -clearance * 3f));
		}

		internal static float DrakeStep(float clearance, bool water, float dt)
		{
			float speed = DrakeVerticalSpeed(clearance, water);
			if (speed == 0f || !(dt > 0f)) return 0f;
			return Math.Sign(speed) * Math.Min(Math.Abs(clearance), Math.Abs(speed) * dt);
		}

		internal static bool CanRevive(long actor, long owner, long borrower, bool allowUnclaimed = false)
			=> actor != 0 && (actor == owner || actor == borrower || allowUnclaimed && owner == 0 && borrower == 0);
		internal static bool CanPay(float health, float maximum, float fraction) => maximum > 0f && health > maximum * fraction;
		internal static bool CanComplete(double remaining, double held, float required) => remaining > 0d && held >= required;
		internal static bool CooldownDeathSaved(long token, long terminal, float savedHealth)
			=> token > 0L && (terminal == token || terminal == 0L && !float.IsNaN(savedHealth) && !float.IsInfinity(savedHealth) && savedHealth <= 0f);
		internal static bool RestoreAsLost(FadingStage stage, long token, long terminal, float savedHealth)
			=> token > 0L && (terminal == token || stage == FadingStage.Cooldown && CooldownDeathSaved(token, terminal, savedHealth));
		internal static long SavedRecordToken(long terminal, long marker, long checkpoint, long revived)
			=> terminal != 0L ? terminal : marker != 0L ? marker : checkpoint != 0L ? checkpoint : revived;
	}

	internal struct FadingParameters
	{
		internal float Base, Skill, Bond, HealthStart, HealthEnd, Cost, Cooldown, Hold, Range;
		internal bool FadeOffline;
		internal bool RunsWithoutHandler(FadingStage stage) =>
			stage == FadingStage.Cooldown || (stage == FadingStage.Fading && FadeOffline);
		internal float Duration => Math.Max(1f, Base + Skill + Bond);
		internal float HealthAt(double remaining)
			=> HealthEnd + (HealthStart - HealthEnd) * (float)Math.Max(0d, Math.Min(1d, remaining / Duration));
	}
}
