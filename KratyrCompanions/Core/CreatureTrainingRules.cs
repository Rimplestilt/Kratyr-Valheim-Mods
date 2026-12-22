using System;
using System.IO;
using System.Linq;

namespace Kratyr.Companions
{
	internal enum CreatureAttribute { Vitality, Strength, Agility, Fortitude = 3, Endurance, Discipline, Recovery, Resilience = 7, Potency, Precision, Focus, Ingenuity, Riding = 12 }
	internal enum TrainingActivity { Combat, Travel, Recovery, Injury, Revival, Discipline, Rest, Harvest, MountedJump, MountedSwim, FocusPractice }

	internal readonly struct TrainingCurve
	{
		internal readonly float Base, Scale, Power;
		internal TrainingCurve(float basis, float scale, float power) { Base = basis; Scale = scale; Power = power; }
		internal float Required(int level) => (float)Math.Max(1d, Math.Min(1_000_000_000d, Base * Math.Pow(1d + Math.Max(0, level) / (double)Scale, Power)));
	}

	internal readonly struct TrainingAward
	{
		internal readonly float Experience, AttributeExperience, Secondary;
		internal readonly TrainingActivity Activity;
		internal readonly bool Kill, Boss;
		// Conditioning must never increase lifetime training XP or its death reward.
		internal TrainingAward WithConditioning(float factor) =>
			new TrainingAward(Experience, AttributeExperience * factor, Activity, Kill, Boss, Secondary);

		internal TrainingAward(float experience, float attributeExperience, TrainingActivity activity, bool kill = false, bool boss = false, float secondary = 0f)
		{
			Secondary = secondary; Experience = experience; AttributeExperience = attributeExperience; Activity = activity; Kill = kill; Boss = boss;
		}
	}

	internal sealed class CreatureTrainingRecord
	{
		internal const int AttributeCount = 13;
		private const int OriginalCount = 7, ExpandedCount = 12, RidingExtension = 1 + 12;
		internal static int RidingCost(int rank, int basis = 20, int step = 2) => basis + step * rank;

		internal bool AwardRide(int cm, int metres, int basis, int step, int cap)
		{
			ref var row = ref Attributes[(int)CreatureAttribute.Riding];
			cap = Math.Min(100, cap);
			if (cm <= 0 || metres <= 0 || basis <= 0 || step < 0 || row.Natural >= cap) return false;
			int level = row.Natural;
			double progress = row.XP + cm / (100d * metres);
			while (level < cap && progress + 0.00001 >= RidingCost(level, basis, step))
				progress -= RidingCost(level++, basis, step);
			int refund = Math.Max(0, Math.Min(level - row.Natural, level + row.Allocated - cap));
			if (refund > SafetyLimit - Points) return false;
			row.Natural = level;
			row.Allocated -= refund;
			Points += refund;
			row.XP = level >= cap ? 0 : (float)Math.Max(0, progress);
			AdvanceRevision();
			return true;
		}
		// Formats 6–8 extend 3–5 with five additional natural/allocated/XP triples.
		private const int Extension = 5 * 12;
		internal static float WorkInterval(float seconds, float efficiency) => seconds / (1f + efficiency);
		internal static int RestInterval(int seconds, int floor, float focus)
			=> Math.Max(Math.Max(1, floor), (int)Math.Round(seconds * (1f - focus)));

