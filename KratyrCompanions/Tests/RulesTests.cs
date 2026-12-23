using System;
using System.Collections.Generic;
using System.Linq;
using Kratyr.Companions;

// Test double for persistence only; no Unity or game assemblies required.
internal sealed class ZDO
{
	internal bool Tamed, Construct, Rogue;
	internal bool Owned = true;
	internal int BlobWrites;
	private readonly Dictionary<int, byte[]> blobs = new Dictionary<int, byte[]>();
	internal bool IsOwner() => Owned;
	internal byte[] GetByteArray(int key, byte[] fallback) => blobs.TryGetValue(key, out var value) ? value : fallback;
	internal void Set(int key, byte[] value) { blobs[key] = value; BlobWrites++; }
	internal long GetLong(string key, long fallback) => GetLong(key.GetStableHashCode(), fallback);
	internal int GetInt(string key, int fallback) => GetInt(key.GetStableHashCode(), fallback);
	internal int GetInt(int key, int fallback) => (int)GetLong(key, fallback);
	internal bool GetInt(int key, out int result) { bool present = values.TryGetValue(key, out long value); result = (int)value; return present; }
	private readonly Dictionary<int, long> values = new Dictionary<int, long>();
	private readonly Dictionary<int, float> numbers = new Dictionary<int, float>();
	private readonly Dictionary<int, string> names = new Dictionary<int, string>();
	internal long GetLong(int key, long fallback) => values.TryGetValue(key, out var value) ? value : fallback;
	internal void Set(int key, long value) => values[key] = value;
	internal float GetFloat(int key, float fallback) => numbers.TryGetValue(key, out var value) ? value : fallback;
	internal void Set(int key, float value) => numbers[key] = value;
	internal string GetString(int key, string fallback) => names.TryGetValue(key, out var name) ? name : fallback;
	internal void Set(int key, string value) => names[key] = value;
}
internal sealed class EnvMan
{
	internal static readonly EnvMan instance = new EnvMan();
	internal long m_dayLengthSec = 1800;
	public static implicit operator bool(EnvMan env) => env != null;
}
internal static class Loyalty { internal static long Now; internal static float RememberedBond(ZDO data) => 1f; internal static bool RogueSummon(ZDO data) => data.Rogue; internal static bool BondBroken(ZDO data) => data?.Rogue == true; }
internal static class Construct { internal static bool Valid(ZDO data) => data?.Construct == true; internal static bool IsPrefab(ZDO data) => Valid(data); }
internal static class ZDOVars { internal static readonly int s_maxInstances = "MaxInstances".GetStableHashCode(), s_level = "level".GetStableHashCode(); }
namespace Kratyr.Companions
{
	internal static partial class GameAccess
	{
		internal static bool Tamed(ZDO data) => data?.Tamed == true;
		internal static string SavedFollow(ZDO data) => data.GetString("follow".GetStableHashCode(), "");
	}
}
internal static class TamedProgression
{
	internal static (float Grace, float Loss) BondDecay = (3f, 5f);
}
internal static class StringExtensionMethods
{
	// Valheim's stable hash alternates characters between two accumulators.
	internal static int GetStableHashCode(this string value)
	{
		unchecked
		{
			int even = 5381, odd = 5381;
			for (int index = 0; index < value.Length && value[index] != '\0'; index += 2)
			{
				even = (even * 33) ^ value[index];
				if (index + 1 >= value.Length || value[index + 1] == '\0') break;
				odd = (odd * 33) ^ value[index + 1];
			}
			return even + odd * 1566083941;
		}
	}
}
internal static class Program
{
	private static void Check(bool result, string message) { if (!result) throw new Exception(message); }
	private static string Decide(Command action, long actor, CompanionState state, out CompanionState next, int claims = 0, int followers = 0, int claimLimit = 10, int followLimit = 6, bool allowUnclaimed = true, bool claiming = true, string actorName = "")
		=> Rules.Decide(action, actor, state, claiming, allowUnclaimed, claims, followers, claimLimit, followLimit, out next, actorName: actorName);
	private static bool Nearly(float a, float b) => Math.Abs(a - b) < 0.001f;
	private static void CheckCreatureTraining()
	{
		var chase=new TargetPursuit();
		Check(chase.Continue(0,12,false) && chase.Continue(4,10,false) && chase.Continue(8,10,false)
			&& !chase.Continue(9,10,false),"Target timeout measures time since meaningful progress");
		var engaged=new TargetPursuit();
		Check(engaged.Continue(0,0,false) && engaged.Continue(6,.8f,false) && engaged.Continue(12,4,true) && TargetPursuit.Duration==12,"Target close range and duration");
		Check(TargetPursuit.Speed(0)==0 && TargetPursuit.Damage(0)==0 && Nearly(TargetPursuit.Speed(1),.10f)
			&& Nearly(TargetPursuit.Damage(10),.29f),"Focus Fire bonuses are exclusive to ranked orders");
		var curve = new TrainingCurve(10f, 10f, 2f);
		// Manual and AI mount strikes enter this same encounter share and combat award.
		foreach (float ranged in new[]{0f,.5f,1f})
		foreach (bool kill in new[]{false,true})
		{
			var mountRecord=new CreatureTrainingRecord();
			float share=CreatureTrainingRules.Share(40f,50f,100f,50f,1,0f);
			mountRecord.Award(new TrainingAward(share,share,TrainingActivity.Combat,kill,secondary:ranged),curve,curve,1,100);
			var mountStrength=mountRecord.Attributes[(int)CreatureAttribute.Strength];
			var precision=mountRecord.Attributes[(int)CreatureAttribute.Precision];
			Check(mountStrength.Natural==(ranged==0?1:0) && precision.Natural==(ranged==1?1:0)
				&& Nearly(mountStrength.XP,ranged==0?2f:ranged==1?0f:6f)
				&& Nearly(precision.XP,ranged==1?2f:ranged==0?0f:6f)
				&& Nearly(mountRecord.Attributes[(int)CreatureAttribute.Vitality].XP,5f)
				&& Nearly(mountRecord.Attributes[(int)CreatureAttribute.Agility].XP,3f)
				&& mountRecord.Kills==(kill?1:0) && mountRecord.Assists==(kill?0:1),"combat share trains melee, ranged and mixed attributes");
		}
		var care = new CreatureTrainingRecord();
		var conditioned = new TrainingAward(24f, 30f, TrainingActivity.Combat, true, false, .5f)
			.WithConditioning(1f+AbilityProgression.ConditioningBonus(1));
		var conditionedRecord = new CreatureTrainingRecord();
		conditionedRecord.Award(conditioned, curve, curve, 1, 100);
		Check(Nearly(conditioned.AttributeExperience,31.5f) && Nearly(conditionedRecord.LifetimeXP,24f)
			&& conditioned.Kill && conditioned.Secondary==.5f && conditioned.Activity==TrainingActivity.Combat,
			"Conditioning increases attribute XP only and preserves death reward basis");
		care.Award(new TrainingAward(24f, 24f, TrainingActivity.Revival), curve, curve, 1, 100);
		Check(care.Attributes[(int)CreatureAttribute.Recovery].Natural == 1
			&& Nearly(care.Attributes[(int)CreatureAttribute.Recovery].XP, 5.6f)
			&& Nearly(care.Attributes[(int)CreatureAttribute.Fortitude].XP, 0f) && care.Kills == 0 && care.Assists == 0,
			"revival advances Recovery without crediting a combat kill");
		care.Award(new TrainingAward(8f, 8f, TrainingActivity.Injury), curve, curve, 1, 100);
		Check(care.Attributes[(int)CreatureAttribute.Fortitude].XP == 6.8f
			&& Nearly(care.Attributes[(int)CreatureAttribute.Recovery].XP, 5.6f),
			"taking credible hostile damage trains Fortitude independently of healing");
		care.Award(new TrainingAward(5f, 5f, TrainingActivity.Recovery), curve, curve, 1, 100);
		Check(Nearly(care.Attributes[(int)CreatureAttribute.Recovery].XP, 9.6f),
			"recovery gives most of its attribute experience to Recovery");
		var coached = new CreatureTrainingRecord();
		coached.Award(new TrainingAward(0f, 2f, TrainingActivity.Discipline), curve, curve, 1, 100);
		coached.Award(new TrainingAward(0f, 6f, TrainingActivity.Discipline), curve, curve, 1, 100);
		coached.Award(new TrainingAward(0f, 1.5f, TrainingActivity.Discipline), curve, curve, 1, 100);
		Check(Nearly(coached.Attributes[(int)CreatureAttribute.Discipline].XP, 9.5f)
			&& coached.Attributes[(int)CreatureAttribute.Recovery].XP == 0f && coached.XP == 0f && coached.Points == 0,
			"meals, successful calming and completed orders train only the Discipline attribute");
		var record = new CreatureTrainingRecord { Traits = new[] { CreatureTrait.Hardy, CreatureTrait.Daredevil, (CreatureTrait)700 }, LastCombatAward = 51L };
		record.Award(new TrainingAward(10f, 20f, TrainingActivity.Combat, kill: true, boss: true), curve, curve, 1, 100);
		Check(record.Level == 1 && record.Points == 1 && record.Kills == 1 && record.Bosses == 1 && Nearly(record.LifetimeXP, 10f),
			"only one overall award from a split activity budget");
		Check(record.Attributes[(int)CreatureAttribute.Strength].Natural == 1, "natural Strength advancement");
		int first = record.Revision;
		var strength = new int[CreatureTrainingRecord.AttributeCount];
		strength[(int)CreatureAttribute.Strength] = 1;
		Check(record.Spend(strength, first) && !record.Spend(strength, first)
			&& record.Points == 0 && record.Attributes[(int)CreatureAttribute.Strength].Allocated == 1, "same point and revision cannot be spent twice");
		var restored = CreatureTrainingRecord.Decode(record.Encode());
		Check(restored != null && restored.Traits.SequenceEqual(record.Traits) && restored.LastCombatAward == 51L && restored.Revision == record.Revision
			&& restored.Attributes[(int)CreatureAttribute.Strength].Allocated == 1 && restored.Kills == 1, "persistent training record round trip");
		Check(CreatureTrainingRecord.Decode("broken") == null && CreatureTrainingRecord.Decode("").Traits == null, "corrupt and missing records are distinct");
		byte[] legacy = Convert.FromBase64String(record.Encode()).Skip(1).Take(133).ToArray();
		legacy[0] = 1;
		BitConverter.GetBytes(17).CopyTo(legacy, 85);
		BitConverter.GetBytes(4).CopyTo(legacy, 89);
		BitConverter.GetBytes(3.75f).CopyTo(legacy, 93);
		BitConverter.GetBytes((1 << (int)CreatureTrait.Hardy) | (1 << (int)CreatureTrait.Devoted)).CopyTo(legacy, 13);
		var migrated = CreatureTrainingRecord.Decode(Convert.ToBase64String(legacy));
		Check(migrated?.Traits.SequenceEqual(new[] { CreatureTrait.Hardy, CreatureTrait.Devoted }) == true
			&& migrated.Revision == record.Revision && migrated.Attributes[(int)CreatureAttribute.Strength].Allocated == 1,
			"existing v1 records keep traits, attributes, and revisions");
		var twice = CreatureTrainingRecord.Decode(migrated.Encode());
		Check(twice.Attributes[3].Natural == 17 && twice.Attributes[3].Allocated == 4 && twice.Attributes[3].XP == 3.75f
			&& twice.Attributes.Skip(7).All(a => a.Natural == 0 && a.Allocated == 0 && a.XP == 0), "Fortitude migration is idempotent");
		BitConverter.GetBytes(-1).CopyTo(legacy, 13);
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(legacy))?.Traits == null, "old unrolled offspring can roll at maturity");
		BitConverter.GetBytes(0).CopyTo(legacy, 13);
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(legacy))?.Traits.Length == 0, "old tames that rolled zero traits keep that result");
		legacy[0] = 2;
		BitConverter.GetBytes(1).CopyTo(legacy, 13);
		var unranked = CreatureTrainingRecord.Decode(Convert.ToBase64String(legacy.Concat(BitConverter.GetBytes((ushort)CreatureTrait.Hardy)).ToArray()));
		Check(unranked?.Traits[0] == CreatureTrait.Hardy && unranked.TraitRank(0) == 1, "existing v2 traits keep their normal strength");
		var upgrades = new CreatureTrainingRecord { Points = 40, Traits = new[] { CreatureTrait.Hardy, CreatureTrait.Swift } };
		Check(upgrades.ReplaceTrait(0, CreatureTrait.Amphibious, 3, 100L) && upgrades.Points == 38
			&& upgrades.Traits[1] == CreatureTrait.Amphibious && upgrades.TraitRank(1) == 3
			&& !upgrades.ReplaceTrait(0, CreatureTrait.Hardy, 1, 100L), "trait replacement preserves rank through sorting and cannot apply twice");
		Check(upgrades.StarPrice == 5 && upgrades.BuyStar(1, 50, 101L) && upgrades.StarPrice == 10
			&& !upgrades.BuyStar(1, 50, 102L) && !upgrades.BuyStar(2, 1, 102L)
			&& upgrades.BuyStar(2, 50, 102L) && upgrades.StarPrice == 15 && upgrades.Points == 23,
			"star pricing follows paid upgrades and disallows a repeated level, receipt or purchase above the cap");
		byte[] expanded = Convert.FromBase64String(upgrades.Encode());
		byte[] twelve = expanded.Skip(1).Take(193).Concat(expanded.Skip(206)).ToArray();
		twelve[0] = 6;
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(twelve)).Encode() == upgrades.Encode(), "12 attributes preserve trailing receipts");
		byte[] ranked = twelve.Take(133).Concat(twelve.Skip(193)).ToArray();
		ranked[0] = 3;
		upgrades = CreatureTrainingRecord.Decode(Convert.ToBase64String(ranked));
		Check(upgrades.Encode() == Convert.ToBase64String(expanded), "format 3 to 6 keeps ranked traits, stars, TP and receipts");
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(expanded.Take(expanded.Length-1).ToArray())) == null,
			"truncated expanded records fail closed");
		expanded[1] = 12;
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(expanded)) == null, "invalid attribute count");
		expanded[0] = 12;
		var ride = new CreatureTrainingRecord();
		var ridingDraft=new int[CreatureTrainingRecord.AttributeCount];
		ridingDraft[12]=1;
		var trainedRide=new CreatureTrainingRecord{Points=3};
		trainedRide.Attributes[12].Natural=99;
		Check(!trainedRide.Spend(new int[12],0) && trainedRide.Spend(ridingDraft,0) && !trainedRide.Spend(ridingDraft,1) &&
			trainedRide.AwardRide(218000,10,20,2,100) && trainedRide.Points==3 &&
			!trainedRide.AwardRide(218000,10,20,2,100) && trainedRide.Points==3,"Riding discards stale requests and caps with one refund");
		CreatureTraits.MountTraits=_=>true;
		for(int n=0;n<128;n++)
		{
			var chosen=CreatureTraits.Roll(n,0,3,"Wolf",MountProfiles.For("Wolf"),true);
			Check(!(chosen.Contains(CreatureTrait.Nimble) && chosen.Contains(CreatureTrait.HeavyFooted)) &&
				!(chosen.Contains(CreatureTrait.PoorSwimmer) && chosen.Contains(CreatureTrait.StrongSwimmer)), "opposing mount traits");
		}
		CreatureTraits.MountTraits=null;
		Check(ride.AwardRide(100000,10,20,2,100) && ride.Attributes[12].Natural == 4 && ride.Attributes[12].XP == 8 && ride.XP == 0, "one km");
		ride.Attributes[12] = new CreatureTrainingRecord.Attribute { Natural = 34, XP = 55 };
		Check(ride.AwardRide(33000,10,20,2,100) && ride.Attributes[12].Natural == 35 && ride.Attributes[12].XP == 0, "rank carry");
		ride.Attributes[12] = new CreatureTrainingRecord.Attribute { Natural = 98, Allocated = 2 };
		ride.AwardRide(216000,10,20,2,100);
		ride = CreatureTrainingRecord.Decode(ride.Encode());
		Check(ride.Points == 1 && ride.Attributes[12].Natural == 99 && ride.Attributes[12].Allocated == 1, "refund overlap once");
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(expanded)) == null, "unknown training format rejected");
		float efficiency = CreatureTrainingRecord.SpecialistBonus(CreatureAttribute.Ingenuity, 200f);
		float focus = CreatureTrainingRecord.SpecialistBonus(CreatureAttribute.Focus, 200f);
		Check(Nearly(efficiency,.25f) && Nearly(CreatureTrainingRecord.WorkInterval(2f,efficiency),1.6f)
			&& Nearly(CreatureTrainingRecord.SpecialistBonus(CreatureAttribute.Potency,100f),.25f)
			&& Nearly(focus,.15f) && CreatureTrainingRecord.RestInterval(120,5,focus)==102
			&& CreatureTrainingRecord.RestInterval(5,5,focus)==5, "specialist caps, reciprocal work and cooldown floor");
		var specialist = new CreatureTrainingRecord { Points = 5 };
		int[] draft = new int[CreatureTrainingRecord.AttributeCount];
		for (int i = 7; i < 12; ++i) draft[i] = 1;
		Check(!specialist.Spend(new int[7],0) && specialist.Spend(draft,0) && !specialist.Spend(draft,0)
			&& CreatureTrainingRecord.Decode(specialist.Encode()).Attributes.Skip(7).Take(5).All(x => x.Allocated == 1),
			"expanded allocations are atomic, persist and reject old lengths or stale revisions");
		upgrades = CreatureTrainingRecord.Decode(upgrades.Encode());
		Check(upgrades?.TrainedLevel == 3 && upgrades.StarPurchases == 2 && upgrades.TraitRank(1) == 3 && upgrades.LastSpecialSpend == 102L,
			"star upgrades, ranks and special spend receipts survive a save");
		Check(upgrades.AddTrait(CreatureTrait.Hardy, 1, 103L) && upgrades.Points == 20
			&& upgrades.Traits.Length == 3 && !upgrades.AddTrait(CreatureTrait.Hardy, 1, 104L)
			&& upgrades.SpecialSpend(CreatureTrainingRecord.ReliabilityPrice, 104L) && upgrades.Points == 19
			&& !upgrades.SpecialSpend(CreatureTrainingRecord.ReliabilityPrice, 104L), "trait additions cost three points and Reliability spends are idempotent");
		var respec = new CreatureTrainingRecord { Points = 22, Level = 12, XP = 2.25f, LifetimeXP = 213, StarPurchases = 1, TrainedLevel = 2 };
		respec.Attributes[3].Natural = 9;
		respec.Attributes[3].XP = 4.75f;
		Check(!respec.ResetAllocations(0, 77) && respec.LastSoulSpend == 0, "empty reset cannot consume a receipt");
		var invested = Enumerable.Repeat(1, CreatureTrainingRecord.AttributeCount).ToArray();
		Check(respec.Spend(invested, 0) && !respec.ResetAllocations(0, 77) && respec.Points == 9
			&& respec.ResetAllocations(1, 77), "paid reset requires current revision");
		respec = CreatureTrainingRecord.Decode(respec.Encode());
		Check(respec.Points == 22 && respec.RefundablePoints == 0 && respec.Attributes[3].Natural == 9
			&& respec.Attributes[3].XP == 4.75f && respec.StarPurchases == 1 && respec.TrainedLevel == 2
			&& respec.Level == 12 && respec.XP == 2.25f && respec.TotalTrainingXP(curve) == 213
			&& respec.Spend(invested, respec.Revision) && !respec.ResetAllocations(respec.Revision,77),
			"all 13 allocations refund once, preserve natural progress, stars and training XP, and can be spent again");
		respec.Points = CreatureTrainingRecord.SafetyLimit;
		Check(!respec.ResetAllocations(respec.Revision,78) && respec.RefundablePoints == 13, "reset never loses TP to overflow");
		var resetDonor = new CreatureTrainingRecord { Points = 13 };
		Check(resetDonor.ApplyEssence(15,1,curve,1) && resetDonor.Spend(invested,resetDonor.Revision)
			&& resetDonor.ResetAllocations(resetDonor.Revision,2)
			&& CreatureTrainingRecord.Decode(resetDonor.Encode()).TotalTrainingXP(curve) == 15
			&& !resetDonor.ApplyEssence(15,1,curve,1), "reset preserves prior XP transfers and rejects stale wallet receipts");
		var amphibious = CreatureTraits.Find(CreatureTrait.Amphibious);
		Check(amphibious.Weight("Neck") == CreatureTraits.Find(CreatureTrait.Swift).Weight("Neck")
			&& amphibious.Weight("Boar") > 0 && amphibious.Weight("Boar") < amphibious.Weight("Neck")
			&& CreatureTraits.Rank(CreatureTrait.Amphibious, 79) == 1 && CreatureTraits.Rank(CreatureTrait.Amphibious, 80) == 2
			&& CreatureTraits.Rank(CreatureTrait.Amphibious, 96) == 2 && CreatureTraits.Rank(CreatureTrait.Amphibious, 97) == 3,
			"Amphibious is normal on aquatic species, rare elsewhere, and rolls ranks at the intended boundaries");
		var heavyFooted = CreatureTraits.Find(CreatureTrait.HeavyFooted);
		var ranks = Enumerable.Range(0, 100).Select(roll => CreatureTraits.Rank(CreatureTrait.HeavyFooted, roll)).ToArray();
		Check(ranks.Count(rank => rank == 1) == 80 && ranks.Count(rank => rank == 2) == 17 && ranks.Count(rank => rank == 3) == 3,
			"Heavy-Footed ranks use the shared 80/17/3 roll");
		foreach (var (rank, jump, impact) in new[] { (1, -0.15f, -0.05f), (2, -0.25f, -0.10f), (3, -0.40f, -0.20f) })
		{
			var (effects, scale) = heavyFooted.AtRank(rank);
			Check(Nearly(effects.Single(effect => effect.Effect == TraitEffect.JumpHeight).Fraction * scale, jump)
				&& Nearly(effects.Single(effect => effect.Effect == TraitEffect.ImpactTaken).Fraction * scale, impact)
				&& heavyFooted.DisplayName(rank) == (rank == 1 ? "Heavy-Footed" : $"Heavy-Footed ({rank})"),
				"Heavy-Footed rank " + rank + " uses its exact effects and display name");
		}
		var attr = new CreatureTrainingRecord.Attribute { Natural = 100, Allocated = 3 };
		Check(Nearly(CreatureTrainingRecord.Effective(attr, 100, 2.5f), 107.5f), "allocated overflow has the configured multiplier");
		float extra=CreatureTrainingRecord.Effective(new CreatureTrainingRecord.Attribute { Natural=100, Allocated=10 },100,2.5f);
		Check(Nearly(CreatureTrainingRecord.AttributeBonus(extra,.002f,.5f),.25f) &&
			Nearly(CreatureTrainingRecord.AttributeBonus(extra,.004f,1f),.5f),"Agility and Endurance swim bonuses above 100");
		foreach (var (rank, expected) in new[] { (0,0f), (50,.4f), (99,.792f), (100,.80f), (101,.81f), (110,.90f), (115,.95f), (130,.95f) })
		{
			var endurance = new CreatureTrainingRecord.Attribute { Natural = Math.Min(100,rank), Allocated = Math.Max(0,rank-100) };
			Check(Nearly(CreatureTrainingRecord.MountCapacity(endurance,100,2.5f),Math.Min(rank,100)*.005f+Math.Max(0,rank-100)*.0125f),"mount capacity rank "+rank);
			Check(Nearly(CreatureTrainingRecord.JointWearReduction(endurance,.01f,2f),expected),"joint wear rank "+rank);
		}
		var mixed = new CreatureTrainingRecord.Attribute { Natural=93, Allocated=5 };
		Check(Nearly(CreatureTrainingRecord.JointWearReduction(mixed,.01f,2f,3),.81f)
			&& Nearly(CreatureTrainingRecord.JointWearReduction(mixed,.01f,.65f,3),.65f),"joint wear preview crosses 100 and honors lower host caps");
		foreach (var (tp, expected) in new[] { (0,.25f), (1,.25625f), (10,.3125f), (40,.50f), (50,.50f) })
		{
			var discipline = new CreatureTrainingRecord.Attribute { Natural=100, Allocated=tp };
			Check(Nearly(CreatureTrainingRecord.AttributeBonus(CreatureTrainingRecord.Effective(discipline,100,2.5f),.0025f,.5f),expected),"task power TP "+tp);
		}
		var testTame = new CreatureTrainingRecord { XP = 6f };
		var vitality = new int[CreatureTrainingRecord.AttributeCount];
		vitality[(int)CreatureAttribute.Vitality] = 1;
		testTame.Attributes[(int)CreatureAttribute.Vitality].XP = 3f;
		Check(testTame.AddNaturalLevels(CreatureAttribute.Vitality, 4, 5) == 4
			&& testTame.Attributes[(int)CreatureAttribute.Vitality].XP == 3f && testTame.Points == 0 && testTame.Level == 0,
			"direct natural levels preserve partial XP and leave overall progression alone");
		Check(testTame.AddLevels(3, 2) == 3 && testTame.Level == 3 && testTame.XP == 6f && testTame.Points == 6
			&& testTame.LifetimeXP == 0f && testTame.Spend(vitality, testTame.Revision),
			"direct training levels use configured point rewards and normal revision-checked spending");
		Check(testTame.AddNaturalLevels(CreatureAttribute.Vitality, 2, 5) == 1
			&& testTame.AddNaturalLevels(CreatureAttribute.Vitality, 1, 5) == 0
			&& testTame.Attributes[(int)CreatureAttribute.Vitality].XP == 0f
			&& CreatureTrainingRecord.Decode(testTame.Encode()).Attributes[(int)CreatureAttribute.Vitality].Allocated == 1,
			"direct grants clamp at the natural cap and persist alongside allocated points");
		record.Award(new TrainingAward(20f, 100f, TrainingActivity.Combat), curve, curve, 1, 1);
		Check(record.Attributes[(int)CreatureAttribute.Strength].Natural == 1 && record.Level > 1 && record.Assists == 1,
			"capped natural training still grants overall XP and records assists");
		int startingLevel = record.Level;
		record.Award(new TrainingAward(20f, 15f, TrainingActivity.Travel), curve, curve, 1, 100, levels: false);
		Check(record.Level == startingLevel && record.LifetimeXP == 50f && record.Attributes[(int)CreatureAttribute.Agility].XP > 0f,
			"overall levels can be disabled while attributes and history continue");
		string recovered = record.Encode();
		var redeployed = CreatureTrainingRecord.Decode(recovered);
		Check(redeployed.TrainingXPSince(curve, recovered) == 0 && redeployed.XP == record.XP,
			"a recovered kit preserves fractional XP and cannot pay twice for previous training");
		redeployed.Award(new TrainingAward(20f, 15f, TrainingActivity.Travel), curve, curve, 1, 100);
		Check(redeployed.TrainingXPSince(curve, recovered) > 0 && redeployed.TrainingXPSince(curve, recovered) ==
			redeployed.TotalTrainingXP(curve) - record.TotalTrainingXP(curve), "only additional training earns Dust on redeployment");
		double paid = record.TotalTrainingXP(curve);
		Check(record.UnrecoveredXP(curve, paid) == 0 && redeployed.UnrecoveredXP(curve, paid) == redeployed.TrainingXPSince(curve, recovered)
			&& redeployed.UnrecoveredXP(curve, redeployed.TotalTrainingXP(curve)) == 0, "retaming only pays for new training after each broken bond");
		Check(GolemStatText.Comparison("HP",1.5f,1.25f,true).Contains("#A3E394>1.50× HP</color> <color=#FFD45A>(+0.25×)")
			&& GolemStatText.Comparison("wear",.8f,1f,true,true).Contains("#A3E394")
			&& GolemStatText.Comparison("resistance",0,.1f,false).Contains("(-10%)")
			&& !GolemStatText.Comparison("damage",1f,1f,true).Contains("#FFD45A"), "kit changes use signed yellow deltas independently of stat color");
		var batch = new CreatureTrainingRecord { Points = 4, Revision = 19 };
		var allocation = new int[CreatureTrainingRecord.AttributeCount];
		allocation[(int)CreatureAttribute.Vitality] = 2;
		allocation[(int)CreatureAttribute.Agility] = 1;
		Check(batch.CanSpend(allocation, 19, out int total) && total == 3 && batch.Points == 4
			&& batch.Attributes[(int)CreatureAttribute.Vitality].Allocated == 0,
			"preview validation leaves the creature and points untouched");
		allocation[(int)CreatureAttribute.Strength] = -1;
		Check(!batch.Spend(allocation, 19) && batch.Revision == 19 && batch.Points == 4,
			"negative counts reject the entire allocation");
		allocation[(int)CreatureAttribute.Strength] = int.MaxValue;
		Check(!batch.Spend(allocation, 19) && batch.Attributes[(int)CreatureAttribute.Vitality].Allocated == 0,
			"over-budget requests leave every attribute untouched");
		allocation[(int)CreatureAttribute.Strength] = 0;
		Check(batch.Spend(allocation, 19) && batch.Revision == 20 && batch.Points == 1
			&& batch.Attributes[(int)CreatureAttribute.Vitality].Allocated == 2
			&& batch.Attributes[(int)CreatureAttribute.Agility].Allocated == 1 && !batch.Spend(allocation, 19),
			"confirmation commits multiple attributes once at the specified revision");
		float preview = CreatureTrainingRecord.Effective(attr, 100, 2.5f, extraPoints: 2);
		Check(Nearly(preview, 112.5f) && attr.Allocated == 3 && Nearly(CreatureTrainingRecord.AttributeBonus(preview, 0.01f, 1.1f), 1.1f),
			"preview applies overflow and the effect cap without changing saved points");
		var capped = new CreatureTrainingRecord { Points = 5 };
		strength[(int)CreatureAttribute.Strength] = 5;
		Check(capped.Spend(strength, capped.Revision) && capped.AddNaturalLevels(CreatureAttribute.Strength, 95, 100) == 95,
			"allocated points leave the natural allowance intact");
		capped.Award(new TrainingAward(0f, 100_000f, TrainingActivity.Combat), curve, curve, 1, 100, levels: false);
		var cappedStrength = capped.Attributes[(int)CreatureAttribute.Strength];
		Check(cappedStrength.Natural == 100 && cappedStrength.Allocated == 5 && cappedStrength.XP == 0f
			&& capped.AddNaturalLevels(CreatureAttribute.Strength, 1, 100) == 0,
			"combat training reaches 100 natural Strength and leaves 5 allocated for a total of 105");
		for (int seed = 0; seed < 100; seed++)
		{
			var traits = CreatureTraits.Roll(seed, 1023, 3, "Boar", MountProfiles.For("Boar"), true);
			Check(traits.SequenceEqual(CreatureTraits.Roll(seed, 1023, 3, "Boar", MountProfiles.For("Boar"), true))
				&& !(traits.Contains(CreatureTrait.Intelligent) && traits.Contains(CreatureTrait.SlowLearner))
				&& !(traits.Contains(CreatureTrait.Hardy) && traits.Contains(CreatureTrait.Frail)),
				"personality seeds are stable and contradictory traits never roll together");
		}
		CheckMountTraits();
		CheckExpansion();
		int eligible=0;
		for(uint id=1;id<=10000;id++) if(SpeciesPerkRules.HasPerk(984321,id)) eligible++;
		Check(eligible>9400 && eligible<9600,"species perks near 95 percent");
		Check(SpeciesPerkRules.Radius(0,SpeciesPerk.StrongNose)==0 && SpeciesPerkRules.Radius(1,SpeciesPerk.StrongNose)==19 &&
			SpeciesPerkRules.Radius(10,SpeciesPerk.StrongNose)==28 && SpeciesPerkRules.Radius(10,SpeciesPerk.None)==23,"Strong Nose respects unlock and adds five metres");
		long water=SpeciesPerkRules.Refresh(0,100,true,false);
		Check(water==400 && SpeciesPerkRules.Refresh(water,110,true,false)==water,"water buff is nonstacking");
		water=SpeciesPerkRules.Refresh(water,130,false,true);
		Check(water==430 && SpeciesPerkRules.Active(water,429) && !SpeciesPerkRules.Active(water,430)
			&& SpeciesPerkRules.Refresh(water,410,true,false)==710 && !SpeciesPerkRules.Active(water,99),"five minutes after exit, refresh and clock rollback");
		var joy=SpeciesPerkRules.AddJoy(new EmotionAxes(96,2,3,4,5,6,7,8,9),SpeciesPerkRules.Joy);
		Check(joy.Happiness==100 && joy.Anger==2 && joy.Confidence==9 && Nearly(1+SpeciesPerkRules.Speed,1.03f),"Water Lover bounds");
		Check(Nearly(CreatureTrainingRules.CreditDamage(65f, 100f, 75f), 25f)
			&& CreatureTrainingRules.CreditDamage(10f, 100f, 100f) == 0f, "healing cannot create another damage budget");
		float weak = CreatureTrainingRules.EncounterXP(30f, 10f, 1f, 30f, 10f, 0.65f, 0.35f, 1f, 0.05f, 100f);
		float strong = CreatureTrainingRules.EncounterXP(300f, 40f, 1f, 30f, 10f, 0.65f, 0.35f, 1f, 0.05f, 100f);
		Check(Nearly(weak, 1f) && strong > weak * 5f, "encounter difficulty scales with health and available attack data");
		float light = CreatureTrainingRules.Share(10f, 10f, 100f, 50f, 2, 0.2f);
		float heavy = CreatureTrainingRules.Share(10f, 40f, 100f, 50f, 2, 0.2f);
		Check(Nearly(light + heavy, 5f) && heavy > light, "weighted XP shares one pool and accounts for unrelated damage");
	}

	private static void CheckExpansion()
	{
		var before=CreatureTraits.MountTraits;
		CreatureTraits.MountTraits=_=>true;
		var allowed=CreatureTraits.ParseIds(CreatureTraits.DefaultIds);
		const TraitBody ground=TraitBody.Expansion|TraitBody.Ride|TraitBody.Jump|TraitBody.Momentum|TraitBody.Steps|TraitBody.Cargo;
		const TraitBody tame=ground|TraitBody.Tame|TraitBody.Fall|TraitBody.Fed|TraitBody.Swim|TraitBody.Drown;
		foreach (string flyer in new[]{"Hatchling","Seeker"})
		for (int slots=1;slots<=3;slots++)
		{
			var body=(tame&~TraitBody.Fall)|TraitBody.Flight|(flyer=="Hatchling"?TraitBody.Drake:0);
			var profile=MountProfiles.For(flyer);
			int wind=0,sky=0;
			for(int n=0;n<100000;n++)
			{
				var rolls=CreatureTraits.Roll(unchecked(n*486187739),1023,slots,flyer,profile,true,body:body,allowed:allowed);
				bool a=rolls.Contains(CreatureTrait.Windrider), b=rolls.Contains(CreatureTrait.Skyhunter);
				Check(!(a&&b) && rolls.Length==slots,"exclusive flight roll");
				if(a) wind++;
				if(b) sky++;
			}
			Console.WriteLine($"{flyer} {slots}: {wind} Windrider, {sky} Skyhunter");
			Check(Math.Abs(wind-3000)<200 && Math.Abs(sky-2000)<200,"flight gate");
			var inheritedWing=new[]{CreatureTrait.Skyhunter};
			var flightRecord=new CreatureTrainingRecord { Traits=inheritedWing,TraitRanks=new byte[]{1} };
			Check(CreatureTrainingRecord.Decode(flightRecord.Encode()).Traits.Single()==CreatureTrait.Skyhunter &&
				!CreatureTraits.Live(CreatureTraits.Find(CreatureTrait.Skyhunter),1,tame).Any(),"flight persistence and dormancy");
			Check(CreatureTraits.Roll(3,1023,0,flyer,profile,true,inheritedWing,1,body:body,allowed:allowed).Length==0 &&
				!CreatureTraits.Roll(3,1023,1,flyer,profile,true,inheritedWing,1,body:tame,allowed:allowed).Contains(CreatureTrait.Skyhunter),"zero slot and ground inheritance");
			Check(CreatureTraits.Roll(1,1023,1,flyer,profile,true,inheritedWing,1,body:body,allowed:allowed).Single()==CreatureTrait.Skyhunter &&
				CreatureTraits.Reroll(0,flyer,profile,false,false,inheritedWing,-1,new Random(3),0,body,1UL<<40)==null,"flight inheritance and conflict");
			var hollow=CreatureTraits.Live(CreatureTraits.Find(CreatureTrait.HollowBoned),1,body).ToDictionary(x=>x.Item1,x=>x.Item2);
			Check(hollow[TraitEffect.Fragility]==.08f && hollow[TraitEffect.Knockback]==.20f && !hollow.ContainsKey(TraitEffect.Landing) && hollow[TraitEffect.AirClimb]==.06f,"flight without landing support");
		}
		var seen=new HashSet<CreatureTrait>();
		int inherited=0,coincidence=0,trials=0;
		foreach(string name in new[]{"Neck","Wolf","Deer","Lox","Troll","Seeker","Draugr","Summon","KC_Construct_Neck","KC_Construct_Troll","KC_Construct_Seeker"})
		{
			bool summon=name=="Summon", construct=name.StartsWith("KC_");
			var body=construct?ground|(name.EndsWith("Seeker")?0:TraitBody.Wear)|TraitBody.Construct:
				summon || name=="Seeker"?TraitBody.Expansion:name=="Lox"?tame&~TraitBody.Cargo:tame;
			int mask=summon?255:1023;
			var profile=MountProfiles.For(name);
			var pool=CreatureTraits.Pool(mask,name,profile,!summon,true,body,allowed);
			var counts=new int[4]; var ranks=new int[4];
			int total=0,added=0;
			var seeds=new Random(72511);
			for(int draw=0;draw<10000;draw++)
			{
				int seed=seeds.Next();
				int n=new Random(seed).Next(100);
				int count=summon?(n<50?0:n<90?1:n<99?2:3):(n<30?0:n<80?1:n<98?2:3);
				int key=unchecked(seed*16777619);
				var ids=CreatureTraits.Roll(key,mask,count,name,profile,!summon,body:body,allowed:allowed);
				Check(ids.Length==count,"trait count");
				counts[count]++;
				var random=new Random(unchecked(seed*486187739));
				for(int i=0;i<count;i++)
				{
					var def=CreatureTraits.Find(ids[i]);
					var rank=CreatureTraits.RollRank(ids[i],random,0);
					if(def.Ranked) ranks[rank]++;
					total++;
					if(def.Needs!=0)
					{
						added++; seen.Add(def.Id);
						Check(!summon && CreatureTraits.Live(def,rank,body).Any() && construct==((def.Needs&TraitBody.Construct)!=0),"effective on origin");
					}
					for(int j=0;j<i;j++) Check(ids[j]<ids[i] && !CreatureTraits.Conflict(ids[i],ids[j]) &&
						!CreatureTraits.Conflict(ids[j],ids[i]) && (def.Group==0 || def.Group!=CreatureTraits.Find(ids[j]).Group),"sorted and compatible");
				}
				if(name=="Wolf" && count>0)
				{
					trials++;
					var parent=new[]{CreatureTrait.PackBred};
					var child=CreatureTraits.Roll(key,mask,count,name,profile,true,parent,.15f,body:body,allowed:allowed);
					if(new Random(key).NextDouble()<.15f) { inherited++; Check(child.Contains(parent[0]),"parent priority"); }
					else if(child.Contains(parent[0])) coincidence++;
				}
			}
			Console.WriteLine($"P1 {name} counts {string.Join("/",counts)} ranks {string.Join("/",ranks.Skip(1))} new {added}/{total} weights "+
				string.Join(",",pool.Select(t=>$"{(int)t.Id}={t.Weight(name)}")));
		}
		Console.WriteLine($"P1 parent opportunities {inherited}/{trials}, incidental {coincidence}");
		Check(seen.Count==11 && inherited>.14*trials && inherited<.16*trials,"all new rolls and inheritance");
		var wolf=MountProfiles.For("Wolf");
		var old=new[]{CreatureTrait.HeavyFooted};
		TraitDefinition Pick(int i)=>CreatureTraits.Reroll(0,"Wolf",wolf,false,false,old,i,new Random(4),0,tame,1UL<<23);
		Check(Pick(0)?.Id==CreatureTrait.PackBred && Pick(-1)==null,"reroll releases only replaced slot");
		Check(CreatureTraits.Pool(0,"Wolf",wolf,false,false,TraitBody.Expansion|TraitBody.Tame,allowed).Count==0,"missing mechanics");
		var rec=new CreatureTrainingRecord { Traits=new[]{CreatureTrait.PackBred,CreatureTrait.DampedJoints,(CreatureTrait)700},TraitRanks=new byte[]{3,2,1} };
		var saved=CreatureTrainingRecord.Decode(rec.Encode());
		Check(saved.Traits.SequenceEqual(rec.Traits) && saved.TraitRank(0)==3 && saved.TraitRank(1)==2 &&
			CreatureTraits.DecodeCandidates(CreatureTraits.EncodeCandidates(rec.Traits)).SequenceEqual(rec.Traits),"new ranks and unknown ids");
		var values=new float[(int)TraitEffect.Count];
		foreach(var id in new[]{CreatureTrait.PackBred,CreatureTrait.Powerful,CreatureTrait.SoftLanding})
			CreatureTraits.Accumulate(values,CreatureTraits.Find(id),3,tame);
		Check(Nearly(values[(int)TraitEffect.Carry],1.30f*1.06f-1) && Nearly(values[(int)TraitEffect.Landing],-.35f),"direct factors once");
		CreatureTraits.MountTraits=before;
	}

	private static void CheckMountTraits()
	{
		Check(Nearly(MountProfile.NativeSwim(2f,.2f,0f),2.4f) && Nearly(MountProfile.NativeSwim(.5f,.25f,0f),.625f)
			&& Nearly(MountProfile.NativeSwim(0f,.2f,.12f),1.32f) && MountProfile.NativeSwim(0f,.25f,0f)==0f,
			"Agility scales native swimming and preserves the Amphibious minimum without enabling swimming");
		var neck = MountProfiles.For("Neck");
		var boar = MountProfiles.For("Boar");
		var wolf = MountProfiles.For("Wolf");
		Check(neck.Height(0.60f, 100f, 0.08f) == 0f && neck.SwimSpeed > boar.SwimSpeed
			&& MountProfiles.For("Deer").JumpHeight > wolf.JumpHeight && wolf.JumpHeight > boar.JumpHeight
			&& MountProfiles.For("Skeleton").JumpHeight == 0f, "creature profiles preserve jump and swim roles");
		Check(Nearly(boar.Height(0f, 100f, 0.08f), boar.JumpHeight * 1.08f)
			&& Nearly(boar.Swimming(0.25f - 0.15f), boar.SwimSpeed * 1.10f), "bond, training and traits use fractional bonuses");
		Check(MountProfiles.TryParse("Boar=0.9,1.5;Neck=0,4", out var profiles)
			&& Nearly(MountProfiles.For("BOAR", profiles).JumpHeight, 0.9f) && MountProfiles.For("Neck", profiles).Aquatic
			&& Nearly(MountProfiles.For("Boar", profiles).JumpSpeed, boar.JumpSpeed)
			&& !MountProfiles.TryParse("Boar=0.5,2;boar=1,3", out _) && !MountProfiles.TryParse("Wolf=NaN,3", out _),
			"custom profiles validate numbers and duplicate IDs");
		var ulv = MountProfiles.For("Ulv");
		var asksvin = MountProfiles.For("Asksvin");
		var tick = MountProfiles.For("Tick");
		var growth = MountProfiles.For("BlobTar");
		Check(ulv.JumpSpeed > wolf.JumpSpeed && ulv.JumpReach > wolf.JumpReach
			&& asksvin.JumpSpeed > ulv.JumpSpeed && asksvin.JumpHeight < ulv.JumpHeight
			&& tick.JumpHeight > asksvin.JumpHeight && tick.JumpReach < ulv.JumpReach
			&& growth.JumpHeight > MountProfiles.For("Deer").JumpHeight && growth.JumpSpeed < tick.JumpSpeed
			&& MountProfiles.For("BlobFrost").JumpHeight == growth.JumpHeight, "creature jumps have distinct height, speed and reach");
		Check(MountProfiles.TryParse("Ulv=1.5,1.2,7.5,5", out var tuned)
			&& Nearly(MountProfiles.For("Ulv", tuned).ForwardLimit(0f, 0.02f), 7.5f)
			&& Nearly(MountProfiles.For("Ulv", tuned).ForwardLimit(4.95f, 0.02f), 2.5f)
			&& MountProfiles.For("Ulv", tuned).ForwardLimit(5f, 0.02f) == 0f
			&& !MountProfiles.TryParse("Tick=1,0,3", out _), "forward speed is limited separately from reach");
		Check(AbilityProgression.ConditioningCooldown(1) == 1800 && AbilityProgression.ConditioningCooldown(2) == 1785
			&& AbilityProgression.ConditioningDuration(2) == 630L && Nearly(AbilityProgression.ConditioningBonus(2), .06f)
			&& Nearly(AbilityProgression.ConditioningBonus(3), .06f) && Nearly(AbilityProgression.ConditioningBonus(9), .09f)
			&& Nearly(AbilityProgression.ConditioningBonus(10), .10f) && Nearly(AbilityProgression.ConditioningBonus(20), .10f)
			&& AbilityProgression.ConditioningDuration(10)==870L,
			"Conditioning rank one and first upgrade");
		Check(Nearly(AbilityProgression.CrippleMovementSlow(1, 1f), .4f) && Nearly(AbilityProgression.CrippleMovementSlow(2, 1.1f), .451f)
			&& Nearly(AbilityProgression.CrippleMovementSlow(int.MaxValue, 1.2f), 1f) && AbilityProgression.CrippleCooldown(2) == 225 && AbilityProgression.CrippleDuration(2) == 8L
			&& AbilityProgression.BloodScentCooldown(2) == 290 && AbilityProgression.BloodScentDuration(2) == 35L
			&& Nearly(AbilityProgression.BloodScentBonus(2), .21f), "Hunting ability rank scaling");
		Check(AbilityProgression.CrippleCooldown(int.MaxValue) == 60 && AbilityProgression.BloodScentCooldown(int.MaxValue) == 60
			&& AbilityProgression.ConditioningCooldown(int.MaxValue) == 60 && AbilityProgression.HuntCooldown(60, 60, 1f) == 60
			&& AbilityProgression.HuntCooldown(240, 60, 1f) == 228 && AbilityProgression.HuntCooldown(40, 1, 1f) == 38, "Huntmaster and cooldown floors");
		Check(Nearly(AbilityProgression.HaulWeight(1, 0f), 300f) && Nearly(AbilityProgression.HaulWeight(2, 0f), 350f)
			&& Nearly(AbilityProgression.HaulWeight(2, 1f), 420f), "Haul weight and Industrialist capacity");
		Check(AbilityProgression.RallyCooldown(1) == 300 && AbilityProgression.RallyCooldown(2) == 295
			&& AbilityProgression.RallyCooldown(48) == 65 && AbilityProgression.RallyCooldown(49) == 60 && AbilityProgression.RallyCooldown(int.MaxValue) == 60
			&& AbilityProgression.RallyDuration(1) == 60 && AbilityProgression.RallyDuration(2) == 65
			&& Nearly(AbilityProgression.RallyResistance(1, true), .225f) && Nearly(AbilityProgression.RallyResistance(2, true), .24f) && Nearly(AbilityProgression.RallyRadius(2), 10.5f)
			&& Nearly(AbilityProgression.RallyResistance(2), .16f) && Nearly(AbilityProgression.RallyRecovery(2), .27f)
			&& Nearly(AbilityProgression.RallyDiscipline(2), .21f), "Rally scaling and cooldown floor");
		var mountedCycle = RepairProgress.Start(500f);
		float mountedTotal = 0f;
		for (int repairSecond = 1; repairSecond <= 30; repairSecond++)
		{
			mountedCycle = mountedCycle.Advance(1f, 250f - mountedTotal, out float gain);
			mountedTotal += gain;
			if (repairSecond == 10 || repairSecond == 20)
				mountedCycle = RepairProgress.Restore(mountedCycle.Seconds, mountedCycle.RemainingHealth, mountedCycle.Cooldown, 500f);
			Check(gain > 0f && Nearly(mountedTotal, 40f * repairSecond / 30f), "Repair ticks preserve budget across control changes");
		}
		Check(!mountedCycle.Busy && Nearly(mountedTotal, 40f), "One mounted repair pays exactly one budget");
		Check(Nearly(RepairProgress.Start(500f, rank: 2).RemainingHealth, 45f)
			&& Nearly(RepairProgress.Start(500f, rank: 23).RemainingHealth, 150f)
			&& Nearly(RepairProgress.Restore(15f, 150f, 15f, 500f, rank: 99).RemainingHealth, 75f), "Repair gains one percent per rank and caps at 30% through reload");
		Check(Nearly(RepairProgress.Start(500f, 1.1f).RemainingHealth, 44f)
			&& Nearly(RepairProgress.Restore(15f, 22f, 15f, 500f, 1.1f).RemainingHealth, 22f), "Quartermaster repair survives a save with a single 10% bonus");
		var rankedRolls = new Random(77);
		int high = 0, highest = 0;
		for (int i = 0; i < 100000; i++)
		{
			byte rank = CreatureTraits.RollRank(CreatureTrait.MountainClimber, rankedRolls, 1f);
			if (rank >= 2) high++;
			if (rank == 3) highest++;
		}
		Check(Math.Abs(high - 22000) < 500 && Math.Abs(highest - 3300) < 200, "Trainer increases upper-tier probabilities relatively");
		int positive = 0;
		for (int seed = 0; seed < 10000; seed++)
			if (CreatureTraits.Roll(seed, (1 << (int)CreatureTrait.Powerful) | (1 << (int)CreatureTrait.Frail), 1,
				"Wolf", wolf, false, amphibious: false, trainer: 1f)[0] == CreatureTrait.Powerful) positive++;
		Check(Math.Abs(positive - 5500) < 80, "Trainer changes a 50% positive trait chance to 55%");
		var parent = new[] { CreatureTrait.SpringLegged, CreatureTrait.WebFooted };
		Check(CreatureTraits.DecodeCandidates(CreatureTraits.EncodeCandidates(parent.Reverse())).SequenceEqual(parent),
			"parent candidates use a stable ordering for egg and birth metadata");
		var forced = CreatureTraits.Roll(17, 1023, 3, "Wolf", wolf, true, parent, 1f);
		Check(forced.Contains(CreatureTrait.SpringLegged) && !forced.Contains(CreatureTrait.WebFooted)
			&& !forced.Contains(CreatureTrait.HeavyFooted) && !forced.Contains(CreatureTrait.Daredevil),
			"inheritance respects species and excludes conflicting jump traits");
		var web = CreatureTraits.Find(CreatureTrait.WebFooted);
		Check(web.Fits(neck, "Neck") && !web.Fits(MountProfiles.For("Seal"), "Seal"), "trait eligibility supports exact prefab restrictions");
		Check(CreatureTraits.Roll(42, 1023, 0, "Neck", neck, true, parent, 1f).Length == 0
			&& CreatureTraits.Roll(42, 1023, 1, "Wolf", wolf, true, parent, 0f)
				.SequenceEqual(CreatureTraits.Roll(42, 1023, 1, "Wolf", wolf, true)),
			"parental traits give no extra slots and can be disabled");
		int baseline = 0, inherited = 0;
		for (int seed = 0; seed < 1200; seed++)
		{
			if (CreatureTraits.Roll(seed, 1023, 1, "Wolf", wolf, true).Contains(CreatureTrait.SpringLegged)) baseline++;
			if (CreatureTraits.Roll(seed, 1023, 1, "Wolf", wolf, true, parent, 0.15f).Contains(CreatureTrait.SpringLegged)) inherited++;
		}
		Check(inherited > baseline + 90 && inherited < 400, "rare inheritance increases the parent's odds while most single rolls stay different");
	}

	private static void CheckTacticalOrders()
	{
		Check(Nearly(Rules.TacticalRange(25, 50, 100, 125, 0, 0), 25)
			&& Nearly(Rules.TacticalRange(25, 50, 100, 125, 100, 0), 75)
			&& Nearly(Rules.TacticalRange(25, 50, 100, 125, 150, 0), 100)
			&& Nearly(Rules.TacticalRange(25, 50, 100, 125, -20, 0), 25)
			&& Nearly(Rules.TacticalRange(25, 50, 100, 125, 500, 5), 125), "Leadership and creature range caps");
		Check(Nearly(Rules.LeadershipRadius(15, 0, 0.25f, 0), 15)
			&& Nearly(Rules.LeadershipRadius(15, 0, 0.25f, 100), 40)
			&& Nearly(Rules.LeadershipRadius(15, 0, 0.25f, 200), 65)
			&& Nearly(Rules.LeadershipRadius(60, 20, 0.5f, -100), 60)
			&& Nearly(Rules.LeadershipRadius(60, 20, 0.5f, 20), 60)
			&& Nearly(Rules.LeadershipRadius(60, 20, 0.5f, 200), 150)
			&& Nearly(Rules.LeadershipRadius(60, 0, 0f, 200), 60), "independent command and travel scaling extend past 100");
		var state = new CompanionState { Owner = 1, Controller = 1, Revision = 1 };
		Check(Rules.CanGiveTacticalOrder(1, state, 0) && !Rules.CanGiveTacticalOrder(2, state, 0), "a current follower accepts only its controller");
		state.Controller = 0;
		Check(Rules.SharedMountSlot(42,42,42) && !Rules.SharedMountSlot(0,42,42)
			&& !Rules.SharedMountSlot(42,0,42) && !Rules.SharedMountSlot(42,42,0)
			&& !Rules.SharedMountSlot(17,42,42) && !Rules.SharedMountSlot(0,0,0),
			"guest riding requires a current grant and an active owner slot");
		Check(Rules.CanStopSharedRide(42,42,42,42,17) && !Rules.CanStopSharedRide(42,42,42,42,42)
			&& !Rules.CanStopSharedRide(17,42,42,42,17) && !Rules.CanStopSharedRide(42,42,42,0,17),"only the owner can stop following during a guest ride");
		Check(!Rules.ChargeRider(17,42,17) && Rules.ChargeRider(17,0,17) && !Rules.ChargeRider(42,0,17)
			&& !Rules.ChargeRider(17,0,0) && !Rules.ChargeRider(17,17,17),"guest costs move once on stop and disappear on dismount");
		Check(Rules.ConfirmedRide(true,true,7,7), "confirmed rider can release Hold regardless of handler");
		Check(!Rules.ConfirmedRide(false,true,7,7) && !Rules.ConfirmedRide(true,false,7,7)
			&& !Rules.ConfirmedRide(true,true,7,8) && !Rules.ConfirmedRide(true,true,0,0),
			"reservations, pending ownership, other riders and empty seats cannot release Hold");
		var borrowedDrake = new CompanionState { Owner = 1, Borrower = 2, Summon = 1 };
		Check(borrowedDrake.CanOrderLoan(2) && !borrowedDrake.CanOrderLoan(1) && !borrowedDrake.CanOrderLoan(3), "parked loan permits only borrower");
		borrowedDrake.Controller = 2;
		Check(borrowedDrake.CanOrderLoan(2) && Rules.CanGiveTacticalOrder(2, borrowedDrake, 0), "borrowed summon accepts orders");
		borrowedDrake.OwnerName = "Caster";
		borrowedDrake.BorrowerName = "Handler";
		Check(borrowedDrake.CanOrderLoan(2) && !borrowedDrake.CanOrderLoan(1), "original caster does not control a loaned follower");
		borrowedDrake.Lost = true;
		Check(!borrowedDrake.CanOrderLoan(2), "lost loan cannot be commanded");
		borrowedDrake.Lost = false;
		borrowedDrake.Controller = 3;
		Check(!borrowedDrake.CanOrderLoan(2), "another controller blocks borrower");
		borrowedDrake.Controller = 0;
		borrowedDrake.AwaitingSlot = true;
		Check(!borrowedDrake.CanOrderLoan(2), "pending loan blocked");
		borrowedDrake.AwaitingSlot = false;
		borrowedDrake.Borrower = 0;
		Check(!borrowedDrake.CanOrderLoan(2) && !borrowedDrake.CanOrderLoan(0), "returned loan revokes access");
		Check(Rules.HoverCorrection(0f, 10f) == 0 && Rules.HoverCorrection(0.1f, 10f) == 0 &&
			Rules.HoverCorrection(1f, 0f) == 0, "held flyer stops at the saved post");
		Check(Nearly(Rules.HoverCorrection(0.25f, 10f), 0.05f) && Nearly(Rules.HoverCorrection(1.9f, 10f), 0.2f)
			&& Rules.HoverCorrection(2f, 1f) == 1f, "held flyers correct drift without full-speed overshoot");
		Check(Rules.ParkedByOwner(1,1,0,0) && !Rules.ParkedByOwner(2,1,0,0)
			&& !Rules.ParkedByOwner(1,1,2,0) && !Rules.ParkedByOwner(1,1,0,2)
			&& !Rules.ParkedByOwner(0,0,0,0),"only the owner retains Hold on an idle claimed companion outside a loan");
		Check(Rules.CanGiveTacticalOrder(1, state, 1) && !Rules.CanGiveTacticalOrder(1, state, 0), "Hold retains eligibility while unassigned animals stay out");
		state.Borrower = 2;
		Check(!Rules.CanGiveTacticalOrder(1, state, 1) && Rules.CanGiveTacticalOrder(2, state, 2), "loan rules apply to stationed followers");
		Check(TamedStatRules.NativeMaximum(85f, 85f, -15f) == 100f, "signed personality HP never compounds");
	}
	private static void CheckStatPreviewText()
	{
		var display = new System.Text.StringBuilder("Progression");
		StatPreviewText.AppendBonus(display, "Trust bonus", default);
		Check(display.ToString() == "Progression", "omit zero stat bonus rows");
		StatPreviewText.AppendBonus(display, "Trust bonus", new StatBonus(0.5f, 0.25f));
		Check(display.ToString() == "Progression\nTrust bonus  +50% HP · +25% attack", "label each displayed bonus by stat");
		StatPreviewText.AppendBonus(display, "Bond bonus", new StatBonus(0f, 0.00005f));
		Check(display.ToString().EndsWith("\nBond bonus  <0.01% attack", StringComparison.Ordinal), "small positive bonuses remain visible");
	}
	private static void CheckTamedProgression()
	{
		var profile = TamedStatProfile.Default;
		var baseBonus = TamedStatRules.Calculate(profile, 0f, 0f, 0f);
		Check(Nearly(baseBonus.Health, 0.5f) && Nearly(baseBonus.Damage, 0.2f), "base natural tame bonuses");
		var maximum = TamedStatRules.Calculate(profile, 100f, 100f, 100f);
		Check(Nearly(maximum.Health, 1.5f) && Nearly(maximum.Damage, 0.7f), "default maximum skill and loyalty bonuses");
		var fullyBonded = TamedStatRules.Calculate(profile, 100f, 100f, 100f, 100f);
		Check(Nearly(fullyBonded.Health, 2f) && Nearly(fullyBonded.Damage, 0.95f)
			&& Nearly(fullyBonded.Bond.Movement, 0.10f) && Nearly(fullyBonded.Bond.AttackSpeed, 0.05f), "full trust and bond balance");
		var summon = TamedStatRules.Calculate(profile, 100f, 100f, 80f, 80f, socialOnly: true);
		Check(Nearly(summon.Trust.Health, summon.Bond.Health) && Nearly(summon.Trust.Damage, summon.Bond.Damage)
			&& Nearly(summon.Health, 0.8f) && Nearly(summon.Damage, 0.4f), "summons get equal relationship bonuses and zero natural tame bonuses");
		var summonDefault = TamedStatRules.Calculate(profile, 100f, 100f, 80f, 80f, socialOnly: true, trustEnabled: false);
		Check(summonDefault.Trust.Health == 0f && Nearly(summonDefault.Health, 0.4f) && Nearly(summonDefault.Bond.Movement, 0.08f),
			"summon defaults suppress Trust while retaining Bond stats");
		var traitEffects = CreatureTraits.Find(CreatureTrait.Hardy).Effects.Concat(CreatureTraits.Find(CreatureTrait.Swift).Effects);
		var hardyAndSwift = new StatBonus(traitEffects.Where(effect => effect.Effect == TraitEffect.Health).Sum(effect => effect.Fraction),
			0f, traitEffects.Where(effect => effect.Effect == TraitEffect.Movement).Sum(effect => effect.Fraction));
		var traitTotal = TamedStatRules.Combine(default, default, hardyAndSwift);
		Check(Nearly(traitTotal.Health, 0.05f) && Nearly(traitTotal.Movement, 0.05f), "Hardy and Swift net to +5% for both stats");
		foreach (float providerMaximum in new[] { 200f, 220f, 264f })
		{
			float basis = TamedStatRules.HealthBonusBase(100f, providerMaximum, 0.25f, summon: true);
			float extra = TamedStatRules.ExtraHealth(providerMaximum, basis, traitTotal.Health);
			float finalMaximum = providerMaximum + extra;
			Check(Nearly(finalMaximum, providerMaximum * 1.05f) &&
				Nearly(TamedStatRules.NativeMaximum(finalMaximum, finalMaximum, extra), providerMaximum) &&
				Nearly(TamedStatRules.AppliedHealth(finalMaximum, finalMaximum, extra), extra)
				&& TamedStatRules.AppliedHealth(providerMaximum, finalMaximum, extra) == 0f,
				"traited same-star summons have more max HP on each identical provider baseline, with no stale applied HP after a reset");
		}
		Check(TamedStatRules.ZephyrFeedback(190f, 200f, 200f, 190f), "provider feedback is recognized even when it reduces current maximum");
		var customSpeed = profile;
		customSpeed.Domestication.Movement = 0.12f;
		customSpeed.Taming.Maximum.AttackSpeed = 0.16f;
		customSpeed.Loyalty.Movement = 0.08f;
		var speeds = TamedStatRules.Combine(TamedStatRules.Calculate(customSpeed, 50f, 0f, 50f, 50f),
			new StatBonus(0f, 0f, 0.22f, 0.01f), hardyAndSwift);
		Check(Nearly(speeds.Movement, 0.48f) && Nearly(speeds.AttackSpeed, 0.115f),
			"configured movement and attack speed stack with capped attributes and signed traits");
		Check(Nearly(TamedStatRules.ExtraDamage(10f * 1.5f, 2f, 0.25f, 0.2f), 3.75f),
			"damage bonus uses the attack-adjusted input and the configured star blend");
		var trustOnly = TamedStatRules.Calculate(profile, 0f, 0f, 80f, 80f, bondEnabled: false);
		Check(trustOnly.Bond.Health == 0f && trustOnly.Bond.Damage == 0f && trustOnly.Bond.Movement == 0f
			&& trustOnly.Bond.AttackSpeed == 0f && Nearly(trustOnly.Trust.Health, 0.4f), "Bond toggle also suppresses speed");
		var domesticationOnly = TamedStatRules.Calculate(profile, 0f, 0f, 80f, 80f, trustEnabled: false, bondEnabled: false);
		Check(Nearly(domesticationOnly.Health, 0.5f) && Nearly(domesticationOnly.Damage, 0.2f), "both tame toggles preserve domestication");
		var negative = TamedStatRules.Calculate(profile, -20f, -10f, 0f);
		Check(Nearly(negative.Health, baseBonus.Health) && Nearly(negative.Damage, baseBonus.Damage), "negative skill adds no penalty");
		var partial = TamedStatRules.Calculate(profile, 50f, 10f, 80f);
		Check(Nearly(partial.Health, 1.15f) && Nearly(partial.Damage, 0.525f), "Taming and loyalty contributions are linear");
		Check(Nearly(profile.StarScalingBlend, 0.25f), "default 25 percent star blend");
		foreach (var pair in new[] { (0f, 550f), (0.25f, 600f), (0.5f, 650f), (1f, 750f) })
			Check(Nearly(500f + TamedStatRules.BlendedBaseline(100f, 500f, pair.Item1) * baseBonus.Health, pair.Item2),
				"star blend yields expected HP at " + pair.Item1);
		Check(Nearly(40f + TamedStatRules.BlendedBaseline(10f, 40f, 0.25f) * baseBonus.Damage, 43.5f),
			"attack blend uses the attack's scaled damage as its upper base");
		Check(TamedStatRules.NativeMaximum(650f, 650f, 150f) == 500f && TamedStatRules.NativeMaximum(700f, 650f, 150f) == 700f,
			"reapplication removes only the recorded contribution");
		const float bruteNative = 1050f, bruteApplied = 1534.0693f, bruteBonus = 484.0693f;
		float bruteLive = bruteNative;
		for (int owner = 0; owner < 5; owner++)
		{
			float baseline = TamedStatRules.NativeMaximum(bruteLive, bruteApplied, bruteBonus);
			Check(TamedStatRules.SameMaximum(baseline, bruteNative), "Brute provider baseline survives fallback and ownership changes");
			bruteLive = baseline + bruteBonus;
			Check(TamedStatRules.SameMaximum(bruteLive, bruteApplied), "restoring the saved Brute bonus does not compound it");
		}
		const float boarAHealth = 75792373514240f, boarALastApplied = 68902155452416f;
		const float boarBHealth = 46603536695296f, boarBLastApplied = 42366849253376f;
		Check(TamedStatRules.ZephyrFeedback(boarAHealth, boarALastApplied, boarALastApplied, boarAHealth)
			&& TamedStatRules.ZephyrFeedback(boarBHealth, boarBLastApplied, boarBLastApplied, boarBHealth),
			"both recorded runaway boars match the Zephyrfit feedback signature");
		Check(!TamedStatRules.ZephyrFeedback(52.67f, 52.67f, 52.67f, 52.67f)
			&& !TamedStatRules.ZephyrFeedback(110f, 100f, 80f, 110f), "stable pools and independent external scaling are not marked for repair");
		Check(TamedStatRules.UnscaledZephyrMaximum(2, 10f, 11f, 10f, 11f, 1.1f)
			&& TamedStatRules.UnscaledZephyrMaximum(2, 10f, 10f, 10f, 10f, 1f),
			"one-star boars can retain a zero-star Zephyrfit maximum for either sex");
		Check(!TamedStatRules.UnscaledZephyrMaximum(1, 10f, 11f, 10f, 11f, 1.1f)
			&& !TamedStatRules.UnscaledZephyrMaximum(2, 10f, 22f, 20f, 22f, 1.1f)
			&& !TamedStatRules.UnscaledZephyrMaximum(2, 10f, 30f, 10f, 11f, 1.1f)
			&& !TamedStatRules.UnscaledZephyrMaximum(2, 10f, 11f, 10f, 12f, 1.1f),
			"zero-star boars, scaled pools and independent external overrides are not treated as stale");
		Check(Nearly(20f + TamedStatRules.BlendedBaseline(10f, 20f, 0.25f) * baseBonus.Health, 26.25f)
			&& Nearly(22f + TamedStatRules.BlendedBaseline(10f, 22f, 0.25f) * baseBonus.Health, 28.5f),
			"follow-up Kratyr bonuses use the full one-star pool plus any Zephyrfit factor");
		var traitSummary = new System.Text.StringBuilder();
		StatPreviewText.AppendBonus(traitSummary, "Frail", new StatBonus(-0.15f, 0f));
		Check(traitSummary.ToString().Contains("−15% HP"), "the Combat page shows negative health contributions");
		Check(TamedStatRules.RunawayMaximum(boarAHealth, 60f) && TamedStatRules.RunawayMaximum(float.PositiveInfinity, 60f)
			&& !TamedStatRules.RunawayMaximum(66f, 60f), "unsafe native maxima cannot seed the progression calculation");
		float nativeMax = 66f, krBonus = 14f, totalMax = nativeMax + krBonus;
		for (int i = 0; i < 200; i++)
		{
			float visibleToZephyrfit = TamedStatRules.NativeMaximum(totalMax, totalMax, krBonus);
			float decodedFirstLayer = TamedStatRules.SameMaximum(visibleToZephyrfit, nativeMax) ? 60f : visibleToZephyrfit;
			float reappliedZephyrfit = decodedFirstLayer * 1.1f;
			totalMax = reappliedZephyrfit + krBonus;
		}
		Check(Nearly(totalMax, 80f), "compound modifiers remain stable across repeated refreshes");
		float bjorn = 500f * (1f + 11 * .5f);
		float colossal = TamedStatRules.StarPool(bjorn, 1.15f, 0f);
		Check(Nearly(colossal, 3737.5f) && Nearly(TamedStatRules.StarPool(bjorn, 1.15f, 40f), 3777.5f),
			"11-star Bjorn keeps Colossal and flat health once");
		Check(Nearly(TamedStatRules.StarPool(5f * (1f + 12 * 1f), 1f, 0f), 65f)
			&& Nearly(TamedStatRules.StarPool(bjorn, 1f, 0f), 3250f), "Neck and ordinary wild species preserve provider rates");
		float trained = colossal + TamedStatRules.ExtraHealth(colossal, TamedStatRules.HealthBonusBase(500f, colossal, .25f, false), .4f);
		Check(Nearly(trained, 4261.25f) && Nearly(TamedStatRules.HealthFraction(3000, 6000) * trained, 2130.625f)
			&& Nearly(TamedStatRules.NativeMaximum(trained, trained, trained - colossal), colossal), "tame recalculation preserves injury and strips old bonus");
		Check(TamedStatRules.StarPool(float.NaN, 1, 0) == 0 && TamedStatRules.StarPool(100, -1, 0) == 0, "reject invalid pools");
		Check(Nearly(TamedStatRules.RecoveredHealthFraction(boarAHealth * 0.4f, boarAHealth, 80f), 0.4f) &&
			TamedStatRules.RecoveredHealthFraction(float.PositiveInfinity, float.PositiveInfinity, 80f) == 1f &&
			TamedStatRules.RecoveredHealthFraction(0f, float.PositiveInfinity, 80f) == 0f,
			"recovery preserves injuries and does not resurrect creatures");
		float fullWolf = TamedStatRules.HealthAfterSetup(570.82f, 570.82f, 570.82f, 800f);
		float injuredWolf = TamedStatRules.HealthAfterSetup(649.41f, 656f, 649.41f, 880f);
		Check(Nearly(fullWolf, 800f) && Nearly(TamedStatRules.HealthFraction(injuredWolf, 880f) * 656f, 649.41f),
			"portal setup preserves full and injured wolves through intermediate vanilla caps");
		float idleHp = 3500f;
		for (int i = 0; i < 20; i++)
			idleHp = TamedStatRules.HealthAfterSetup(idleHp, 4300f, idleHp, 6000f) / 6000f * 4300f;
		Check(Nearly(idleHp, 3500f), "repeated idle bear reloads preserve missing HP");
		Check(Nearly(TamedStatRules.HealthAfterSetup(90, 100, 50, 50), 45)
			&& TamedStatRules.HealthAfterSetup(90, 100, 70, 150) == 70
			&& TamedStatRules.HealthAfterSetup(90, 100, 95, 150) == 95
			&& TamedStatRules.HealthAfterSetup(90, 100, 0, 150) == 0,
			"handle cap clamp without undoing damage, healing or death");
		Check(Nearly(TamedStatRules.HealthFraction(260f, 650f), 0.4f) && TamedStatRules.HealthFraction(0f, 650f) == 0f,
			"health percentage is preserved and dead health remains zero");
		profile.Enabled = false;
		var disabled = TamedStatRules.Calculate(profile, 100f, 100f, 100f);
		Check(disabled.Health == 0f && disabled.Damage == 0f, "disabled profiles contribute no stats");
	}
	private static void CheckPayouts()
	{
		var guest = new DeathPayout("1:42","Drake",42,19,false,88);
		var owner = new DeathPayout("1:42","Drake",42,69,false,88);
		var adjusted = DeathPayout.Read(guest.Adjusted(51).Encode())[0];
		Check(adjusted.Amount==70 && adjusted.Share=="79.5%" && owner.Adjusted(-51).Share=="20.5%"
			&& owner.Adjusted(-51).Amount+adjusted.Amount==88 && guest.Amount==19, "signed correction preserves one reward pool");
		Check(new DeathPayout("1:4","Golem",2,13,true,13).Share=="100%" &&
			DeathPayout.Read("1:42|42|19|Drake")[0].Share=="—" &&
			new DeathPayout("a","Medal points",10,6,false).Share=="—", "full and unknown shares");
		string saved = "";
		for (int i=1;i<=70;i++)
			saved=DeathPayout.Prepend(saved,new DeathPayout("1:"+i,"Drake|<test>\nII",i,19,i%2==0));
		var rows=DeathPayout.Read(saved);
		Check(rows.Count==64 && rows[0].Id=="1:70" && rows[63].Id=="1:7", "newest 64 death receipts");
		Check(rows[0].Amount==19 && rows[0].Dust && !rows[1].Dust && rows[0].Name=="Drake|(test) II","safe labels and currency");
		Check(DeathPayout.Prepend(saved,new DeathPayout("1:71","empty",71,0,true))==saved,"skip zero credit");
		rows=DeathPayout.Read("broken\n1:8|8|19|Drake\n1:7|7|-13|Golem");
		DeathPayout.MergeArchive(rows,new[]{new DeathPayout("1:8","duplicate",8,69,false),new DeathPayout("1:6","Bear",6,36,false)});
		Check(rows.Count==3 && rows[0].Amount==19 && rows[1].Dust && rows[2].Amount==36,"older archive never duplicates or replaces the player's credit");
	}

	private static void CheckCommunityClaims()
	{
		Check(Decide(Command.CommunityClaim,1,default,out var shared,claims:10,actorName:"A")==null &&
			shared.Community && !shared.CountsClaim(1) && shared.Owner==1, "community ignores personal cap");
		Check(Decide(Command.CommunityClaim,1,new CompanionState {Owner=1,Controller=1},out var converted)==null &&
			converted.Controller==1 && !converted.CountsClaim(1), "share personal follower in place");
		Check(Decide(Command.CommunityClaim,1,new CompanionState {Owner=1,Summon=1},out _)!=null &&
			Decide(Command.CommunityClaim,1,new CompanionState {Owner=2},out _)!=null &&
			Decide(Command.CommunityClaim,1,new CompanionState {Owner=1,Borrower=2},out _)!=null, "no summons, loans or theft");
		Check(Decide(Command.Claim,1,shared,out _)!=null && Decide(Command.Follow,2,shared,out _,followers:6)!=null, "idle claim and follower cap");
		Check(Decide(Command.Follow,2,shared,out var active,allowUnclaimed:false)==null &&
			active.Controller==2 && active.CanControl(2) && !active.CountsClaim(2), "public follow");
		var data = new ZDO();
		active.Write(data);
		active = CompanionState.Read(data);
		Check(active.Community && active.Controller==2 && Decide(Command.Follow,3,active,out _)!=null &&
			Decide(Command.RecallLoan,1,active,out _)!=null && Decide(Command.Release,1,active,out _)!=null, "exclusive after reload");
		Check(Decide(Command.Claim,2,active,out _,claims:10)!=null && Decide(Command.Claim,1,active,out _)!=null, "private claim checks");
		Check(Decide(Command.Claim,2,active,out var personal)==null && personal.CountsClaim(2) &&
			personal.Controller==2 && personal.Borrower==0 && !personal.Loanable, "handler takes personal claim");
		personal.Write(data);
		Check(!CompanionState.Read(data).Community, "clear community on disk");
		Check(Decide(Command.Wander,2,active,out var parked)==null && parked.Borrower==0 && parked.CanFollow(3,false), "released to pool");
		Check(CompanionBond.SplitReward(data,100,active.Handler)[0]==(2L,100) &&
			CompanionBond.SplitReward(data,100,parked.Handler)[0]==(1L,100), "zero bond fallback");
		CompanionBond.Gain(data,active,1,10,Loyalty.Now);
		CompanionBond.Gain(data,active,2,30,Loyalty.Now);
		var shares = CompanionBond.SplitReward(data,active.DeathRewardPool(100),active.Handler);
		Check(shares.Length==2 && Array.Exists(shares,x=>x==(1L,25)) && Array.Exists(shares,x=>x==(2L,75)), "community pays one full pool");
	}

	private static void CheckBondsAndTransfer()
	{
		Check(new CompanionState().IdleForBondReward && !new CompanionState { Owner = 1 }.IdleForBondReward &&
			!new CompanionState { Controller = 2 }.IdleForBondReward && !new CompanionState { Lost = true }.IdleForBondReward &&
			!new CompanionState { AwaitingSlot = true }.IdleForBondReward, "only idle unclaimed companions split by bond");
		Check(new CompanionState { Owner = 7 }.DeathRewardPool(100) == 100 &&
			new CompanionState { Controller = 7 }.DeathRewardPool(100) == 80 &&
			new CompanionState().DeathRewardPool(101) == 80 &&
			new CompanionState().DeathRewardPool(1000000000) == 800000000, "unclaimed pool reduced once before sharing");
		var pool = new ZDO();
		Loyalty.Now = 1800L;
		Check(CompanionBond.SplitReward(pool, 100).Length == 0, "no payout without positive bond");
		void AddBond(long id, float value) => CompanionBond.Gain(pool, new CompanionState { Owner = id }, id, value, Loyalty.Now);
		AddBond(2, 30);
		AddBond(1, 30);
		var equal = CompanionBond.SplitReward(pool, 100);
		Check(equal.Length == 2 && equal[0].Amount == 50 && equal[1].Amount == 50, "equal bonds share one 100 point reward");
		var reduced = CompanionBond.SplitReward(pool, new CompanionState().DeathRewardPool(100));
		Check(reduced.Length == 2 && reduced[0].Amount == 40 && reduced[1].Amount == 40, "equal bonds split 80 percent once");
		var odd = CompanionBond.SplitReward(pool, 101);
		Check(Array.Exists(odd, s => s.Player == 1 && s.Amount == 51) && Array.Exists(odd, s => s.Player == 2 && s.Amount == 50), "tie goes to lower player ID");
		AddBond(2, 30);
		AddBond(3, 10);
		var split = CompanionBond.SplitReward(pool, 100);
		Check(split.Length == 3 && Array.Exists(split, s => s.Player == 2 && s.Amount == 60) && Array.Exists(split, s => s.Player == 1 && s.Amount == 30) && Array.Exists(split, s => s.Player == 3 && s.Amount == 10), "proportional bonds");
		for (int id = 4; id <= 8; id++) AddBond(id, id * 0.73f);
		for (int n = 0; n <= 1001; n++)
		{
			int budget = n == 1001 ? 1000000000 : n;
			var seen = new System.Collections.Generic.HashSet<long>();
			int allocated = 0;
			foreach (var share in CompanionBond.SplitReward(pool, budget))
			{
				Check(share.Amount >= 0 && seen.Add(share.Player), "unique bond shares");
				allocated += share.Amount;
			}
			Check(allocated == budget, "bond rewards conserve the budget");
		}
		var data = new ZDO();
		var loan = new CompanionState { Owner = 1L, OwnerName = "Owner", Controller = 2L, Borrower = 2L, BorrowerName = "Borrower",
			Loanable = true, Revision = 8 };
		Loyalty.Now = 1800L;
		Check(CompanionBond.Value(data, 1L) == 0f && CompanionBond.Value(data, 2L) == 0f, "bonds begin at zero");
		Check(CompanionBond.Gain(data, loan, 1L, 80f, Loyalty.Now) && CompanionBond.Gain(data, loan, 2L, 30f, Loyalty.Now)
			&& !CompanionBond.Gain(data, loan, 3L, 25f, Loyalty.Now), "only the owner and borrower can gain personal bond");
		CompanionBond.Combat(data, loan, 2L, Loyalty.Now);
		CompanionBond.Combat(data, loan, 2L, Loyalty.Now + 1);
		Check(Nearly(CompanionBond.Value(data, 2L), 30.25f), "combat has a shared cooldown");
		Loyalty.Now += 7 * EnvMan.instance.m_dayLengthSec;
		Check(Nearly(CompanionBond.Value(data, 1L), 60f), "80 Bond falls to 60 after seven days at default decay");
		TamedProgression.BondDecay = (0f, 0f);
		Check(Nearly(CompanionBond.Value(data, 1L), 80f), "host can disable decay");
		TamedProgression.BondDecay = (3f, 5f);
		CompanionBond.Hurt(data, 1L, 0.25f, Loyalty.Now);
		Check(Nearly(CompanionBond.Value(data, 1L), 52f) && Nearly(CompanionBond.Value(data, 2L), 10.25f),
			"only the offending player's bond falls and neglect time still applies");
		var adult = new ZDO();
		CompanionBond.Copy(data, adult);
		Check(Nearly(CompanionBond.Value(adult, 1L), 52f) && Nearly(CompanionBond.Value(adult, 2L), 10.25f), "growth preserves remembered bonds");
		CompanionBond.Retain(adult, .25f);
		Check(Nearly(CompanionBond.Value(adult, 1L), 13f) && Nearly(CompanionBond.Value(adult, 2L), 2.5625f),
			"retaming preserves a separate fraction for each former partner");
		CompanionBond.Clear(adult);
		Check(CompanionBond.Value(adult, 1L) == 0f && CompanionBond.Value(adult, 2L) == 0f, "a wild reset clears personal bonds");

		string Transfer(CompanionState state, long actor, long recipient, int used, out CompanionState after) =>
			Rules.Decide(Command.Transfer, actor, state, true, true, used, 6, 10, 6, out after, recipient: recipient, recipientName: "Borrower");
		Check(Decide(Command.Release, 1L, loan, out _) == "Recall the loan before releasing this claim.", "owner cannot release an active loan");
		Check(Transfer(loan, 1, 2, 0, out var moved) == null && moved.Owner == 2L && moved.OwnerName == "Borrower" && moved.Controller == 2L
			&& moved.Borrower == 0L && moved.BorrowerName == "" && !moved.Loanable && moved.Revision == 9, "atomic transfer preserves follow at the follower cap");
		var parked = loan;
		parked.Controller = 0;
		Check(Transfer(parked, 1, 2, 0, out moved) == null && moved.Controller == 0, "parked loan stays parked after transfer");
		Check(Transfer(loan, 1, 2, 10, out _) != null && Transfer(loan, 2, 2, 0, out _) != null
			&& Transfer(loan, 1, 3, 0, out _) != null, "transfer checks the owner, borrower, and claim cap");
		var summonLoan = loan;
		summonLoan.Summon = 1;
		Check(Transfer(summonLoan, 1, 2, 0, out _) != null, "summon transfer requires verified bond and capacity");
		string Gift(float bond, bool room, int claims, out CompanionState result) =>
			Rules.Decide(Command.Transfer, 1, summonLoan, true, true, claims, 1, 10, 8, out result,
				recipient: 2, recipientName: "Borrower", borrowerBond: bond, staffRoom: room);
		Check(Gift(99.99f,true,0,out _) != null && Gift(float.NaN,true,0,out _) != null &&
			Gift(100,false,0,out _) != null && Gift(100,true,10,out _) != null, "summon needs unrounded full bond plus staff and claim space");
		Check(Gift(100,true,9,out var gifted) == null && gifted.IsSummon && gifted.Owner == 2 && gifted.Borrower == 0 &&
			gifted.Controller == summonLoan.Controller && !gifted.Loanable, "permanent gift preserves summon and follower state");
		Check(SummonLifetimeRules.RechargeEligible(false,true) && !SummonLifetimeRules.RechargeEligible(false,false) &&
			SummonLifetimeRules.RechargeEligible(true,false), "Recharge only adds the assigned foreign summon");
		Check(!SummonLifetimeRules.ChargeAllowed(true,false,true) && SummonLifetimeRules.ChargeAllowed(true,true,true) &&
			SummonLifetimeRules.ChargeAllowed(true,false,false) && SummonLifetimeRules.ChargeAllowed(false,false,true),
			"Low priority pauses automatic charging in combat but permits manual orders");
		Check(SummonLifetimeRules.RechargeAmount(3, .2)==60 && SummonLifetimeRules.RechargeAmount(1, 0)==30, "Recharge effective rank and core power");
		Check(SummonLifetimeRules.RechargeGain(99.7,100,30)==0 && SummonLifetimeRules.RechargeGain(100,100,30)==0 && SummonLifetimeRules.RechargeGain(0,100,30)==0 &&
			SummonLifetimeRules.RechargeGain(97,100,30)==3, "Recharge skips full and expired summons and caps gains");
		Check(!SummonLifetimeRules.AutoRechargeDue(100,100,30,5) && !SummonLifetimeRules.AutoRechargeDue(98,100,30,5) &&
			SummonLifetimeRules.AutoRechargeDue(70,100,30,5) && SummonLifetimeRules.AutoRechargeDue(10,20,30,5), "Auto Charge waits for useful time or imminent expiry");
		Check(SummonLifetimeRules.TransferSeconds(300,600,900)==450 && SummonLifetimeRules.TransferSeconds(450,900,600)==300 &&
			SummonLifetimeRules.TransferSeconds(0,900,600)==0, "gift preserves remaining lifetime fraction");
		var orphan = loan;
		orphan.Owner = 0;
		Check(orphan.ClearOrphanedLoan() && orphan.Controller == 0L && orphan.Borrower == 0L && !orphan.Loanable, "orphan loan can be repaired");
	}
	private static void CheckCompanionAllegiance()
	{
		var bear = new ZDO { Tamed = true };
		var boar = new ZDO();
		var wildBear = new ZDO();
		var summonedBear = new ZDO();
		summonedBear.Set(GameAccess.OriginalSummonerKey.GetStableHashCode(), 42L);
		foreach (var ally in new[] { bear, summonedBear, new ZDO { Construct = true } })
			Check(GameAccess.EnemyDamageRate(2f, ally) == 1f && GameAccess.EnemyDamageRate(0.5f, ally) == 1f,
				"Allied attackers ignore world enemy damage settings");
		Check(GameAccess.EnemyDamageRate(2f, boar) == 2f && GameAccess.EnemyDamageRate(2f, wildBear) == 2f && GameAccess.EnemyDamageRate(2f, null) == 2f,
			"Wild and unknown attackers keep world difficulty against any target");
		foreach (var record in new[] { bear, boar, wildBear, summonedBear }) record.Set("faction".GetStableHashCode(), "Predators");
		Check(GameAccess.IsCompanion(bear) && GameAccess.IsCompanion(summonedBear) && GameAccess.IsCompanion(new ZDO { Construct = true })
			&& !GameAccess.IsCompanion(boar) && !GameAccess.IsCompanion(wildBear), "A shared bear/boar faction cannot confer or revoke allegiance");
		boar.Set(ZDOVars.s_maxInstances, 3L);
		Check(!GameAccess.IsCompanion(boar), "A wild spawn cap is not a player summon");
		boar.Set("follow".GetStableHashCode(), "handler");
		Check(GameAccess.IsCompanion(boar), "Legacy summons retain their player follow evidence");
		Check(!GameAccess.TryGetRemoteLevel(summonedBear, 8, out _), "An incomplete replica keeps its level");
		summonedBear.Set(ZDOVars.s_level, 8L);
		Check(GameAccess.TryGetRemoteLevel(summonedBear, 1, out int level) && level == 8
			&& !GameAccess.TryGetRemoteLevel(summonedBear, 8, out _), "A remote seven-star summon refreshes once without a training record");
		summonedBear.Set(ZDOVars.s_level, 1L);
		Check(GameAccess.TryGetRemoteLevel(summonedBear, 8, out level) && level == 1, "An explicit authoritative level decrease propagates");
		wildBear.Set(ZDOVars.s_level, 8L);
		Check(!GameAccess.TryGetRemoteLevel(wildBear, 1, out _), "Wild creatures retain provider level handling");
		wildBear.Tamed = true;
		wildBear.Rogue = true;
		Check(!GameAccess.IsCompanion(wildBear), "A broken bond overrides stale tame state");
		wildBear.Rogue = false;
		Check(GameAccess.IsCompanion(wildBear), "Retaming restores ally status");
		summonedBear.Rogue = true;
		Check(!GameAccess.IsCompanion(summonedBear), "Broken-bond rogue summons are not player allies");
	}

	private static void CheckOverviewControls()
	{
		OverviewControls View(CompanionState state, long actor = 1, CreatureMood mood = CreatureMood.Normal,
			bool allowed = true, bool inRange = true, bool combat = true, bool claiming = true, bool follow = true)
			=> new OverviewControls(state, actor, mood, allowed, inRange, claiming, follow, claiming, combat);
		var pet = new CompanionState { Owner = 1, Controller = 1 };
		var owned = View(pet);
		Check(owned.Following && owned.CanClaim && owned.Combat && owned.Owner, "Owned active Overview");
		Check(View(pet,mood:CreatureMood.Scared).Reassure && !View(pet,mood:CreatureMood.Independent).CanFollow, "Mood controls");
		var other = View(pet,2);
		Check(!other.CanClaim && !other.CanFollow && !other.Control && !other.Combat, "Another player's Overview");
		var free = View(default);
		var follower = new CompanionState { Controller=1 };
		Check(OverviewControls.ClaimUnowned(default,1,true) && OverviewControls.ClaimUnowned(follower,1,true)
			&& !OverviewControls.ClaimUnowned(follower,2,true) && !OverviewControls.ClaimUnowned(pet,1,true)
			&& !OverviewControls.ClaimUnowned(new CompanionState { Summon=1 },1,true)
			&& !OverviewControls.ClaimUnowned(default,1,false) && !OverviewControls.ClaimUnowned(default,0,true),
			"Quick claim excludes existing claims, other followers, summons and disabled claims");
		Check(free.CanClaim && free.CanFollow && !free.Owner && !View(default,follow:false).CanFollow, "Unclaimed Overview");
		var offer = new CompanionState { Owner=1, Loanable=true };
		Check(View(offer,2).BorrowOnFollow, "Loan offer");
		var loan = new CompanionState { Owner=1, Borrower=2, Controller=2 };
		Check(View(loan).CanTransfer && !View(loan).Combat && !View(loan,claiming:false).CanTransfer, "Lender controls");
		Check(View(loan,2).Borrower && View(loan,2).Combat && !View(loan,2).CanClaim, "Borrower controls");
		pet.Summon=1;
		Check(!View(pet).CanClaim && View(pet).Combat && !View(pet,2).Combat, "Summon Overview");
		loan.Summon=1;
		Check(View(loan).CanTransfer && !View(loan,2).CanTransfer,"Only summoner can offer permanent transfer");
		var golem = new CompanionState { Owner=1, Controller=1 };
		Check(View(golem).Control && View(golem).Combat && !View(golem,2).Control, "Golem owner and observer");
		Check(!View(golem,inRange:false).Combat && !View(golem,allowed:false).Control
			&& !View(golem,combat:false).Combat && View(golem,combat:false).CanClaim, "Host and range restrictions");
	}

	private static void TestMenuMetrics()
	{
		Check(MenuMetrics.InventorySlot(0, 0, 52, 4, 8, 10) == 0 &&
			MenuMetrics.InventorySlot(443, 51, 52, 4, 8, 10) == 7 &&
			MenuMetrics.InventorySlot(56, 56, 52, 4, 8, 10) == 9, "cargo hits in scroll-local coordinates");
		Check(MenuMetrics.InventorySlot(52, 0, 52, 4, 8, 10) == -1 &&
			MenuMetrics.InventorySlot(1, 55, 52, 4, 8, 10) == -1 &&
			MenuMetrics.InventorySlot(112, 56, 52, 4, 8, 10) == -1 &&
			MenuMetrics.InventorySlot(-1, 0, 52, 4, 8, 10) == -1 &&
			MenuMetrics.InventorySlot(448, 0, 52, 4, 8, 10) == -1, "ignore gutters and unoccupied grid area");
		Check(MenuMetrics.InventorySlot(47, 46, 42.5f, 4, 8, 16) == -1 &&
			MenuMetrics.InventorySlot(47, 47, 42.5f, 4, 8, 16) == 9, "fractional inventory grid");
		void Size(int w,int h,bool auto,int preference,double expected,int x,int y)
		{
			double z=MenuMetrics.Scale(w,h,auto,preference,true,1);
			Check(Math.Abs(z*100-expected)<0.006 && Math.Abs(z*1640-x)<=1 && Math.Abs(z*950-y)<=1,"wide menu scale");
		}
		Size(1920,1080,true,100,100,1640,950);
		Size(2560,1080,true,100,100,1640,950);
		Size(1920,1200,true,100,110,1804,1045);
		Size(2560,1440,true,100,125,2050,1188);
		Size(3440,1440,true,100,125,2050,1188);
		Size(3440,1440,true,110,137.5,2255,1306);
		Size(3440,1440,false,140,140,2296,1330);
		Size(3840,2160,true,100,185,3034,1758);
		Size(1920,1080,true,150,111.16,1823,1056);
		foreach (int width in new[]{1280,1600,1920,2560,3440,3840,5120})
			for (int height=720;height<=3000;height+=15)
				foreach (int percent in new[]{50,100,110,150,300})
				{
					double z=MenuMetrics.Scale(width,height,true,percent,true,1);
					Check(z>0 && z*1640<=width-23.999 && z*950<=height-23.999,"protected fit");
				}
		Check(MenuMetrics.Scale(0,0,true,100,true,1.25)==1.25 && MenuMetrics.Valid(301)==100,"invalid viewport or percentage");
		Check(MenuMetrics.Scale(1640,950,false,300,false,1)==1 && MenuMetrics.Auto(990)==90,"essential bounds and interpolation");
		Check(MenuMetrics.BookWidth==882 && MenuMetrics.BookX+MenuMetrics.BookWidth==MenuMetrics.Width-MenuMetrics.Inset &&
			MenuMetrics.SelectionTop==632 && MenuMetrics.ListHeight==336,"party columns and six complete roster rows");
		long rail=MenuMetrics.RailUnits(55,45,5,false);
		Check(rail==55 && Math.Abs(MenuMetrics.Meter(35,rail)-MenuMetrics.Meter(20,rail)-3d/11)<.00001
			&& Math.Abs(1-MenuMetrics.Meter(45,rail)-2d/11)<.00001,"three-slot Seeker and two open slots");
		Check(MenuMetrics.RailUnits(55,65,6,false)==65 && MenuMetrics.RailUnits(100,0,0,false)==100
			&& MenuMetrics.RailUnits(0,0,0,false)==0,"overflow, empty party and zero budget");
		Check(MenuMetrics.RailUnits(-1,50,10,false)==60 && MenuMetrics.RailUnits(55,10,3,true)==30,
			"unlimited shows add space and unknown ranks show bodies only");
		Check(MenuMetrics.RailStep(100)==10 && 500000L/MenuMetrics.RailStep(500000)<=80,"bounded slot drawing");
		long spent=0;
		foreach (int price in new[]{1,1,2,2}) spent+=CommandCosts.Units(price,0,StarPricing.Off);
		long wolf=CommandCosts.Units(2,0,StarPricing.Off);
		Check(spent==60 && CommandCosts.Fits(4,8,spent,110,wolf) &&
			Math.Abs(MenuMetrics.Meter(spent+wolf,110)-8d/11)<0.00001 && spent==60,"6/11 to 8/11 projection");
		Check(!CommandCosts.Fits(8,8,spent,110,wolf) && !CommandCosts.Fits(4,8,110,110,wolf),"body and command limits");
		Check(Math.Abs(MenuMetrics.Meter(26,55)-5.2/11)<.00001 && MenuMetrics.Meter(1,0)==0,"exact meter");
	}

	private static void Main()
	{
		var layout = new StaffLayout(new[]{"Feed","Hold","Sleep","Resize"}, "Hold,-Feed,Hold,Missing,-Sleep");
		Check(layout.Encode()=="Hold,-Feed,-Sleep,Resize","staff layout retains hidden abilities and adds new abilities");
		var draft = new StaffLayout(new[]{"Feed","Hold","Resize"},layout.Encode());
		draft.Move(2,0);
		draft.Hidden.Clear();
		layout.Merge(draft);
		Check(layout.Encode()=="Resize,Hold,-Sleep,Feed","staff layout reorders unlocked entries without losing locked preferences");

		Check(KeeperRules.Resplit(new[]{"kc_resplit","01:0042","12","13","51","confirm"},out var corrected,out var payer,out var payee,out var delta)
			&& corrected=="1:42" && payer==12 && payee==13 && delta==51
			&& !KeeperRules.Resplit(new[]{"kc_resplit","1:42","12","12","51"},out _,out _,out _,out _)
			&& !KeeperRules.Resplit(new[]{"kc_resplit","1:42","12","13","-51"},out _,out _,out _,out _)
			&& !KeeperRules.Resplit(new[]{"kc_resplit","1:42","12","13","51","yes"},out _,out _,out _,out _), "receipt correction syntax");
		Check(KeeperRules.Repayment(new[]{"kc_repay","5000000000","01:00042","160"},out long account,out string lossRef,out int repaid)
			&& account==5000000000L && lossRef=="1:42" && repaid==160 && CreatureTrainingRecord.SoulEssenceReward(321.084, .5f)==160,"canonical loss reference and training repayment");
		foreach(var invalid in new[]{"1:1|","0:1","1:0","1:2:3","1:-1"})
			Check(!KeeperRules.Repayment(new[]{"kc_repay","42",invalid,"1"},out _,out _,out _),"reject invalid payment reference");
		Check(!KeeperRules.Repayment(new[]{"kc_repay","42","1:123","-1"},out _,out _,out _),"no negative repayment");
		foreach (string prefab in new[] { "BMP_BjornFriendly", "BMP_ArmoredSkellies", "BMP_ToxicSlime_Friendly", "BMP_HatchlingFriendly" })
		{
			Check(TamedStatRules.CopiedSkill(prefab, 3.9985936f, true) == 1f && TamedStatRules.CopiedSkill(prefab, 3.96f, false) == 3.96f, "copied caster skill only removed from MagicPlugin summons");
			Check(TamedStatRules.SneakFactor(prefab, 4f, 2f, true) == 1.5f
				&& TamedStatRules.SneakFactor(prefab, 4f, 1f, true) == 1f, "summon sneak limits respect stricter host settings");
		}
		Check(TamedStatRules.SneakFactor("Hatchling", 4f, 2f, false) == 1.5f && TamedStatRules.SneakFactor("Bjorn", 4f, 2f, false) == 2f
			&& TamedStatRules.SneakFactor("BMP_BjornFriendly", 1.2f, 2f, true) == 1.2f && TamedStatRules.CopiedSkill("Skeleton_Friendly", 2f, true) == 2f, "ordinary summons and lower sneak factors preserved");
		TestMenuMetrics();
		var formRecipe = new BenchRecipe(ConstructPart.Chassis,new string('0',ConstructChassis.Greydwarf.Materials),"",ConstructChassis.Greydwarf,0);
		Check(BenchRecipe.Parse(formRecipe.Code)?.Code == formRecipe.Code && BenchRecipe.Parse("1:0:0:Hbad:")==null,
			"Preset form round trip and malformed core rejection");
		for (int i=1;i<=3;++i)
			Check(BenchRecipe.Parse(formRecipe.Code + ":" + i)?.Paint == i, "painted Form recipe round trip");
		Check(BenchRecipe.Parse(formRecipe.Code + ":12")==null && BenchRecipe.Parse(formRecipe.Code + ":0")==null
			&& BenchRecipe.Dye(1)=="Raspberry" && BenchRecipe.Dye(2)=="Blueberries" && BenchRecipe.Dye(3)=="Dandelion", "valid Form dyes");
		for (int i=0;i<ConstructMaterial.All.Length;i++)
		{
			var surface=ConstructMaterial.All[i];
			bool valid=ConstructMaterial.CanFit(ConstructPart.Chassis,i);
			Check((BenchRecipe.Parse(formRecipe.Code + ":" + (i+4)) != null) == valid, "material finish eligibility");
			if (valid) Check(BenchRecipe.Dye(i+4)==surface.Prefab && (surface.Metallic > 0)==(surface.Group==ConstructMaterialGroup.Metal), "finish cost and metallic surface");
		}
		Check(ConstructMaterial.All[0].Smoothness < .2f && ConstructMaterial.All[2].Smoothness < .2f
			&& ConstructMaterial.All[3].Smoothness > .8f && ConstructMaterial.All[17].Smoothness > .6f, "wood stone obsidian flint finish");
		var coreRecipe = new BenchRecipe(ConstructPart.Core,"H22222.010.000.");
		Check(BenchRecipe.Parse(coreRecipe.Code)?.Code == new BenchRecipe(ConstructPart.Core,"H22222.100.000.").Code,
			"Equivalent core recipes match independent of material order within a category");
		char hideCode=ConstructMaterial.Code(Array.FindIndex(ConstructMaterial.All,x=>x.Group==ConstructMaterialGroup.Hide));
		var jointsRecipe=new BenchRecipe(ConstructPart.Joints,new string(hideCode,ConstructMaterials.JointUnits),JointMaterials.DefaultBindings);
		Check(BenchRecipe.Parse(jointsRecipe.Code)?.Code==jointsRecipe.Code && BenchRecipe.Parse(jointsRecipe.Code+"?")==null,
			"Preset joints retain bindings and reject corrupted reinforcement");
		foreach(var shape in ConstructChassis.All)
		{
			var fitted=new BenchRecipe(ConstructPart.Chassis,new string('0',shape.Materials),"",shape,shape.MaxSlots);
			Check(BenchRecipe.Parse(fitted.Code)?.Shape==shape && !new BenchRecipe(ConstructPart.Chassis,fitted.Mix,"",shape,shape.MaxSlots+1).Valid,
				"Preset forms preserve the exact species and enforce socket limits");
		}
		foreach (string drake in new[] { "Hatchling", "BMP_HatchlingFriendly" })
			Check(TamedStatRules.SneakFactor(drake, 1f, 2f, drake != "Hatchling", true) == 1.5f
				&& TamedStatRules.SneakFactor(drake, 4f, 1f, drake != "Hatchling", true) == 1f,
				"Drake cold balls receive 1.5x sneak damage unless restricted by the host");
		Check(TamedStatRules.SneakFactor("Hatchling", 4f, 1f, false) == 1f
			&& TamedStatRules.SneakFactor("Bjorn", 4f, 1.5f, false) == 1.5f
			&& TamedStatRules.SneakFactor("BMP_HatchlingFriendly", 1f, 1.5f, true) == 1f, "Host sneak cap and non-sneak hits preserved");
		foreach (int stars in new[] {0,1,4,5,6,9,10,11,60})
		{
			Check(CommandCosts.Units(3,stars,StarPricing.Off)==30, "off");
			Check(CommandCosts.Units(3,stars,StarPricing.PerStar)==30L+stars, "tenths");
			Check(CommandCosts.Units(3,stars,StarPricing.FullFive)==30L+stars/5*10, "whole groups");
		}
		Check(CommandCosts.Format(52)=="5.2" && CommandCosts.Format(140)=="14" && CommandCosts.Format(-1)=="-0.1", "exact display");
		Check(CommandCosts.Units(100,int.MaxValue,StarPricing.PerStar)>int.MaxValue, "provider overflow");
		for (int stars=0;stars<=20;stars++)
		{
			long cost=CommandCosts.Units(2,stars,StarPricing.PerStar);
			Check(CommandCosts.Fits(3,8,60,80,cost)==(stars<10) && CommandCosts.Over(60+cost,80)==(stars>=10),"whole point grace "+stars);
		}
		Check(!CommandCosts.Over(4*CommandCosts.Units(2,1,StarPricing.PerStar),80) &&
			CommandCosts.Over(4*CommandCosts.Units(2,3,StarPricing.PerStar),80),"sum fractions before grace");
		Check(CommandCosts.Fits(0,8,0,10,19) && !CommandCosts.Fits(0,8,0,10,20) && !CommandCosts.Fits(0,0,0,-1,10),"starter and cap");
		Check(!CommandCosts.Fits(8,8,80,220,10) && CommandCosts.Fits(2,-1,800,-1,10),"body cap and unlimited");
		Check(CommandCosts.Fits(3,8,120,140,20) && !CommandCosts.Fits(4,8,140,140,10),"exact and exceeded");
		var commandPrices = new CommandCosts(Array.Empty<string>());
		int Price(string id) => commandPrices.Get(id.GetStableHashCode());
		Check(Price("Boar") == 1, "command cost Boar");
		Check(Price("Deer") == 1, "command cost Deer");
		Check(Price("Greyling") == 1, "command cost Greyling");
		Check(Price("Greydwarf") == 1, "command cost Greydwarf");
		Check(Price("Neck") == 1, "command cost Neck");
		Check(Price("Greydwarf_Elite") == 2, "command cost Greydwarf_Elite");
		Check(Price("Greydwarf_Shaman") == 2, "command cost Greydwarf_Shaman");
		Check(Price("Wolf") == 2, "command cost Wolf");
		Check(new[]{"Skeleton_Friendly","Skeleton_Poison","SkeletonMage_TW","BMP_ArmoredSkellies","KC_Construct_SkeletonArcher"}.All(id => Price(id)==1), "Skeleton command costs");
		foreach(var body in ConstructChassis.All.Where(f=>f.Id>=45))
			Check(Price(body.Prefab)==Price(body.Source), "New golem matches species command cost "+body.Name);
		Check(Price("Skeleton") == 1, "command cost Skeleton");
		Check(Price("Draugr") == 2, "command cost Draugr");
		Check(Price("Bjorn") == 3, "command cost Bjorn");
		Check(Price("BMP_BjornFriendly")==Price("Bjorn") && CommandCosts.Units(Price("BMP_BjornFriendly"),4,StarPricing.PerStar)==34,"summoned bear matches natural bear before star pricing");
		Check(Price("Draugr_Elite") == 3, "command cost Draugr_Elite");
		Check(Price("Goblin") == 3, "command cost Goblin");
		Check(Price("Troll") == 4, "command cost Troll");
		Check(Price("Abomination") == 4, "command cost Abomination");
		Check(Price("StoneGolem") == 4, "command cost StoneGolem");
		Check(Price("GoblinBrute") == 4, "command cost GoblinBrute");
		Check(Price("KC_Construct_Abomination") == 4, "command cost KC_Construct_Abomination");
		Check(Price("KC_Construct_Boar") == 1, "command cost KC_Construct_Boar");
		Check(Price("KC_Construct_Charred_Archer") == 3, "command cost KC_Construct_Charred_Archer");
		Check(Price("KC_Construct_Charred_Melee") == 3, "command cost KC_Construct_Charred_Melee");
		Check(Price("KC_Construct_Draugr") == 2, "command cost KC_Construct_Draugr");
		Check(Price("KC_Construct_Draugr_Elite") == 3, "command cost KC_Construct_Draugr_Elite");
		Check(Price("KC_Construct_Dverger") == 3, "command cost KC_Construct_Dverger");
		Check(Price("KC_Construct_DvergerMageFire") == 3, "command cost KC_Construct_DvergerMageFire");
		Check(Price("KC_Construct_DvergerMageIce") == 3, "command cost KC_Construct_DvergerMageIce");
		Check(Price("KC_Construct_DvergerMageSupport") == 3, "command cost KC_Construct_DvergerMageSupport");
		Check(Price("KC_Construct_Elaking") == 3, "command cost KC_Construct_Elaking");
		Check(Price("KC_Construct_Fenring") == 3, "command cost KC_Construct_Fenring");
		Check(Price("KC_Construct_Goblin") == 3, "command cost KC_Construct_Goblin");
		Check(Price("KC_Construct_GoblinBrute") == 4, "command cost KC_Construct_GoblinBrute");
		Check(Price("KC_Construct_Greydwarf_Elite") == 2, "command cost KC_Construct_Greydwarf_Elite");
		Check(Price("KC_Construct_Greydwarf_Shaman") == 2, "command cost KC_Construct_Greydwarf_Shaman");
		Check(Price("KC_Construct_Greydwarf_Wood") == 1, "command cost KC_Construct_Greydwarf_Wood");
		Check(Price("KC_Construct_Greyling") == 1, "command cost KC_Construct_Greyling");
		Check(Price("KC_Construct_Lox") == 4, "command cost KC_Construct_Lox");
		Check(Price("KC_Construct_Neck") == 1, "command cost KC_Construct_Neck");
		Check(Price("KC_Construct_Seeker") == 3, "command cost KC_Construct_Seeker");
		Check(Price("KC_Construct_Skeleton") == 1, "command cost KC_Construct_Skeleton");
		Check(Price("KC_Construct_StoneGolem") == 4, "command cost KC_Construct_StoneGolem");
		Check(Price("KC_Construct_Surtling") == 2, "command cost KC_Construct_Surtling");
		Check(Price("KC_Construct_Troll") == 3 && Price("KC_Construct_TrollFull") == 4 && Price("KC_Construct_Hatchling") == Price("Hatchling"), "command cost KC_Construct_Troll");
		Check(Price("KC_Construct_Wolf") == 2, "command cost KC_Construct_Wolf");
		Check(Price("Charred_Mage") == 4, "command cost Charred_Mage");
		Check(Price("GoblinShaman") == 4, "command cost GoblinShaman");
		Check(Price("JotunWitch") == 4, "command cost JotunWitch");
		Check(Price("KC_Construct_Charred_Mage") == 4, "command cost KC_Construct_Charred_Mage");
		Check(Price("KC_Construct_GoblinShaman") == 4, "command cost KC_Construct_GoblinShaman");
		Check(Price("KC_Construct_JotunWitch") == 4, "command cost KC_Construct_JotunWitch");
		Check(Price("Barka") == 5, "command cost Barka");
		Check(Price("BonemawSerpent") == 5, "command cost BonemawSerpent");
		Check(Price("ElakingMole") == 5, "command cost ElakingMole");
		Check(Price("FallenValkyrie") == 5, "command cost FallenValkyrie");
		Check(Price("Gjall") == 5, "command cost Gjall");
		Check(Price("JotunWarrior") == 5, "command cost JotunWarrior");
		Check(Price("JotunWarriorDualWield") == 5, "command cost JotunWarriorDualWield");
		Check(Price("KC_Construct_ElakingMole") == 5, "command cost KC_Construct_ElakingMole");
		Check(Price("KC_Construct_JotunWarrior") == 5, "command cost KC_Construct_JotunWarrior");
		Check(Price("KC_Construct_Morgen") == 5, "command cost KC_Construct_Morgen");
		Check(Price("KC_Construct_SeekerBrute") == 5, "command cost KC_Construct_SeekerBrute");
		Check(Price("Morgen") == 5, "command cost Morgen");
		Check(Price("Morgen_NonSleeping") == 5, "command cost Morgen_NonSleeping");
		Check(Price("SeekerBrute") == 5, "command cost SeekerBrute");
		Check(commandPrices.Prices.Count == 162 && Enumerable.Range(1,5).Select(n => commandPrices.Prices.Values.Count(x => x == n)).SequenceEqual(new[] {33,38,52,24,15}), "base price distribution");
		var variants = new CommandCosts(new[]{"Troll=5","Troll_Variant_B=2"});
		variants.RegisterVariants(new[]{"Troll_Variant_A","Troll_Variant_B","FakeTroll_Variant_A"});
		Check(variants.Get("Troll_Variant_A".GetStableHashCode()) == 5 && variants.Get("Troll_Variant_B".GetStableHashCode()) == 2 && variants.Get("FakeTroll_Variant_A".GetStableHashCode()) == 2, "exact overrides and recognized variants");
		variants.RegisterVariants(Array.Empty<string>());
		Check(variants.Get("Troll_Variant_A".GetStableHashCode()) == 2, "absent provider");
		var exactPrices = new CommandCosts(new[]{"Troll=100","Neck=2"});
		Check(exactPrices.Get("Troll".GetStableHashCode())==100 && exactPrices.Get("Neck".GetStableHashCode())==2 && exactPrices.Version!=commandPrices.Version, "custom price boundaries and policy revision");
		Check(Price("UnknownPrefab") == 2 && new CommandCosts(new[]{"Troll=5"}).Get("Troll".GetStableHashCode()) == 5, "fallback and override");
		Check(CommandCosts.Fits(2,8,10*(Price("Troll")+Price("Bjorn")),80,10*Price("Neck")), "mixed party fits");
		Check(!CommandCosts.Fits(2,8,60,80,30) && !CommandCosts.Fits(8,8,80,120,10), "independent ceilings");
		Check(CommandCosts.Fits(7,8,70,80,10) && !CommandCosts.Fits(8,8,80,-1,10) && CommandCosts.Fits(9,-1,90,-1,40), "unlimited per limit");
		Check(CommandCosts.Fits(1,8,40,80,30) && !CommandCosts.Fits(2,8,70,80,30), "reserved cost blocks second admission");

		var colored = CreatureTraits.DescribeEffects(new[]{(TraitEffect.Health,-.12f),(TraitEffect.Response,.06f),(TraitEffect.Drain,-.1f),(TraitEffect.TrustLoss,.1f)}, color:true);
		Check(colored.Contains("#FF7979>-12% health") && colored.Contains("#79E68C>+6% mounted response")
			&& colored.Contains("#79E68C>-10% mounted sprint") && colored.Contains("#FF7979>+10% Trust loss"), "Trait colors follow benefit, including reduced costs");
		var trollForm = ConstructChassis.Find(11);
		Check(trollForm.AttackSource=="troll_punch troll_groundslam troll_throw" &&
			trollForm.AlternateAttacks=="troll_log_swing_h troll_log_swing_v" &&
			ConstructChassis.All.Count(form=>form.AlternateAttacks!=null)==2 && ConstructChassis.Find(34).AlternateAttacks == trollForm.AlternateAttacks,"Both Troll forms have the same two exclusive weapon sets");
		Check(trollForm.CatalystCount == 1 && trollForm.SelectCatalyst(0,1,0,0) == "TrophyFrostTroll", "blue Troll Trophy");
		Check(trollForm.SelectCatalyst(1,0,0,0) == "TrophyForestTroll" && trollForm.SelectCatalyst(1,1,0,0) == "TrophyForestTroll", "preserve forest preference");
		Check(trollForm.SelectCatalyst(0,1,1,0) == "TrophyFrostTroll" && trollForm.SelectCatalyst(0,0,0,1) == "TrophyFrostTroll", "pack before nearby trophies");
		Check(trollForm.SelectCatalyst(0,0,1,1) == "TrophyForestTroll" && trollForm.SelectCatalyst(0,0,0,0) == "TrophyForestTroll", "storage and empty fallback");
		var frostBill = new System.Collections.Generic.Dictionary<string,int>{{"TrophyFrostTroll",1}};
		Check(trollForm.BilledCatalyst(frostBill) == "TrophyFrostTroll" && ConstructChassis.Greydwarf.BilledCatalyst(frostBill) == "TrophyGreydwarf", "only Troll uses alternate trophy");
		foreach (var (value,tier) in new[]{(4.99m,0),(5m,1),(8m,2),(10m,3),(15m,4),(20m,4),(20.01m,5)})
		{
			Check(MountHighlight.Tier("Sprint","+"+value+"%")==tier,"Mount bonus threshold "+value);
			int penalty=value>=20 ? -5 : -tier;
			Check(MountHighlight.Tier("Sprint","-"+value+"%")==penalty &&
				MountHighlight.Tier("Sprint cost","+"+value+"%")==penalty,"Mount penalty threshold "+value);
		}
		Check(MountHighlight.Tier("Sprint cost","-8%")==2 && MountHighlight.Tier("Jump stamina","\u22128%")==2 &&
			MountHighlight.Tier("Jump stamina","+10%")==-3 && MountHighlight.Tier("Protection","35%")==0 &&
			MountHighlight.Tier("Max slope","+6 deg")==0 && MountHighlight.Tier("Turn","-15%")==-4,"Signed innate percentages only");
		foreach (var (efficiency,cost,expected) in new[]{("+10%","-10%",3),("-8%","+8%",-2),("0%","0%",0)})
		{
			string[] raw={"Jump stamina","5%",efficiency,"4.5%","Positive innate efficiency saves stamina."};
			var display=MountHighlight.JumpCostRow(raw);
			Check(raw[2]==efficiency && display[2]==cost && display[3]==raw[3] &&
				MountHighlight.Tier(display[0],display[2])==expected &&
				MountHighlight.Direction(display[0],display[2])==Math.Sign(expected),"Jump cost sign and border");
		}
		Check(MountHighlight.Direction("Sprint cost","-2%")==1 && MountHighlight.Direction("Swim stamina","-")==0 &&
			MountHighlight.Direction("Sprint","+2%")==1,"Small bonuses and unrolled swim cost");
		Check(!CreatureTrainingRules.VictoryActive(0,1) && !CreatureTrainingRules.VictoryActive(100,99)
			&& CreatureTrainingRules.VictoryActive(100,100) && CreatureTrainingRules.VictoryActive(100,579)
			&& !CreatureTrainingRules.VictoryActive(100,580), "Verified victory has an eight-minute world-clock window.");
		Check(CreatureTrainingRules.VictoryReady(0,1) && !CreatureTrainingRules.VictoryReady(100,99)
			&& !CreatureTrainingRules.VictoryReady(100,1899) && CreatureTrainingRules.VictoryReady(100,1900),
			"Repeated victories and backwards clock movement cannot refresh the thirty-minute cooldown.");
		ChronicleTests.Run();
		TemperamentTests.Run();
		EpisodeTests.Run();
		CareTests.Run();
		ImmersionTests.Run();
		OriginTests.Run();
		var bookTabs = new CreatureBookNavigation();
		foreach (var page in new[]{CreatureTab.Overview,CreatureTab.Details,CreatureTab.Ability,CreatureTab.Attributes,CreatureTab.Traits,CreatureTab.History})
		{
			bookTabs.Choose(page);
			if(bookTabs.Page(true,false)!=page || bookTabs.Page(false,true)!=page) throw new Exception("Lost shared book page "+page);
		}
		foreach (var page in new[]{CreatureTab.Repair,CreatureTab.Modifications})
		{
			bookTabs.Choose(page);
			if(bookTabs.Page(false,true)!=CreatureTab.Temperament || bookTabs.Page(false,false)!=CreatureTab.Overview) throw new Exception("Missing book fallback");
			bookTabs.Choose(CreatureTab.Temperament);
			if(bookTabs.Page(true,false)!=CreatureTab.Repair) throw new Exception("Open golem service on Repair");
		}
		bookTabs.Choose(CreatureTab.Modifications);
		Check(bookTabs.Page(true,false)==CreatureTab.Modifications,"Keep active Modify subpage during refresh");
		bookTabs.ResetService();
		Check(bookTabs.Page(true,false)==CreatureTab.Repair,"Default to Repair on another golem");
		var serviceTabs=new[]{CreatureTab.Ability,CreatureTab.Repair,CreatureTab.Attributes,CreatureTab.Mount};
		Check(MenuCycle.Book(serviceTabs,CreatureTab.Modifications,1,false)==CreatureTab.Attributes &&
			MenuCycle.Book(serviceTabs,CreatureTab.Modifications,-1,false)==CreatureTab.Ability,"Modify cycles from Repair/Modify");
		CheckOverviewControls();
		Check(AbilityProgression.WorkSectionCost(4, false) < AbilityProgression.WorkSectionCost(1, true)
			&& AbilityProgression.WorkSectionCost(1, true) < AbilityProgression.WorkSectionCost(36, false)
			&& AbilityProgression.WorkSectionCost(1, true) < float.PositiveInfinity,
			"Work Detail prefers nearby free sections but can share one surface");
		Check(CreatureTrainingRecord.SoulEssenceReward(173, .5f) == 86, "Follower payouts round down once");
		if (ModuleDefinition.All.Count!=34 || ModuleRules.GoldChance(10)!=0 || ModuleRules.GoldChance(30)!=20 || ModuleRules.Discount(10)!=25
			|| ModuleRules.Quantity(1,30)!=1 || ModuleRules.Quantity(10,10)!=8
			|| 5*ModuleRules.Capacity(5,true)!=60 || ModuleRules.Capacity(30,false)!=32)
			throw new Exception("Module crafting, storage or slot price regression.");
		var purification = ModuleDefinition.All[ModuleKind.Purification];
		var chances = new[] { 2,5,10,15,25 };
		var radii = new[] { 3,5,8,12,16 };
		for (int i=0;i<5;i++)
			Check(purification.Value(i+1,false)==chances[i] && ModuleRules.PurificationRadius(i+1)==radii[i] && purification.Unique && purification.Toggle, "Purification tier " + (i+1));
		foreach(var def in ModuleDefinition.All.Values)
			for(int tier=def.FirstTier;tier<=5;tier++)
				if(string.IsNullOrWhiteSpace(def.Description(tier)) || def.Effect(tier,false)==def.Effect(tier,true) || def.Value(tier,false)<=0 || Math.Abs(def.Value(tier,true)-1.5*def.Value(tier,false))>.001 || def.Recipe(tier).Count<3)
					throw new Exception("Invalid module tier: "+def.Kind);
		CheckCompanionAllegiance();
		var legacyTraining = new CreatureTrainingRecord();
		var essenceCurve = new TrainingCurve(200f, 4f, 1f);
		var previewTrainee = new CreatureTrainingRecord { Level = 5, XP = 260f, Points = 3 };
		var originalTraining = previewTrainee.Encode();
		Check(previewTrainee.PreviewEssence(109, essenceCurve) == (5,369f)
			&& previewTrainee.PreviewEssence(190, essenceCurve) == (6,0f)
			&& previewTrainee.PreviewEssence(700, essenceCurve) == (7,10f)
			&& previewTrainee.Encode() == originalTraining, "XP preview handles partial, exact and multiple levels without spending");
		previewTrainee.XP = 260.25f;
		var projectedTraining = previewTrainee.PreviewEssence(700, essenceCurve);
		Check(previewTrainee.ApplyEssence(700,1,essenceCurve,1)
			&& projectedTraining == (previewTrainee.Level,previewTrainee.XP) && projectedTraining.XP == 10.25f,
			"fractional XP preview matches the actual training purchase");
		previewTrainee.Level = CreatureTrainingRecord.SafetyLimit-1;
		previewTrainee.XP = 0;
		Check(previewTrainee.PreviewEssence(1,new TrainingCurve(1f,1f,0f)) == (CreatureTrainingRecord.SafetyLimit,0f),
			"preview stops at the training cap");
		int normalEssence = CreatureTrainingRecord.SoulEssenceReward(201f, 0.5f);
		Check(CreatureTrainingRecord.LoanDeathShare(88, 5, 25) == 73
			&& CreatureTrainingRecord.LoanDeathShare(88, 0, 20) == 88
			&& CreatureTrainingRecord.LoanDeathShare(88, 20, 0) == 0
			&& CreatureTrainingRecord.LoanDeathShare(88, 0, 0) == 0
			&& CreatureTrainingRecord.LoanDeathShare(88, 20, 20) == 44
			&& CreatureTrainingRecord.LoanDeathShare(101, 30, 30) == 50
			&& CreatureTrainingRecord.LoanDeathShare(88, 25, 5) == 15, "loan death rewards follow relative bond");
		Check(normalEssence == 100 && CreatureTrainingRecord.BorrowerEssence(normalEssence, 20f) == 10
			&& CreatureTrainingRecord.BorrowerEssence(normalEssence, 100f) == 50
			&& CreatureTrainingRecord.BorrowerEssence(101, 100f) == 50
			&& CreatureTrainingRecord.BorrowerEssence(101, float.NaN) == 0,
			"broken-bond Essence is a share of one payout, rounded down with the remainder going to the owner");
		Check(legacyTraining.EssenceToNextLevel(essenceCurve, 500) == 200
			&& legacyTraining.ApplyEssence(200, 10L, essenceCurve, 1)
			&& legacyTraining.Level == 1 && legacyTraining.Points == 1 && legacyTraining.LifetimeXP == 0f
			&& CreatureTrainingRecord.Decode(legacyTraining.Encode()) is CreatureTrainingRecord savedEssence
			&& !savedEssence.ApplyEssence(200, 10L, essenceCurve, 1)
			&& savedEssence.ApplyEssence(50, 11L, essenceCurve, 1) && savedEssence.XP == 50f
			&& savedEssence.TotalTrainingXP(essenceCurve) == 250 && savedEssence.Attributes.All(attribute => attribute.XP == 0f),
			"Essence increases total Training XP exactly once and grants no natural attribute XP");
		Check(Nearly(Rules.PassiveTameHealing(1000f, 60f, 0.25f, 0f, 0f), 2.5f)
			&& Nearly(Rules.PassiveTameHealing(1000f, 60f, 0.25f, 0.25f, 0f), 5f)
			&& Nearly(Rules.PassiveTameHealing(1000f, 60f, 0.25f, 0.25f, 3600f), 19.1667f),
			"passive recovery is modest when hungry, improves in warmth, and preserves the faster fed rate");
		var bulk = new CreatureTrainingRecord();
		var flat = new TrainingCurve(1f, 10f, 0f);
		Check(bulk.ApplyEssence(300, 1L, flat, 2) && bulk.Level == 300 && bulk.XP == 0 && bulk.Points == 600
			&& !bulk.ApplyEssence(300, 1L, flat, 2), "large donations cross more than 64 levels and grant TP exactly once");
		bulk.Level = CreatureTrainingRecord.SafetyLimit - 1;
		Check(bulk.EssenceCapacity(flat, 500) == 1 && !bulk.ApplyEssence(2, 2L, flat, 1)
			&& bulk.ApplyEssence(1, 2L, flat, 1) && bulk.EssenceCapacity(flat, 500) == 0, "training cap limits accepted Essence");
		var brute = new CreatureTrainingRecord();
		brute.Award(new TrainingAward(1644.2f, 0, TrainingActivity.Combat), new TrainingCurve(200f, 10f, 2f), essenceCurve, 1, 100);
		var savedBrute = CreatureTrainingRecord.Decode(brute.Encode());
		Check(savedBrute.Level == 5 && Nearly(savedBrute.XP, 184.2f) && CreatureTrainingRecord.SoulEssenceReward(savedBrute.TotalTrainingXP(essenceCurve), .5f) == 822, "level-five brute returns half its lifetime natural XP after reload");
		var mixedTraining = new CreatureTrainingRecord();
		mixedTraining.Award(new TrainingAward(101.25f, 0, TrainingActivity.Travel), essenceCurve, essenceCurve, 1, 100);
		mixedTraining.ApplyEssence(600, 1L, essenceCurve, 1);
		byte[] format5 = Convert.FromBase64String(mixedTraining.Encode());
		// This donor has no traits. Format 4 ended immediately after its transfer receipt.
		var format8 = format5.Skip(1).Take(193).Concat(format5.Skip(206)).ToArray();
		format8[0]=8;
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(format8)).Encode()==mixedTraining.Encode(), "format 8 exact");
		var format7=format8.Take(format8.Length-sizeof(long)).ToArray();
		format7[0]=7;
		Check(CreatureTrainingRecord.Decode(Convert.ToBase64String(format7)).LastSoulSpend==1, "format 7 receipt");
		format5 = format5.Skip(1).Take(133).Concat(format5.Skip(206)).ToArray();
		format5[0] = 5;
		var donor5 = CreatureTrainingRecord.Decode(Convert.ToBase64String(format5));
		Check(donor5.Encode() == mixedTraining.Encode(), "format 5 keeps exact transfer total and receipt");
		byte[] format4 = format5.Take(format5.Length - sizeof(long)).ToArray();
		format4[0] = 4;
		var oldDonor = CreatureTrainingRecord.Decode(Convert.ToBase64String(format4));
		Check(oldDonor.TotalTrainingXP(essenceCurve) == 701.25d && !oldDonor.ApplyEssence(600, 1L, essenceCurve, 1)
			&& oldDonor.ApplyEssence(200, 2L, essenceCurve, 1)
			&& CreatureTrainingRecord.SoulEssenceReward(CreatureTrainingRecord.Decode(oldDonor.Encode()).TotalTrainingXP(flat), .5f) == 450,
			"older transfers survive reload, a later transfer, and a subsequent change to the training curve");
		var replacement = new CreatureTrainingRecord();
		replacement.ApplyEssence(450, 1L, flat, 1);
		Check(CreatureTrainingRecord.SoulEssenceReward(replacement.TotalTrainingXP(flat), .5f) == 225,
			"a replacement that dies before earning XP can return half its invested Essence");
		var fresh = new CreatureTrainingRecord();
		Check(fresh.ApplyEssence(442, 1L, new TrainingCurve(200, 10, 2), 1) && fresh.Level == 2 && fresh.Points == 2 && fresh.XP == 0,
			"442 transferred XP still pays for exactly two fresh training levels");
		Check(AbilityProgression.ReconcilePurchase(5, 2, 4, out int totalPurchased) && totalPurchased == 7
			&& !AbilityProgression.ReconcilePurchase(7, 4, 4, out _) && !AbilityProgression.ReconcilePurchase(7, 4, 3, out _)
			&& AbilityProgression.ReconcilePurchase(7, 0, 2, out int acrossWorlds) && acrossWorlds == 9,
			"wallet receipts recover missed grants and ignore duplicate or rolled-back packets across worlds");
		var bought = AbilityProgression.SaveBranch(0, 0, 12d, 2, 0, 0);
		Check(AbilityProgression.TryReadBranch(bought, out var budget, 3) && budget.Best == 0 && budget.Bonus == 0 && budget.XP == 12d
			&& !AbilityProgression.TryReadBranch(bought, out _, 2), "purchased ability budget survives reload without changing skill or practice");
		var legacyMaterials = default(ConstructMaterials);
		Check(ConstructChassis.HitEvents("attack_icicle")==3 && ConstructChassis.HitEvents("roll_right")==3
			&& ConstructChassis.HitEvents("rageattack")==3 && ConstructChassis.HitEvents("attack_slam")==2
			&& ConstructChassis.HitEvents("attack_cast")==1, "clip hit counts divide each attack budget");
		for (int tier = 1; tier <= 7; tier++)
		{
			var compact = new FormBuild(true,tier);
			var massive = new FormBuild(false,tier);
			float change = .15f + .05f*tier;
			Check(Nearly(compact.Size,-change) && Nearly(massive.Size,change)
				&& Nearly(compact.Health,-.04f-.01f*tier) && Nearly(massive.Speed,compact.Health)
				&& Nearly(compact.Speed,.08f+.02f*tier) && Nearly(massive.Health,compact.Speed), "Form tradeoffs tier "+tier);
			foreach (var build in new[]{compact,massive})
				Check(Nearly(ConstructConditionRules.SizeFactor(6,true,false,build.Size),1f)
					&& Nearly(ConstructConditionRules.SizeFactor(6,false,true,build.Size),.5f)
					&& Nearly(ConstructConditionRules.SizeFactor(6,false,false,build.Size),1.35f*(1+build.Size)), "Form size modes tier "+tier);
		}
		Check(ConstructChassis.All.Where(x => x.FlightPace != 1f).Select(x => x.Source).OrderBy(x=>x)
			.SequenceEqual(new[] { "Gjall", "Hatchling", "Seeker", "Wraith" }) && Nearly(ConstructChassis.Find(24).FlightPace, .8f)
			&& Nearly(ConstructChassis.Find(24).Pace, WoodGreydwarf.MovementFactor)
			&& ConstructChassis.Find(25).Source == "SeekerBrute", "Seeker flight reduction leaves land speed and Soldier intact");
		var largeTroll = ConstructChassis.Find(34);
		var mini = ConstructChassis.Find(11);
		var drakeForm = ConstructChassis.Find(35);
		Check(mini.Prefab == "KC_Construct_Troll" && mini.Health == 450 && mini.MaxSlots == 4 && mini.SavedSlotLimit == 5
			&& mini.Materials == 150 && mini.Plates == 20 && ConstructChassis.Find(13).MaxSlots == 4, "mini and abomination slots");
		Check(largeTroll.Health == 600 && largeTroll.Materials == 300 && largeTroll.Plates == 40 && largeTroll.MaxSlots == 5
			&& Nearly(largeTroll.Pace * 6,5.5f) && largeTroll.CatalystCount == 2, "full Troll stats and costs");
		Check(largeTroll.FrostCount(1,0,0,1)==1 && largeTroll.FrostCount(0,2,2,0)==2 && largeTroll.FrostCount(0,0,2,2)==0
			&& largeTroll.FixedTrophies(ConstructChassis.ForestTrophy, frostBill)==1 && largeTroll.FixedTrophies(ConstructChassis.FrostTrophy, frostBill)==1, "mixed Troll trophies kept out of savings");
		Check(drakeForm.Materials==50 && drakeForm.Plates==5 && drakeForm.Catalyst=="TrophyHatchling"
			&& !new BenchRecipe(ConstructPart.Chassis,new string('2',50),"",drakeForm,0).Valid
			&& !ConstructMaterials.TryAssemble(new string('1',50), "1444","9999",out _,shape:drakeForm,frameUnits:50), "wood only Drake frames");
		var forms = ConstructChassis.All;
		Check(forms.Length == 52 && forms.Select(f => f.Id).Distinct().Count() == 52
			&& forms.Select(f => f.Prefab).Distinct().Count() == 52 && forms.Select(f => f.RecipeName).Distinct().Count() == 52
			&& forms.GroupBy(f => f.Biome).Select(g => g.Count()).SequenceEqual(new[]{3,12,7,4,7,7,6,6}),
			"52 distinct Forms and recipes");
		Check(forms.Count(f => !f.LegacyRandom)==50 && forms.Where(f => f.Troll && !f.LegacyRandom).Select(f=>f.Id).OrderBy(id=>id).SequenceEqual(new[]{41,42,43,44}),
			"Only Rock and Log Troll recipes per size");
		Check(forms.Where(f=>f.Troll).All(f=>f.DisplayTrophy==ConstructChassis.FrostTrophy && !f.CraftChoice.LegacyRandom &&
			f.CraftChoice.FullTroll==f.FullTroll && f.BaseStats.Contains("move speed")), "Blue Troll icons and compatible legacy forms");
		Check(forms.Sum(f => forms.Count(f.CanSwitchTo)) == 40, "Only six compatible loadout groups");
		Check(!mini.CanSwitchTo(largeTroll) && !ConstructChassis.Find(6).CanSwitchTo(ConstructChassis.Find(7))
			&& !ConstructChassis.Find(20).CanSwitchTo(ConstructChassis.Find(28))
			&& !ConstructChassis.Find(21).CanSwitchTo(ConstructChassis.Find(31))
			&& !ConstructChassis.Find(16).CanSwitchTo(ConstructChassis.Find(17)), "No size, elite, biome or shaman conversions");
		Check(forms.Where(f => f.MaxSlots == 6).Select(f => f.Id).SequenceEqual(new[]{29,32,33})
			&& ConstructChassis.Find(8).Health == 1200 && ConstructChassis.Find(11).Scale == .5f
			&& ConstructChassis.Find(13).Scale == .5f, "heavy Form balance");
		Check(forms.Where(f => f.Dvergr).Select(f => f.RecipeName).Distinct().Count() == 4, "Four selectable Dvergr recipes");
		foreach (var shape in ConstructChassis.All)
		{
			string frame = new string(shape.Drake ? '0' : '2', shape.Materials);
			string plates = new string('6', shape.Plates);
			Check(ConstructMaterials.TryAssemble(frame, "1444", "9999", out var specimen, AnimationCoreMaterials.RecipeVersion,
					plates, resinJoints: true, shape: shape, frameUnits: shape.Materials)
				&& ConstructMaterials.TryDecode(specimen.Code, out var restoredChassis) && restoredChassis.Chassis == shape && restoredChassis.UsesImage
				&& restoredChassis.FrameUnits == shape.Materials && restoredChassis.Part(ConstructPart.Chassis) == frame
				&& restoredChassis.Plating == plates && Nearly(restoredChassis.HealthFactor, (shape.Drake ? 1f : 1.5f) + .18f + .05f)
				&& Nearly(restoredChassis.PlatingArmor, 0.18f), $"{shape.Name} saves its recipe, type, and fitted armor");
			foreach (var variant in forms.Where(shape.CanSwitchTo))
			{
				Check(variant.CanSwitchTo(shape) && Price(variant.Prefab) == Price(shape.Prefab)
					&& specimen.WithVariant(variant).WithVariant(shape).Code == specimen.Code, "Reversible variant, same command cost " + variant.Name);
					var rolled = specimen.WithRank(ConstructPart.Chassis, 17).WithVariant(variant);
					Check(ConstructMaterials.TryDecode(rolled.Code,out var persisted) && persisted.Chassis == variant
						&& persisted.Code == rolled.Code && persisted.QualityRank(ConstructPart.Chassis) == 17
						&& persisted.Plating == plates, "permanent variant " + variant.Name);
				}
			Check(!ConstructMaterials.TryAssemble(frame.Substring(1), "1444", "9999", out _, AnimationCoreMaterials.RecipeVersion,
					plates, shape: shape, frameUnits: shape.Materials)
				&& !ConstructMaterials.TryAssemble(frame, "1444", "9999", out _, AnimationCoreMaterials.RecipeVersion,
					plates.Substring(1), shape: shape, frameUnits: shape.Materials), $"{shape.Name} requires its full frame and plating amounts");
		}
		Check(ConstructOperationRules.CoreCost(1) == 40 && ConstructOperationRules.CoreCost(16) == 10 && ConstructOperationRules.CoreCost(58) == 10
			&& ConstructOperationRules.BlastCooldown(1) == 300 && ConstructOperationRules.BlastCooldown(58) == 15, "discharge costs and cooldown caps");
		Check(Nearly(ConstructOperationRules.DefenseIncoming(1), 0.7f) && Nearly(ConstructOperationRules.DefenseIncoming(21), 0.4f)
			&& Nearly(ConstructOperationRules.DefenseMovement(21), 0.9f) && Nearly(ConstructOperationRules.DefenseSpeed(2), 0.9f)
			&& Nearly(ConstructOperationRules.DefenseSpeed(3), 0.91f) && Nearly(ConstructOperationRules.DefenseSpeed(21), 0.95f)
			&& Nearly(ConstructOperationRules.AutoThreshold(1), 0.5f) && Nearly(ConstructOperationRules.AutoThreshold(9), 0.9f), "defense and auto-repair progression");
		Check(ConstructOperationRules.SlotAfterStorageBreak(0, 0, 3) == -1
			&& ConstructOperationRules.SlotAfterStorageBreak(2, 0, 3) == -1
			&& ConstructOperationRules.SlotAfterStorageBreak(3, 0, 3) == 0
			&& ConstructOperationRules.SlotAfterStorageBreak(5, 0, 3) == 2
			&& ConstructOperationRules.SlotAfterStorageBreak(2, 3, 4) == 2
			&& ConstructOperationRules.SlotAfterStorageBreak(3, 3, 4) == -1
			&& ConstructOperationRules.SlotAfterStorageBreak(6, 3, 4) == -1,
			"breaking either Storage Module spills only its slots and keeps surviving cargo in order");
		foreach (var shape in ConstructChassis.All)
		{
			float baseline = shape.Id switch { 11 or 13 or 41 or 42 => .5f, 8 or 19 or 25 or 33 => .8f, 29 => .75f, _ => 1f };
			Check(Nearly(shape.Scale * ConstructConditionRules.SizeFactor(1,false),baseline)
				&& Nearly(shape.Scale * ConstructConditionRules.SizeFactor(6,false,true),baseline * .5f)
				&& Nearly(shape.Scale * ConstructConditionRules.SizeFactor(6,true),baseline)
				&& Nearly(shape.Scale * ConstructConditionRules.SizeFactor(6,false),baseline * 1.35f),
				shape.Name + " uses its own baseline for Shrink, Normal and trained True size");
		}
		Check(Nearly(ConstructConditionRules.SizeFactor(1, false), 1f)
			&& Nearly(ConstructConditionRules.SizeFactor(6, false), 1.35f)
			&& Nearly(ConstructConditionRules.SizeFactor(6, true), 1f), "trained construct stars grow true size and preserve its original size for Resize");
		foreach (var (recipe, resistance) in new[] { ("2222222211112222", .50f), ("2222000011112222", .25f), ("0000000011112222", 0f) })
		{
			Check(ConstructMaterials.TryDecode(recipe,out var existing) && Nearly(existing.FormWearResistance,resistance),"legacy Form reads saved stone fraction");
			float form=75f,core=100f,joint=100f;
			ConstructConditionRules.ApplyHitWear(.25f,false,1f,ref form,ref core,ref joint,materials:existing);
			Check(Nearly(form,75f-3.2f*(1f-resistance)),"stone reduces future wear on a damaged Form");
		}
		Check(ConstructMaterials.TryAssemble(new string('2',10)+new string('0',10),"0000","9999",out var mixedStone)
			&& Nearly(mixedStone.FormWearResistance,.25f),"modern mixed Form uses proportional stone resistance");
		foreach (var (name, resistance) in new[]{("Iron",.50f),("Copper",.20f),("Bronze",.35f),("Tin",.10f),("Flint",.20f)})
		{
			char code = ConstructMaterial.Code(Array.FindIndex(ConstructMaterial.All, entry => entry.Prefab == name));
			Check(ConstructMaterials.TryAssemble(new string(code,20),"0000","9999",out var metalForm)
				&& Nearly(metalForm.FormWearResistance,resistance), name + " Form wear resistance");
			Check(ConstructMaterials.TryAssemble(new string(code,10)+new string('2',10),"0000","9999",out var mixedForm)
				&& Nearly(mixedForm.FormWearResistance,(resistance+.5f)/2f),name + " and Stone mixed Form wear resistance");
		}
		char flint = ConstructMaterial.Code(Array.FindIndex(ConstructMaterial.All, entry => entry.Prefab == "Flint"));
		Check(ConstructMaterials.PreviewPart(new string(flint, 5), ConstructPart.Chassis, frameUnits: 25).Contains(ConstructMaterials.WearText(.96f)), "partial Flint recipe previews weighted wear");
		foreach (var (prefab, weight) in new[] { ("Wood", 0.5f), ("FineWood", 0.6f), ("RoundLog", 0.8f), ("ElderBark", 0.8f),
			("YggdrasilWood", 0.8f), ("Blackwood", 0.8f), ("Frostwood", 0.8f) })
		{
			int material = Array.FindIndex(ConstructMaterial.All, entry => entry.Prefab == prefab);
			Check(ConstructMaterials.TryAssemble(new string(ConstructMaterial.Code(material), 20), "0000", "9999", out var wooden)
				&& Nearly(wooden.WeightFactor, weight), $"{prefab} chassis uses its material mass");
		}
		Check(Nearly(ConstructConditionRules.RunningJointWear(3600f), 80f)
			&& Nearly(ConstructConditionRules.RunningJointWear(4500f), 100f)
			&& Nearly(ConstructConditionRules.RunningJointWear(0f), 0f), "basic joints last 75 minutes of active running");
		foreach (bool attackerPvp in new[] { false, true })
		foreach (bool ownerPvp in new[] { false, true })
			Check(ConstructOperationRules.AllowsPlayerHit(1L, 2L, attackerPvp, _ => ownerPvp) == (attackerPvp && ownerPvp),
				"damage to another player's construct requires mutual PvP");
		Check(ConstructOperationRules.ConditionText(80, 81, 80) == ""
			&& ConstructOperationRules.ConditionText(60, 81, 80) == "Slightly damaged"
			&& ConstructOperationRules.ConditionText(40, 81, 60) == "Damaged"
			&& ConstructOperationRules.ConditionText(20, 81, 40) == "Very Damaged"
			&& ConstructOperationRules.ConditionText(5, 81, 5) == "Critical"
			&& ConstructOperationRules.ConditionText(100, 5, 100) == "Critical"
			&& ConstructOperationRules.ConditionText(100, 4.99f, 100) == "WARNING: Catastrophic failure imminent!", "part thresholds and core warning");
		Check(Nearly(ConstructOperationRules.RepairSeconds(1), 5f) && Nearly(ConstructOperationRules.RepairSeconds(9), 4.2f)
			&& Nearly(ConstructOperationRules.TinkerSeconds(9), 8.4f) && Nearly(ConstructOperationRules.SaveChance(9), 0.09f), "field service rank scaling");
		Check(ConstructOperationRules.AllowsPlayerHit(1L, 1L, true, _ => false)
			&& !ConstructOperationRules.AllowsPlayerHit(1L, 1L, false, _ => true)
			&& !ConstructOperationRules.AllowsPlayerHit(1L, 0L, true, _ => true)
			&& !ConstructOperationRules.AllowsPlayerHit(0L, 1L, true, _ => true), "owner opts in to friendly fire; unknown owners and attackers are blocked");
		float chassisCondition = 100f, coreCondition = 100f, joints = 100f;
		ConstructConditionRules.ApplyHitWear(0.25f, false, 1f, ref chassisCondition, ref coreCondition, ref joints);
		Check(Nearly(chassisCondition, 96.8f) && Nearly(joints, 99.6f) && Nearly(coreCondition, 100f - ConstructConditionRules.CoreWear(1.6f, 96.8f, 1f)),
			"a hit taking a quarter of maximum HP uses the reduced base wear rate");
		chassisCondition = joints = 1f;
		ConstructConditionRules.ApplyHitWear(0.25f, true, 1f, ref chassisCondition, ref coreCondition, ref joints);
		Check(Nearly(chassisCondition, 0f) && Nearly(joints, .2f), "Speed mode doubles joint wear and broken parts stop at zero");
		Check(Nearly(ConstructConditionRules.ClimbAngle(0f), 45f)
			&& Math.Abs(ConstructConditionRules.ClimbAngle(.75f) - 60.255f) < .01f
			&& Nearly(ConstructConditionRules.UphillRecovery(4f, 2f, 2f, .75f), 1.5f)
			&& Nearly(ConstructConditionRules.UphillRecovery(4f, 4f, 4f, .75f), 0f)
			&& Nearly(ConstructConditionRules.UphillRecovery(4f, 2f, 4.5f, .75f), 0f), "Surefooted slope grade and bounded uphill speed");
		Check(Nearly(ConstructConditionRules.Movement(100f, 0f), 0.10f)
			&& Nearly(ConstructConditionRules.Movement(0f, 100f), 0.70f)
			&& Nearly(ConstructConditionRules.IncomingDamage(0f, 0f), 2f)
			&& Nearly(ConstructConditionRules.IncomingDamage(50f, 0.1f), 1.35f)
			&& Nearly(ConstructConditionRules.CoreWear(1f, 100f, 1f), 0.1f)
			&& Nearly(ConstructConditionRules.CoreWear(1f, 0f, 2f), 1.5f),
			"part failures affect movement, chassis damage exposure and protected core wear independently");
		int attempts = 0;
		Check(ConstructOperationRules.MaterialsSaved(30, () => { attempts++; return 0f; }) == 2 && attempts == 30
			&& ConstructOperationRules.MaterialsSaved(5, () => 0f) == 1 && ConstructOperationRules.MaterialsSaved(20, () => 0f) == 1
			&& ConstructOperationRules.MaterialsSaved(21, () => 0f) == 2 && ConstructOperationRules.MaterialsSaved(5, () => .05f) == 0,
			"Tinkerer rolls each raw unit and rounds each ingredient cap up");
		Check(ConstructMaterials.TryAssemble(new string('0', 20), "0000", "9999", out var plainParts), "normal construct for component quality");
		for (int mask = 0; mask <= 7; mask++)
		{
			var kit = plainParts.WithQuality(mask);
			Check(ConstructMaterials.TryDecode(kit.Code, out var loadedKit) && loadedKit.QualityMask == mask
				&& loadedKit.WithQuality(0).Code == plainParts.Code && Nearly(kit.WeightFactor, plainParts.WeightFactor)
				&& Nearly(loadedKit.DamageFactor, plainParts.DamageFactor + ((mask & 1) != 0 ? .05f : 0f) + ((mask & 2) != 0 ? .05f : 0f))
				&& loadedKit.Part(ConstructPart.Joints) == plainParts.Part(ConstructPart.Joints), "mixed component quality round trip");
		}
		var preview = new RankStat(2, 1);
		Check(preview.Show(r => 1.15 + .1 * r, "%") == "1.35% (+0.1%)"
			&& preview.Show(r => 65 - 5 * r, "s") == "55s (-5s)"
			&& preview.Show(r => 60, "s") == "60s" && new RankStat(1, 0).Show(r => r) == "1", "signed rank-preview changes and capped stats");
		var masterwork = plainParts.WithRank(ConstructPart.Core, 100).WithRank(ConstructPart.Joints, 37);
		Check(ConstructMaterials.TryDecode(masterwork.Code, out var loadedMasterwork) && loadedMasterwork.QualityRank(ConstructPart.Joints) == 37
			&& loadedMasterwork.QualityRank(ConstructPart.Core) == 100 && ConstructMaterials.TryDecode(plainParts.Code + "!2", out var oldKit)
			&& oldKit.QualityRank(ConstructPart.Core) == 1, "per-component crafting ranks and legacy components");
		Check(SubclassRules.FollowerXpMultiplier(0) == 1d && SubclassRules.FollowerXpMultiplier(1) == 1d
			&& SubclassRules.FollowerXpMultiplier(2) == 1.05d && SubclassRules.FollowerXpMultiplier(3) == 1.08d
			&& SubclassRules.FollowerXpMultiplier(4) == 1.10d && SubclassRules.FollowerXpMultiplier(100) == 1.10d,
			"nearby follower XP bonus diminishes and caps at ten percent");
		for (int subclassIndex = 0; subclassIndex < 12; subclassIndex++)
		{
			int group = subclassIndex / 3, matching = 1 << group, other = 1 << ((group + 1) % 4);
			Check(SubclassRules.ExperiencePerHour(0, group, false) == 5
				&& SubclassRules.ExperiencePerHour(other, group, false) == 12
				&& SubclassRules.ExperiencePerHour(other | matching, group, false) == 40
				&& SubclassRules.ExperiencePerHour(0, group, true) == 156, "shared XP tiers for subclass " + subclassIndex);
		}
		Check(SubclassRules.ExperiencePerHour(0, 3, false) == 5
			&& SubclassRules.ExperiencePerHour(2, 3, false) == 12
			&& SubclassRules.ExperiencePerHour(8, 3, false) == 40
			&& SubclassRules.ExperiencePerHour(10, 3, false) == 40
			&& SubclassRules.ExperiencePerHour(10, 3, true) == 156
			&& Nearly((float)SubclassRules.Earn(1d, SubclassRules.AugmentExperience), 1.05f), "follower group rates and completed augmentation XP");
		Check(Math.Abs(SubclassRules.Grant(30.45, 1) - 31.45) < .000001 && SubclassRules.Grant(99.7, 1) == 100
			&& Math.Abs(SubclassRules.Earn(1.5, 101.5) - 2.5) < .000001 && SubclassRules.Earn(99, 999) == 100
			&& SubclassRules.Strength(1) == 1 && SubclassRules.Strength(100) == 2, "subclass XP overflow, purchase fraction, cap and power");
		Check(SubclassRules.DisobedienceFactor(0f) == 1f
			&& Math.Abs(SubclassRules.DisobedienceFactor(SubclassRules.Strength(1)) - .90f) < .00001f
			&& Math.Abs(SubclassRules.DisobedienceFactor(SubclassRules.Strength(34)) - .866667f) < .00001f
			&& Math.Abs(SubclassRules.DisobedienceFactor(SubclassRules.Strength(100)) - .80f) < .00001f,
			"Trainer and Commander scale relative disobedience reduction from 10% to 20%");
		Check(!ConstructMaterials.TryDecode(plainParts.Code + "!8", out _) && !ConstructMaterials.TryDecode(plainParts.Code + "!1!1", out _)
			&& Nearly(ConstructConditionRules.WearFactor(1f, 1), .9f / 1.1f)
			&& Nearly(ConstructConditionRules.WearFactor(0f, 0), 1f), "quality decoding and independent Mechanist wear reduction");
		Check(ConstructMaterial.ClearSelection("A0B00C",'0')=="ABC"
			&& ConstructMaterial.ClearSelection("AAA",'A')==""
			&& ConstructMaterial.ClearSelection("ABC",'0')=="ABC","Clear only the chosen ingredient and preserve mix order");
		Check(ConstructMaterial.RemainingSelection(150,30,200,0)==120
			&& ConstructMaterial.RemainingSelection(150,30,95,12)==83
			&& ConstructMaterial.RemainingSelection(5,5,45,2)==0
			&& ConstructMaterial.RemainingSelection(5,1,2,3)==0,"Material Max honors space, shared reservations and stock");
		var resizeFollower = new CompanionState { Controller = 42 };
		Check(resizeFollower.FollowingUnclaimed(42) && !resizeFollower.FollowingUnclaimed(7) && !resizeFollower.FollowingUnclaimed(0),"Unclaimed resize requires own follower");
		resizeFollower.Lost = true;
		Check(!resizeFollower.FollowingUnclaimed(42),"Lost followers cannot grant resize");
		resizeFollower.Lost = false;
		resizeFollower.Owner = 9;
		Check(!resizeFollower.FollowingUnclaimed(42),"Following does not override ownership");
		var offeredGems = new Dictionary<string,int> { ["GemstoneBlue"]=2,["AncientGemstoneGreen"]=3,["Diamond_TW"]=1 };
		Check(GemPayment.Value(GemPayment.Plan(100,offeredGems))==85 && GemPayment.Value(GemPayment.Plan(24,offeredGems))==20
			&& GemPayment.Plan(4,offeredGems).Count==0 && GemPayment.Value(offeredGems)==85,"Whole gems only, never spend excess");
		var proof = GemPayment.Gems.Select(g => offeredGems.TryGetValue(g.Id, out int count) ? count : 0).ToArray();
		Check(GemPayment.Validate(90,5,proof,out int gemDue)==null && gemDue==5
			&& GemPayment.Validate(90,4,proof,out _)!=null && GemPayment.Validate(84,100,proof,out _)!=null
			&& GemPayment.Validate(90,90,null,out gemDue)==null && gemDue==90, "Discounted gem and Dust payments");
		proof[0] = -1;
		Check(GemPayment.Validate(90,100,proof,out _)!=null,"Negative gem count");
		proof[0] = int.MaxValue;
		Check(GemPayment.Validate(90,100,proof,out _)!=null,"Overflowing gem count");
		offeredGems.Remove("Diamond_TW");
		Check(GemPayment.Value(GemPayment.Plan(30,offeredGems))==30,"Prefer three tens to a single 25");
		for(int mask=0;mask<256;mask++)
		{
			var candidates=new Dictionary<string,int>();
			var totals=new HashSet<int>{0};
			int k=0;
			foreach(var gem in GemPayment.Gems.GroupBy(g=>g.Value).Select(g=>g.First()))
			{
				int amount=(mask>>(k++*2))&3;
				candidates.Add(gem.Id,amount);
				for(int j=0;j<amount;j++) foreach(int v in totals.ToArray()) totals.Add(v+gem.Value);
			}
			for(int cost=0;cost<=125;cost++)
			{
				var bill=GemPayment.Plan(cost,candidates);
				Check(GemPayment.Value(bill)==totals.Where(v=>v<=cost).Max() && bill.All(pair=>pair.Value<=candidates[pair.Key]), "Optimal gem payment");
			}
		}
		var woodIron = FrameProfile.Calculate("06",2);
		Check(Nearly(woodIron.Blunt,.10f) && Nearly(woodIron.Slash,.025f) && Nearly(woodIron.Pierce,.125f)
			&& Nearly(woodIron.Fire,-.325f) && Nearly(woodIron.Frost,-.075f) && Nearly(woodIron.Lightning,.075f)
			&& Nearly(100*(1-woodIron.Fire),132.5f), "Mixed Form defenses and vulnerability");
		foreach (var brittle in new[]{("Obsidian",.80f),("Flint",.60f),("Crystal",.75f)})
		{
			var id=ConstructMaterial.Code(Array.FindIndex(ConstructMaterial.All,m=>m.Name==brittle.Item1));
			var profile=FrameProfile.Calculate(id.ToString(),1);
			Check(Nearly(profile.Blunt,-.20f) && Nearly(profile.Pierce,.25f) && profile.Slash==0
				&& Nearly(1+profile.CapacityDelta,brittle.Item2), "Brittle material profile");
		}
		Check(ConstructChassis.Find(8).Scale==.8f && ConstructChassis.Find(8).Health==1200, "Stone Golem size and HP");
		Check(ConstructMaterials.TryAssemble(new string('0',20),"H0.000.000.","9999",out var platedShell,3,plating:new string('Y',5))
			&& Nearly(platedShell.PlatingHealthBonus,.1f) && Nearly(platedShell.Frame.Slash,-.15f), "Chitin plating cannot double frame resistance");
		Check(!CoreFabrication.Valid("HAB.000.000.") && !CoreFabrication.Valid("HCC.000.000.") && CoreFabrication.Valid("HC0000.000.000.XYZ[")
			&& Nearly(CoreValue("HA.000.000.",CoreStat.Steal),.025f)
			&& Nearly(CoreValue("HB.000.000.",CoreStat.Lightning),.12f)
			&& Nearly(CoreValue("HC.000.000.XX",CoreStat.Regen),.025f)
			&& Nearly(CoreValue("HC.000.000.YZ[[",CoreStat.Durability),.18f), "Gemstone limit and full effects");
		Check(ModuleDefinition.All[ModuleKind.Storage].Recipe(1)["DeerHide"]==2
			&& ModuleDefinition.All[ModuleKind.Mobility].Recipe(3)["TrophyDeer"]==2
			&& ModuleDefinition.All[ModuleKind.Storm].Recipe(5)["Thunderstone"]==3
			&& ModuleDefinition.All[ModuleKind.Sacrificial].Recipe(5)["Frostwood"]==30
			&& ModuleDefinition.All[ModuleKind.Spirit].Recipe(3)["Silver"]==16
			&& ModuleDefinition.All[ModuleKind.Maintenance].Recipe(2)["Iron"]==10, "Tiered module ingredients merge before discount");
		string mixedCore = "1" + ConstructMaterial.Code(20) + "47";
		Check(CoreFabrication.Categories.Select(c => c.Options.Length).SequenceEqual(new[]{13,16,14,37}), "Core material catalog sizes");
		for (int count = 0; count <= 6; count++)
		{
			string selection = CoreFabrication.Encode(new[]{new string('5',count),"000","000",""});
			Check(CoreFabrication.Valid(selection) == (count >= 1 && count <= 5), "Heart minimum and maximum");
			if (count >= 1 && count <= 5)
			{
				var stats = CoreFabrication.Stats(selection);
				Check(Nearly(stats[(int)CoreStat.Damage], .08f*count) && Nearly(stats[(int)CoreStat.Health], .03f*count)
					&& Nearly(stats[(int)CoreStat.Durability], .12f*count) && Nearly(stats[(int)CoreStat.Wear], -.02f*count)
					&& Nearly(stats[(int)CoreStat.Cooldown], -.03f*count), "each Black Core gives its full five properties");
			}
		}
		float CoreValue(string code, CoreStat stat) => CoreFabrication.Stats(code)[(int)stat];
		Check(Nearly(CoreValue("H22222.000.000.", CoreStat.Damage), .05f)
			&& Nearly(CoreValue("H22222.000.000.", CoreStat.Fire), .05f)
			&& Nearly(CoreValue("H33333.000.222.", CoreStat.Lightning), .10f)
			&& Nearly(CoreValue("H0.000.222.", CoreStat.Lightning), 0f), "Heart elemental balance and copper casing");
		Check(Nearly(CoreValue("H11111.000.000.", CoreStat.FireRes), -.05f)
			&& Nearly(CoreValue("H0.000.000.EEE", CoreStat.Regen), .0099f)
			&& Nearly(CoreValue("H0.000.000.E", CoreStat.Regen), .0033f)
			&& Nearly(CoreValue("H1.000.000.", CoreStat.Regen), .01f), "Ancient Seed Heart and Infusion have independent effects");
		Check(ConstructMaterials.TryAssemble(new string('0',20), "H12.000.000.", "9999", out var coloredKit, 3)
			&& coloredKit.KitPreview().Contains("<color=#A3E394>+1% bonus fire damage</color>")
			&& coloredKit.KitPreview().Contains("<color=#FF9E96>-51% fire resistance</color>")
			&& GolemStatText.Factor("wear", .8f, true).Contains("#A3E394")
			&& !GolemStatText.Factor("wear", 1f, true).Contains("<color"), "kit preview distinguishes benefits, penalties, and neutral values");
		for (int rank = 1; rank <= CoreFabrication.MaxInfusions; rank++)
		{
			string coal = "H0.000.000." + new string('0',rank);
			Check(Nearly(CoreValue(coal,CoreStat.Fire), .01f*rank) && Nearly(CoreValue(coal,CoreStat.Wear), 0f), "per-Coal Infusion fire and wear");
			string surtling = "H0.000.000." + new string('W',rank);
			Check(CoreFabrication.Valid(surtling) && Nearly(CoreValue(surtling,CoreStat.Fire), .02f*rank) && Nearly(CoreValue(surtling,CoreStat.Wear), .02f*rank), "per-Surtling Core Infusion fire and wear");
			string freezeGland = "H0.000.000." + new string('4',rank);
			Check(Nearly(CoreValue(freezeGland,CoreStat.FrostRes), .05f*rank) && Nearly(CoreValue(freezeGland,CoreStat.FireRes), -.05f*rank) && Nearly(CoreValue(freezeGland,CoreStat.Frost), .02f*rank), "per-Freeze Gland Infusion resistance tradeoff and frost damage");
			string ooze = "H0.000.000." + new string('2',rank);
			Check(Nearly(CoreValue(ooze,CoreStat.Poison), .02f*rank) && Nearly(CoreValue(ooze,CoreStat.Wear), .02f*rank), "per-Ooze Infusion poison and wear");
			string bloodbags = "H0.000.000." + new string('H', rank);
			Check(Nearly(CoreValue(bloodbags, CoreStat.Steal), .005f * rank), "Bloodbag Infusion grants 0.5% life steal per item");
			string fangs = CoreFabrication.Encode(new[]{"22222","000","000",new string('I',rank)});
			Check(CoreFabrication.WithinInfusionRank(fangs,rank) && !CoreFabrication.WithinInfusionRank(fangs,rank-1)
				&& Nearly(CoreValue(fangs,CoreStat.CritChance), .01f*rank) && Nearly(CoreValue(fangs,CoreStat.CritDamage), .02f*rank)
				&& ConstructMaterials.TryAssemble(new string('0',20), fangs,"9999",out var fangKit,3)
				&& ConstructMaterials.TryDecode(fangKit.Code,out var restoredFangs) && restoredFangs.Part(ConstructPart.Core)==fangs,
				"Infusion rank, per-Fang scaling, and saved Core capacity");
		}
		foreach (int count in new[]{1, 3})
		{
			string infusionMix = "H0.000.000." + string.Concat(Enumerable.Repeat("5FG", count));
			Check(CoreFabrication.Valid(infusionMix) && Nearly(CoreValue(infusionMix, CoreStat.Cooldown), -.02f * count)
				&& Nearly(CoreValue(infusionMix, CoreStat.Spirit), .0267f * count) && Nearly(CoreValue(infusionMix, CoreStat.SpiritRes), .0333f * count)
				&& Nearly(CoreValue(infusionMix, CoreStat.Damage) - CoreValue("H0.000.000.", CoreStat.Damage), .02f * count) && Nearly(CoreValue(infusionMix, CoreStat.Wear), .02f * count)
				&& Nearly(CoreValue(infusionMix, CoreStat.Durability) - CoreValue("H0.000.000.", CoreStat.Durability), -.02f * count), "mixed Silver, Amber Pearl, and Ruby Infusions scale per item");
		}
		Check(Nearly(CoreValue("H0.770.000.", CoreStat.Durability), -.07f)
			&& Nearly(CoreValue("H0.770.000.", CoreStat.Damage), .0866f)
			&& Nearly(CoreValue("H0.770.000.", CoreStat.Wear), -.0666f)
			&& Nearly(CoreValue("H0.770.000.", CoreStat.Power), .04f), "two Crystal Structure units and a Greydwarf Eye Heart");
		Check(Nearly(CoreValue("H0.000.000.CCCCCCCC", CoreStat.Lightning), .48f)
			&& Nearly(CoreValue("H0.000.000.CCCCCCCC", CoreStat.Wear), .40f), "eight Thunderblood Essence Infusions stack linearly");
		string heartMix = "H88556.000.000.";
		var combinedHeart = CoreFabrication.Stats(heartMix);
		Check(Nearly(combinedHeart[(int)CoreStat.Damage],.37f) && Nearly(combinedHeart[(int)CoreStat.Health],.14f)
			&& Nearly(combinedHeart[(int)CoreStat.Durability],.80f) && Nearly(combinedHeart[(int)CoreStat.Wear],.12f)
			&& Nearly(combinedHeart[(int)CoreStat.Fire],.14f) && Nearly(combinedHeart[(int)CoreStat.FireRes],.16f)
			&& Nearly(combinedHeart[(int)CoreStat.FrostRes],-.14f) && Nearly(combinedHeart[(int)CoreStat.Direct],.015f)
			&& Nearly(combinedHeart[(int)CoreStat.Cooldown],-.06f), "mixed Heart acceptance example");
		Check(ConstructMaterials.TryAssemble(new string('0',20), heartMix+"0", "9999", out var infused, 3, resinJoints:true, jointExtras:"666664")
			&& ConstructMaterials.TryDecode(infused.WithRank(ConstructPart.Core,45).Code,out var savedInfused)
			&& savedInfused.Part(ConstructPart.Core)==heartMix+"0" && savedInfused.JointBindings=="66666" && savedInfused.Reinforcement=="4"
			&& savedInfused.QualityRank(ConstructPart.Core)==45 && Nearly(savedInfused.Core(CoreStat.Fire),.14f+.01f)
			&& Nearly(savedInfused.CoreDurability,1.8f), "Core, partial Infusion, Joint extras and crafting rank round trip");
		Check(!CoreFabrication.Valid("H0.00.000.") && !CoreFabrication.Valid("H0.000.00.") && !CoreFabrication.Valid("H0.000.000.00000000000")
			&& !CoreFabrication.Valid("H0.000.000.!"), "reject incomplete, overfull and unknown category selections");
		string migratedCore = AnimationCoreMaterials.Migrate(mixedCore);
		Check(AnimationCoreMaterials.Valid(migratedCore) && AnimationCoreMaterials.Migrated(migratedCore)
			&& AnimationCoreMaterials.Costs(migratedCore).SequenceEqual(AnimationCoreMaterials.Costs(mixedCore))
			&& AnimationCoreMaterials.Stats(migratedCore)==AnimationCoreMaterials.Stats(mixedCore), "legacy Core retains its complete bill and original power");
		var coreStats = AnimationCoreMaterials.Stats(mixedCore);
		var coreCosts = AnimationCoreMaterials.Costs(mixedCore).ToDictionary(cost => cost.Prefab, cost => cost.Count);
		Check(AnimationCoreMaterials.Valid(mixedCore) && !AnimationCoreMaterials.Valid("1000") && !AnimationCoreMaterials.Valid("7444")
			&& coreStats.Health == 1f && coreStats.Damage == 1f && Nearly(coreStats.AttackSpeed, 1.01f)
			&& coreCosts["SurtlingCore"] == 1 && coreCosts["AncientSeed"] == 1 && coreCosts["Resin"] == 5
			&& coreCosts["Tin"] == 1 && coreCosts["Copper"] == 1 && coreCosts["Silver"] == 1,
			"animation cores require a valid source and three protectors and average mixed metal effects");
		Check(ConstructMaterials.TryAssemble(new string('0', 20), "0444", "9999", out var eye, AnimationCoreMaterials.RecipeVersion)
			&& ConstructMaterials.TryDecode(eye.Code, out var savedEye) && savedEye.HealthFactor == 0.5f && savedEye.DamageFactor == 1f
			&& ConstructMaterials.TryAssemble(new string('0', 20), "5777", "9999", out var frost, AnimationCoreMaterials.RecipeVersion)
			&& ConstructMaterials.TryDecode(frost.Code, out var savedFrost) && Nearly(savedFrost.HealthFactor, 2.4f)
			&& savedFrost.DamageFactor == 2f && savedFrost.CoreDurability > savedEye.CoreDurability,
			"source power, protection and core recipe version survive a save round trip");
		Check(ConstructMaterials.TryDecode("2222222211112222", out var originalConstruct)
			&& ConstructMaterials.TryAssemble(originalConstruct.Part(ConstructPart.Chassis), mixedCore, originalConstruct.Part(ConstructPart.Joints),
				out var newCoreOnLegacy, AnimationCoreMaterials.RecipeVersion, preservedLegacyParts: originalConstruct.LegacyPartsExcept(ConstructPart.Core))
			&& ConstructMaterials.TryDecode(newCoreOnLegacy.Code, out var recoveredConstruct)
			&& Nearly(recoveredConstruct.HealthFactor, originalConstruct.HealthFactor)
			&& Nearly(recoveredConstruct.SpeedFactor, originalConstruct.SpeedFactor)
			&& recoveredConstruct.LegacyRepairWood(ConstructPart.Joints) == originalConstruct.LegacyRepairWood(ConstructPart.Joints),
			"replacing a legacy construct's core preserves its original chassis and joints");
		Check(legacyMaterials.Majority.Prefab == "Wood" && Nearly(legacyMaterials.HealthFactor, 1f)
			&& Nearly(legacyMaterials.DamageFactor, 1f) && Nearly(legacyMaterials.SpeedFactor, 1f), "legacy constructs and kits retain Wood stats");
		string woodChassis = new string('0', 20);
		Check(!ConstructMaterials.TryCompletePart(ConstructPart.Chassis, "", "", out _)
			&& !ConstructMaterials.TryCompletePart(ConstructPart.Chassis, "", new string('0', 19), out _)
			&& ConstructMaterials.TryCompletePart(ConstructPart.Chassis, "", woodChassis, out var builtChassis) && builtChassis == woodChassis
			&& ConstructMaterials.TryCompletePart(ConstructPart.Chassis, "00000", new string('2', 15), out var finishedBlank)
			&& finishedBlank == "00000" + new string('2', 15)
			&& ConstructMaterials.TryCompletePart(ConstructPart.Core, "1111", "", out var savedCore) && savedCore == "1111"
			&& ConstructMaterials.TryCompletePart(ConstructPart.Joints, "88", "9A", out var savedJoints) && savedJoints == "889A"
			&& !ConstructMaterials.TryCompletePart(ConstructPart.Joints, "88", "02", out _)
			&& ConstructMaterials.TryAssemble(finishedBlank, savedCore, savedJoints, out _),
			"assembly validates complete slots and combines planned fittings with previously crafted parts");
		Check(ConstructMaterials.TryAssemble("00000" + new string('2', 15), "1111", "89AB", out var mixed)
			&& mixed.Count(0) == 5 && mixed.Count(2) == 15 && mixed.Majority.Prefab == "Stone"
			&& Nearly(mixed.HealthFactor, 1.375f) && Nearly(mixed.WeightFactor, 1.2875f)
			&& Nearly(mixed.DamageFactor, 1.09f + .015f) && Nearly(mixed.AttackSpeedFactor, 1.0475f),
			"chassis fittings alone name the construct and contribute to HP, damage and mass");
		Check(ConstructMaterials.TryAssemble(woodChassis, "7777", "BBBB", out var modified)
			&& Nearly(modified.HealthFactor, 1f) && Nearly(modified.DamageFactor, 1.126f) && Nearly(modified.SpeedFactor, 1.08f)
			&& ConstructMaterials.TryDecode(modified.Code, out var saved) && saved.Code == modified.Code,
			"core and joint materials change independent stats and round-trip");
		Check(ConstructMaterials.TryAssemble(new string('1', 10) + new string('0', 10), "7777", "9999", out var tied) && tied.Majority.Prefab == "Wood"
			&& !ConstructMaterials.TryAssemble(woodChassis, "003", "8888", out _)
			&& !ConstructMaterials.TryAssemble("8" + new string('0', 19), "0000", "8888", out _)
			&& !ConstructMaterials.TryDecode("0123456701234568", out _)
			&& !ConstructMaterial.CanFit(ConstructPart.Joints, 2) && ConstructMaterial.CanFit(ConstructPart.Joints, 12),
			"material naming is stable on ties and assembly rejects incomplete or invalid mixes");
		Check(ConstructMaterials.TryDecode("0000222200000000", out var originalKit) && originalKit.Legacy
			&& originalKit.Majority.Prefab == "Wood" && Nearly(originalKit.HealthFactor, 1.20f)
			&& originalKit.CoreRecipeVersion == 1 && legacyMaterials.CoreRecipeVersion == 0
			&& ConstructMaterials.TryAssemble(woodChassis, "0000", "8888", out var withOldCore, coreRecipeVersion: 0)
			&& ConstructMaterials.TryDecode(withOldCore.Code, out var oldCoreSaved) && oldCoreSaved.CoreRecipeVersion == 0,
			"existing kits retain their original stats and core costs follow the fitted part across assembly and reload");
		Check(ConstructMaterials.RepairUnits(20, 50f) == 10 && ConstructMaterials.RepairUnits(3, 99f) == 1
			&& ConstructMaterials.RepairUnits(20, 0f) == 20 && ConstructMaterials.RepairUnits(20, 100f) == 0,
			"repairs scale up to the full recipe");
		Check(JointMaterials.Bindings.Length == 13 && JointMaterials.Hides.Length == 12 && JointMaterials.Reinforcements.Length == 15, "complete Joint catalogs");
		string linen = new string(ConstructMaterial.Code(Array.FindIndex(JointMaterials.Bindings, m => m.Prefab == "LinenThread")), 5);
		char spring = ConstructMaterial.Code(Array.FindIndex(JointMaterials.Reinforcements, m => m.Prefab == "MechanicalSpring"));
		string wolfHides = new string(ConstructMaterial.Code(Array.FindIndex(ConstructMaterial.All, m => m.Prefab == "WolfPelt")), 4);
		string mix = linen + new string(spring, 3);
		Check(ConstructMaterials.TryAssemble(woodChassis, "1111", wolfHides, out var expanded, resinJoints: true, jointExtras: mix)
			&& ConstructMaterials.TryDecode(expanded.WithRank(ConstructPart.Joints, 19).Code, out var savedJoint) && savedJoint.QualityRank(ConstructPart.Joints) == 19
			&& savedJoint.JointBindings + savedJoint.Reinforcement == mix && Nearly(expanded.SpeedFactor, 1.33f) && Nearly(expanded.AttackSpeedFactor, 1.35f)
			&& Nearly(expanded.HealthFactor, 1.08f) && Nearly(expanded.JointArmor, .02f) && Nearly(expanded.Joint(JointStat.Crit), .05f)
			&& Nearly(expanded.Joint(JointStat.Dodge), .05f) && Nearly(expanded.JointConditionCost, .8f / 1.4f), "fabricated Joint mix survives save with exact material properties");
		for (int nails = 0; nails <= 3; nails++)
		{
			string extras = linen + new string('4', nails);
			Check(ConstructMaterials.TryAssemble(woodChassis, "1111", wolfHides, out var partial, resinJoints:true, jointExtras:extras)
				&& Nearly(partial.Joint(JointStat.Durability), .20f*nails), "partial reinforcement uses full denominator");
		}
		Check(!ConstructMaterials.ValidJointExtras("00000!") && !ConstructMaterials.ValidJointExtras("000000000"), "malformed Joint materials rejected");
		string trollJoints = new string(ConstructMaterial.Code(Array.FindIndex(ConstructMaterial.All, material => material.Prefab == "TrollHide")), 4);
		Check(ConstructMaterials.TryAssemble(woodChassis, "1111", trollJoints, out var plated, plating: "44444", resinJoints: true)
			&& ConstructMaterials.TryDecode(plated.Code, out var platedSave) && platedSave.Plating == "44444" && platedSave.ResinJoints
			&& platedSave.ChassisName == "Copper plated Wood Greydwarf" && Nearly(platedSave.HealthFactor, 1.20f)
			&& platedSave.DisplayName("Bobby", false) == "Copper plated Wood Bobby" && platedSave.DisplayName("Bobby", true) == "Bobby"
			&& platedSave.DisplayName("", true) == "Greydwarf"
			&& Nearly(platedSave.Armor, 0.13f) && platedSave.WeightFactor > 0.5f && platedSave.SpeedFactor < 1f
			&& !ConstructMaterials.TryAssemble(woodChassis, "1111", trollJoints, out _, plating: "4444")
			&& !ConstructMaterials.TryAssemble(woodChassis, "1111", trollJoints, out _, plating: "40000")
			&& !ConstructMaterials.TryAssemble(woodChassis, "1111", "8888", out _, resinJoints: true),
			"plating and hides keep their separate materials, recipe, name, and stats in the saved construct");
		Check(ConstructMaterials.TryAssemble(woodChassis, "1111", trollJoints, out var bare, resinJoints: true)
			&& ConstructMaterials.TryAssemble(woodChassis, "1111", trollJoints, out var mixedPlates, plating: "44666", resinJoints: true)
			&& Nearly(bare.PlatingHealthBonus, 0f) && Nearly(bare.HealthFactor, 1.10f)
			&& Nearly(mixedPlates.PlatingHealthBonus, .148f) && Nearly(mixedPlates.HealthFactor, bare.HealthFactor + .148f)
			&& Nearly(mixedPlates.Armor, bare.Armor + .148f), "mixed plates add HP and defense in proportion to each fitted metal");
		var partSupplies = new Dictionary<string, int> { ["Wood"] = 20, ["Copper"] = 5 };
		var fullSalvage = ConstructMaterials.Salvage(partSupplies, 100f);
		var brokenSalvage = ConstructMaterials.Salvage(partSupplies, 0f);
		Check(fullSalvage.Values.Sum() == 12 && brokenSalvage.Values.Sum() == 2
			&& fullSalvage["Wood"] <= 20 && fullSalvage["Copper"] <= 5,
			"salvage returns about half from intact parts and under a tenth from broken parts");
		var at100 = ConstructMaterials.CreatorBonuses(100f);
		var at300 = ConstructMaterials.CreatorBonuses(300f);
		var at500 = ConstructMaterials.CreatorBonuses(500f);
		Check(ConstructMaterials.CreatorBonuses(-10f) == (0f, 0f)
			&& Nearly(at100.Health, 0.30f) && Nearly(at100.Damage, 0.10f)
			&& Nearly(at300.Health, 0.65f) && Nearly(at300.Damage, 0.20f)
			&& Nearly(at500.Health, 1f) && Nearly(at500.Damage, 0.30f)
			&& ConstructMaterials.CreatorBonuses(900f) == at500,
			"Artificer creation bonuses interpolate between level 0, 100 and 500 and cap beyond 500");
		CheckRations();
		Check(RevivalDutyRules.Cooldown(1) == 300 && RevivalDutyRules.Cooldown(2) == 295
			&& RevivalDutyRules.Cooldown(57) == 20 && RevivalDutyRules.Cooldown(58) == 15 && RevivalDutyRules.Cooldown(int.MaxValue) == 15,
			"Revival Duty has a five-minute base cooldown and a fifteen-second floor");
		Check(RevivalDutyRules.Allows(RevivalTargets.KeeperPlayers, player: true, personal: true)
			&& !RevivalDutyRules.Allows(RevivalTargets.KeeperPlayers, player: true, personal: false)
			&& RevivalDutyRules.Allows(RevivalTargets.OtherPlayers, player: true, personal: false)
			&& !RevivalDutyRules.Allows(RevivalTargets.OtherPlayers, player: true, personal: true)
			&& RevivalDutyRules.Allows(RevivalTargets.Companions, player: false, personal: true)
			&& !RevivalDutyRules.Allows(RevivalTargets.Companions, player: false, personal: false)
			&& RevivalDutyRules.Allows(RevivalTargets.OtherCompanions, player: false, personal: false)
			&& !RevivalDutyRules.Allows(RevivalTargets.OtherCompanions, player: false, personal: true)
			&& RevivalDutyRules.Mode(3 | RevivalDutyRules.AutomaticBit) == RevivalTargets.Default
			&& RevivalDutyRules.Mode(RevivalDutyRules.VersionedBit) == RevivalTargets.None,
			"Revival Duty target checkboxes are independent and migrate legacy settings");
		var heldRest = new SummonRestMark();
		Check(heldRest.Sustains(11L, 42L, 3L) && heldRest.Matches(11L, 42L, 3L) && !heldRest.Matches(11L, 42L, 4L)
			&& !heldRest.Matches(12L, 42L, 3L) && !heldRest.Matches(11L, 0L, 3L) && heldRest.Sustains(11L, 43L, 4L),
			"held Sustain keeps the original cast and stops when the summon takes damage or changes handler");
		var grant = new HeldSummonRest();
		Check(!grant.Update(42L, false, false, 9d) && grant.Cast == 0L
			&& grant.Update(42L, false, true, 10d) && grant.Cast == 42L
			&& grant.Update(0L, true, false, 11d) && grant.Update(0L, true, true, 12d)
			&& grant.Update(0L, true, true, 600d), "held Sustain survives a missed warmth sample when the caster stops");
		var damagedGrant = grant;
		var restoredGrant = new HeldSummonRest();
		restoredGrant.Restore(grant.Cast);
		restoredGrant.Reconnect(2000d);
		var coldGrant = restoredGrant;
		foreach (bool online in new[] { false, true })
		foreach (bool sustained in new[] { false, true })
		{
			var reason = SummonLifetimeRules.PauseReason(41, online, false, sustained);
			Check(SummonLifetimeRules.Sustained(reason) == sustained && SummonLifetimeRules.OfflinePaused(reason) == !online &&
				SummonLifetimeRules.TimerRuns(online, reason) == (online && !sustained),
				"Independent offline and Sustain pauses, online=" + online + ", sustained=" + sustained);
		}
		var offlineGrant = restoredGrant;
		var handoff = restoredGrant;
		Check(handoff.Update(0, true, true, 2001d) && handoff.Update(0, true, false, 2008d)
			&& handoff.Update(0, true, true, 2011d) && handoff.Cast == 42L
			&& !handoff.Update(0, true, false, 2015d), "A cached warm sample must not cancel the reconnect window or extend it forever");
		var interrupted = restoredGrant;
		Check(!interrupted.Update(0, false, true, 2001d) && interrupted.Cast == 0,
			"Reconnect cannot preserve a released, damaged or transferred summon");
		var savedMark = new SummonRestMark();
		savedMark.Sustains(41, offlineGrant.Cast, 7);
		Check(savedMark.Matches(41, offlineGrant.Cast, 7) &&
			SummonLifetimeRules.PauseReason(41, false, false, offlineGrant.Update(0, true, false, 2001d)) == SustainState.HeldOffline &&
			SummonLifetimeRules.PauseReason(41, false, false, offlineGrant.Update(0, true, true, 2010d)) == SustainState.HeldOffline &&
			SummonLifetimeRules.PauseReason(41, true, false, offlineGrant.Update(0, true, true, 2200d)) == SustainState.Active &&
			!savedMark.Matches(41, offlineGrant.Cast, 8) && !savedMark.Matches(42, offlineGrant.Cast, 7),
			"Host reload keeps held Sustain visible through offline and rejoin without offline rewards");
		Check(SummonLifetimeRules.PauseReason(41, false, false, offlineGrant.Update(0, true, false, 2210d)) == SustainState.Offline &&
			offlineGrant.Cast == 0, "A cold fireplace ends a held grant even while the handler is offline");
		Check(restoredGrant.Cast == 42L && restoredGrant.Update(0, true, false, 2006d)
			&& restoredGrant.Update(0, true, true, 2009d) && !restoredGrant.Update(0, false, true, 2010d)
			&& !coldGrant.Update(0, true, false, 2013d), "Rejoined held summons wait briefly for fire sync, never bypass Hold or damage");
		Check(!damagedGrant.Update(0L, false, true, 601d) && damagedGrant.Cast == 0L
			&& !grant.Update(0L, true, false, 604d) && grant.Cast == 0L
			&& !grant.Update(0L, false, true, 605d), "damage or releasing Hold ends Sustain immediately, and expired heat needs a new cast");
		Check(SummonLifetimeRules.HasRestFuel(false, 2f, 40f, 79d) && !SummonLifetimeRules.HasRestFuel(false, 2f, 40f, 80d)
			&& !SummonLifetimeRules.HasRestFuel(false, 0f, 40f, 0d) && SummonLifetimeRules.HasRestFuel(true, 0f, 40f, 800d),
			"unloaded resting areas follow native fireplace fuel and elapsed world time");
		Check(Nearly(CreatureTrainingRules.CareFraction(100f, 500f), 0.2f)
			&& Nearly(CreatureTrainingRules.CareFraction(100f, 2000f), 0.06f)
			&& Nearly(CreatureTrainingRules.CareFraction(100f, 8000f), 0.03f)
			&& CreatureTrainingRules.CareFraction(160f, 8000f) < CreatureTrainingRules.CareAwardThreshold
			&& CreatureTrainingRules.CareFraction(170f, 8000f) >= CreatureTrainingRules.CareAwardThreshold,
			"small creatures retain their care rate and smaller hits build toward a tank's care award");
		Check(CreatureTrainingRules.CareFraction(-1f, 8000f) == 0f && CreatureTrainingRules.CareFraction(3f, float.NaN) == 0f,
			"invalid or negative health changes do not earn care XP");
		var split = new CreatureTrainingRecord();
		var careCurve = new TrainingCurve(10f, 10f, 1f);
		Check(CreatureTrainingRecord.RestInterval(300,30,.15f)==255 && CreatureTrainingRecord.RestInterval(60,60,.15f)==60,
			"Focus reduces ability timers while respecting minimum cooldowns");
		var timerTraining = new CreatureTrainingRecord();
		timerTraining.Award(new TrainingAward(0,.2f,TrainingActivity.FocusPractice),careCurve,careCurve,1,100);
		Check(Nearly(timerTraining.Attributes[(int)CreatureAttribute.Focus].XP,.2f) && timerTraining.LifetimeXP == 0f
			&& timerTraining.Assists == 0 && timerTraining.Attributes[(int)CreatureAttribute.Potency].XP == 0f,
			"timer practice grants only Focus");
		var mountPractice = new CreatureTrainingRecord();
		mountPractice.Award(new TrainingAward(0,.2f,TrainingActivity.MountedJump),careCurve,careCurve,1,100);
		mountPractice.Award(new TrainingAward(0,1f,TrainingActivity.MountedSwim),careCurve,careCurve,1,100);
		var exercised = CreatureTrainingRecord.Decode(mountPractice.Encode());
		Check(Nearly(exercised.Attributes[(int)CreatureAttribute.Agility].XP,.2f) &&
			Nearly(exercised.Attributes[(int)CreatureAttribute.Endurance].XP,1f) &&
			exercised.Attributes[(int)CreatureAttribute.Riding].XP == 0 && exercised.XP==0 && exercised.LifetimeXP==0,
			"mounted practice persists without general or duplicate Riding XP");
		Check(exercised.AwardRide(20000,20,20,2,100) && exercised.Attributes[12].Natural==0 &&
			Nearly(exercised.Attributes[12].XP,10) && exercised.AwardRide(20000,20,20,2,100) &&
			exercised.Attributes[12].Natural==1 && exercised.Attributes[12].XP==0,"first rank after 400 m");
		split.Award(new TrainingAward(0, 8, TrainingActivity.Injury, secondary: .25f), careCurve, careCurve, 1, 100);
		split.Award(new TrainingAward(0, 8, TrainingActivity.Combat, secondary: .75f), careCurve, careCurve, 1, 100);
		split.Award(new TrainingAward(0, 1, TrainingActivity.Rest), careCurve, careCurve, 1, 100);
		split.Award(new TrainingAward(0, 1, TrainingActivity.Harvest), careCurve, careCurve, 1, 100);
		var a = CreatureTrainingRecord.Decode(split.Encode()).Attributes;
		Check(Nearly(a[3].XP,5.1f) && Nearly(a[7].XP,1.7f) && Nearly(a[1].XP,1.2f) && Nearly(a[9].XP,3.6f)
			&& a[8].XP == 1 && a[10].XP == .5f && a[11].XP == 1, "typed defense, ranged share, Rest and work persist independently");
		Check(AbilityProgression.BeastUtilityDuration(1) == 30L && AbilityProgression.BeastUtilityDuration(5) == 50L
			&& AbilityProgression.BeastUtilityCooldown(1) == 180 && AbilityProgression.BeastUtilityCooldown(5) == 160
			&& AbilityProgression.BeastUtilityCooldown(40) == 0, "Beastmaster utility duration and per-companion cooldown");
		Check(Nearly(AbilityProgression.TreasureRange(1), 0.8f) && Nearly(AbilityProgression.TreasureRange(5), 1f)
			&& AbilityProgression.TreasureRange(6) > 1f && AbilityProgression.TreasureRange(25) > AbilityProgression.TreasureRange(6),
			"Treasure Hunter reaches Wishbone range at rank five");
		var mountain = CreatureTraits.Find(CreatureTrait.MountainClimber);
		for (int rank = 1; rank <= 3; rank++)
		{
			var (effects, scale) = mountain.AtRank(rank);
			Check(effects[0].Effect == TraitEffect.Climbing && Nearly(effects[0].Fraction * scale, 0.05f * rank), "Mountain Climber rank bonus");
		}
		int best = AbilityProgression.BestLevel(0, 4.9f);
		Check(best == 4 && AbilityProgression.BestLevel(best, 2f) == 4 && AbilityProgression.BestLevel(best, 4f) == 4
			&& AbilityProgression.BestLevel(best, 7f) == 7, "ability points follow new whole-level records and survive skill loss");
		Check(AbilityProgression.Price(0, 0) == 0 && AbilityProgression.Price(0, 1) == 3
			&& AbilityProgression.Price(0, 2) == 3 && AbilityProgression.Price(1, 0) == 3 && AbilityProgression.Price(2, 30) == 3
			&& AbilityProgression.Spent(0, 3) == 6 && AbilityProgression.Spent(2, 3) == 9,
			"starters are available immediately and paid unlocks and upgrades have the same price");
		Check(AbilityProgression.Price(3, 0) == 3 && AbilityProgression.Price(3, 1) == 0
			&& AbilityProgression.Spent(3, 1) == 3, "Sustain is a one-time purchase from the Summoner budget");
		var soul = SummonActionRules.Default;
		var areaCost = soul.SoulCost(0f, individual: false);
		var individualCost = soul.SoulCost(0f, individual: true);
		var discountedCost = soul.SoulCost(100f, individual: false);
		var discountedIndividual = soul.SoulCost(100f, individual: true);
		var minimumCost = soul.SoulCost(500f, individual: true);
		Check(Nearly(areaCost.Eitr, 25f) && Nearly(areaCost.Health, 0.25f)
			&& Nearly(individualCost.Eitr, 20f) && Nearly(individualCost.Health, 0.20f)
			&& Nearly(discountedCost.Eitr, 21f) && Nearly(discountedCost.Health, 0.21f)
			&& Nearly(discountedIndividual.Eitr, 16f) && Nearly(discountedIndividual.Health, 0.16f)
			&& Nearly(minimumCost.Eitr, 5f) && Nearly(minimumCost.Health, 0.05f),
			"Soul Link discounts both resources for a focused cast and for Summoner skill, with separate cost floors");
		Check(Nearly(AbilityProgression.SoulFraction(soul.HealFraction, 1), 0.08f)
			&& Nearly(AbilityProgression.SoulFraction(soul.HealFraction, 3), 0.09f)
			&& AbilityProgression.SoulCooldown(soul.Cooldown, 1) == 40f && AbilityProgression.SoulCooldown(soul.Cooldown, 3) == 39f,
			"Soul Link starts at eight percent and the first two upgrades add half a point each");
		Check(Nearly(AbilityProgression.BindMultiplier(1), 1f) && Nearly(AbilityProgression.BindMultiplier(3), 1.10f)
			&& AbilityProgression.BindCooldown(1) == 60 && AbilityProgression.BindCooldown(3) == 58 && AbilityProgression.BindCooldown(61) == 0
			&& Nearly(AbilityProgression.WardFraction(1), 0.10f) && Nearly(AbilityProgression.WardFraction(3), 0.14f)
			&& AbilityProgression.WardDuration(1) == 20 && AbilityProgression.WardDuration(3) == 22,
			"Bind Circle and Soul Ward scale their effects and durations from the rank-one balance");
		Check(Nearly(AbilityProgression.SubsumeFraction(1), 0.10f) && Nearly(AbilityProgression.SubsumeFraction(5), 0.14f)
			&& AbilityProgression.SubsumeFraction(100) == 1f && AbilityProgression.SubsumeCooldown(1) == 60
			&& AbilityProgression.SubsumeCooldown(5) == 56 && AbilityProgression.SubsumeCooldown(61) == 0,
			"Subsume adds one percentage point of recovery and removes one second of cooldown per rank");
		var ward = new AbilityCost(25f, 0.10f, 40f);
		var wardGroup = ward.ForTargets(3);
		Check(Nearly(wardGroup.Eitr, 3f * ward.Eitr) && Nearly(wardGroup.Health, 3f * ward.Health)
			&& Nearly(AbilityCost.UnusedShare(3, 2), 1f / 3f) && AbilityCost.UnusedShare(3, 0) == 1f
			&& AbilityCost.UnusedShare(3, 3) == 0f && AbilityCost.UnusedShare(0, 1) == 0f,
			"group spells multiply the discounted price and refund only the unsuccessful share");
		Check(AbilityProgression.TryUnpack(AbilityProgression.Pack(15, 2, 3, 1), out var branch)
			&& branch == (15, 2, 3, 1) && !AbilityProgression.TryUnpack(AbilityProgression.Pack(14, 2, 3, 1), out _)
			&& AbilityProgression.TryUnpack(AbilityProgression.Pack(3, 1, 0, 1), out _),
			"rank validation enforces the shared point budget with no separate skill thresholds");
		Check(AbilityProgression.TryUnpack(AbilityProgression.Pack(0, 0, 0, 0), out var newStarter, legacy: true)
			&& newStarter == (0, 1, 0, 0) && AbilityProgression.TryUnpack(AbilityProgression.Pack(25, 3, 1, 1), out var migrated, legacy: true)
			&& migrated == (25, 3, 1, 1),
			"migration grants free starters and preserves existing ranks and highest levels");
		string savedBranch = AbilityProgression.SaveBranch(500, 4, 123.625d, 150, 4, 1);
		Check(AbilityProgression.TryReadBranch(savedBranch, out var updatedBranch) && updatedBranch == (500, 4, 123.625d, 150, 4, 1)
			&& AbilityProgression.TryReadBudget("504,150,4,1", out var remoteBranch) && remoteBranch == (504, 150, 4, 1)
			&& !AbilityProgression.TryReadBudget("504,175,4,1", out _) && !AbilityProgression.TryReadBudget("2147483647,2147483647,1,1", out _),
			"high ranks survive saved and network round trips and the full point budget is checked without overflow");
		for (int rank=1; rank<=11; rank++)
		{
			Check(AbilityProgression.RecallAward(100,rank)==89+rank && AbilityProgression.RecallAward(0,rank)==0
				&& AbilityProgression.RecallAward(int.MaxValue,rank)==(int)((long)int.MaxValue*(89+rank)/100),
				"Spirit Recall uses only the eligible award and does not overflow at the highest rank");
			Check(AbilityProgression.ForageSlots(rank)==2+Math.Min(10,rank) && AbilityProgression.ForageRadius(rank)==13+Math.Min(10,rank),
				"Forage gains one slot and one metre per rank up to rank ten");
		}
		int extraPoints = 0;
		double practiceXP = 0d;
		AbilityProgression.AdvancePractice(ref extraPoints, ref practiceXP, 2190f);
		Check(extraPoints == 2 && practiceXP == 90d && AbilityProgression.PracticeXPRequired(extraPoints) == 1200d,
			"repeatable point progress carries excess XP and each later point costs more");
		for(int r=1;r<=20;r++)
		{
			Check(AbilityProgression.RestDuration(r)==12+2*(r-1) && AbilityProgression.RestCooldown(r)==123-3*r
				&& Nearly(AbilityProgression.RestHealRate(r),(.4f+.1f*r)/100),"gradual Rest progression");
			Check(AbilityProgression.SubsumeAward(100,r)==Math.Min(95,79+r),"Subsume recovery progression");
		}
		Check(Nearly(AbilityProgression.RestHeal(40f, 100f, 1), .5f)
			&& Nearly(AbilityProgression.RestHeal(40f, 100f, 1, 1.5f), .75f)
			&& Nearly(AbilityProgression.RestHeal(99.75f, 100f, 1, 1.5f), .25f)
			&& Nearly(AbilityProgression.RestHeal(99f, 100f, 3), .7f)
			&& AbilityProgression.RestHeal(100f, 100f, 1) == 0f,
			"Rest heals missing HP without requiring injury credit or exceeding maximum health");
		Check(AbilityProgression.RestDuration(1) == 12 && AbilityProgression.RestDuration(2) == 14
			&& AbilityProgression.RestDuration(3) == 16 && AbilityProgression.RestDuration(4) == 18
			&& AbilityProgression.RestCooldown(1) == 120 && AbilityProgression.RestCooldown(3) == 114
			&& AbilityProgression.RestCooldown(100) == 5
			&& Nearly(AbilityProgression.RestHealRate(2), .006f) && Nearly(AbilityProgression.RestHealRate(3), .007f),
			"Rest gains three seconds and 0.1 percentage points per rank, with a five-second cooldown floor");
		Check(AbilityProgression.WorkTargets(1) == 1 && AbilityProgression.WorkTargets(3) == 3
			&& AbilityProgression.WorkTargets(int.MaxValue) == AbilityProgression.MaxWorkTargets
			&& AbilityProgression.WorkDuration(1) == 20 && AbilityProgression.WorkDuration(3) == 30
			&& AbilityProgression.WorkDuration(int.MaxValue) == 180,
			"Work Detail gains one mark and five seconds per rank up to its bounded limits");
		Check(AbilityProgression.StaffObjectMarks == 3 && AbilityProgression.StaffWorkTargets(1) == 1
			&& AbilityProgression.StaffWorkTargets(2) == 2 && AbilityProgression.StaffWorkTargets(int.MaxValue) == 3,
			"the base staff has three object slots, and Work Detail can submit at most one job per rank within that limit");
		Check(AbilityProgression.SoulFraction(soul.HealFraction, 100) < 0.18f && AbilityProgression.SoulFraction(soul.HealFraction, 100) > AbilityProgression.SoulFraction(soul.HealFraction, 10) && AbilityProgression.SoulCooldown(soul.Cooldown, 100) >= 30f
			&& AbilityProgression.HaulCapacity(4) == 6 && AbilityProgression.HaulCapacity(6) == 8 && AbilityProgression.HaulCapacity(7) == 9
			&& AbilityProgression.HaulCapacity(14) == 16 && AbilityProgression.HaulCapacity(22) == 24 && AbilityProgression.HaulCapacity(30) == 32
			&& AbilityProgression.HaulCapacity(int.MaxValue) == AbilityProgression.MaximumCargoSlots
			&& AbilityProgression.HaulDuration(1) == 5L && AbilityProgression.HaulDuration(20) == 5L
			&& AbilityProgression.TrailStaminaSavings(1000) < 1f && AbilityProgression.PackFollowupBonus(4) > AbilityProgression.PackFollowupBonus(3),
			"abilities progress beyond rank three while healing, storage and stamina savings stay bounded");
		Check(Nearly(AbilityProgression.RestBondMultiplier(0f), 1f)
			&& Nearly(AbilityProgression.RestBondMultiplier(50f), 1.05f)
			&& Nearly(AbilityProgression.RestBondMultiplier(100f), 1.10f)
			&& Nearly(AbilityProgression.RestBondMultiplier(120f), 1.10f),
			"Rest's bonus from the handler's Bond scales to a maximum of ten percent");
		CheckSpecializations();
		CheckSummonLifetime();
		CheckSummonActions();
		CheckFading();
		CheckCreatureNames();
		CheckStatPreviewText();
		CheckTamedProgression();
		CheckCreatureTraining();
		CheckTacticalOrders();
		CheckLostFollowers();
		CheckPayouts();
		CheckCommunityClaims();
		var parkedBeast = new CompanionState { Owner=1 };
		Check(Rules.CanRestParked(1,parkedBeast) && !Rules.CanRestParked(2,parkedBeast)
			&& !Rules.CanGiveTacticalOrder(1,parkedBeast,0)
			&& !Rules.CanRestParked(1,new CompanionState {Owner=1,Borrower=2})
			&& !Rules.CanRestParked(1,new CompanionState {Owner=1,Controller=2})
			&& !Rules.CanRestParked(1,new CompanionState {Owner=1,Lost=true})
			&& !Rules.CanRestParked(1,new CompanionState {Owner=1,Community=true})
			&& !Rules.CanRestParked(1,new CompanionState {Owner=1,Summon=1}), "only parked personal beasts get the extra Rest permission");
		CheckBondsAndTransfer();
		var empty = new CompanionState();
		Check(Decide(Command.Claim, 1, empty, out var owned, actorName: "Owner") == null && owned.Owner == 1 && owned.OwnerName == "Owner" && owned.Controller == 0, "claim independent of follow");
		Check(Decide(Command.Claim, 2, owned, out _) != null, "cannot steal claim");
		Check(Decide(Command.Follow, 2, owned, out _) != null, "cannot command other owner's tame");
		Check(Decide(Command.Follow, 1, owned, out var following) == null && following.Controller == 1, "owner follow");
		Check(Decide(Command.Wander, 1, following, out var stay) == null && stay.Owner == 1 && stay.Controller == 0, "stay preserves claim");
		Check(empty.Handler == 0 && owned.Handler == 1
			&& new CompanionState { Owner = 1, Borrower = 2 }.Handler == 2
			&& new CompanionState { Owner = 1, Borrower = 2, Controller = 3 }.Handler == 3,
			"companion credit goes to the active controller, then borrower, then owner");
		var unclaimedPortal = new CompanionState { Controller = 1 };
		Check(RecallRules.AllowsPortalFollow(following, 1, false)
			&& RecallRules.AllowsPortalFollow(unclaimedPortal, 1, false)
			&& !RecallRules.AllowsPortalFollow(unclaimedPortal, 2, false)
			&& !RecallRules.AllowsPortalFollow(unclaimedPortal, 1, true)
			&& !RecallRules.AllowsPortalFollow(stay, 1, false)
			&& !RecallRules.AllowsPortalFollow(empty, 1, false), "stale portal orders cannot override current follow or Hold");
		Check(RecallRules.CanRecall(following, 1, true) && !RecallRules.CanRecall(stay, 1, true)
			&& RecallRules.CanRecall(stay, 1, false) && !RecallRules.CanRecall(empty, 1, false)
			&& !RecallRules.CanRecall(new CompanionState { Owner = 1, AwaitingSlot = true }, 1, false), "staff and monument use distinct recall eligibility");
		var borrowedRecall = new CompanionState { Summon = 1, Owner = 1, Borrower = 2, Controller = 2 };
		Check(RecallRules.CanRecall(borrowedRecall, 2, true) && !RecallRules.CanRecall(borrowedRecall, 2, false)
			&& !RecallRules.CanRecall(borrowedRecall, 1, false) && !RecallRules.CanRecall(borrowedRecall, 1, true),
			"borrowers can call their active followers with the staff and the monument preserves active loans");
		Check(RecallRules.CanCallFallen(following, 1) && RecallRules.CanCallFallen(stay, 1)
			&& !RecallRules.CanCallFallen(stay, 2) && !RecallRules.CanCallFallen(empty, 1)
			&& RecallRules.CanCallFallen(borrowedRecall, 2) && !RecallRules.CanCallFallen(borrowedRecall, 1)
			&& !RecallRules.CanCallFallen(new CompanionState { Owner = 1, Lost = true }, 1)
			&& !RecallRules.CanCallFallen(new CompanionState { Owner = 1, AwaitingSlot = true }, 1),
			"only the current handler can call a fallen companion even if following stopped");
		Check(RecallRules.CanCall(following, 1) && RecallRules.CanCall(borrowedRecall, 2)
			&& !RecallRules.CanCall(borrowedRecall, 1) && !RecallRules.CanCall(stay, 1) && !RecallRules.CanCall(empty, 0)
			&& !RecallRules.CanCall(new CompanionState { Controller = 1, Lost = true }, 1)
			&& !RecallRules.CanCall(new CompanionState { Controller = 1, AwaitingSlot = true }, 1),
			"only the current authorized handler may call an active follower");
		Check(RecallRules.CallCooldown(-1) == 300 && RecallRules.CallCooldown(1) == 300
			&& RecallRules.CallCooldown(2) == 295 && RecallRules.CallCooldown(54) == 35
			&& RecallRules.MaxCallRank == 55 && RecallRules.CallCooldown(55) == 30 && RecallRules.CallCooldown(int.MaxValue) == 30,
			"call cooldown drops five seconds per paid rank to a thirty second floor");
		Check(AbilityProgression.TryReadLeadershipRanks("1,2,3", 6, out int hold, out int enrage, out int guardian, out int call)
			&& hold == 1 && enrage == 2 && guardian == 3 && call == 0, "old Leadership saves retain their ranks and get the free Call Follower rank");
		Check(AbilityProgression.TryReadLeadershipRanks("1,2,3,54", 60, out _, out _, out _, out call) && call == 54
			&& !AbilityProgression.TryReadLeadershipRanks("1,2,3,54", 59, out _, out _, out _, out _)
			&& !AbilityProgression.TryReadLeadershipRanks("1,2,3,55", 61, out _, out _, out _, out _), "Call Follower upgrades respect rank and Leadership point limits");
		Check(RecallRules.Cooldown(1) == 600 && RecallRules.Cooldown(2) == 570 && RecallRules.Cooldown(19) == 60
			&& RecallRules.Cooldown(20) == 30 && RecallRules.Cooldown(99) == 30, "recall staff cooldown progression and floor");
		Check(RecallRules.Sickness(1) == 180 && RecallRules.Sickness(2) == 170 && RecallRules.Sickness(18) == 10 && RecallRules.Sickness(19) == 0,
			"Magic Sickness loses ten seconds per upgrade");
		Check(RecallRules.CostFactor(-0.5f) == 1f && Math.Abs(RecallRules.CostFactor(1.2f) - 2f / 3f) < 0.00001f,
			"Blood Magic cost discount caps at one third");
		int[] prices = { 0, 1, 1, 1, 2, 2, 2, 3, 3, 3, 3, 4, 4, 4, 4, 4, 5 };
		for (int companions = 0; companions < prices.Length; companions++)
			Check(RecallRules.Cores(companions) == prices[companions], $"monument price for {companions} companions");
		Check(RecallRules.Cores(RecallRules.MaxBatch) == 5, "monument prices cap at five cores");
		Check(Decide(Command.Follow, 1, empty, out var free) == null && free.Owner == 0, "unclaimed follow");
		Check(free.LossRecipient == 1 && empty.LossRecipient == 0, "Only an active unclaimed follower routes death benefits to the handler");
		Check(new CompanionState { Owner=2, Controller=1, Borrower=1 }.LossRecipient == 2 &&
			new CompanionState { Owner=2 }.LossRecipient == 2, "Claim precedes controller for loans and roaming tames");
		Check(new CompanionState { Controller=1, Lost=true }.LossRecipient == 0 &&
			new CompanionState { Controller=1, AwaitingSlot=true }.LossRecipient == 0 &&
			new CompanionState { Controller=1, Borrower=1 }.LossRecipient == 0 &&
			new CompanionState { Controller=1, Summon=1 }.LossRecipient == 0, "Reject stale, waiting, orphaned and summon controllers");
		Check(Decide(Command.Claim, 2, free, out _) != null, "cannot steal active unclaimed follower");
		Check(Decide(Command.Follow, 1, empty, out _, followers: 6) != null, "reject seventh follower");
		Check(Decide(Command.Claim, 1, empty, out _, claims: 10) != null, "reject eleventh claim");
		Check(Decide(Command.Follow, 1, empty, out _, followers: 999, followLimit: -1) == null, "unlimited");
		Check(Decide(Command.Claim, 1, empty, out _, claimLimit: 0) != null, "zero limit");
		Check(Decide(Command.Release, 1, following, out var released) == null && released.Owner == 0 && released.Controller == 1, "release preserves permitted follow");
		Check(Decide(Command.Release, 1, following, out released, allowUnclaimed: false) == null && released.Controller == 0, "release stops disallowed unclaimed follow");
		Check(Decide(Command.Follow, 1, empty, out _, allowUnclaimed: false) != null, "unclaimed restriction");
		Check(Decide(Command.Claim, 1, empty, out _, claiming: false) != null, "claim feature switch");
		Check(Decide((Command)999, 1, empty, out _) != null, "invalid command");
		var guestData = new ZDO();
		var hostState = new CompanionState {Owner=42,Controller=42};
		hostState.Write(guestData);
		Check(hostState.SharingOwner==42 && guestData.GetLong(CompanionState.GuestRidingKey,0)==0,"guest riding defaults off");
		guestData.Set(CompanionState.GuestRidingKey,42L);
		hostState.Write(guestData);
		Check(guestData.GetLong(CompanionState.GuestRidingKey,0)==42 && !hostState.CanControl(17),"ride sharing leaves command permissions intact");
		hostState.Owner=17;
		hostState.Write(guestData);
		Check(guestData.GetLong(CompanionState.GuestRidingKey,0)==0,"transfer clears guest riding");
		Check(new CompanionState {Owner=42,Borrower=17}.SharingOwner==0 && new CompanionState {Owner=42,Lost=true}.SharingOwner==0 &&
			new CompanionState {Owner=42,AwaitingSlot=true}.SharingOwner==0 && default(CompanionState).SharingOwner==0,"loan, lost, pending and unclaimed mounts cannot share");
		var zdo = new ZDO(); following.Write(zdo); var restored = CompanionState.Read(zdo);
		Check(restored.Owner == following.Owner && restored.Controller == following.Controller && restored.Revision == following.Revision, "state round trip");
		Check(Decide(Command.Passive, 1, following, out var passive) == null && passive.IsPassive && passive.Controller == 1, "passive preserves follow");
		Check(Decide(Command.Aggressive, 1, passive, out var aggressive) == null && !aggressive.IsPassive, "aggressive restores native targeting");
		Check(Decide(Command.PrioritizeStrong, 1, aggressive, out var strong) == null
			&& strong.PriorityMode == TargetPriority.Strong && strong.Mode == CombatMode.Aggressive, "priority changes independently of combat mode");
		Check(Decide(Command.Passive, 1, strong, out var passiveStrong) == null && passiveStrong.IsPassive
			&& passiveStrong.PriorityMode == TargetPriority.Strong, "switching combat mode keeps the saved priority");
		strong.Write(zdo);
		Check(CompanionState.Read(zdo).PriorityMode == TargetPriority.Strong, "target priority is persistent");
		Check(Decide(Command.PrioritizeClosest, 1, strong, out var closest) == null, "target priority can reset");
		closest.Write(zdo);
		Check(CompanionState.Read(zdo).PriorityMode == TargetPriority.Closest, "resetting priority clears the stored value");
		Check(Decide(Command.PrioritizeWeak, 2, strong, out _) != null
			&& Rules.Decide(Command.PrioritizeStrong, 1, aggressive, true, true, 0, 0, 10, 6, out _, combatEnabled: false) != null,
			"priority follows combat permissions");
		Check(Rules.PreferCombatTarget(TargetPriority.Strong, 900f, 40f, 60f, 10f)
			&& !Rules.PreferCombatTarget(TargetPriority.Weak, 900f, 40f, 60f, 10f)
			&& Rules.PreferCombatTarget(TargetPriority.Weak, 25f, 40f, 60f, 10f)
			&& Rules.PreferCombatTarget(TargetPriority.Strong, 60f, 5f, 60f, 10f), "prefer max HP with nearest as tiebreaker");
		Check(Decide(Command.IgnoreDeer, 1, strong, out var ignoreDeer) == null && ignoreDeer.IgnoreDeer
			&& ignoreDeer.Mode == strong.Mode && ignoreDeer.PriorityMode == strong.PriorityMode
			&& Decide(Command.TargetDeer, 2, ignoreDeer, out _) != null, "Ignore Deer is separate from combat mode and respects command authorization");
		ignoreDeer.Write(zdo);
		string clearDeer = Decide(Command.TargetDeer, 1, ignoreDeer, out var deerAllowed);
		Check(CompanionState.Read(zdo).IgnoreDeer && clearDeer == null && !deerAllowed.IgnoreDeer, "Ignore Deer persists and can be cleared");
		deerAllowed.Write(zdo);
		Check(!CompanionState.Read(zdo).IgnoreDeer, "clearing Ignore Deer persists");
		Check(Rules.SwitchCombatTarget(TargetPriority.Closest, false, true, 60f, 130f, 15f, 4f, true)
			&& !Rules.SwitchCombatTarget(TargetPriority.Strong, true, false, 600f, 4f, 60f, 130f, true)
			&& Rules.SwitchCombatTarget(TargetPriority.Weak, true, false, 15f, 40f, 60f, 10f, true)
			&& !Rules.SwitchCombatTarget(TargetPriority.Closest, false, false, 60f, 90f, 60f, 100f, true)
			&& Rules.SwitchCombatTarget(TargetPriority.Closest, false, false, 60f, 40f, 60f, 100f, true)
			&& !Rules.SwitchCombatTarget(TargetPriority.Strong, false, false, 105f, 100f, 100f, 100f, true),
			"Closest and Strong favor threats and retain a good target while Weak can choose prey");
		var offspring = new OffspringStarRules(true, 0.20f, 0.02f);
		Check(offspring.RollLevel(4, 7, 1, 0f, 0f) == 8, "a rare offspring roll goes one raw level above the higher parent");
		Check(offspring.RollLevel(4, 7, 1, 0.10f, 0f) == 2
			&& offspring.RollLevel(7, 4, 1, 0.10f, 1f) == 3, "lower offspring rolls may drop one or two raw levels");
		Check(offspring.RollLevel(4, 7, 1, 0.50f, 0f) == 4 && offspring.RollLevel(4, 7, 1, 0.50f, 1f) == 7,
			"the ordinary roll includes both parents' levels");
		Check(offspring.RollLevel(1, 1, 1, 0.10f, 0f) == 1 && offspring.RollLevel(4, 7, 5, 0.10f, 0f) == 5,
			"offspring honors the species floor");
		Check(new OffspringStarRules(false, 0.20f, 0.02f).RollLevel(4, 7, 1, 0f, 0f) == 0
			&& offspring.RollLevel(4, 0, 1, 0f, 0f) == 0, "disabled or missing parent data leaves provider levels alone");
		Check(Decide(Command.Passive, 2, following, out _) != null, "combat owner protection");
		Check(Rules.Decide(Command.SetDistance, 1, following, true, true, 0, 0, 10, 6, out var distance, 900) == null && distance.DistanceCm == 900, "distance stored");
		Check(Rules.Decide(Command.SetDistance, 1, following, true, true, 0, 0, 10, 6, out _, 9999) != null, "distance bounded");
		Check(Rules.Decide(Command.Passive, 1, following, true, true, 0, 0, 10, 6, out _, combatEnabled: false) != null, "combat host switch");
		Check(Rules.Decide(Command.SetDistance, 1, following, true, true, 0, 0, 10, 6, out _, 500, distanceEnabled: false) != null, "distance host switch");
		var summon = new CompanionState { Owner = 1, Controller = 1, Summon = 1 };
		Check(Decide(Command.Wander, 1, summon, out var parkedSummon) == null && parkedSummon.Controller == 0 && parkedSummon.Owner == 1, "summon stay preserves original owner");
		Check(Decide(Command.Follow, 1, parkedSummon, out _, followers: 6) != null, "summon follow checks follower cap");
		Check(Decide(Command.Release, 1, summon, out _) != null, "summon release locked");
		Check(Decide(Command.Claim, 1, summon, out _) != null, "summon claim locked");
		Check(Decide(Command.Passive, 2, summon, out _) != null, "summon other player locked");
		Check(Decide(Command.Passive, 1, summon, out var passiveSummon, followers: 999) == null && passiveSummon.Owner == 1 && passiveSummon.Controller == 1, "summon combat does not consume tame slots");
		Check(Decide(Command.Follow, 1, owned, out var followingTame) == null
			&& Rules.NeedsFollowerOrder(Command.Wander, 1, followingTame)
			&& Rules.NeedsFollowerOrder(Command.Wander, 1, summon)
			&& !Rules.NeedsFollowerOrder(Command.Wander, 1, parkedSummon), "stay all covers tames and summons actively following");
		Check(Rules.NeedsStaffFollow(Command.Follow, 1, owned, false)
			&& Rules.NeedsStaffFollow(Command.Follow, 1, parkedSummon, false)
			&& !Rules.NeedsStaffFollow(Command.Wander, 1, parkedSummon, false)
			&& Rules.NeedsStaffFollow(Command.Wander, 1, followingTame, false)
			&& !Rules.NeedsStaffFollow(Command.Follow, 1, followingTame, false)
			&& !Rules.NeedsStaffFollow(Command.Wander, 2, followingTame, true)
			&& !Rules.NeedsStaffFollow(Command.Follow, 2, parkedSummon, true),
			"staff group buttons filter mixed selections by direction and handler");
		Check(Rules.NeedsFollowerOrder(Command.Guard, 1, summon)
			&& !Rules.NeedsFollowerOrder(Command.Guard, 1, parkedSummon)
			&& !Rules.NeedsFollowerOrder(Command.Passive, 1, passiveSummon), "group combat selects active followers and skips matching modes");
		Check(!Rules.IsFollowerOrder(Command.SetDistance) && Rules.IsFollowerOrder(Command.Follow)
			&& !Rules.NeedsFollowerOrder(Command.Passive, 1, owned)
			&& !Rules.NeedsFollowerOrder(Command.Passive, 2, summon), "group combat skips parked creatures and other players' followers");
		Check(Rules.CanAutoFill(1, owned) && Rules.CanAutoFill(1, parkedSummon)
			&& !Rules.CanAutoFill(1, empty) && !Rules.CanAutoFill(2, owned)
			&& !Rules.CanAutoFill(1, following), "auto fill recruits parked companions already owned by the player");
		passiveSummon.DistanceCm = 800; passiveSummon.Write(zdo); restored = CompanionState.Read(zdo);
		Check(restored.IsPassive && restored.IsSummon && restored.DistanceCm == 800 && restored.Owner == 1, "new state round trip");
		Check(Decide(Command.Defensive, 1, following, out var defensive) == null && defensive.Mode == CombatMode.Defensive, "defensive mode stored");
		Check(Decide(Command.OfferLoan, 2, free, out _) != null, "unclaimed companion cannot be offered");
		Check(Decide(Command.OfferLoan, 1, following, out var offer, actorName: "Owner") == null && offer.Owner == 1 && offer.Controller == 0 && offer.Loanable, "offering a loan frees movement and preserves ownership");
		Check(Decide(Command.Follow, 2, offer, out _, followers: 6) != null, "borrowing checks follower cap");
		Check(Decide(Command.Follow, 2, offer, out var loan, allowUnclaimed: false, actorName: "Borrower") == null
			&& loan.Owner == 1 && loan.Controller == 2 && loan.Borrower == 2 && loan.BorrowerName == "Borrower", "borrow permitted even if unclaimed following is disabled");
		Check(Decide(Command.Follow, 3, loan, out _) != null && Decide(Command.Claim, 2, loan, out _) != null, "active loan cannot be stolen or converted to a claim");
		Check(Decide(Command.Wander, 2, loan, out var parkedLoan) == null && parkedLoan.Controller == 0 && parkedLoan.Borrower == 2, "staying releases the follower slot while retaining the loan");
		Check(!Rules.CanAutoFill(1, offer) && !Rules.CanAutoFill(1, parkedLoan)
			&& !Rules.CanAutoFill(2, parkedLoan), "auto fill preserves open loan offers and active loans");
		Check(Decide(Command.Follow, 3, parkedLoan, out _) != null && Decide(Command.Follow, 1, parkedLoan, out _) != null, "parked loan remains reserved for its borrower");
		Check(Decide(Command.Follow, 2, parkedLoan, out var resumedLoan, actorName: "Borrower") == null && resumedLoan.Controller == 2, "borrower can resume");
		Check(Decide(Command.ReturnLoan, 2, resumedLoan, out var returned) == null && returned.Borrower == 0 && returned.Controller == 0 && returned.Loanable, "returned loan is available again");
		Check(Decide(Command.RecallLoan, 2, loan, out _) != null, "only owner can recall");
		Check(Decide(Command.RecallLoan, 1, loan, out var recalled) == null && recalled.Borrower == 0 && recalled.Controller == 0 && !recalled.Loanable, "recall closes the loan without taking a follower slot");
		Check(Decide(Command.Follow, 1, offer, out var reclaimed) == null && !reclaimed.Loanable && reclaimed.Borrower == 0, "owner follow closes the open offer");
		Check(Decide(Command.OfferLoan, 1, summon, out var summonOffer) == null, "summon can be offered for loan");
		Check(Decide(Command.Follow, 2, summonOffer, out var summonLoan) == null
			&& summonLoan.IsSummon && summonLoan.Owner == 1 && summonLoan.Controller == 2, "summon can be borrowed without changing summoner");
		Check(!Rules.NeedsFollowerOrder(Command.Wander, 1, summonLoan)
			&& Rules.NeedsFollowerOrder(Command.Wander, 2, summonLoan)
			&& Decide(Command.Wander, 2, summonLoan, out var parkedSummonLoan) == null && parkedSummonLoan.Borrower == 2,
			"the active borrower can use stay all while retaining the loan");
		summonLoan.Write(zdo);
		var savedSummonLoan = CompanionState.Read(zdo);
		Check(Rules.SameSummoner(savedSummonLoan.Owner, 1, "", "New name")
			&& !Rules.SameSummoner(savedSummonLoan.Owner, savedSummonLoan.Controller, "Same name", "Same name"),
			"staff attribution survives a loan and world save, and a matching name cannot override a recorded summoner");
		Check(Rules.SameSummoner(0, 1, "Legacy owner", "Legacy owner") && !Rules.SameSummoner(0, 1, "Shared name", ""),
			"legacy saves can use a unique saved name");
		var neckCasters = new[] { 1L, 1L, 1L, 2L };
		Check(!Rules.Full(neckCasters.Count(id => Rules.SameSummoner(id, 1, "", "")), 4)
			&& Rules.Full(neckCasters.Count(id => Rules.SameSummoner(id, 2, "", "")), 1),
			"four neck summons shared by two casters occupy each staff's separate capacity");
		Check(Rules.NeckCooldownFactor(-15f) == 1f && Rules.NeckCooldownFactor(50f) == 0.75f
			&& Rules.NeckCooldownFactor(100f) == 0.5f && Rules.NeckCooldownFactor(120f) == 0.5f,
			"Neck Totem cooldown scales from 0 to 100 Blood Magic and clamps extended skill levels");
		Check(Rules.NeckHealingAmount(80f, 160f, 20f) == 32f, "a Neck's meal restores a percentage of max HP");
		Check(Rules.NeckHealingAmount(155f, 160f, 20f) == 5f
			&& Rules.NeckHealingAmount(160f, 160f, 20f) == 0f
			&& Rules.NeckHealingAmount(80f, 160f, 0f) == 0f, "Neck recovery respects missing HP and disabled healing");
		loan.Write(zdo); restored = CompanionState.Read(zdo);
		Check(restored.Loanable && restored.Borrower == 2 && restored.BorrowerName == "Borrower" && restored.OwnerName == "Owner", "loan and player names round trip");
		var legacy = new ZDO();
		legacy.Set("KratyrCompanions.Owner".GetStableHashCode(), 1L);
		legacy.Set("KratyrCompanions.Combat".GetStableHashCode(), 1L);
		restored = CompanionState.Read(legacy);
		Check(restored.IsPassive && restored.Owner == 1 && restored.OwnerName == "" && !restored.Loanable && restored.Borrower == 0, "legacy ownership and passive mode migrate without adding a loan");
		var bounds = new DistanceBounds(400, 1200, 200);
		Check(bounds.Default == 400 && bounds.Effective(0) == 400, "default clamped");
		Check(bounds.Effective(1500) == 1200 && bounds.Effective(100) == 400, "stored values clamped");
		Check(new DistanceBounds(900, 200, 500).Max == 900, "inverted range normalized");
		Check(Rules.Decide(Command.SetDistance, 1, following, true, true, 0, 0, 10, 6, out _, 1300, minDistanceCm: 400, maxDistanceCm: 1200) != null, "host rejects above maximum");
		Check(Rules.Decide(Command.SetDistance, 1, following, true, true, 0, 0, 10, 6, out _, 300, minDistanceCm: 400, maxDistanceCm: 1200) != null, "host rejects below minimum");
		Check(Rules.Decide(Command.SetDistance, 1, following, true, true, 0, 0, 10, 6, out var reset, 0, minDistanceCm: 400, maxDistanceCm: 1200) == null && reset.DistanceCm == 0, "reset tracks host default");
		Check(Rules.FollowSpacing(3f, 2f) == FollowMovement.Approach
			&& Rules.FollowSpacing(3f, 10f) == FollowMovement.BackOff
			&& Rules.FollowSpacing(3f, 20f) == FollowMovement.BackOff,
			"changing follow distance changes movement with the player still standing in place");
		Check(Rules.FollowSpacing(2.5f, 2f) == FollowMovement.Hold
			&& Rules.FollowSpacing(19.5f, 20f) == FollowMovement.Hold
			&& Rules.FollowSpacing(20.6f, 20f) == FollowMovement.Approach,
			"followers settle in a half-meter band and resume following outside it");
		Check(FollowRecovery.AcrossLip(10f, .12f, .9f) && FollowRecovery.AcrossLip(2f, 1f, 1f)
			&& !FollowRecovery.AcrossLip(5f, .1f, .9f) && !FollowRecovery.AcrossLip(8f, -.2f, .5f)
			&& !FollowRecovery.AcrossLip(12f, 0f, .4f), "cross a glancing ledge only for a goal on its far side");
		Check(FollowRecovery.LandingLift(.64f,1f)==0f && Math.Abs(FollowRecovery.LandingLift(.64f,.8f)-.16f)<.001f,
			"Brute capsule on flat stone and sloped dungeon landings");
		Check(FollowRecovery.DungeonLanding(.75f,1f,3f,1f,1.64f) && !FollowRecovery.DungeonLanding(.75f,.1f,3f,1f,1.64f)
			&& !FollowRecovery.DungeonLanding(.75f,1f,1f,.7f,1.64f) && !FollowRecovery.DungeonLanding(2.2f,3f,3f,1f,1.64f),
			"dungeon recovery advances toward a lower goal without overshooting or exceeding drop limit");
		Check(FollowRecovery.DropReach(1.2f,.8f,1f) > 2f && FollowRecovery.DropReach(1.2f,.8f,.7f) > FollowRecovery.DropReach(1.2f,.8f,1f),
			"large followers clear the edge on straight and angled drops");
		Check(FollowRecovery.CloserLanding(3f,.7f,2.5f) && !FollowRecovery.CloserLanding(1f,.5f,2.5f),
			"side landings must make progress toward the order");
		Check(FollowRecovery.ShortDrop(.45f, .4f) && !FollowRecovery.ShortDrop(.8f, .2f)
			&& FollowRecovery.ShortDrop(1.6f, 2f) && FollowRecovery.ShortDrop(2.02f, 2f) && !FollowRecovery.ShortDrop(2.2f, 3f) && !FollowRecovery.ShortDrop(.02f, 1f), "short drops toward a lower goal only");
		Check(FollowRecovery.CanLand(1.02f, FollowRecovery.ClimbJump(.65f), 2.3f, 2.5f)
			&& !FollowRecovery.CanLand(1.3f, FollowRecovery.ClimbJump(.65f), 2.3f, 2.5f)
			&& FollowRecovery.ClimbJump(0f) == 0f && FollowRecovery.ClimbJump(1.45f) == 1.45f, "bear step clearance without changing stronger jumpers");
		Check(FollowRecovery.SeparateLevels(.5f,true) && FollowRecovery.SeparateLevels(-1f,true)
			&& !FollowRecovery.SeparateLevels(.35f,true) && !FollowRecovery.SeparateLevels(.8f,false)
			&& FollowRecovery.SeparateLevels(2f,false), "follow across built steps without crowding on slopes");
		Check(FollowRecovery.WrongFloor(.5f) && FollowRecovery.WrongFloor(-1f) && !FollowRecovery.WrongFloor(.15f), "do not finish staff travel underneath a step");
		Check(FollowRecovery.CanLand(.45f, 0, 1.5f, 0) && !FollowRecovery.CanLand(.55f, 0, 1.5f, 0), "small steps without a mount jump");
		Check(FollowRecovery.CanLand(1.15f, 1.45f, 2, 5.6f) && !FollowRecovery.CanLand(1.4f, 1.45f, 2, 5.6f)
			&& !FollowRecovery.CanLand(.8f, 1.45f, 3, 2) && !FollowRecovery.CanLand(2, 3, 2, 4), "jump height, clearance and reach");
		Check(!FollowRecovery.CanLand(.03f, 1, 1, 1) && !FollowRecovery.CanLand(-.3f, 1, 1, 1), "ignore flat ground and drops");
		Check(GameAccess.NewTreeImpact(1f, 0f) && !GameAccess.NewTreeImpact(1.24f, 1.25f)
			&& GameAccess.NewTreeImpact(1.25f, 1.25f), "one native or recovered impact per victim per log interval");
		var travelWatch = new FollowRecovery.TravelProgress();
		Check(!travelWatch.Blocked(10, 0) && !travelWatch.Blocked(14, 19) && travelWatch.Blocked(9.8f, 20), "travel tolerates detours but expires on pacing");
		travelWatch = default;
		Check(!travelWatch.Blocked(10, 21) && !travelWatch.Blocked(9.5f, 39) && !travelWatch.Blocked(12, 58)
			&& travelWatch.Blocked(10, 59), "fresh orders and meaningful progress renew travel");
		Check(FollowRecovery.SeparationSquared(3, 250, 4, true) == 25
			&& FollowRecovery.SeparationSquared(3, 250, 4, false) == 62525
			&& FollowRecovery.SeparationSquared(101, 250, 0, true) > 10000,
			"Airborne Drake tracking ignores altitude but retains horizontal loss distance");
		Check(FollowRecovery.RemoteDrakeFlight(7, 7, 0) && !FollowRecovery.RemoteDrakeFlight(7, 7, 7)
			&& !FollowRecovery.RemoteDrakeFlight(7, 8, 0) && !FollowRecovery.RemoteDrakeFlight(0, 0, 0),
			"Remote Drake tracking requires the attached rider and ends when landed");
		var detours = Enumerable.Range(0, FollowRecovery.DetourCount).Select(i => FollowRecovery.Detour(i, 1, 0.5f)).ToArray();
		Check(detours.Select(step => Math.Sign(step.Side)).SequenceEqual(new[] { 1, 1, -1, -1, 1, 1, -1, -1 })
			&& detours.Where(step => step.Side > 0).Select(step => step.Side).SequenceEqual(new[] { 3f, 5.5f, 9.5f, 14.5f })
			&& detours.All(step => Math.Abs(step.Side) <= FollowRecovery.MaximumDetour && step.Forward <= 0f)
			&& FollowRecovery.Detour(0, -1, 0.5f).Side == -3f,
			"blocked followers widen their search on either side and stay within the recovery budget");
		Check(FollowRecovery.GateDirection(-2f, 4f) == 1 && FollowRecovery.GateDirection(2f, -4f) == -1
			&& FollowRecovery.GateDirection(.05f, 2f) == 1 && FollowRecovery.GateDirection(1f, 4f) == 0
			&& FollowRecovery.GateDirection(-7f, 4f) == 0 && FollowRecovery.GateDirection(2f, .1f) == 0,
			"Only cross nearby open gates toward a handler on the other side");
		Check(FollowRecovery.GateFloor(35f,35f,35.15f) && !FollowRecovery.GateFloor(35f,35f,34.4f)
			&& !FollowRecovery.GateFloor(35f,35.7f,35.9f), "Gate lanes allow uneven floors but reject drops and high steps");
		Check(FollowRecovery.WalkableStep(5000f, 5000f, 4999.5f)
			&& FollowRecovery.WalkableStep(5000f, 4999.5f, 4999.1f)
			&& !FollowRecovery.WalkableStep(5000f, 5000f, 4999f)
			&& !FollowRecovery.WalkableStep(5000f, 4999.2f, 4998.8f)
			&& !FollowRecovery.WalkableStep(5000f, 4999.5f, 4999.9f), "dungeon step-down bounds");
		Check(FollowRecovery.HasProgress(1f) && !FollowRecovery.HasProgress(0.01f),
			"a native path can make progress in any direction, while a stationary follower stalls");
		Check(!FollowRecovery.RestartForMovedGoal(3.99f) && FollowRecovery.RestartForMovedGoal(4f),
			"moving the follow target two metres resets an old detour or probe cooldown");
		var navigation = FollowNavigation.Detours | FollowNavigation.Hop | FollowNavigation.ClearSaplings;
		byte movementFlags = FollowRecovery.Pack(autoFill: true, navigation);
		Check((movementFlags & 1) != 0 && FollowRecovery.Unpack(movementFlags) == navigation
			&& FollowRecovery.Unpack(1) == FollowNavigation.None && FollowRecovery.Pack(true, FollowNavigation.None) == 1,
			"host navigation flags preserve Auto Fill and understand older hosts");
		var milestones = new[] { 4, 8, 12, 16, 20, 25, 30, 36, 42, 50, 60, 70, 80, 90, 100, 120, 150, 200, 300, 400, 500 };
		var partyTotals = new[] { 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22 };
		var progression = FollowerProgression.Default;
		for (int level = -1; level <= 501; level++)
		{
			int index = Array.FindLastIndex(milestones, x => x <= level);
			Check(progression.Limit(level, 1) == (index < 0 ? 1 : partyTotals[index]), $"Leadership {level}");
		}
		var customProgression = FollowerProgression.Parse(" 5:4, 12:8 , 150:25 ");
		Check(customProgression != null && customProgression.Limit(-20, 3) == 3
			&& customProgression.Limit(11, 3) == 4 && customProgression.Limit(12, 3) == 8
			&& customProgression.Limit(150, 3) == 25, "custom base and milestones");
		Check(customProgression.Limit(5, 6) == 6 && customProgression.Limit(150, -1) == -1, "base floor and unlimited configuration");
		Check(FollowerProgression.Parse("").Limit(120, 2) == 2, "empty milestone list keeps the base cap");
		foreach (string invalid in new[] { "5=4", "3:2, 3:3", "9:3, 8:4", "4:6, 6:5", "0:2", "4:-1", "5:10001", "2:3," })
			Check(FollowerProgression.Parse(invalid) == null, $"reject invalid milestones {invalid}");
		Check(Rules.LeadershipClaimLimit(10, -20, 20, 1) == 10 && Rules.LeadershipClaimLimit(10, 20, 20, 1) == 11, "Leadership claim bonus");
		Check(Rules.LeadershipClaimLimit(-1, 120, 20, 1) == -1, "unlimited claim cap");
		var freshSummon = new CompanionState { Owner = 1, OwnerName = "Owner", Summon = 1, AwaitingSlot = true, Revision = 1 };
		var pendingFollower = freshSummon;
		pendingFollower.Controller = 1;
		Check(!Rules.NeedsFollowerOrder(Command.Wander, 1, pendingFollower)
			&& !Rules.NeedsFollowerOrder(Command.Guard, 1, pendingFollower)
			&& !Rules.CanAutoFill(1, freshSummon), "group orders wait for host staff admission");
		Check(Decide(Command.Follow, 1, freshSummon, out _, followers: 0) != null
			&& Decide(Command.OfferLoan, 1, freshSummon, out _) != null, "orders cannot bypass the host's staff admission");
		Check(Rules.AssignSummonSlot(freshSummon, 0, 1).Controller == 1, "fresh summon follows with one free slot");
		var roaming = Rules.AssignSummonSlot(freshSummon, 1, 1);
		Check(roaming.Controller == 0 && roaming.Owner == 1 && roaming.IsSummon && !roaming.AwaitingSlot && roaming.Revision == 2, "summon at cap roams and keeps its owner");
		Check(Decide(Command.Follow, 1, roaming, out _, followers: 1, followLimit: 1) != null, "roaming summon observes the normal follow cap");
		Check(Decide(Command.Wander, 1, following, out var stayed) == null && stayed.Controller == 0, "stay frees the existing follower slot");
		Check(Decide(Command.Follow, 1, roaming, out var recruited, followers: 0, followLimit: 1) == null
			&& recruited.Controller == 1 && recruited.Owner == 1 && !recruited.AwaitingSlot, "roaming summon can be recruited after a slot frees up");
		freshSummon.Write(zdo);
		Check(CompanionState.Read(zdo).AwaitingSlot, "spawn reservation persists while the host decides");
		Check(Decide(Command.Guard, 1, following, out var guarding) == null && guarding.Mode == CombatMode.Guard
			&& guarding.Owner == following.Owner && guarding.Controller == following.Controller, "Guard preserves ownership and follow state");
		Check(Decide(Command.Guard, 2, following, out _) != null, "Guard respects control permissions");
		Check(Decide(Command.GuardFollowers, 1, following, out var groupGuard) == null && groupGuard.Mode == CombatMode.GuardFollowers
			&& groupGuard.Controller == following.Controller && Rules.IsCombatOrder(Command.GuardFollowers)
			&& !Rules.NeedsFollowerOrder(Command.GuardFollowers, 1, groupGuard) && Decide(Command.GuardFollowers, 2, following, out _) != null,
			"Guard Followers preserves the handler and honors control permissions");
		Check(Decide(Command.FollowPlayerCombat, 1, following, out var assisting) == null && assisting.Mode == CombatMode.FollowPlayer
			&& assisting.Controller == following.Controller && Rules.NeedsFollowerOrder(Command.FollowPlayerCombat, 1, following)
			&& !Rules.NeedsFollowerOrder(Command.FollowPlayerCombat, 1, assisting)
			&& Decide(Command.FollowPlayerCombat, 2, following, out _) != null,
			"Follow player respects control permissions and works as a group combat mode");
		Check(PlayerAttackMarks.PendingMountHit(72,72,72,true,true,true)
			&& !PlayerAttackMarks.PendingMountHit(41,72,72,true,true,true)
			&& !PlayerAttackMarks.PendingMountHit(72,72,41,true,true,true)
			&& !PlayerAttackMarks.PendingMountHit(72,72,72,false,true,true)
			&& !PlayerAttackMarks.PendingMountHit(72,72,72,true,false,true)
			&& !PlayerAttackMarks.PendingMountHit(72,72,72,true,true,false),
			"only resolve a delayed mounted hit for the original rider, simulation owner and wild victim");
		Check(PlayerAttackMarks.SameRider(72,72,false) && !PlayerAttackMarks.SameRider(72,41,false)
			&& !PlayerAttackMarks.SameRider(0,0,false) && !PlayerAttackMarks.SameRider(72,72,true),
			"manual strike belongs to the same active rider with orders enabled");
		byte[] firstEnemy = PlayerAttackMarks.Add(null, 41L);
		byte[] secondEnemy = PlayerAttackMarks.Add(null, 41L);
		firstEnemy = PlayerAttackMarks.Add(firstEnemy, 72L);
		Check(PlayerAttackMarks.Contains(firstEnemy, 41L) && PlayerAttackMarks.Contains(secondEnemy, 41L)
			&& PlayerAttackMarks.Contains(firstEnemy, 72L) && !PlayerAttackMarks.Contains(secondEnemy, 72L)
			&& !PlayerAttackMarks.Contains(null, 41L) && PlayerAttackMarks.Add(firstEnemy, 41L) == firstEnemy,
			"different enemies retain the right players and repeated hits add no duplicate marks");
		Check(Decide(Command.Reassure, 1, following, out var reassured) == null && reassured.Controller == following.Controller
			&& reassured.Mode == following.Mode && Decide(Command.Reassure, 2, following, out _) != null,
			"Reassure observes control permissions and preserves the assigned order");
		var moodOptions = new MoodOptions(true, DestructiveTargets.EnvironmentOnly, 30, 120, 600);
		Check(LoyaltyRules.RetameCredit(-1) == 0f && LoyaltyRules.RetameCredit(0) == .5f
			&& LoyaltyRules.RetameCredit(900) == .5f && LoyaltyRules.RetameCredit(2250) == .25f
			&& LoyaltyRules.RetameCredit(3600) == 0f && LoyaltyRules.RetameCredit(7200) == 0f,
			"first wild meal locks in half credit for fifteen minutes, tapering to zero by an hour");
		Check(LoyaltyRules.WildBondFraction(0) == .5f && LoyaltyRules.WildBondFraction(1800) == .25f
			&& LoyaltyRules.WildBondFraction(3600) == 0f, "individual bonds fade over the wild hour");
		var loyalty = new LoyaltyRules(true, "TestMonster:55,2,1.5,0.5;TestPet:55,65,85,95,1.5,0.5,0.75", 0.35f, 0.75f, 0.4f, 600, 0.8f, 6f, 120, 1f, 180, 12f, moodOptions);
		var troll = loyalty.Profile("troll", false, false, 600f);
		var vile = loyalty.Profile("Unbjorn", false, false, 1200f);
		var abomination = loyalty.Profile("Abomination", false, false, 900f);
		var wolf = loyalty.Profile("Wolf", false, true, 80f);
		var boar = loyalty.Profile("Boar", false, true, 10f);
		var skeleton = loyalty.Profile("SkeletonFriend", true, false, 300f);
		var custom = loyalty.Profile("TestMonster", false, false, 1000f);
		var ranged = loyalty.Profile("TestPet", false, false, 1000f);
		Check(troll.Start == 10f && troll.EffectMin == 8f && troll.EffectMax == 22f && wolf.EffectMin == 90f
			&& boar.Start == 60f && boar.GainScale > troll.GainScale && boar.LossScale < troll.LossScale,
			"embedded roster supplies exact prefab ranges and care rates");
		Check(vile.StartMin == 5f && vile.StartMax == 15f && vile.EffectMin == troll.EffectMin && vile.EffectMax == troll.EffectMax
			&& vile.GainScale == troll.GainScale && vile.LossScale == troll.LossScale, "Vile matches the low Troll starting profile");
		Check(abomination.StartMin == troll.StartMin && abomination.StartMax == troll.StartMax &&
			abomination.EffectMin == troll.EffectMin && abomination.EffectMax == troll.EffectMax,
			"an Abomination has Troll-like starting Trust and Reliability when a provider supports it");
		Check(custom.Start == 55f && custom.Difficulty == 2f && custom.GainScale == 1.5f && custom.LossScale == 0.5f,
			"legacy species overrides preserve start, risk and care settings");
		Check(ranged.StartMin == 55f && ranged.StartMax == 65f && ranged.EffectMin == 85f && ranged.EffectMax == 95f
			&& ranged.Difficulty == 0.75f && ranged.GainScale == 1.5f && ranged.LossScale == 0.5f, "ranged species overrides");
		Check(skeleton.Start > wolf.Start && wolf.Start > troll.Start, "summons and native tames begin more loyal than trolls");
		var summonRolls = (from first in Enumerable.Range(0, 21)
			from second in Enumerable.Range(0, 21)
			from third in Enumerable.Range(0, 21)
			select LoyaltyRules.RollInitialTrust(skeleton, 5, first / 20f, second / 20f, third / 20f)).ToArray();
		Check(summonRolls.Min() == 70f && summonRolls.Max() == 100f &&
			Math.Abs(summonRolls.Average() - 85f) < 0.001f &&
			summonRolls.Count(value => value >= 75f && value <= 95f) > summonRolls.Length * 0.9f,
			"summon Trust averages 85 with over 90 percent rolling within 75 to 95, regardless of stars");
		Check(LoyaltyRules.Initial(troll, 2, 0f) == 1f && LoyaltyRules.Initial(troll, 0, 1f) == 15f
			&& LoyaltyRules.InitialEffectiveness(troll, 0.5f) == 15f, "roll ranges and stars produce the per-creature starting values");
		Check(loyalty.Profile("Unknown", false, false, 700f).EffectMin < loyalty.Profile("Unknown", false, false, 100f).EffectMin,
			"stronger unknown wild creatures receive less reliable fallbacks");
		Check(loyalty.Neglect(41f, 1000d, troll) == 11f && loyalty.Neglect(24f, 1000d, troll) == 0f
			&& loyalty.Neglect(41f, -2d, troll) == 0f, "neglect is capped even across long unloaded periods");
		Check(loyalty.Hurt(10f, 100f, false, wolf) < 0.1f && loyalty.Hurt(10f, 100f, true, wolf) > 5f,
			"routine damage is small and handler hits incur a larger penalty");
		float Risk(float value, float effect, int stars = 0, int leadership = 0, bool content = false) =>
			MoodRules.Chance(value, effect, 1f, stars, leadership, content);
		Check(Risk(40f, 20f) > Risk(40f, 95f) && Risk(40f, 20f, stars: 2) > Risk(40f, 20f),
			"effectiveness and stars affect risk at equal loyalty");
		Check(Risk(40f, 20f, leadership: 120) < Risk(40f, 20f) && Risk(40f, 20f, leadership: -20) == Risk(40f, 20f)
			&& Risk(100f, 20f) > 0f && Risk(100f, 95f) < 0.001f, "Leadership and high-loyalty risk");
		foreach (CreatureMood mood in Enum.GetValues(typeof(CreatureMood)))
			Check(MoodRules.HoldRefusalChance(mood) == (mood is CreatureMood.Angry or CreatureMood.Vicious ? .8f : mood == CreatureMood.Rebellious ? .75f : 0f),
				$"Hold refusal for {mood}");
		foreach (CreatureMood mood in Enum.GetValues(typeof(CreatureMood)))
		{
			bool hostileHold = mood is CreatureMood.Angry or CreatureMood.Vicious;
			Check(MoodRules.HoldCheckDue(mood, 100, 0) == hostileHold
				&& !MoodRules.HoldCheckDue(mood, 100, 110)
				&& !MoodRules.HoldCheckDue(mood, 104, 105)
				&& MoodRules.HoldCheckDue(mood, 105, 105) == hostileHold
				&& MoodRules.HoldCheckDue(mood, 100, 120) == hostileHold, $"Hold timing for {mood}");
		}
		CreatureMood[] Rolls(int value, bool threat = true, bool destructive = true) =>
			Enumerable.Range(0, 100).Select(i => MoodRules.Roll(value, i, threat, destructive)).ToArray();
		var low = Rolls(10);
		var medium = Rolls(50);
		var high = Rolls(90);
		Check(low.Count(MoodRules.IsMild) == 34 && medium.Count(MoodRules.IsMild) == 68 && high.Count(MoodRules.IsMild) == 83,
			"mild incidents get a larger share as loyalty increases");
		Check(low.Count(m => m == CreatureMood.Angry) == 14 && medium.Count(m => m == CreatureMood.Angry) == 2
			&& !high.Contains(CreatureMood.Angry), "Angry is rare at medium loyalty and absent at high loyalty");
		Check(low.Count(m => m == CreatureMood.Destructive) == 2 && !Rolls(10, destructive: false).Contains(CreatureMood.Destructive)
			&& !Rolls(50, threat: false).Contains(CreatureMood.Scared), "destructive toggle and flee eligibility");
		Check(MoodRules.Active(CreatureMood.Angry, 125, 120) == CreatureMood.Angry && MoodRules.Active(CreatureMood.Angry, 125, 125) == CreatureMood.Normal
			&& !MoodRules.CanSootheByCommand(Command.Wander), "stay cannot clear a mood and expiry does");
		const CreatureMood independent = CreatureMood.Independent;
		Check(MoodRules.Expiration(independent, 251073, 247420, 0, 255100, 0) == MoodExpiry.ClockRollback
			&& MoodRules.Expiration(independent, 251073, 247420, 0, 0, 0) == MoodExpiry.ExcessDuration,
			"the recovered Brute's legacy Independent mood fails both rollback and duration validation");
		foreach (long rollback in new[] { 600L, 7200L })
			Check(MoodRules.Expiration(independent, 100180, 100200 - rollback, 100000, 100200, 180) == MoodExpiry.ClockRollback,
				"a recovered owner clears expired Independent after ten-minute and two-hour clock rollbacks");
		Check(MoodRules.Expiration(independent, 100180, 100100, 100000, 100095, 180) == MoodExpiry.Active
			&& MoodRules.Expiration(independent, 100180, 100180, 100000, 100160, 180) == MoodExpiry.Expired
			&& MoodRules.Expiration(independent, 100180, 100040, 100000, 100030, 120) == MoodExpiry.ExcessDuration
			&& MoodRules.Expiration(CreatureMood.Vicious, 100015, 100008, 100000, 100000, 8) == MoodExpiry.Active,
			"saved moods expire on schedule, honor their scaled duration, and preserve the Vicious swing window");
		Check(MoodRules.CountsTime(true, false, CreatureMood.Normal) && !MoodRules.CountsTime(false, false, CreatureMood.Normal)
			&& !MoodRules.CountsTime(true, true, CreatureMood.Normal) && !MoodRules.CountsTime(true, false, CreatureMood.Angry),
			"only active and nearby unridden followers roll new moods");
		float Recovery(CreatureMood mood, bool pet) => MoodRules.RecoveryChance(mood, pet, 50f, 50f);
		Check(Recovery(CreatureMood.Lazy, false) > Recovery(CreatureMood.Scared, false)
			&& Recovery(CreatureMood.Scared, false) > Recovery(CreatureMood.Distracted, false)
			&& Recovery(CreatureMood.Scared, true) < 1f && Recovery(CreatureMood.Lazy, true) >= 0.85f,
			"valid commands are never a guaranteed mood reset");
		Check(MoodRules.ContentSeconds(moodOptions, 20f) == 48 && MoodRules.ContentSeconds(moodOptions, 95f) == 115
			&& Risk(50f, 20f, content: true) >= Risk(50f, 20f) * 0.65f
			&& Risk(50f, 95f, content: true) < Risk(50f, 95f) * 0.15f
			&& !MoodRules.CanStartContent(CreatureMood.Normal, 150L, 600L, 155L)
			&& MoodRules.CanStartContent(CreatureMood.Normal, 150L, 600L, 600L), "Content has a shared cooldown and weaker effects for trolls");
		Check(MoodRules.CanTargetPiece(DestructiveTargets.EnvironmentOnly, false, false)
			&& !MoodRules.CanTargetPiece(DestructiveTargets.EnvironmentOnly, true, true)
			&& !MoodRules.CanTargetPiece(DestructiveTargets.CraftingStations, true, false)
			&& MoodRules.CanTargetPiece(DestructiveTargets.CraftingStations, true, true)
			&& MoodRules.CanTargetPiece(DestructiveTargets.PlayerStructures, true, false), "player-piece targeting is opt-in");
		Check(!KeeperRules.Authorized(false,"123","1234") && KeeperRules.Authorized(false,"123","11, 123") && !KeeperRules.Authorized(false,"","") && KeeperRules.Authorized(true,"234",""),"host access");
        Check(KeeperRules.CanReverse(20,20,5,5,false) && !KeeperRules.CanReverse(20,20,4,5,false) && !KeeperRules.CanReverse(19,20,5,5,false) && !KeeperRules.CanReverse(20,20,5,5,true),"split revival debit");
        var edited=new CreatureTrainingRecord{Traits=new[]{CreatureTrait.PackBred},TraitRanks=new byte[]{3}};
        Check(!KeeperRules.ChangeTrait(edited,CreatureTraits.Find(CreatureTrait.HeavyHauler),1) && KeeperRules.ChangeTrait(edited,CreatureTraits.Find(CreatureTrait.Hardy),1) && CreatureTrainingRecord.Decode(edited.Encode()).TraitRank(1)==3 && KeeperRules.ChangeTrait(edited,CreatureTraits.Find(CreatureTrait.Hardy),0) && edited.TraitRank(0)==3,"editor trait checks");
        {
            var browser=new GuideHistory<string>();
            browser.Visit("home");
            browser.Visit("traits:scroll=80");
            if(browser.Move("swift",false)!="traits:scroll=80" || browser.Move("traits",true)!="swift")
                throw new Exception("Article history did not restore the previous visit.");
            browser.Move("swift",false);
            browser.Visit("traits");
            if(browser.CanForward) throw new Exception("New links must discard the forward branch.");
            browser.Visit("admin.edit");
            browser.RemoveWhere(page=>page.StartsWith("admin."));
            if(browser.Move("bookmarks",false)!="traits") throw new Exception("A hidden article remained in history.");
            browser.Clear();
            if(browser.CanForward || browser.CanBack) throw new Exception("History survived a new session.");
        }
        {
            var journal=new ChronicleRecord(DateTime.UtcNow.Ticks);
            journal.Observe(1,2,3,-77,ChronicleFact.Tamed);
            journal.Observe(1,2,4,-77,ChronicleFact.Tamed);
            journal.Observe(1,2,5,99,ChronicleFact.Owned);
            if(!ChronicleRecord.Decode(journal.Encode()).TamedSpecies().SequenceEqual(new[]{-77}))
                throw new Exception("Creature discovery must preserve signed hashes and exclude ownership alone.");
        }
        Console.WriteLine("All companion rule checks passed.");
	}

	private static void CheckRations()
	{
		var rules = RationRules.Defaults;
		var health = new[] { 100f, 300f, 500f, 1000f, 1500f, 3000f, 5000f, 10000f };
		var healing = new[] { 60f, 60f, 70.7107f, 100f, 122.4745f, 173.2051f, 223.6068f, 316.2278f };
		for (int i = 0; i < health.Length; i++)
			Check(Math.Abs(rules.Healing(health[i], 3, 1) - healing[i]) < 0.01f, "ration square-root healing and minimum");
		foreach (var (rank, seconds, amount) in new[] { (1, 30, 100f), (10, 21, 109f), (30, 1, 129f), (31, 0, 130f) })
			Check(rules.Duration(rank) == seconds && rules.Cooldown(rank) == seconds && Nearly(rules.Healing(1000f, 3, rank), amount),
				$"ration healing and timers at rank {rank}");
		Check(Nearly(rules.Healing(100f, 4, 1), 63f) && Nearly(rules.Healing(100f, 2, 1), 54f)
			&& Nearly(rules.Healing(100f, 1, 1), 48f), "food multiplier applies after the minimum");
		Check(rules.Tier("FishCooked") == 4 && rules.Tier("SA_SeaTurtleMeatCooked") == 3
			&& rules.Tier("RawMeat") == 2 && rules.Tier("Coins") == 0 && rules.Tier(null) == 0, "vanilla and optional food lookup");
		var custom = new RationRules(duration: 40f, cooldownReduction: 2f, foods: new[] { " NewRation ", "", "", "newration" });
		Check(custom.Tier("NewRation") == 4 && custom.Tier("RawMeat") == 0
			&& custom.Duration(10) == 31f && custom.Cooldown(10) == 12f, "custom tiers and independently configurable timers");
		Check(RationRules.ClockStep(200d, 199d) == 0f && RationRules.ClockStep(200d, 400d) == 0f
			&& RationRules.ClockStep(0d, 1d) == 1f, "rollback and gaps cannot advance ration recovery");
		Check(Nearly(RationRules.Slice(100f, 30f, 1f), 100f / 30f) && RationRules.Slice(12f, 0.5f, 1f) == 12f
			&& RationRules.Effective(100f, 90f, 100f) == 10f && RationRules.Effective(100f, 0f, 100f) == 0f
			&& RationRules.Effective(100f, 100f, 100f) == 0f, "ration pulses and effective healing for wounded, dead and full-health creatures");
		Check(RationRules.ShouldAutoEat(49f, 100f, 0.5f) && !RationRules.ShouldAutoEat(50f, 100f, 0.5f)
			&& !RationRules.ShouldAutoEat(0f, 100f, 0.5f) && !RationRules.ShouldAutoEat(100f, 100f, 0.95f)
			&& RationRules.AutoEatThreshold(float.NaN) == 0.5f && Nearly(RationRules.AutoEatAt(0.5f, 2), 0.55f)
			&& Nearly(RationRules.AutoEatAt(0.5f, 9), 0.90f) && Nearly(RationRules.AutoEatAt(0.5f, 31), 0.90f)
			&& !RationRules.ShouldAutoEat(90f, 100f, RationRules.AutoEatAt(0.5f, 31)),
			"automatic rations trigger below the rank-scaled threshold, with no triggers at or above 90 percent");
	}

	private static void CheckSpecializations()
	{
		int[] counts = { 0, 1, 2, 6, 11, 20 };
		float[] expected = { 0f, 1f, 1.1f, 1.5f, 2f, 2f };
		Check(Nearly(SpecializationRules.ClassExperienceMultiplier(CompanionKind.Beast, CompanionKind.Beast), 1.1f)
			&& Nearly(SpecializationRules.ClassExperienceMultiplier(CompanionKind.Construct, CompanionKind.Construct), 1.1f)
			&& Nearly(SpecializationRules.ClassExperienceMultiplier(CompanionKind.Construct, CompanionKind.Enemy), 1f)
			&& Nearly(SpecializationRules.ClassExperienceMultiplier(CompanionKind.Enemy, CompanionKind.Beast), 1f)
			&& Nearly(SpecializationRules.ClassExperienceMultiplier(null, CompanionKind.Summon), 1f),
			"only the selected specialization earns the class XP multiplier");
		for (int i = 0; i < counts.Length; i++)
			Check(Nearly(SpecializationRules.GroupMultiplier(counts[i], 0.10f, 1f), expected[i]), "specialization group XP for " + counts[i]);
		float summoner = SpecializationRules.CombatShare(20f, 30f, 100f, 120f);
		float warden = SpecializationRules.CombatShare(20f, 90f, 100f, 120f);
		Check(Nearly(summoner, 5f) && Nearly(warden, 15f), "mixed groups apportion one bounded combat pool");
		Check(Nearly(SpecializationRules.CombatShare(20f, 12f, 100f, 12f), 2.4f), "other damage cannot be claimed by a single companion");
		Check(SpecializationRules.ClassifyTame(true, CompanionKind.Beast, CompanionKind.Summon) == CompanionKind.Beast
			&& SpecializationRules.ClassifyTame(false, CompanionKind.Enemy, CompanionKind.Summon) == CompanionKind.Summon
			&& SpecializationRules.ClassifyTame(true, CompanionKind.Enemy, CompanionKind.Beast) == CompanionKind.Beast,
			"origin protects verified tames while host overrides classify provider prefabs");
		var owner = new CompanionState { Owner = 1 };
		Check(SpecializationRules.Handler(owner, 0, 0, SpecializationActivity.Combat) == 0
			&& SpecializationRules.Handler(owner, 0, 0, SpecializationActivity.Travel) == 0, "idle claims award no combat or travel");
		Check(SpecializationRules.Handler(owner, 1, 0, SpecializationActivity.Combat) == 1
			&& SpecializationRules.Handler(owner, 1, 0, SpecializationActivity.Travel) == 0, "Hold can fight but cannot earn travel");
		var loan = new CompanionState { Owner = 1, Borrower = 2, Controller = 2 };
		Check(SpecializationRules.Handler(loan, 0, 0, SpecializationActivity.Combat) == 2
			&& SpecializationRules.Handler(loan, 0, 2, SpecializationActivity.MountedTravel) == 2
			&& SpecializationRules.Handler(loan, 0, 1, SpecializationActivity.MountedTravel) == 0
			&& SpecializationRules.Handler(loan, 0, 2, SpecializationActivity.Travel) == 0, "loan and mounted credit go to the authorized borrower only");
		Check(SpecializationRules.HandlingActor(loan, 0) == 2 && SpecializationRules.HandlingActor(owner, 0) == 1,
			"handling bonuses use the active borrower or current keeper");
		loan.Controller = 1;
		Check(SpecializationRules.HandlingActor(loan, 0) == 0, "stale control cannot use the original owner's handling bonuses");
		Check(SpecializationRules.Handler(loan, 0, 0, SpecializationActivity.Combat) == 0, "stale original owner cannot earn loaned combat XP");
		loan.Lost = true;
		Check(SpecializationRules.Handler(loan, 2, 2, SpecializationActivity.MountedTravel) == 0, "lost followers award no XP");
		const float ceiling = 1.5f;
		Check(SpecializationRules.EffectScale(-50f, SpecializationScaling.Diminishing, ceiling) == 0f
			&& SpecializationRules.EffectScale(float.NaN, SpecializationScaling.Diminishing, ceiling) == 0f
			&& SpecializationRules.EffectScale(25f, SpecializationScaling.Diminishing, ceiling) == 0.25f
			&& SpecializationRules.EffectScale(100f, SpecializationScaling.Diminishing, ceiling) == 1f
			&& Nearly(SpecializationRules.EffectScale(500f, SpecializationScaling.Diminishing, ceiling), 1.4f)
			&& SpecializationRules.EffectScale(500f, SpecializationScaling.Capped, ceiling) == 1f
			&& SpecializationRules.EffectScale(500f, SpecializationScaling.Linear, ceiling) == 5f, "raw levels resolve independently in all scaling modes");
		Check(Nearly(SpecializationRules.ResolveEffect(0.4f, 5f, 0.85f), 0.85f)
			&& Nearly(0.5f * (1f + SpecializationRules.ResolveEffect(0.35f, 1f, 2f)), 0.675f)
			&& SpecializationRules.ScaledDuration(12, 0.5f) == 8, "effects cap and compose with creature training and mood rates");
		float[] summonOdds = { 50f, 40f, 9f, 1f };
		Check(SpecializationRules.TraitCount(summonOdds, 0.49d) == 0 && SpecializationRules.TraitCount(summonOdds, 0.5d) == 1
			&& SpecializationRules.TraitCount(summonOdds, 0.9d) == 2 && SpecializationRules.TraitCount(summonOdds, 0.99d) == 3,
			"summon trait count follows the configured distribution");
		Check(RecallRules.Cooldown(1, 0.5f) == 300 && RecallRules.Cooldown(20, 0.5f) == 30,
			"summon recall discount preserves the existing cooldown floor");
		var profile = TamedStatProfile.Default;
		var beast21 = TamedStatRules.Calculate(profile, 0, 0, 0, beastmaster: 21).Beastmaster;
		Check(Nearly(beast21.Health, .105f) && Nearly(beast21.Damage, .042f)
			&& Nearly(TamedStatRules.Calculate(profile, 0, 0, 0, beastmaster: 100).Beastmaster.Health, .5f)
			&& Nearly(TamedStatRules.Calculate(profile, 0, 0, 0, beastmaster: 100).Beastmaster.Damage, .2f)
			&& Nearly(TamedStatRules.Calculate(profile, 0, 0, 0, beastmaster: 500).Beastmaster.Health, 2.5f)
			&& Nearly(TamedStatRules.Calculate(profile, 0, 0, 0, beastmaster: 500).Beastmaster.Damage, 1f)
			&& !TamedStatRules.Calculate(profile, 0, 0, 0, socialOnly: true, beastmaster: 100).Beastmaster.HasEffects,
			"domestication Beastmaster scales through legendary level 500 and excludes summons");
		var troll = TamedStatRules.WardenDomestication(profile, "Troll").Domestication;
		var greyling = TamedStatRules.WardenDomestication(profile, "Greyling").Domestication;
		profile.Domestication.Health = 0f;
		profile.DomesticOverrides = 1;
		var overrideFuling = TamedStatRules.WardenDomestication(profile, "Goblin").Domestication;
		Check(Nearly(troll.Health, 0.15f) && Nearly(troll.Damage, 0.05f) && Nearly(greyling.Health, 0.5f)
			&& Nearly(greyling.Damage, 0.2f) && overrideFuling.Health == 0f && Nearly(overrideFuling.Damage, 0.15f),
			"species profiles preserve individual configured overrides including zero");
	}

	private static void CheckSummonLifetime()
	{
		var paidFirst = new StaffRefreshGate();
		Check(!paidFirst.Ready(true,false) && paidFirst.Ready(true,true) && !paidFirst.Ready(true,true), "one refresh per paid staff cast");
		var triggerFirst = new StaffRefreshGate();
		Check(!triggerFirst.Ready(false,true) && !triggerFirst.Ready(false,true) && triggerFirst.Ready(true,false)
			&& !triggerFirst.Ready(true,false), "early trigger waits for payment and never duplicates");
		Check(!StaffRefreshGate.CanExtend(0, 600) && !StaffRefreshGate.CanExtend(600, 600)
			&& StaffRefreshGate.CanExtend(300, 600), "manual refill excludes full and expired timers");
		var profile = SummonLifetimeProfile.Default;
		float loanBond = SummonLifetimeProfile.LifetimeBond(20f, 80f);
		Check(loanBond == 80f && SummonLifetimeProfile.LifetimeBond(80f, 20f) == 80f
			&& SummonLifetimeProfile.LifetimeBond(20f, 0f) == 20f, "higher current bond only, including returned loans");
		var ranksForTimer = new CreatureTrainingRecord.Attribute { Natural = 95, Allocated = 5 };
		Check(Nearly(CreatureTrainingRecord.SummonDurationBonus(CreatureTrainingRecord.Effective(ranksForTimer,100,2.5f)),.20f)
			&& Nearly(CreatureTrainingRecord.SummonDurationBonus(CreatureTrainingRecord.Effective(ranksForTimer,100,2.5f,10)),.25f),
			"natural and allocated Focus include overflow for summons");
		var practiceClock = new SummonClock { Remaining = 500d, Running = true };
		var practice = new SummonPractice();
		Check(practice.Collect(practiceClock,30)==0 && Nearly(practice.Collect(practiceClock,60),.1f)
			&& practice.Collect(practiceClock,60)==0, "batch passive Focus without double counting");
		practiceClock.Change(60,false);
		Check(practice.Collect(practiceClock,200)==0 && Nearly(practice.Collect(practiceClock,200,60),.2f)
			&& practice.Collect(practiceClock,200,-20)==0, "paused time and cap losses give no Focus, actual refill trains");
		practiceClock.Change(300,true,2f);
		Check(Nearly(practice.Collect(practiceClock,330),.1f), "Anchor trains on seconds consumed");
		var focused = profile.WithBonuses(2f, CreatureTrainingRecord.SummonDurationBonus(100f));
		double loanCap = 1350d * 1.2d * 1.2d * 1.08d;
		Check(Math.Abs(focused.Full(50f, loanBond) - loanCap) < .001d
			&& Math.Abs(focused.Refresh(loanCap - 1, 50f, loanBond) - loanCap) < .001d
			&& Math.Abs(focused.Revived(50f, loanBond) - loanCap * .675d) < .001d
			&& focused.Refresh(1, 50f, loanBond) == 111 && profile.Full(50f) == 1350, "Focus increases lifetime and revival without inflating refill amount or other summons");
		foreach (var (level, full, refresh) in new[] { (-12, 600, 60), (0, 600, 60), (50, 1350, 110),
			(100, 2100, 160), (200, 3600, 260), (300, 5100, 360), (500, 8100, 560) })
		{
			Check(profile.Full(level) == full && profile.Refresh(1d, level) == 1 + refresh, "raw summon durations at " + level);
			Check(profile.Refresh(full - 1d, level) == full && profile.Refresh(0d, level) == 0d,
				"sustain fills the headroom and cannot refresh an expired creature");
		}
		Check(Math.Abs(profile.Full(100f, 100f) - 2310d) < 0.001d
			&& Math.Abs(profile.Refresh(2305d, 100f, 100f) - 2310d) < 0.001d
			&& Math.Abs(profile.Refresh(2305d, 100f, 100f, 1.4d) - 2310d) < 0.001d, "Bond adds 10% and both sustain paths use the same cap");
		Check(Math.Abs(profile.Revived(0f, 0f) - 120d) < 0.001d
			&& Math.Abs(profile.Revived(50f, 50f) / profile.Full(50f, 50f) - 0.60d) < 0.001d
			&& Math.Abs(profile.Revived(500f, 100f) - profile.Full(500f, 100f)) < 0.001d,
			"expiration revival restores 20%, increases with Summoner and Bond and caps at 100%");
		var provider = new SummonLifetimeOverrides { BaseSeconds = 300, SecondsPerLevel = 12, RefreshSeconds = 100 };
		var exact = new SummonLifetimeOverrides { MaximumSeconds = 1000, RefreshSeconds = 40, RefreshPerLevel = 1 };
		profile = exact.Apply(provider.Apply(profile));
		Check(profile.Full(0f) == 300d && profile.Full(100f) == 1000d
			&& profile.Refresh(995d, 100f, 100f) == 1000d && profile.Revived(100f, 100f) == 1000d
			&& SummonLifetimeProfile.Default.Refresh(2095d, 100f) == 2100d
			&& profile.Refresh(1300d, 100f) == 1000d, "prefab overrides inherit provider settings and enforce the hard maximum");
		var anchorClock = new SummonClock { Remaining = 60d };
		anchorClock.Change(10d, true, 2f);
		anchorClock.Change(15d, true, .5f);
		Check(anchorClock.At(19d) == 48d, "rate transitions bank elapsed time at the previous rate");
		anchorClock.Change(19d, true, .25f);
		Check(anchorClock.At(23d) == 47d, "two Soul Anchors quarter the Fading drain");
		// During a solo pause frames continue but simulation time stays at 23 seconds.
		for (int frame=0;frame<600;frame++)
			Check(anchorClock.At(23d)==47d && anchorClock.Snapshot(23d)==47000L,"paused Fading display and save agree");
		var pausedReload=SummonClock.FromSnapshot(anchorClock.Snapshot(23d));
		pausedReload.Change(500d,true,.25f);
		Check(pausedReload.At(504d)==46d,"only resumed time counts at the anchor rate");
		anchorClock.Change(23d, false);
		Check(anchorClock.Snapshot(90d) == 47000L, "offline and saved anchored timers preserve remaining time");
		var clock = new SummonClock { Remaining = 600d };
		clock.Change(10d, true);
		Check(clock.At(90d) == 520d, "online elapsed time reduces the countdown");
		clock.Change(90d, false);
		Check(clock.At(9000d) == 520d, "offline time does not reduce duration");
		clock.Change(9000d, true);
		long saved = clock.Snapshot(9050.125d);
		var reloaded = SummonClock.FromSnapshot(saved);
		Check(saved == 469875L && !reloaded.Running && reloaded.At(22000d) == 469.875d,
			"a running clock reloads paused with the same remaining milliseconds");
		reloaded.Change(22000d, true);
		Check(reloaded.At(22020d) == 449.875d && SummonClock.FromSnapshot(0L).At(22000d) == 0d,
			"rejoining resumes from the saved balance and an expired snapshot never refills");
		Check(!SummonLifetimeRules.RedTimer(-1) && SummonLifetimeRules.RedTimer(0) &&
			SummonLifetimeRules.RedTimer(299) && !SummonLifetimeRules.RedTimer(300), "red only under five minutes");
		Check(SummonLifetimeRules.PauseReason(41, false, false, false) == SustainState.Offline &&
			SummonLifetimeRules.PauseReason(41, true, false, false) == SustainState.None &&
			SummonLifetimeRules.PauseReason(41, true, false, true) == SustainState.Active &&
			SummonLifetimeRules.PauseReason(41, true, true, true) == SustainState.SoulAnchor,
			"offline pause ends on rejoin independently of deliberate sustain or anchor");
		var firstRest = new SummonRestMark();
		var secondRest = new SummonRestMark();
		Check(firstRest.Sustains(1, 41, 7) && secondRest.Sustains(1, 41, 13), "one cast can sustain multiple summons");
		Check(!firstRest.Sustains(1, 41, 8) && !firstRest.Sustains(1, 41, 8) && secondRest.Sustains(1, 41, 13),
			"a damaged summon stays unpaused for that cast while nearby summons stay sustained");
		Check(firstRest.Sustains(1, 42, 8), "an explicit recast can sustain the damaged summon again");
		var state = new CompanionState { Owner = 1, Controller = 1, Summon = 1 };
		Check(SummonLifetimeRules.Handler(state, 1) == 1, "following uses the authorized owner");
		state.Controller = 0;
		Check(SummonLifetimeRules.Handler(state, 1) == 1, "hold and wander use the same owner's online status");
		Check(SummonLifetimeRules.CanSustain(state,1,1) && !SummonLifetimeRules.CanSustain(state,1,3), "roaming summon accepts its claimant");
		state.Borrower = 2;
		state.Lost = true;
		Check(SummonLifetimeRules.Handler(state, 1) == 2, "loan and Lost do not stop an online borrower clock");
		Check(SummonLifetimeRules.CanSustain(state,1,1) && SummonLifetimeRules.CanSustain(state,1,2) &&
			!SummonLifetimeRules.CanSustain(state,1,3), "loan preserves both claimant and handler Sustain");
		Check(SummonLifetimeRules.WarningMask(121d) == 0 && SummonLifetimeRules.WarningMask(120d) == 1
			&& SummonLifetimeRules.WarningMask(30d) == 3 && SummonLifetimeRules.WarningSeconds(7 & ~3) == 10,
			"warning thresholds are cumulative and can be deduplicated");
	}

	private static void CheckSummonActions()
	{
		var policy = SummonActionRules.Default;
		Check(policy.Eitr == 25f && policy.Range == 30f && policy.DismissalHold == 120f && policy.Cooldown == 40f,
			"summon action defaults");
		Check(Nearly(SummonActionRules.Heal(40f, 100f, policy.HealFraction), 25.2982f)
			&& Nearly(SummonActionRules.Heal(1f, 250f, policy.HealFraction), 40f)
			&& Nearly(SummonActionRules.Heal(100f, 1000f, policy.HealFraction), 80f)
			&& Nearly(SummonActionRules.Heal(100f, 4000f, policy.HealFraction), 160f)
			&& Nearly(SummonActionRules.Heal(100f, 1000f, AbilityProgression.SoulFraction(policy.HealFraction, 2)), 85f)
			&& Nearly(SummonActionRules.Heal(94f, 100f, policy.HealFraction), 6f)
			&& SummonActionRules.Heal(100f, 100f, policy.HealFraction) == 0f
			&& SummonActionRules.Heal(0f, 100f, policy.HealFraction) == 0f, "Soul Link is capped by missing HP and cannot revive");
		Check(SummonActionRules.MatchesReservation(5, 100, 5, 100)
			&& !SummonActionRules.MatchesReservation(5, 101, 5, 100)
			&& !SummonActionRules.MatchesReservation(6, 100, 5, 100)
			&& SummonActionRules.MatchesReservation(5, 0, 5, 100), "dismissal applies to the verified family with conservative legacy fallback");
		int held = 2;
		Check(Rules.Full(held, 2) && !Rules.Full(held, 3), "multiple holds preserve unused native staff slots");
		var clock = new SummonClock { Remaining = policy.DismissalHold };
		clock.Change(60d, true);
		var reloaded = new SummonClock { Remaining = clock.At(120d) };
		reloaded.Change(90d, true);
		Check(reloaded.At(149d) == 1d && reloaded.At(150d) == 0d, "dismissal hold resumes after reload and releases at its deadline");
	}

	private static void CheckFading()
	{
		var rules = new FadingRules();
		var offline = new FadingRules { FadeWhileOffline = false }.Resolve(0, 0, CompanionKind.Beast);
		var revived = SummonClock.FromSnapshot(1800000);
		revived.Change(10, offline.RunsWithoutHandler(FadingStage.Cooldown));
		Check(!offline.RunsWithoutHandler(FadingStage.Fading) && revived.At(11) == 1799 && revived.At(1810) == 0,
			"saved revival cooldown runs without a handler even when offline Fading is disabled");
		foreach (var (skill, bond, expected) in new[] { (0, 0, 120), (0, 100, 420), (50, 50, 420), (100, 0, 420),
			(100, 100, 720), (200, 100, 1020), (300, 100, 1200), (500, 99, 1197) })
			Check(rules.Resolve(skill, bond, CompanionKind.Summon).Duration == expected, "separately capped Fading window " + skill + "/" + bond);
		foreach (var (skill, initial, halfway) in new[] { (0, 0.2f, 0.125f), (50, 0.45f, 0.25f), (100, 0.7f, 0.375f),
			(150, 0.95f, 0.5f), (160, 1f, 0.525f), (500, 1f, 0.525f) })
		{
			var resolved = rules.Resolve(skill, 65f, CompanionKind.Summon);
			Check(Nearly(resolved.HealthAt(resolved.Duration), initial) && Nearly(resolved.HealthAt(resolved.Duration / 2f), halfway)
				&& Nearly(resolved.HealthAt(0d), 0.05f), "linear health decline at raw specialization " + skill);
		}
		foreach (var (skill, expected) in new[] { (-5, 1800), (0, 1800), (50, 1500), (100, 1200), (150, 900), (200, 600), (250, 300), (500, 300) })
			Check(rules.Resolve(skill, 0f, CompanionKind.Beast).Cooldown == expected, "snapshot cooldown " + skill);
		var captured = rules.Resolve(100f, 100f, CompanionKind.Enemy);
		rules.MaxSkillSeconds = 60f;
		rules.HealthPerLevel = 0f;
		Check(captured.Duration == 720f && Nearly(captured.HealthAt(360), 0.375f), "in-progress Fading retains resolved settings");
		Check(Nearly(captured.Cost, 0.1f) && Nearly(rules.Resolve(0f, 0f, CompanionKind.Summon).Cost, 0.2f)
			&& !FadingRules.CanPay(20f, 100f, 0.2f) && FadingRules.CanPay(20.1f, 100f, 0.2f)
			&& !FadingRules.CanComplete(0d, 3d, 3f) && !FadingRules.CanComplete(1d, 2.99d, 3f)
			&& FadingRules.CanComplete(0.001d, 3d, 3f), "strict affordability, full hold and deadline");
		Check(FadingRules.SavedRecordToken(22L, 21L, 20L, 20L) == 22L
			&& FadingRules.SavedRecordToken(0L, 22L, 21L, 21L) == 22L
			&& FadingRules.SavedRecordToken(0L, 0L, 22L, 21L) == 22L, "saved Fading links favor the current generation");
		Check(FadingRules.RestoreAsLost(FadingStage.Restoring, 22L, 22L, 50f)
			&& FadingRules.RestoreAsLost(FadingStage.Cooldown, 22L, 0L, 0f)
			&& !FadingRules.RestoreAsLost(FadingStage.Cooldown, 22L, 0L, 50f)
			&& !FadingRules.RestoreAsLost(FadingStage.Cooldown, 22L, 21L, 0f)
			&& !FadingRules.RestoreAsLost(FadingStage.Restoring, 22L, 0L, 0f), "saved deaths cannot revive and living or still-restoring companions remain intact");
		Check(Nearly(FadingRules.DrakeStep(float.PositiveInfinity, false, .02f), -.04f)
			&& Nearly(FadingRules.DrakeStep(.1f, false, 1f), -.1f)
			&& FadingRules.DrakeStep(-.4f, false, .02f) == 0f, "drift on reload and clamp to surface");
		Check(FadingRules.DrakeVerticalSpeed(float.PositiveInfinity, false) == -2f &&
			FadingRules.DrakeVerticalSpeed(30f, true) == -2f &&
			Nearly(FadingRules.DrakeVerticalSpeed(0.1f, false), -0.3f) &&
			FadingRules.DrakeVerticalSpeed(-1f, false) == 0f &&
			FadingRules.DrakeVerticalSpeed(-5f, true) == 1.5f, "Drakes descend slowly, only water lifts them");
		foreach (bool water in new[] { false, true })
		{
			float clearance = 40f;
			for (int tick = 0; tick < 1200; tick++) clearance += 0.02f * FadingRules.DrakeVerticalSpeed(clearance, water);
			Check(clearance >= 0f && clearance <= 0.04f, "fading Drake settles at surface");
		}
		Check(FadingRules.CanRevive(1L, 1L, 2L) && FadingRules.CanRevive(2L, 1L, 2L)
			&& !FadingRules.CanRevive(3L, 1L, 2L) && !FadingRules.CanRevive(0L, 0L, 0L), "only owner and active borrower can revive");
		Check(FadingRules.CanRevive(1L, 0L, 0L, allowUnclaimed: true)
			&& !FadingRules.CanRevive(0L, 0L, 0L, allowUnclaimed: true)
			&& !FadingRules.CanRevive(3L, 1L, 2L, allowUnclaimed: true), "unclaimed revival never grants access to someone else's companion");
	}
	private static void CheckCreatureNames()
	{
		Check(CreatureDisplayName.WithNickname("Flame resistant blinking Boar", "Boar", "Bobby") == "Flame resistant blinking Bobby",
			"nickname preserves modifier prefixes");
		Check(CreatureDisplayName.WithNickname("Armored Neck (Summon) of Frost", "Neck (Summon)", "Ripple") == "Armored Ripple of Frost",
			"nickname preserves modifier suffixes");
		Check(CreatureDisplayName.WithNickname("Boar", "Boar", " Bobby ") == "Bobby"
			&& CreatureDisplayName.WithNickname("Blinking Boar", "Boar", "") == "Blinking Boar", "plain and unnamed creatures keep native naming");
		Check(CreatureDisplayName.WithNickname("Cloaked Boarling", "Boar", "Bobby") == "Bobby · Cloaked Boarling",
			"an unmatched decorator remains visible without partial species replacement");
	}

	private static void CheckLostFollowers()
	{
		var summon = new CompanionState { Summon = 1, Owner = 1, OwnerName = "Caster", Controller = 1, Revision = 9, DistanceCm = 500 };
		Check(Rules.CanBecomeLost(summon, 1) && !Rules.CanBecomeLost(summon, 2), "only the active handler can lose a follower");
		var data = new ZDO();
		summon.Write(data);
		Check(!CompanionState.Read(data).Lost, "existing active creatures default to recovered");
		Rules.SetLost(summon, true).Write(data);
		var lost = CompanionState.Read(data);
		Check(lost.Lost && lost.Revision == 10 && lost.Controller == 1 && lost.Owner == 1 && lost.IsSummon
			&& lost.OwnerName == "Caster" && lost.DistanceCm == 500 && Rules.Full(lost.Controller == 1 ? 1 : 0, 1),
			"lost state persists, retains identity and reserves its follower slot");
		Check(Decide(Command.Passive, 1, lost, out _) != null && Decide(Command.Wander, 1, lost, out _) != null
			&& Decide(Command.Follow, 1, lost, out _) != null && Decide(Command.RemoveLost, 2, lost, out _) != null
			&& !Rules.NeedsFollowerOrder(Command.Wander, 1, lost) && !Rules.CanGiveTacticalOrder(1, lost, 1)
			&& !RecallRules.CanRecall(lost, 1, true) && !RecallRules.CanRecall(lost, 1, false),
			"lost followers reject individual and group orders, tactical orders, recall and removal by strangers");
		Check(!Rules.CanRecoverLost(lost, 1, 61f * 61f, 60f) && !Rules.CanRecoverLost(lost, 2, 1f, 60f)
			&& Rules.CanRecoverLost(lost, 1, 60f * 60f, 60f) && Rules.LostDistance(90, 120, 20) == 240
			&& Rules.LostDistance(90, 40, 3) == 150 && Rules.LostDistance(350, 120, 20) == 350
			&& Rules.LostDistance(90, 40, 160) == 170,
			"automatic recovery uses handler command range and has separation hysteresis");
		var recovered = Rules.SetLost(lost, false);
		Check(recovered.Controller == 1 && recovered.Revision == 11 && Rules.GroupSummon(recovered, 1) == SummonGroup.Following,
			"recovery restores the original assignment at a new revision");
		Check(Decide(Command.RemoveLost, 1, lost, out var roaming) == null && !roaming.Lost && roaming.Controller == 0
			&& roaming.IsSummon && roaming.Owner == 1 && roaming.OwnerName == "Caster" && roaming.Revision == 11
			&& Rules.GroupSummon(roaming, 1) == SummonGroup.NotFollowing && Rules.GroupSummon(lost, 1) == SummonGroup.Lost,
			"removing a lost summon frees its slot and keeps the summon bound to its caster");
		var loan = lost;
		loan.Controller = loan.Borrower = 2;
		Check(Rules.GroupSummon(loan, 1) == SummonGroup.Loaned && Rules.IsPersonal(loan, 1) && Rules.IsPersonal(loan, 2)
			&& !Rules.IsPersonal(loan, 3) && Decide(Command.RemoveLost, 2, loan, out var loaned) == null && loaned.Borrower == 2 && loaned.Owner == 1,
			"the original caster sees a loaned summon, and removing it from the borrower's following preserves the loan");
		var beasts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CustomWolf" };
		var enemies = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "CustomEnemy", "Neck" };
		Check(Rules.Classify(true, "Troll", false, beasts, enemies) == CompanionKind.Summon
			&& Rules.Classify(false, "Wolf", false, beasts, enemies) == CompanionKind.Beast
			&& Rules.Classify(false, "CustomWolf", false, beasts, enemies) == CompanionKind.Beast
			&& Rules.Classify(false, "Neck", true, beasts, enemies) == CompanionKind.Enemy
			&& Rules.Classify(false, "Greydwarf", false, beasts, enemies) == CompanionKind.Enemy,
			"summon identity takes priority and hostile beasts retain their beast classification");
	}
}
