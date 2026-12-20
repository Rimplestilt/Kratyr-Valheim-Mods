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
		SureFooted = 18, FleetFooted, LongStride, Tireless, Nimble,
		PackBred=23, HollowBoned=24, SoftLanding=25, DeepLungs=26, QuickStart=27, HeavyHauler=28, SoftPaws=29, Trailwise=30,
		LoadBearingFrame=37, DampedJoints=38, Counterweighted=39, Windrider=40, Skyhunter=41
	}

	internal enum TraitEffect { Health, Damage, Movement, Resilience, CommandRange, NaturalXP, TrustGain, TrustLoss, JumpHeight, SwimSpeed, SwimAcceleration, ImpactTaken, Climbing, Slope, Sprint, Reach, Drain, Turn, Response, Steps, Carry, Landing, Overload, Acceleration, Brake, JumpDrain, SprintDrain, SwimDrain,
		Drowning, FedRegen, FedDelay, LandingWear, RunningWear, AirDrain, AirWindow, AirBrake, AirTurn, AirAccel, AirResponse, AirClimb, AirAttack, CruiseDrain, Fragility, Knockback, Count }
	internal enum TraitGroup { None, Constitution, Learning, Jump, Swimming }
	internal enum TraitHabitat { Any, Jumping, Swimming, Aquatic }

	[Flags]
	internal enum TraitBody
	{
		None=0, Ride=1, Cargo=2, Fall=4, Swim=8, Steps=16, Fed=32, Jump=64, Drown=128,
		Wear=256, Construct=512, Tame=1024, Momentum=2048, Expansion=4096, Flight=8192, Drake=16384
	}

	internal sealed class TraitDefinition
	{
		internal readonly CreatureTrait Id;
		internal readonly string Name;
		internal readonly TraitHabitat Habitat;
		internal readonly TraitGroup Group;
		internal readonly (TraitEffect Effect, float Fraction)[] Effects;
		internal string[] Prefabs { get; set; }
		internal string[] CommonPrefabs { get; set; }
		internal TraitBody Needs;
		internal int DefaultWeight { get; set; } = 100;
		internal bool Ranked { get; set; }
		internal (TraitEffect Effect, float Fraction)[] RankTwo { get; set; }
		internal (TraitEffect Effect, float Fraction)[] RankThree { get; set; }
		private string description;
		internal string Description => description ??= Id switch {
			CreatureTrait.Windrider=>"Drakes spend 8% less cruising or boosting. Seekers fly under power 8% longer. Air braking is 4% weaker.",
			CreatureTrait.Skyhunter=>"Frost volleys and flying slams cost 8% less. Turn 6% faster in flight. Moving under power costs 4% more.",
			_=>CreatureTraits.DescribeEffects(Effects)+Impact(1)
		};
		private string Impact(int rank)=>Id switch {
			CreatureTrait.Powerful=>"  Carry strength +12% with Taming.",
			CreatureTrait.Hardy=>"  Carry strength +6% with Taming.",
			CreatureTrait.Frail=>"  Carry strength -10% and fall damage +8% with Taming.",
			CreatureTrait.SpringLegged=>"  Fall damage -10% with Taming.",
			CreatureTrait.Daredevil=>"  Fall damage -6% with Taming.",
			CreatureTrait.HeavyFooted=>$"  Fall damage +{(rank==1?6:rank==2?10:15)}% with Taming.",
			_=>""
		};
		internal string DisplayName(int rank) => Ranked && rank > 1 ? $"{Name} ({rank})" : Name;
		internal string Describe(int rank, bool color = false)
		{
			if (color)
			{
				if (Id == CreatureTrait.Windrider) return CreatureTraits.Tint("Drakes spend 8% less cruising or boosting. Seekers fly under power 8% longer.",true)+" "+CreatureTraits.Tint("Air braking is 4% weaker.",false);
				if (Id == CreatureTrait.Skyhunter) return CreatureTraits.Tint("Frost volleys and flying slams cost 8% less. Turn 6% faster in flight.",true)+" "+CreatureTraits.Tint("Moving under power costs 4% more.",false);
				var values = AtRank(rank);
				string impact = Impact(rank);
				return CreatureTraits.DescribeEffects(values.Effects,values.Scale,true) +
					(impact.Length == 0 ? "" : CreatureTraits.Tint(impact,Id != CreatureTrait.Frail && Id != CreatureTrait.HeavyFooted));
			}
			if (!Ranked || rank == 1) return Description;
			var (effects, scale) = AtRank(rank);
			return CreatureTraits.DescribeEffects(effects, scale)+Impact(rank);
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
		internal const string PreviousIds="23,24,25,26,27,28,29,30,37,38,39";
		internal const string DefaultIds=PreviousIds+",40,41";
		internal static ulong ParseIds(string ids)
		{
			ulong bits=0;
			foreach (var token in (ids??"").Split(','))
				if (ushort.TryParse(token,out var id) && id is >=23 and <=30 or >=37 and <=41) bits|=1UL<<id;
			return bits;
		}
		private static TraitDefinition Extra(CreatureTrait id,string name,TraitBody needs,int weight,
			(TraitEffect,float) primary,(TraitEffect,float)[] rest,float second=0,float third=0)
		{
			(TraitEffect,float)[] Rank(float n)=>new[]{(primary.Item1,n)}.Concat(rest).ToArray();
			return new TraitDefinition(id,name,TraitGroup.None,TraitHabitat.Any,Rank(primary.Item2)){
				Needs=needs|TraitBody.Expansion,DefaultWeight=weight,Ranked=second!=0,
				RankTwo=Rank(second),RankThree=Rank(third)};
		}
		private const TraitBody CargoTame=TraitBody.Tame|TraitBody.Cargo|TraitBody.Ride;
		private const TraitBody GroundTame=TraitBody.Tame|TraitBody.Ride;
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
				{ Ranked = true, DefaultWeight = 12, CommonPrefabs = new[] { "Neck", "BMP_NeckFriendly", "SA_Crocodile" } },
			Extra(CreatureTrait.PackBred,"Pack-Bred",CargoTame,70,(TraitEffect.Carry,.15f),new[]{(TraitEffect.Acceleration,-.04f)},.22f,.30f),
			Extra(CreatureTrait.HollowBoned,"Hollow-Boned",CargoTame|TraitBody.Fall,35,(TraitEffect.Landing,-.25f),new[]{(TraitEffect.Response,.06f),(TraitEffect.Carry,-.18f)}),
			Extra(CreatureTrait.SoftLanding,"Soft Landing",TraitBody.Tame|TraitBody.Fall,65,(TraitEffect.Landing,-.18f),Array.Empty<(TraitEffect,float)>(),-.26f,-.35f),
			Extra(CreatureTrait.DeepLungs,"Deep Lungs",GroundTame|TraitBody.Swim|TraitBody.Drown,65,(TraitEffect.SwimDrain,-.12f),new[]{(TraitEffect.Drowning,-.20f)}),
			Extra(CreatureTrait.QuickStart,"Quick Start",GroundTame,75,(TraitEffect.Acceleration,.14f),new[]{(TraitEffect.Response,.05f),(TraitEffect.SprintDrain,.06f)}),
			Extra(CreatureTrait.HeavyHauler,"Heavy Hauler",CargoTame,45,(TraitEffect.Overload,-.4f),new[]{(TraitEffect.Sprint,-.04f)}),
			Extra(CreatureTrait.SoftPaws,"Soft Paws",GroundTame|TraitBody.Steps,60,(TraitEffect.Steps,-.30f),new[]{(TraitEffect.Brake,-.05f)}),
			Extra(CreatureTrait.Trailwise,"Trailwise",GroundTame|TraitBody.Fed,65,(TraitEffect.FedRegen,.12f),new[]{(TraitEffect.FedDelay,-.10f)}),
			Extra(CreatureTrait.Windrider,"Windrider",GroundTame|TraitBody.Flight,3,(TraitEffect.AirBrake,-.04f),Array.Empty<(TraitEffect,float)>()),
			Extra(CreatureTrait.Skyhunter,"Skyhunter",GroundTame|TraitBody.Flight,2,(TraitEffect.AirAttack,-.08f),new[]{(TraitEffect.AirTurn,.06f),(TraitEffect.AirDrain,.04f)}),
			Extra(CreatureTrait.LoadBearingFrame,"Load-Bearing Frame",TraitBody.Construct|TraitBody.Cargo,75,(TraitEffect.Carry,.20f),new[]{(TraitEffect.RunningWear,.08f)},.28f,.36f),
			Extra(CreatureTrait.DampedJoints,"Damped Joints",TraitBody.Construct|TraitBody.Wear,75,(TraitEffect.LandingWear,-.20f),new[]{(TraitEffect.JumpDrain,.06f)},-.30f,-.40f),
			Extra(CreatureTrait.Counterweighted,"Counterweighted",TraitBody.Construct|TraitBody.Ride,65,(TraitEffect.Brake,.16f),new[]{(TraitEffect.Response,.08f),(TraitEffect.Carry,-.10f)})
		};
		private static readonly Dictionary<CreatureTrait, TraitDefinition> byId = definitions.ToDictionary(trait => trait.Id);

		private static TraitDefinition General(CreatureTrait id, string name, TraitGroup group, params (TraitEffect, float)[] effects)
			=> new TraitDefinition(id, name, group, TraitHabitat.Any, effects);

		internal static TraitDefinition Find(CreatureTrait id) => byId.TryGetValue(id, out var trait) ? trait : null;

		internal static string DescribeEffects((TraitEffect Effect, float Fraction)[] effects, float scale = 1f, bool color = false) => string.Join(" · ", effects.Select(effect =>
		{
			var text = EffectText(effect,scale);
			if (!color || effect.Fraction * scale == 0) return text;
			bool lowerBetter = effect.Effect is TraitEffect.TrustLoss or TraitEffect.ImpactTaken or TraitEffect.Drain
				or TraitEffect.Steps or TraitEffect.Landing or TraitEffect.Overload or TraitEffect.JumpDrain
				or TraitEffect.SprintDrain or TraitEffect.SwimDrain or TraitEffect.Drowning or TraitEffect.FedDelay
				or TraitEffect.LandingWear or TraitEffect.RunningWear or TraitEffect.AirDrain or TraitEffect.AirAttack
				or TraitEffect.CruiseDrain or TraitEffect.Fragility or TraitEffect.Knockback;
			return Tint(text, (effect.Fraction * scale < 0) == lowerBetter);
		}));

		internal static string Tint(string text, bool good) => (good ? "<color=#79E68C>" : "<color=#FF7979>") + text + "</color>";

		private static string EffectText((TraitEffect Effect, float Fraction) effect, float scale)
		{
			if (effect.Effect == TraitEffect.Slope) return $"+{effect.Fraction*scale:0.#} degrees mounted slope";
			if (effect.Effect==TraitEffect.Resilience) return (effect.Fraction*scale*100).ToString("+0.#;-0.#;0",CultureInfo.InvariantCulture)+" percentage points combat damage reduction";
			string amount = (effect.Fraction * scale * 100f).ToString("+0.#;-0.#;0", CultureInfo.InvariantCulture) + "%";
			string label = effect.Effect switch
			{
				TraitEffect.Health => "health", TraitEffect.Damage => "attack damage", TraitEffect.Movement => "movement speed",
				TraitEffect.Resilience => "damage reduction", TraitEffect.CommandRange => "tactical command range",
				TraitEffect.NaturalXP => "natural attribute XP", TraitEffect.TrustGain => "Trust gain", TraitEffect.TrustLoss => "Trust loss",
				TraitEffect.JumpHeight => "jump height", TraitEffect.SwimSpeed => "swim speed", TraitEffect.SwimAcceleration => "swim acceleration",
				TraitEffect.ImpactTaken => "stagger buildup and knockback taken", TraitEffect.Climbing => "climbing strength",
				TraitEffect.Sprint => "mounted sprint", TraitEffect.Reach => "mounted approach sprint",
				TraitEffect.Drain => "mounted sprint and jump drain", TraitEffect.Turn => "mounted steering",
				TraitEffect.Response => "mounted response", TraitEffect.Steps => "footstep volume",
				TraitEffect.Carry=>"carry strength", TraitEffect.Landing=>"landing HP loss", TraitEffect.Overload=>"overload stress only",
				TraitEffect.Acceleration=>"mounted acceleration", TraitEffect.Brake=>"braking", TraitEffect.JumpDrain=>"jump cost",
				TraitEffect.SprintDrain=>"sprint cost", TraitEffect.SwimDrain=>"swim cost", TraitEffect.Drowning=>"drowning HP loss",
				TraitEffect.FedRegen=>"refill while fed", TraitEffect.FedDelay=>"refill delay while fed",
				TraitEffect.CruiseDrain=>"cruise and boost cost", TraitEffect.AirDrain=>"powered flight cost", TraitEffect.AirBrake=>"air braking", TraitEffect.AirWindow=>"powered flight time",
				TraitEffect.AirAttack=>"volley or flying slam cost", TraitEffect.AirTurn=>"air turning", TraitEffect.AirAccel=>"air acceleration",
				TraitEffect.AirResponse=>"air response", TraitEffect.AirClimb=>"climb rate", TraitEffect.Fragility=>"combat damage taken",
				TraitEffect.Knockback=>"knockback received",
				TraitEffect.LandingWear=>"landing wear", TraitEffect.RunningWear=>"running joint wear", _ => ""
			};
			return amount + " " + label;
		}

		// Live effects are resolved at the existing training cache boundary. Stored IDs and ranks never change.
		internal static IEnumerable<(TraitEffect Effect,float Fraction)> Live(TraitDefinition def,int rank,TraitBody body)
		{
			if (!Supported(def,body)) yield break;
			var (effects,scale)=def.AtRank(rank);
			bool Has(TraitBody flags)=>(body&flags)==flags;
			bool p1=Has(TraitBody.Expansion);
			bool stride=p1 && def.Id==CreatureTrait.LongStride && Has(TraitBody.Momentum|TraitBody.Ride);
			float Pick(float a,float b,float c)=>rank==1?a:rank==2?b:c;
			foreach(var effect in effects)
			{
				float number=effect.Fraction*scale;
				if (p1)
				{
					if (effect.Effect==TraitEffect.Landing && !Has(TraitBody.Fall)) continue;
					if (stride && effect.Effect==TraitEffect.Reach) continue;
					if (effect.Effect==TraitEffect.Carry && !Has(TraitBody.Cargo) || effect.Effect==TraitEffect.JumpDrain && !Has(TraitBody.Jump)) continue;
					number=(def.Id,effect.Effect) switch {
						(CreatureTrait.Frail,TraitEffect.Health)=>-.12f,
						(CreatureTrait.HeavyFooted,TraitEffect.JumpHeight)=>Pick(-.12f,-.18f,-.25f),
						(CreatureTrait.Amphibious,TraitEffect.SwimSpeed)=>Pick(.08f,.12f,.16f),
						(CreatureTrait.Amphibious,TraitEffect.SwimAcceleration)=>Pick(.15f,.25f,.35f),
						_=>number };
				}
				yield return (effect.Effect,number);
			}
			if (!p1) yield break;
			if (def.Id==CreatureTrait.HollowBoned)
			{
				yield return (TraitEffect.Fragility,.08f);
				yield return (TraitEffect.Knockback,.20f);
			}
			if (Has(TraitBody.Flight))
			{
				if (def.Id==CreatureTrait.Windrider) yield return Has(TraitBody.Drake) ? (TraitEffect.CruiseDrain,-.08f) : (TraitEffect.AirWindow,.08f);
				if (def.Id==CreatureTrait.QuickStart) yield return (TraitEffect.AirAccel,.05f);
				if (def.Id==CreatureTrait.HollowBoned)
				{
					yield return (TraitEffect.AirClimb,.06f);
					yield return (TraitEffect.AirDrain,-.04f);
				}
				if (def.Id is CreatureTrait.Nimble or CreatureTrait.HollowBoned)
					yield return (TraitEffect.AirResponse,def.Id==CreatureTrait.Nimble?.04f:.06f);
			}
			switch(def.Id)
			{
				case CreatureTrait.Hardy or CreatureTrait.Powerful when Has(TraitBody.Cargo): yield return (TraitEffect.Carry,.06f); break;
				case CreatureTrait.Frail when Has(TraitBody.Ride): yield return (TraitEffect.Response,.06f); break;
				case CreatureTrait.SpringLegged when Has(TraitBody.Fall): yield return (TraitEffect.Landing,-.10f); break;
				case CreatureTrait.HeavyFooted when Has(TraitBody.Cargo): yield return (TraitEffect.Carry,Pick(.08f,.14f,.20f)); break;
				case CreatureTrait.Daredevil when Has(TraitBody.Jump): yield return (TraitEffect.JumpDrain,-.08f); break;
				case CreatureTrait.StrongSwimmer when Has(TraitBody.Swim): yield return (TraitEffect.SwimDrain,-.08f); break;
				case CreatureTrait.WebFooted: yield return (TraitEffect.SwimAcceleration,.15f); break;
				case CreatureTrait.Amphibious when Has(TraitBody.Drown): yield return (TraitEffect.Drowning,Pick(-.10f,-.20f,-.30f)); break;
				case CreatureTrait.LongStride when stride:
					yield return (TraitEffect.Acceleration,.08f);
					if (Has(TraitBody.Jump)) yield return (TraitEffect.JumpDrain,-.06f);
					break;
			}
		}
		internal static void Accumulate(float[] sums,TraitDefinition def,int rank,TraitBody body)
		{
			foreach (var (key,value) in Live(def,rank,body))
			{
				int i=(int)key;
				sums[i]=key>=TraitEffect.Carry ? (1+sums[i])*(1+value)-1 : sums[i]+value;
			}
		}

		internal static CreatureTrait[] FromLegacy(int mask)
			=> mask < 0 ? null : definitions.Where(t => (int)t.Id < LegacyCount && (mask & 1 << (int)t.Id) != 0).Select(t => t.Id).ToArray();

		internal static CreatureTrait[] Roll(int seed, int legacyMask, int count, string prefab, MountProfile profile, bool mobilityTraits,
			CreatureTrait[] candidates = null, float inheritanceChance = 0f, bool amphibious = true, float trainer = 0f, TraitBody body=0, ulong allowed=0)
		{
			if (count == 0) return Empty;
			var pool = Pool(legacyMask, prefab, profile, mobilityTraits, amphibious,body,allowed);
			var random = new Random(seed);
			var result = new List<CreatureTrait>(Math.Min(count, MaxTraits));
			if (candidates?.Length > 0 && inheritanceChance > 0f && random.NextDouble() < inheritanceChance)
			{
				var inherited = pool.Where(t => Array.IndexOf(candidates, t.Id) >= 0).ToArray();
				if (inherited.Length > 0) Pick(trainer > 0f ? Weighted(inherited.ToList(), prefab, random, trainer, true) : inherited[random.Next(inherited.Length)]);
			}
			if (result.Count<count && FlightPick(pool,random) is TraitDefinition flight) Pick(flight);
			while (result.Count < count && pool.Count > 0) Pick(Weighted(pool, prefab, random, trainer));
			result.Sort();
			return result.ToArray();

			void Pick(TraitDefinition trait)
			{
				result.Add(trait.Id);
				pool.RemoveAll(t => t.Id == trait.Id || Conflict(t.Id,trait.Id) || trait.Group != TraitGroup.None && t.Group == trait.Group);
			}
		}

		internal static bool Supported(TraitDefinition def,TraitBody body)
		{
			var needs=def.Needs;
			if (def.Id==CreatureTrait.HollowBoned && (body&TraitBody.Flight)!=0) needs&=~TraitBody.Fall;
			return (body&needs)==needs;
		}

		// Exactly one opportunity after inheritance. Never consume RNG for a ground pool.
		private static TraitDefinition FlightPick(List<TraitDefinition> pool, Random random)
		{
			if (!pool.Exists(t=>(t.Needs&TraitBody.Flight)!=0)) return null;
			int roll=random.Next(100);
			var chosen=roll<3?CreatureTrait.Windrider:CreatureTrait.Skyhunter;
			var result=roll<5 ? pool.Find(t=>t.Id==chosen) : null;
			pool.RemoveAll(t=>(t.Needs&TraitBody.Flight)!=0);
			return result;
		}

		internal static bool Conflict(CreatureTrait a,CreatureTrait b)
		{
			if (a>b) (a,b)=(b,a);
			return a switch {
				CreatureTrait.HeavyFooted=>b is CreatureTrait.Nimble or CreatureTrait.PackBred or CreatureTrait.HollowBoned or CreatureTrait.SoftPaws,
				CreatureTrait.SpringLegged=>b==CreatureTrait.SoftLanding,
				CreatureTrait.Amphibious or CreatureTrait.PoorSwimmer=>b==CreatureTrait.DeepLungs,
				CreatureTrait.LongStride=>b==CreatureTrait.QuickStart,
				CreatureTrait.Tireless=>b is CreatureTrait.QuickStart or CreatureTrait.Trailwise,
				CreatureTrait.PackBred=>b is CreatureTrait.HollowBoned or CreatureTrait.HeavyHauler,
				CreatureTrait.HollowBoned=>b is CreatureTrait.SoftLanding or CreatureTrait.HeavyHauler,
				CreatureTrait.LoadBearingFrame=>b==CreatureTrait.Counterweighted,
				CreatureTrait.Windrider=>b==CreatureTrait.Skyhunter,
				_=>false };
		}
		internal static List<TraitDefinition> Pool(int mask,string prefab,MountProfile profile,bool mobility,bool amphibious,TraitBody body,ulong allowed)
		{
			bool Eligible(TraitDefinition t)
			{
				if (t.Needs!=0) return (allowed & (1UL<<(int)t.Id))!=0 && Supported(t,body);
				if ((int)t.Id<LegacyCount) return (mask & (1<<(int)t.Id))!=0;
				if (t.Id==CreatureTrait.Amphibious) return amphibious;
				if (!mobility) return false;
				if (t.Id is CreatureTrait.SureFooted or CreatureTrait.FleetFooted or CreatureTrait.LongStride or CreatureTrait.Tireless or CreatureTrait.Nimble)
					return MountTraits?.Invoke(prefab)==true;
				return true;
			}
			return definitions.Where(t=>Eligible(t) && t.Fits(profile,prefab)).ToList();
		}

		private static TraitDefinition Weighted(List<TraitDefinition> pool, string prefab, Random random, float trainer, bool equalWeight = false)
		{
			int legacy=0,added=0;
			bool construct=false;
			foreach (var t in pool)
				if (t.Needs==0) legacy+=t.Weight(prefab);
				else { added+=t.Weight(prefab); construct|=(t.Needs&TraitBody.Construct)!=0; }
			if (added>0)
			{
				double share=construct?.4:.3;
				double scale=legacy==0 || equalWeight?1:Math.Min(1,share*legacy/((1-share)*added));
				double W(TraitDefinition t)
				{
					double baseWeight=equalWeight?1:t.Weight(prefab);
					if (t.Needs!=0) return baseWeight*scale;
					return baseWeight*(Positive(t)?1+.1*trainer:1);
				}
				double pick=random.NextDouble()*pool.Sum(W);
				foreach(var t in pool) if ((pick-=W(t))<0) return t;
				return pool[pool.Count-1];
			}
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
			CreatureTrait[] previous, int index, Random random, float trainer = 0f, TraitBody body=0, ulong allowed=0)
		{
			var pool = Pool(mask, prefab, profile, mobility, amphibious,body,allowed);
			pool.RemoveAll(trait => Array.IndexOf(previous, trait.Id) >= 0);
			for (int i = 0; i < previous.Length; i++)
			{
				if (i == index) continue;
				pool.RemoveAll(t => Conflict(t.Id,previous[i]));
				var group = Find(previous[i])?.Group ?? TraitGroup.None;
				if (group != TraitGroup.None) pool.RemoveAll(trait => trait.Group == group);
			}
			return FlightPick(pool,random) ?? (pool.Count > 0 ? Weighted(pool, prefab, random, trainer) : null);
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