		internal static float SpecialistBonus(CreatureAttribute id, float effective)
			=> Math.Min(100f, effective) * (id switch
			{
				CreatureAttribute.Focus => .0015f,
				CreatureAttribute.Potency or CreatureAttribute.Ingenuity => .0025f,
				_ => 0f
			});
		private const byte LegacyFormat = 1, UnrankedFormat = 2, Format = 3, SoulFormat = 4, TransferTotalFormat = 5;
		private const int BinarySize = 133;
		private const int UpgradeDataSize = 2 * sizeof(int) + sizeof(long);
		internal const int SafetyLimit = 1_000_000;
		internal struct Attribute
		{
			internal int Natural, Allocated;
			internal float XP;
		}
		internal readonly Attribute[] Attributes = new Attribute[AttributeCount];
		internal int Revision, Level, Points, Kills, Assists, Bosses;
		internal CreatureTrait[] Traits;
		internal byte[] TraitRanks;
		internal int StarPurchases, TrainedLevel;
		internal float XP, LifetimeXP, Travel;
		// Format 4 stored a transfer receipt but omitted the amount.
		private long transferredXP;
		internal long LastCombatAward, LastSpecialSpend, LastSoulSpend;

		internal int TraitRank(int index) => TraitRanks == null ? 1 : TraitRanks[index];
		internal int StarPrice => 5 * (StarPurchases + 1);

		internal bool CanBuyStar(int level, int maxStars)
			=> level > 0 && level <= maxStars && level >= TrainedLevel && Points >= StarPrice;

		internal bool BuyStar(int level, int maxStars, long receipt)
		{
			if (receipt <= LastSpecialSpend || !CanBuyStar(level, maxStars)) return false;
			Points -= StarPrice;
			StarPurchases++;
			TrainedLevel = level + 1;
			LastSpecialSpend = receipt;
			AdvanceRevision();
			return true;
		}

		internal const int RerollPrice = 2, AddTraitPrice = 3, ReliabilityPrice = 1;
		internal bool ReplaceTrait(int index, CreatureTrait trait, byte rank, long receipt)
		{
			if (Traits == null || (uint)index >= (uint)Traits.Length) return false;
			return ChangeTrait(index, trait, rank, receipt, RerollPrice, Traits.Length);
		}

		internal bool AddTrait(CreatureTrait trait, byte rank, long receipt)
			=> Traits != null && Traits.Length < CreatureTraits.MaxTraits
				&& ChangeTrait(Traits.Length, trait, rank, receipt, AddTraitPrice, Traits.Length + 1);

		private bool ChangeTrait(int index, CreatureTrait trait, byte rank, long receipt, int price, int length)
		{
			if (Points < price || receipt <= LastSpecialSpend || Array.IndexOf(Traits, trait) >= 0 || rank < 1 || rank > 3) return false;
			var traits = new CreatureTrait[length];
			var ranks = new byte[length];
			Array.Copy(Traits, traits, Traits.Length);
			for (int i = 0; i < Traits.Length; i++) ranks[i] = (byte)TraitRank(i);
			traits[index] = trait;
			ranks[index] = rank;
			Array.Sort(traits, ranks);
			Traits = traits;
			TraitRanks = ranks;
			return SpecialSpend(price, receipt);
		}

		internal bool SpecialSpend(int price, long receipt)
		{
			if (price <= 0 || Points < price || receipt <= LastSpecialSpend) return false;
			Points -= price;
			LastSpecialSpend = receipt;
			AdvanceRevision();
			return true;
		}

		internal bool CanSpend(int[] allocation, int expectedRevision, out int total)
		{
			total = 0;
			if (allocation?.Length != AttributeCount || Revision != expectedRevision || Points <= 0) return false;
			for (int i = 0; i < AttributeCount; i++)
			{
				int count = allocation[i];
				if (i == (int)CreatureAttribute.Riding && count > 100 - Attributes[i].Natural - Attributes[i].Allocated) return false;
				if (count < 0 || count > Points - total || count > SafetyLimit - Attributes[i].Allocated) return false;
				total += count;
			}
			return total > 0;
		}

		internal const int ResetCost = 100;

		internal int RefundablePoints
		{
			get
			{
				int total = 0;
				foreach (var attribute in Attributes) total += attribute.Allocated;
				return total;
			}
		}

		internal bool CanReset(int revision)
		{
			int refund = RefundablePoints;
			return Revision == revision && refund > 0 && refund <= SafetyLimit - Points;
		}

