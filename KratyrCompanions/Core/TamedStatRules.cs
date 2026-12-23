using System;

namespace Kratyr.Companions
{
	internal enum DomesticOrigin { Unknown, Tamed, Offspring, DevTamed }

	internal struct StatBonus
	{
		internal float Health, Damage, Movement, AttackSpeed;
		internal StatBonus(float health, float damage, float movement = 0f, float attackSpeed = 0f)
		{
			Health = health; Damage = damage; Movement = movement; AttackSpeed = attackSpeed;
		}
		internal StatBonus Scale(float factor) => new StatBonus(Health * factor, Damage * factor, Movement * factor, AttackSpeed * factor);
		internal StatBonus Plus(StatBonus other) => new StatBonus(Health + other.Health, Damage + other.Damage,
			Movement + other.Movement, AttackSpeed + other.AttackSpeed);
		internal bool HasEffects => Health != 0f || Damage != 0f || Movement != 0f || AttackSpeed != 0f;
	}

	internal struct SkillBonus
	{
		internal bool Enabled;
		internal float Reference;
		internal StatBonus Maximum;
		internal StatBonus At(float level) => Enabled ? Maximum.Scale(TamedStatRules.Factor(level, Reference)) : default;
	}

	internal struct TamedStatProfile
	{
		internal bool Enabled, LoyaltyEnabled;
		internal int DomesticOverrides;
		internal float StarScalingBlend;
		internal StatBonus Domestication, Loyalty;
		internal SkillBonus Taming, Leadership;
		internal static TamedStatProfile Default => new TamedStatProfile
		{
			Enabled = true,
			StarScalingBlend = 0.25f,
			Domestication = new StatBonus(0.50f, 0.20f),
			Taming = new SkillBonus { Enabled = true, Reference = 100f, Maximum = new StatBonus(0.50f, 0.25f) },
			Leadership = new SkillBonus { Enabled = true, Reference = 100f },
			LoyaltyEnabled = true,
			Loyalty = new StatBonus(0.50f, 0.25f)
		};
	}

	internal readonly struct TamedStatBreakdown
	{
		internal readonly StatBonus Domestic, Taming, Leadership, Trust, Bond, Beastmaster;
		internal TamedStatBreakdown(StatBonus domestic, StatBonus taming, StatBonus leadership, StatBonus trust, StatBonus bond, StatBonus beastmaster = default)
		{
			Domestic = domestic; Taming = taming; Leadership = leadership; Trust = trust; Bond = bond; Beastmaster = beastmaster;
		}
		internal StatBonus Total => Domestic.Plus(Taming).Plus(Leadership).Plus(Trust).Plus(Bond).Plus(Beastmaster);
		internal float Health => Total.Health;
		internal float Damage => Total.Damage;
	}

	internal static class TamedStatRules
	{
		internal static bool MagicSummon(string prefab) => prefab != null && prefab.StartsWith("BMP_", StringComparison.Ordinal);

		internal static float SneakFactor(string prefab, float raw, float limit, bool summon, bool frostProjectile = false)
		{
			bool drake = prefab == "Hatchling" || prefab == "BMP_HatchlingFriendly";
			if (drake && frostProjectile) return Math.Min(1.5f, limit);
			if (raw <= 1f) return raw;
			if (drake || summon && MagicSummon(prefab))
				limit = Math.Min(limit, 1.5f);
			return Math.Min(raw, limit);
		}

		internal static float CopiedSkill(string prefab, float saved, bool summon)
			=> summon && MagicSummon(prefab) ? 1f : saved;

