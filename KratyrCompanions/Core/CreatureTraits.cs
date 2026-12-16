using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kratyr.Companions
{
	// Saved IDs are permanent. The first ten also correspond to the original config mask bits.
	internal enum CreatureTrait : ushort
	{
		Hardy = 0, Swift = 1, Powerful = 2, Frail = 3, Resilient = 4, Intelligent = 5, SlowLearner = 6,
		Disciplined = 7, Devoted = 8, Independent = 9, SpringLegged = 10, HeavyFooted = 11,
		Daredevil = 12, StrongSwimmer = 13, PoorSwimmer = 14, WebFooted = 15, Amphibious = 16, MountainClimber = 17,
		SureFooted = 18, FleetFooted, LongStride, Tireless, Nimble
	}

	internal enum TraitEffect { Health, Damage, Movement, Resilience, CommandRange, NaturalXP, TrustGain, TrustLoss, JumpHeight, SwimSpeed, SwimAcceleration, ImpactTaken, Climbing, Slope, Sprint, Reach, Drain, Turn, Response, Steps, Count }
	internal enum TraitGroup { None, Constitution, Learning, Jump, Swimming }
	internal enum TraitHabitat { Any, Jumping, Swimming, Aquatic }

	internal sealed class TraitDefinition
	{
		internal readonly CreatureTrait Id;
		internal readonly string Name;
		internal readonly TraitHabitat Habitat;
		internal readonly TraitGroup Group;
		internal readonly (TraitEffect Effect, float Fraction)[] Effects;
		internal string[] Prefabs { get; set; }
		internal string[] CommonPrefabs { get; set; }
		internal int DefaultWeight { get; set; } = 100;
		internal bool Ranked { get; set; }
		internal (TraitEffect Effect, float Fraction)[] RankTwo { get; set; }
		internal (TraitEffect Effect, float Fraction)[] RankThree { get; set; }
		private string description;
		internal string Description => description ??= CreatureTraits.DescribeEffects(Effects);
		internal string DisplayName(int rank) => Ranked && rank > 1 ? $"{Name} ({rank})" : Name;
		internal string Describe(int rank)
		{
			if (!Ranked || rank == 1) return Description;
			var (effects, scale) = AtRank(rank);
			return CreatureTraits.DescribeEffects(effects, scale);
		}
		internal ((TraitEffect Effect, float Fraction)[] Effects, float Scale) AtRank(int rank) => !Ranked ? (Effects, 1f) : rank switch
		{
			2 => RankTwo != null ? (RankTwo, 1f) : (Effects, 1.5f),
			3 => RankThree != null ? (RankThree, 1f) : (Effects, 2.25f),
			_ => (Effects, 1f)
		};
		internal int Weight(string prefab) => CommonPrefabs?.Contains(prefab, StringComparer.OrdinalIgnoreCase) == true ? 100 : DefaultWeight;

		internal TraitDefinition(CreatureTrait id, string name, TraitGroup group, TraitHabitat habitat,
			params (TraitEffect Effect, float Fraction)[] effects)
		{
			Id = id; Name = name; Group = group; Habitat = habitat; Effects = effects;
		}

		internal bool Fits(MountProfile profile, string prefab) => (Prefabs == null || Prefabs.Contains(prefab, StringComparer.OrdinalIgnoreCase)) && (Habitat switch
		{
			TraitHabitat.Jumping => profile.JumpHeight > 0f,
			TraitHabitat.Swimming => profile.SwimSpeed > 0f,
			TraitHabitat.Aquatic => profile.Aquatic,
			_ => true
		});
	}

	internal static class CreatureTraits
	{
		internal const int LegacyCount = 10, MaxTraits = 3, MaxCandidates = 2 * MaxTraits;
		internal static readonly CreatureTrait[] Empty = Array.Empty<CreatureTrait>();
		internal static Func<string,bool> MountTraits;
		private static readonly TraitDefinition[] definitions =
		{
			new TraitDefinition(CreatureTrait.SureFooted, "Sure-footed", TraitGroup.None, TraitHabitat.Any, (TraitEffect.Slope,2f)),
			new TraitDefinition(CreatureTrait.FleetFooted, "Fleet-footed", TraitGroup.None, TraitHabitat.Any, (TraitEffect.Sprint,.04f)),
			new TraitDefinition(CreatureTrait.LongStride, "Long Stride", TraitGroup.None, TraitHabitat.Jumping, (TraitEffect.Reach,.08f)),
			new TraitDefinition(CreatureTrait.Tireless, "Tireless", TraitGroup.None, TraitHabitat.Any, (TraitEffect.Drain,-.08f)),
			new TraitDefinition(CreatureTrait.Nimble, "Nimble", TraitGroup.None, TraitHabitat.Any, (TraitEffect.Turn,.06f), (TraitEffect.Response,.04f)),
			new TraitDefinition(CreatureTrait.MountainClimber, "Mountain Climber", TraitGroup.None, TraitHabitat.Any, (TraitEffect.Climbing, 0.05f))
			{
				Ranked = true, RankTwo = new[] { (TraitEffect.Climbing, 0.10f) }, RankThree = new[] { (TraitEffect.Climbing, 0.15f) }
			},
			General(CreatureTrait.Hardy, "Hardy", TraitGroup.Constitution, (TraitEffect.Health, 0.15f), (TraitEffect.Movement, -0.05f)),
			General(CreatureTrait.Swift, "Swift", TraitGroup.None, (TraitEffect.Movement, 0.10f), (TraitEffect.Health, -0.10f)),
			General(CreatureTrait.Powerful, "Powerful", TraitGroup.None, (TraitEffect.Damage, 0.10f)),
			General(CreatureTrait.Frail, "Frail", TraitGroup.Constitution, (TraitEffect.Health, -0.15f)),
			General(CreatureTrait.Resilient, "Resilient", TraitGroup.None, (TraitEffect.Resilience, 0.05f)),
			General(CreatureTrait.Intelligent, "Intelligent", TraitGroup.Learning, (TraitEffect.NaturalXP, 0.20f)),
			General(CreatureTrait.SlowLearner, "Slow Learner", TraitGroup.Learning, (TraitEffect.NaturalXP, -0.20f)),
			General(CreatureTrait.Disciplined, "Disciplined", TraitGroup.None, (TraitEffect.CommandRange, 0.15f)),
			General(CreatureTrait.Devoted, "Devoted", TraitGroup.None, (TraitEffect.TrustGain, 0.25f)),
			General(CreatureTrait.Independent, "Independent", TraitGroup.None, (TraitEffect.TrustLoss, -0.25f)),
			new TraitDefinition(CreatureTrait.SpringLegged, "Spring-Legged", TraitGroup.Jump, TraitHabitat.Jumping, (TraitEffect.JumpHeight, 0.12f)),
			new TraitDefinition(CreatureTrait.HeavyFooted, "Heavy-Footed", TraitGroup.Jump, TraitHabitat.Jumping,
				(TraitEffect.JumpHeight, -0.15f), (TraitEffect.Response,-.05f), (TraitEffect.Steps,.10f), (TraitEffect.ImpactTaken, -0.05f))
			{
				Ranked = true,
				RankTwo = new[] { (TraitEffect.JumpHeight, -0.25f), (TraitEffect.Response,-.05f), (TraitEffect.Steps,.10f), (TraitEffect.ImpactTaken, -0.10f) },
				RankThree = new[] { (TraitEffect.JumpHeight, -0.40f), (TraitEffect.Response,-.05f), (TraitEffect.Steps,.10f), (TraitEffect.ImpactTaken, -0.20f) }
			},
			new TraitDefinition(CreatureTrait.Daredevil, "Daredevil", TraitGroup.Jump, TraitHabitat.Jumping, (TraitEffect.JumpHeight, 0.25f), (TraitEffect.Resilience, -0.05f)),
			new TraitDefinition(CreatureTrait.StrongSwimmer, "Strong Swimmer", TraitGroup.Swimming, TraitHabitat.Swimming, (TraitEffect.SwimSpeed, 0.15f)),
			new TraitDefinition(CreatureTrait.PoorSwimmer, "Poor Swimmer", TraitGroup.Swimming, TraitHabitat.Swimming, (TraitEffect.SwimSpeed, -0.15f)),
			new TraitDefinition(CreatureTrait.WebFooted, "Web-Footed", TraitGroup.Swimming, TraitHabitat.Aquatic, (TraitEffect.SwimSpeed, 0.25f), (TraitEffect.Movement, -0.05f))
				{ Prefabs = new[] { "Neck", "SA_Crocodile" } },
			new TraitDefinition(CreatureTrait.Amphibious, "Amphibious", TraitGroup.Swimming, TraitHabitat.Any,
				(TraitEffect.SwimSpeed, 0.12f), (TraitEffect.SwimAcceleration, 0.20f))
				{ Ranked = true, DefaultWeight = 12, CommonPrefabs = new[] { "Neck", "BMP_NeckFriendly", "SA_Crocodile" } }
		};
		private static readonly Dictionary<CreatureTrait, TraitDefinition> byId = definitions.ToDictionary(trait => trait.Id);

		private static TraitDefinition General(CreatureTrait id, string name, TraitGroup group, params (TraitEffect, float)[] effects)
			=> new TraitDefinition(id, name, group, TraitHabitat.Any, effects);

		internal static TraitDefinition Find(CreatureTrait id) => byId.TryGetValue(id, out var trait) ? trait : null;

		internal static string DescribeEffects((TraitEffect Effect, float Fraction)[] effects, float scale = 1f) => string.Join(" · ", effects.Select(effect =>
		{
			if (effect.Effect == TraitEffect.Slope) return $"+{effect.Fraction*scale:0.#} degrees mounted slope";
			string amount = (effect.Fraction * scale * 100f).ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "%";
			string label = effect.Effect switch
			{
				TraitEffect.Health => "health", TraitEffect.Damage => "attack damage", TraitEffect.Movement => "movement speed",
				TraitEffect.Resilience => "damage reduction", TraitEffect.CommandRange => "tactical command range",
				TraitEffect.NaturalXP => "natural attribute XP", TraitEffect.TrustGain => "Trust gain", TraitEffect.TrustLoss => "Trust loss",
				TraitEffect.JumpHeight => "jump height", TraitEffect.SwimSpeed => "swim speed", TraitEffect.SwimAcceleration => "swim acceleration",
				TraitEffect.ImpactTaken => "stagger buildup and knockback taken", TraitEffect.Climbing => "climbing strength",
				TraitEffect.Sprint => "mounted sprint", TraitEffect.Reach => "jump launch and reach cap",
				TraitEffect.Drain => "mounted sprint and jump drain", TraitEffect.Turn => "mounted steering",
				TraitEffect.Response => "mounted response", TraitEffect.Steps => "footstep volume", _ => ""
			};
			return amount + " " + label;
		}));

		internal static CreatureTrait[] FromLegacy(int mask)
			=> mask < 0 ? null : definitions.Where(t => (int)t.Id < LegacyCount && (mask & 1 << (int)t.Id) != 0).Select(t => t.Id).ToArray();

		internal static CreatureTrait[] Roll(int seed, int legacyMask, int count, string prefab, MountProfile profile, bool mobilityTraits,
			CreatureTrait[] candidates = null, float inheritanceChance = 0f, bool amphibious = true, float trainer = 0f)
		{
			if (count == 0) return Empty;
			var pool = Pool(legacyMask, prefab, profile, mobilityTraits, amphibious);
			var random = new Random(seed);
			var result = new List<CreatureTrait>(Math.Min(count, MaxTraits));
			if (candidates?.Length > 0 && inheritanceChance > 0f && random.NextDouble() < inheritanceChance)
			{
				var inherited = pool.Where(t => Array.IndexOf(candidates, t.Id) >= 0).ToArray();
				if (inherited.Length > 0) Pick(trainer > 0f ? Weighted(inherited.ToList(), prefab, random, trainer, true) : inherited[random.Next(inherited.Length)]);
			}
			while (result.Count < count && pool.Count > 0) Pick(Weighted(pool, prefab, random, trainer));
			result.Sort();
			return result.ToArray();

			void Pick(TraitDefinition trait)
			{
				result.Add(trait.Id);
				pool.RemoveAll(t => t.Id == trait.Id || Conflict(t.Id,trait.Id) || trait.Group != TraitGroup.None && t.Group == trait.Group);
			}
		}

		private static bool Conflict(CreatureTrait a,CreatureTrait b) =>
			a==CreatureTrait.Nimble && b==CreatureTrait.HeavyFooted || b==CreatureTrait.Nimble && a==CreatureTrait.HeavyFooted;

		private static List<TraitDefinition> Pool(int mask, string prefab, MountProfile profile, bool mobility, bool amphibious)
			=> definitions.Where(t => (t.Id < CreatureTrait.SureFooted || MountTraits?.Invoke(prefab)==true) && ((int)t.Id < LegacyCount ? (mask & 1 << (int)t.Id) != 0
				: t.Id == CreatureTrait.Amphibious ? amphibious : mobility) && t.Fits(profile, prefab)).ToList();

		private static TraitDefinition Weighted(List<TraitDefinition> pool, string prefab, Random random, float trainer, bool equalWeight = false)
		{
			int Weight(TraitDefinition trait) => equalWeight ? 1 : trait.Weight(prefab);
			bool Positive(TraitDefinition trait) => trait.Id is not (CreatureTrait.Frail or CreatureTrait.SlowLearner or CreatureTrait.HeavyFooted or CreatureTrait.PoorSwimmer);
			if (trainer > 0f)
			{
				int positive = pool.Where(Positive).Sum(Weight);
				int total = pool.Sum(Weight);
				if (positive > 0 && positive < total)
				{
					bool selectPositive = random.NextDouble() < Math.Min(1d, (1d + .1d * trainer) * positive / total);
					pool = pool.Where(trait => Positive(trait) == selectPositive).ToList();
				}
			}
			int roll = random.Next(pool.Sum(Weight));
			foreach (var trait in pool)
				if ((roll -= Weight(trait)) < 0) return trait;
			throw new InvalidOperationException("Invalid trait weights.");
		}

		internal static TraitDefinition Reroll(int mask, string prefab, MountProfile profile, bool mobility, bool amphibious,
			CreatureTrait[] previous, int index, Random random, float trainer = 0f)
		{
			var pool = Pool(mask, prefab, profile, mobility, amphibious);
			pool.RemoveAll(trait => Array.IndexOf(previous, trait.Id) >= 0);
			for (int i = 0; i < previous.Length; i++)
			{
				if (i == index) continue;
				pool.RemoveAll(t => Conflict(t.Id,previous[i]));
				var group = Find(previous[i])?.Group ?? TraitGroup.None;
				if (group != TraitGroup.None) pool.RemoveAll(trait => trait.Group == group);
			}
			return pool.Count > 0 ? Weighted(pool, prefab, random, trainer) : null;
		}

		internal static byte RollRank(CreatureTrait id, Random random, float trainer)
		{
			if (trainer <= 0f) return Rank(id, random.Next(100));
			int roll = random.Next(1000);
			return Find(id)?.Ranked != true || roll < 800 - 20 * trainer ? (byte)1 : roll < 970 - 3 * trainer ? (byte)2 : (byte)3;
		}
		internal static byte Rank(CreatureTrait id, int percentile)
			=> Find(id)?.Ranked != true || percentile < 80 ? (byte)1 : percentile < 97 ? (byte)2 : (byte)3;

		internal static string EncodeCandidates(IEnumerable<CreatureTrait> traits)
			=> string.Join(",", traits.Distinct().OrderBy(id => id).Take(MaxCandidates).Select(id => ((ushort)id).ToString(CultureInfo.InvariantCulture)));

		internal static CreatureTrait[] DecodeCandidates(string text)
		{
			if (string.IsNullOrEmpty(text) || text.Length > MaxCandidates * 6) return Empty;
			string[] parts = text.Split(',');
			if (parts.Length > MaxCandidates) return Empty;
			var result = new CreatureTrait[parts.Length];
			for (int i = 0; i < result.Length; i++)
			{
				if (!ushort.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out ushort id)
					|| i > 0 && id <= (ushort)result[i - 1]) return Empty;
				result[i] = (CreatureTrait)id;
			}
			return result;
		}
	}
}