		internal bool ResetAllocations(int revision, long receipt)
		{
			if (receipt <= LastSoulSpend || !CanReset(revision)) return false;
			Points += RefundablePoints;
			for (int i = 0; i < Attributes.Length; i++) Attributes[i].Allocated = 0;
			LastSoulSpend = receipt;
			AdvanceRevision();
			return true;
		}

		internal bool Spend(int[] allocation, int expectedRevision)
		{
			if (!CanSpend(allocation, expectedRevision, out int total)) return false;
			for (int i = 0; i < AttributeCount; i++) Attributes[i].Allocated += allocation[i];
			Points -= total;
			AdvanceRevision();
			return true;
		}

		internal int AddLevels(int levels, int pointsPerLevel)
		{
			int gained = Math.Min(levels, SafetyLimit - Level);
			if (gained <= 0) return 0;
			Level += gained;
			if (Level == SafetyLimit) XP = 0f;
			GrantPoints(gained, pointsPerLevel);
			AdvanceRevision();
			return gained;
		}

		internal int AddNaturalLevels(CreatureAttribute attribute, int levels, int cap)
		{
			int index = (int)attribute;
			if (index < 0 || index >= AttributeCount || attribute == CreatureAttribute.Riding) return 0;
			ref var entry = ref Attributes[index];
			cap = Math.Min(cap, SafetyLimit);
			int gained = Math.Min(levels, cap - entry.Natural);
			if (gained <= 0) return 0;
			entry.Natural += gained;
			if (entry.Natural == cap) entry.XP = 0f;
			AdvanceRevision();
			return gained;
		}

		private void GrantPoints(int levels, int pointsPerLevel)
			=> Points = (int)Math.Min(SafetyLimit, Points + (long)levels * pointsPerLevel);

		internal double TotalTrainingXP(TrainingCurve curve) => (double)LifetimeXP + TransferredXP(curve);

		internal double TrainingXPSince(TrainingCurve curve, string recoveredRecord)
		{
			double previous = string.IsNullOrEmpty(recoveredRecord) ? 0d : Decode(recoveredRecord)?.TotalTrainingXP(curve) ?? 0d;
			return UnrecoveredXP(curve, previous);
		}

		internal double UnrecoveredXP(TrainingCurve curve, double previous)
		{
			return Math.Max(0d, TotalTrainingXP(curve) - Math.Max(0d, previous));
		}

		private long TransferredXP(TrainingCurve curve)
		{
			if (transferredXP >= 0) return transferredXP;
			double progress = XP;
			if (curve.Power == 0f) progress += Level * (double)curve.Required(0);
			else for (int level = 0; level < Level; level++)
			{
				float cost = curve.Required(level);
				if (cost >= 1e9f)
				{
					progress += (Level - level) * (double)cost;
					break;
				}
				progress += cost;
			}
			return transferredXP = (long)Math.Max(0d, Math.Round(progress - LifetimeXP));
		}

		internal static int SoulEssenceReward(double earned, float fraction)
			=> !double.IsNaN(earned) && !double.IsInfinity(earned) && TamedStatRules.Finite(fraction)
				? (int)Math.Floor(Math.Min(1e9d, Math.Max(0d, earned) * (double)Math.Max(0f, Math.Min(1f, fraction)))) : 0;

		internal static int LoanDeathShare(int total, float ownerBond, float borrowerBond)
		{
			if (total <= 0 || !TamedStatRules.Finite(borrowerBond) || borrowerBond <= 0f) return 0;
			if (!TamedStatRules.Finite(ownerBond)) return 0;
			double owner = Math.Max(0f, Math.Min(100f, ownerBond)), guest = Math.Min(100f, borrowerBond);
			// Nearest whole unit. Exact ties leave the odd unit with the owner.
			return (int)Math.Ceiling(total * guest / (owner + guest) - 0.5d);
		}