		internal static TamedStatProfile WardenDomestication(TamedStatProfile profile, string prefab)
		{
			var defaults = prefab switch
			{
				"Greyling" or "Greydwarf" => new StatBonus(0.50f, 0.20f),
				"Skeleton" => new StatBonus(0.40f, 0.15f),
				"Greydwarf_Elite" or "Goblin" or "GoblinDeepNorth" => new StatBonus(0.30f, 0.15f),
				"Troll" or "Unbjorn" or "Vile" => new StatBonus(0.15f, 0.05f),
				_ => profile.Domestication
			};
			if ((profile.DomesticOverrides & 1) == 0) profile.Domestication.Health = defaults.Health;
			if ((profile.DomesticOverrides & 2) == 0) profile.Domestication.Damage = defaults.Damage;
			return profile;
		}
		internal static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
		internal static float Factor(float value, float reference)
			=> Finite(value) && Finite(reference) && reference > 0f ? Math.Max(0f, Math.Min(1f, value / reference)) : 0f;
		internal static TamedStatBreakdown Calculate(TamedStatProfile profile, float taming, float leadership, float trust,
			float bond = 0f, bool socialOnly = false, bool trustEnabled = true, bool bondEnabled = true, float beastmaster = 0f)
		{
			if (!profile.Enabled) return default;
			float bondFactor = profile.LoyaltyEnabled && bondEnabled ? Factor(bond, 100f) : 0f;
			return new TamedStatBreakdown(socialOnly ? default : profile.Domestication, socialOnly ? default : profile.Taming.At(taming),
				socialOnly ? default : profile.Leadership.At(leadership),
				profile.LoyaltyEnabled && trustEnabled ? profile.Loyalty.Scale(Factor(trust, 100f)) : default,
				new StatBonus(profile.Loyalty.Health * bondFactor, profile.Loyalty.Damage * bondFactor, 0.10f * bondFactor, 0.05f * bondFactor),
				socialOnly ? default : new StatBonus(2.5f, 1f).Scale(Factor(beastmaster, 500f)));
		}
		internal static float BondAfterAbsence(float saved, double daysAway, float graceDays, float dailyLoss)
			=> (float)Math.Max(0d, Math.Min(100d, saved) - Math.Max(0d, daysAway - graceDays) * dailyLoss);
		internal static StatBonus Combine(TamedStatBreakdown progression, StatBonus attributes, StatBonus traits)
		{
			var result = progression.Total.Plus(attributes).Plus(traits);
			result.Movement = Math.Max(-0.9f, Math.Min(0.5f, result.Movement));
			result.AttackSpeed = Math.Max(-0.9f, Math.Min(0.5f, result.AttackSpeed));
			return result;
		}
		// Elite Creatures computes its multiplicative effects against vanilla HP.
		// Replace that base once, leaving additive devoured HP outside the multiplier.
		internal static float StarPool(float scaled, float factor, float flat)
		{
			float result = scaled * factor + flat;
			return scaled > 0f && factor > 0f && flat >= 0f && Finite(result) ? result : 0f;
		}

		internal static float HealthBonusBase(float zeroStar, float native, float blend, bool summon)
			=> summon ? native : BlendedBaseline(zeroStar, native, blend);
		internal static float ExtraHealth(float native, float bonusBase, float bonus)
			=> Math.Max(-native * 0.9f, bonusBase * bonus);
		internal static float ExtraDamage(float baseDamage, float levelFactor, float blend, float bonus)
			=> baseDamage * bonus * BlendedBaseline(1f, levelFactor, blend);
		internal static float NativeMaximum(float current, float lastTotal, float applied)
			=> applied != 0f && Finite(applied) && SameMaximum(current, lastTotal) ? Math.Max(0.0001f, current - applied) : current;
		internal static float AppliedHealth(float current, float recordedMaximum, float recordedBonus)
			=> Finite(recordedBonus) && SameMaximum(current, recordedMaximum) ? recordedBonus : 0f;
		internal static bool SameMaximum(float a, float b)
			=> Finite(a) && Finite(b) && Math.Abs(a - b) <= Math.Max(0.0001f, Math.Max(Math.Abs(a), Math.Abs(b)) * 0.00001f);
		internal static bool RunawayMaximum(float maximum, float reference)
			=> !Finite(maximum) || maximum <= 0f || reference > 0f && maximum / reference > 1024f;
		internal static bool ZephyrFeedback(float current, float kratyrTotal, float zephyrBase, float zephyrTotal)
			=> zephyrBase > 0f && current > 0f && !SameMaximum(current, kratyrTotal)
				&& SameMaximum(zephyrBase, kratyrTotal) && SameMaximum(current, zephyrTotal);
		internal static bool UnscaledZephyrMaximum(int level, float zeroStar, float native, float savedBase, float savedCap, float factor)
			=> level > 1 && zeroStar > 0f && factor > 0f && savedBase > 0f && savedCap > 0f
				&& SameMaximum(savedBase, zeroStar) && SameMaximum(savedCap, zeroStar * factor) && SameMaximum(native, savedCap);
		internal static float RecoveredHealthFraction(float health, float oldMaximum, float next)
			=> float.IsPositiveInfinity(health) ? 1f : HealthFraction(health, Finite(oldMaximum) && oldMaximum > 0f ? oldMaximum : next);
		internal static float BlendedBaseline(float zeroStar, float scaled, float blend)
			=> Finite(scaled) && scaled >= 0f ? zeroStar + (scaled - zeroStar) * Factor(blend, 1f) : zeroStar;
		internal static float HealthAfterSetup(float before, float previous, float current, float maximum)
		{
			// SetupMaxHealth either leaves the raw value alone or clamps it to the new cap.
			// Never replay a snapshot across a separate health change.
			if (previous == maximum || previous <= 0f || maximum <= 0f || before <= 0f ||
				!Finite(previous) || !Finite(maximum) || !Finite(before) || current != Math.Min(before, maximum))
				return current;
			return HealthFraction(before, previous) * maximum;
		}
		internal static float HealthFraction(float health, float maximum)
			=> health > 0f && Finite(health) ? Finite(maximum) && maximum > 0f ? Math.Min(1f, health / maximum) : 1f : 0f;
	}
}