		internal static int BorrowerEssence(int total, float bond)
			=> TamedStatRules.Finite(bond) && total > 0 ? (int)Math.Floor((double)total * Math.Max(0f, Math.Min(100f, bond)) / 200d) : 0;

		internal int EssenceToNextLevel(TrainingCurve curve, int balance)
			=> Level >= SafetyLimit ? 0 : Math.Min(Math.Max(0, balance), (int)Math.Ceiling(Math.Max(0, curve.Required(Level) - XP)));

		internal int EssenceCapacity(TrainingCurve curve, int balance)
		{
			if (balance <= 0 || Level >= SafetyLimit) return 0;
			double lowerBound = (SafetyLimit - Level) * (double)curve.Required(Level) - XP;
			if (lowerBound >= balance) return balance;
			double room = -XP;
			if (curve.Power == 0f) room = lowerBound;
			else for (int level = Level; level < SafetyLimit && room < balance; level++) room += curve.Required(level);
			return (int)Math.Min(balance, Math.Max(0d, Math.Ceiling(room)));
		}

		internal (int Level, float XP) PreviewEssence(int amount, TrainingCurve curve)
		{
			int level = Level;
			double available = (double)XP + amount;
			if (curve.Power == 0f)
			{
				float cost = curve.Required(level);
				int levels = (int)Math.Min(SafetyLimit - level, Math.Floor(available / cost));
				level += levels;
				available -= levels * (double)cost;
			}
			else while (level < SafetyLimit)
			{
				float cost = curve.Required(level);
				if (available < cost) break;
				available -= cost;
				level++;
			}
			return (level, level == SafetyLimit ? 0f : (float)available);
		}

		internal bool ApplyEssence(int amount, long receipt, TrainingCurve curve, int points)
		{
			if (receipt <= LastSoulSpend || amount <= 0 || EssenceCapacity(curve, amount) < amount) return false;
			transferredXP = TransferredXP(curve) + amount;
			int previous = Level;
			(Level, XP) = PreviewEssence(amount, curve);
			int gained = Level - previous;
			GrantPoints(gained, points);
			LastSoulSpend = receipt;
			AdvanceRevision();
			return true;
		}

		internal void Award(TrainingAward award, TrainingCurve levelCurve, TrainingCurve attributeCurve, int points, int naturalCap, bool levels = true)
		{
			if (levels)
			{
				LightlyAdvance(ref Level, ref XP, award.Experience, levelCurve, SafetyLimit, out int gained);
				GrantPoints(gained, points);
			}
			LifetimeXP = Math.Min(1e12f, LifetimeXP + ValidXP(award.Experience));
			if (award.Activity == TrainingActivity.Combat)
			{
				if (award.Kill) Kills = Math.Min(int.MaxValue - 1, Kills) + 1;
				else Assists = Math.Min(int.MaxValue - 1, Assists) + 1;
				if (award.Boss) Bosses = Math.Min(int.MaxValue - 1, Bosses) + 1;
				Train(CreatureAttribute.Strength, .60f * (1f - award.Secondary));
				Train(CreatureAttribute.Precision, .60f * award.Secondary);
				Train(CreatureAttribute.Vitality, 0.25f);
				Train(CreatureAttribute.Agility, 0.15f);
			}
			else if (award.Activity == TrainingActivity.Travel)
			{
				Train(CreatureAttribute.Agility, 0.45f);
				Train(CreatureAttribute.Endurance, 0.35f);
				Train(CreatureAttribute.Discipline, 0.20f);
			}
			else if (award.Activity == TrainingActivity.FocusPractice) Train(CreatureAttribute.Focus, 1f);
			else if (award.Activity == TrainingActivity.MountedJump) Train(CreatureAttribute.Agility, 1f);
			else if (award.Activity == TrainingActivity.MountedSwim) Train(CreatureAttribute.Endurance, 1f);
			else if (award.Activity == TrainingActivity.Injury)
			{
				Train(CreatureAttribute.Fortitude, .85f * (1f - award.Secondary));
				Train(CreatureAttribute.Resilience, .85f * award.Secondary);
				Train(CreatureAttribute.Vitality, 0.15f);
			}
			else if (award.Activity == TrainingActivity.Revival)
			{
				Train(CreatureAttribute.Recovery, 0.65f);
			}
			else if (award.Activity == TrainingActivity.Discipline)
			{
				Train(CreatureAttribute.Discipline, 1f);
			}
			else if (award.Activity == TrainingActivity.Rest)
			{
				Train(CreatureAttribute.Potency, 1f);
				Train(CreatureAttribute.Focus, .5f);
			}
			else if (award.Activity == TrainingActivity.Harvest)
			{
				Train(CreatureAttribute.Ingenuity, 1f);
			}
			else
			{
				Train(CreatureAttribute.Recovery, 0.80f);
			}
			AdvanceRevision();

			void Train(CreatureAttribute attribute, float share)
			{
				if (naturalCap <= 0) return;
				ref var item = ref Attributes[(int)attribute];
				LightlyAdvance(ref item.Natural, ref item.XP, award.AttributeExperience * share, attributeCurve, naturalCap, out _);
			}
		}

		internal void AdvanceRevision() => Revision = Revision == int.MaxValue ? 1 : Revision + 1;
		private static float ValidXP(float value) => TamedStatRules.Finite(value) && value > 0f ? Math.Min(1e9f, value) : 0f;
		private static void LightlyAdvance(ref int level, ref float xp, float earned, TrainingCurve curve, int cap, out int gained)
		{
			gained = 0;
			if (!(earned > 0f) || level >= cap) return;
			xp = Math.Min(1e9f, xp + ValidXP(earned));
			while (gained < 64 && level < cap)
			{
				float cost = curve.Required(level);
				if (xp < cost) break;
				xp -= cost;
				level++;
				gained++;
			}
			if (level == cap) xp = 0f;
		}

		internal static float Effective(Attribute value, int threshold, float overflow, int extraPoints = 0)
		{
			int total = value.Natural + value.Allocated + extraPoints;
			return Math.Min(total, threshold) + Math.Max(0, total - threshold) * overflow;
		}

		internal static float SummonDurationBonus(float effective) => effective * .002f;

		internal static float MountCapacity(Attribute value,int threshold,float overflow,int extraPoints=0) =>
			.005f*Effective(value,threshold,overflow,extraPoints);

		// Joint wear uses actual ranks. The general overflow multiplier still applies to swimming.
		internal static float JointWearReduction(Attribute value, float rate, float cap, int extraPoints = 0)
		{
			int ranks = value.Natural + value.Allocated + extraPoints;
			float weighted = Math.Min(100, ranks) * .8f + Math.Max(0, ranks - 100);
			return AttributeBonus(weighted, rate, Math.Min(.95f, cap));
		}

		internal static float AttributeBonus(float effective, float rate, float cap)
			=> Math.Min(cap, effective * rate);

		internal string Encode()
		{
			using (var stream = new MemoryStream(BinarySize + Extension + RidingExtension + UpgradeDataSize + 2 * sizeof(long) + 3 * CreatureTraits.MaxTraits))
			using (var writer = new BinaryWriter(stream))
			{
				byte format = LastSoulSpend == 0 ? Format : transferredXP < 0 ? SoulFormat : TransferTotalFormat;
				writer.Write((byte)(format + 6));
				writer.Write((byte)AttributeCount);
				writer.Write(Revision); writer.Write(Level); writer.Write(Points); writer.Write(Traits?.Length ?? -1); writer.Write(Kills); writer.Write(Assists); writer.Write(Bosses);
				writer.Write(XP); writer.Write(LifetimeXP); writer.Write(Travel); writer.Write(LastCombatAward);
				foreach (var attribute in Attributes)
				{
					writer.Write(attribute.Natural); writer.Write(attribute.Allocated); writer.Write(attribute.XP);
				}
				writer.Write(StarPurchases); writer.Write(TrainedLevel); writer.Write(LastSpecialSpend);
				if (LastSoulSpend != 0) writer.Write(LastSoulSpend);
				if (format == TransferTotalFormat) writer.Write(transferredXP);
				for (int i = 0; Traits != null && i < Traits.Length; i++)
				{
					writer.Write((ushort)Traits[i]);
					writer.Write((byte)TraitRank(i));
				}
				return Convert.ToBase64String(stream.GetBuffer(), 0, (int)stream.Length);
			}
		}

		internal static CreatureTrainingRecord Decode(string encoded)
		{
			if (string.IsNullOrEmpty(encoded)) return new CreatureTrainingRecord();
			if (encoded.Length < (BinarySize + 2) / 3 * 4
				|| encoded.Length > (BinarySize + Extension + RidingExtension + UpgradeDataSize + 2 * sizeof(long) + 3 * CreatureTraits.MaxTraits + 2) / 3 * 4) return null;
			try
			{
				byte[] bytes = Convert.FromBase64String(encoded);
				if (bytes.Length < BinarySize) return null;
				using (var reader = new BinaryReader(new MemoryStream(bytes, false)))
				{
					byte format = reader.ReadByte();
					bool expanded = format >= 6 && format <= 8;
					bool riding = format >= 9 && format <= 11;
					if (riding && reader.ReadByte() != AttributeCount) return null;
					if (riding) format -= 6;
					else if (expanded) format -= 3;
					if (format != LegacyFormat && format != UnrankedFormat && format != Format && format != SoulFormat && format != TransferTotalFormat) return null;
					int revision = reader.ReadInt32(), level = reader.ReadInt32(), points = reader.ReadInt32(), traitValue = reader.ReadInt32();
					bool ranked = format >= Format;
					int transferBytes = format == TransferTotalFormat ? 2 * sizeof(long) : format == SoulFormat ? sizeof(long) : 0;
					if (traitValue < -1 || (format == LegacyFormat
						? traitValue >= 1 << CreatureTraits.LegacyCount || bytes.Length != BinarySize
						: traitValue > CreatureTraits.MaxTraits
							|| bytes.Length != BinarySize + (riding ? Extension + RidingExtension : expanded ? Extension : 0) + (ranked ? UpgradeDataSize : 0) + transferBytes
								+ Math.Max(0, traitValue) * (ranked ? 3 : 2))) return null;
					var record = new CreatureTrainingRecord
					{
						Revision = revision, Level = level, Points = points,
						Kills = reader.ReadInt32(), Assists = reader.ReadInt32(), Bosses = reader.ReadInt32(),
						XP = reader.ReadSingle(), LifetimeXP = reader.ReadSingle(), Travel = reader.ReadSingle(), LastCombatAward = reader.ReadInt64()
					};
					if (record.Revision < 0 || !ValidCount(record.Level) || !ValidCount(record.Points)
						|| record.Kills < 0 || record.Assists < 0 || record.Bosses < 0 || record.LastCombatAward < 0
						|| !ValidNumber(record.XP) || !ValidNumber(record.LifetimeXP) || !ValidNumber(record.Travel)) return null;
					for (int i = 0; i < (riding ? AttributeCount : expanded ? ExpandedCount : OriginalCount); i++)
					{
						var attribute = new Attribute { Natural = reader.ReadInt32(), Allocated = reader.ReadInt32(), XP = reader.ReadSingle() };
						if (!ValidCount(attribute.Natural) || !ValidCount(attribute.Allocated) || !ValidNumber(attribute.XP)) return null;
						if (i == (int)CreatureAttribute.Riding && (attribute.Natural + attribute.Allocated > 100 || attribute.XP > 1000000f)) return null;
						record.Attributes[i] = attribute;
					}
					if (ranked)
					{
						record.StarPurchases = reader.ReadInt32();
						record.TrainedLevel = reader.ReadInt32();
						record.LastSpecialSpend = reader.ReadInt64();
						if (format >= SoulFormat) record.LastSoulSpend = reader.ReadInt64();
						if (format == SoulFormat) record.transferredXP = -1;
						if (format == TransferTotalFormat)
						{
							record.transferredXP = reader.ReadInt64();
							if (record.LastSoulSpend <= 0 || record.transferredXP < 0 || record.transferredXP > 1_000_000_000L * SafetyLimit) return null;
						}
						if ((uint)record.StarPurchases > 100 || (uint)record.TrainedLevel > 101 || record.LastSpecialSpend < 0
							|| record.LastSoulSpend < 0
							|| (record.StarPurchases == 0 ? record.TrainedLevel != 0 : record.TrainedLevel <= record.StarPurchases)) return null;
					}
					if (format == LegacyFormat)
					{
						record.Traits = CreatureTraits.FromLegacy(traitValue);
						if (record.Traits?.Length > CreatureTraits.MaxTraits) return null;
					}
					else if (traitValue >= 0)
					{
						record.Traits = traitValue == 0 ? CreatureTraits.Empty : new CreatureTrait[traitValue];
						if (ranked && traitValue > 0) record.TraitRanks = new byte[traitValue];
						for (int i = 0; i < traitValue; i++)
						{
							var id = (CreatureTrait)reader.ReadUInt16();
							if (i > 0 && id <= record.Traits[i - 1]) return null;
							record.Traits[i] = id;
							if (ranked)
							{
								byte rank = reader.ReadByte();
								if (rank < 1 || rank > 3) return null;
								record.TraitRanks[i] = rank;
							}
						}
					}
					return record;
				}
			}
			catch (FormatException) { return null; }
		}
		private static bool ValidCount(int value) => value >= 0 && value <= SafetyLimit;
		private static bool ValidNumber(float value) => value >= 0f && TamedStatRules.Finite(value);
	}

	internal static class CreatureTrainingRules
	{
		internal static bool VictoryActive(long stamp,long now) => stamp>0 && now>=stamp && now-stamp<480;
		internal static bool VictoryReady(long stamp,long now) => now>0 && (stamp==0 || now>=stamp && now-stamp>=1800);
		internal const float CareAwardThreshold = 0.05f;

		internal static float CareFraction(float amount, float maximum)
		{
			if (!TamedStatRules.Finite(amount) || !TamedStatRules.Finite(maximum) || amount <= 0f || maximum <= 0f) return 0f;
			float relative = amount / maximum;
			// Retain normal pacing for smaller creatures. Larger creatures get a partial credit for the same raw HP.
			return relative + 0.20f * Math.Max(0f, amount / 1000f - relative);
		}
		internal static float CreditDamage(float lost, float maximum, float alreadyCredited)
			=> TamedStatRules.Finite(lost) && lost > 0f ? Math.Min(lost, Math.Max(0f, maximum - alreadyCredited)) : 0f;

		internal static float EncounterXP(float hp, float attack, float basis, float referenceHealth, float referenceAttack,
			float healthWeight, float attackWeight, float multiplier, float minimum, float maximum)
		{
			if (!(hp > 0f) || !TamedStatRules.Finite(hp) || !(basis > 0f) || !(multiplier > 0f)) return 0f;
			double reward = basis * Math.Pow(Math.Min(1e6f, hp / referenceHealth), healthWeight);
			if (TamedStatRules.Finite(attack) && attack > 0f)
				reward *= Math.Pow(Math.Min(1e6f, attack / referenceAttack), attackWeight);
			return (float)Math.Max(minimum, Math.Min(maximum, reward * multiplier));
		}

		internal static float Share(float pool, float damage, float total, float eligible, int participants, float shared)
		{
			if (!(eligible > 0f) || !(total >= eligible) || participants <= 0 || !(damage > 0f)) return 0f;
			return pool * (eligible / total) * (shared / participants + (1f - shared) * damage / eligible);
		}

	}
}
