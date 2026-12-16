using System;
using System.Collections.Generic;

namespace Kratyr.Taming
{
	public enum BiologicalSex { Unknown, Male, Female, None }
	public enum SexMode { Unassigned, MaleFemale, Sexless }
	public enum BirthMode { Native, Disabled, LiveBirth, EggLaying, DirectOffspring }

	public sealed class SexRule
	{
		public SexMode? Mode { get; set; }
		public float? MaleChance { get; set; }
		public bool? ReadZephyrfitSex { get; set; }
		internal void Validate()
		{
			if (Mode.HasValue && !Enum.IsDefined(typeof(SexMode), Mode.Value)) throw new FormatException("Unknown sex mode.");
			BiologyProfile.Range(MaleChance, 0, 1, "maleChance");
		}
	}

	public sealed class BreedingRule
	{
		public BirthMode? Mode { get; set; }
		public string MateGroup { get; set; }
		public string Offspring { get; set; }
		public string Adult { get; set; }
		public int? Count { get; set; }
		public int? PopulationCap { get; set; }
		public float? Radius { get; set; }
		public float? MinimumHealth { get; set; }
		public float? MatingSeconds { get; set; }
		public float? GestationSeconds { get; set; }
		public float? IncubationSeconds { get; set; }
		public float? GrowthSeconds { get; set; }
		public float? MaturitySeconds { get; set; }
		internal void Validate()
		{
			if (Mode.HasValue && !Enum.IsDefined(typeof(BirthMode), Mode.Value)) throw new FormatException("Unknown reproduction mode.");
			BiologyProfile.Range(Count, 1, 8, "count");
			BiologyProfile.Range(PopulationCap, 2, 64, "populationCap");
			BiologyProfile.Range(Radius, 1, 60, "radius");
			BiologyProfile.Range(MinimumHealth, 0, 1, "minimumHealth");
			BiologyProfile.Range(MatingSeconds, 5, 31536000, "matingSeconds");
			BiologyProfile.Range(GestationSeconds, 1, 31536000, "gestationSeconds");
			BiologyProfile.Range(IncubationSeconds, 1, 31536000, "incubationSeconds");
			BiologyProfile.Range(GrowthSeconds, 1, 31536000, "growthSeconds");
			BiologyProfile.Range(MaturitySeconds, 0, 31536000, "maturitySeconds");
			foreach (var name in new[] { MateGroup, Offspring, Adult })
				if (name != null && (name.Length > 100 || name.Length == 0 || name.Trim() != name)) throw new FormatException("Invalid biological prefab or group ID.");
		}
	}

	internal sealed class BiologyProfile
	{
		internal SexMode Sex;
		internal float MaleChance = .5f;
		internal bool ReadZephyrfitSex;
		internal BirthMode Mode;
		internal string Group, Offspring, Adult;
		internal int Count = 1, Cap = 6;
		internal float Radius = 12, Health = .8f, Interval = 120, Gestation = 60, Incubation = 1200, Growth = 1800, Maturity;
		internal bool Custom => Mode == BirthMode.LiveBirth || Mode == BirthMode.DirectOffspring || Mode == BirthMode.EggLaying;

		internal static Dictionary<string, BiologyProfile> Reviewed()
		{
			var result = new Dictionary<string, BiologyProfile>(StringComparer.Ordinal);
			foreach (var species in new[] { "Neck", "Boar", "Boar_piggy", "Wolf", "Wolf_cub", "Lox", "Lox_Calf", "Deer", "Bjorn", "GrizzlyBear_TW", "Kratyr_NeckYoung" })
				result[species] = new BiologyProfile { Sex = SexMode.MaleFemale };
			foreach (var species in new[] { "Skeleton", "StoneGolem", "Wraith", "Surtling" })
				result[species] = new BiologyProfile { Sex = SexMode.Sexless };
			return result;
		}

		internal static void Range(float? v, float min, float max, string name)
		{
			if (v.HasValue && !(v >= min && v <= max)) throw new FormatException("Invalid " + name);
		}

		internal void Apply(RuleGroup group)
		{
			Sex = group?.Sex?.Mode ?? Sex;
			MaleChance = group?.Sex?.MaleChance ?? MaleChance;
			ReadZephyrfitSex = group?.Sex?.ReadZephyrfitSex ?? ReadZephyrfitSex;
			var b = group?.Breeding;
			if (b == null) return;
			Mode = b.Mode ?? Mode;
			Group = b.MateGroup ?? Group; Offspring = b.Offspring ?? Offspring; Adult = b.Adult ?? Adult;
			Count = b.Count ?? Count; Cap = b.PopulationCap ?? Cap; Radius = b.Radius ?? Radius;
			Health = b.MinimumHealth ?? Health; Interval = b.MatingSeconds ?? Interval;
			Gestation = b.GestationSeconds ?? Gestation; Incubation = b.IncubationSeconds ?? Incubation;
			Growth = b.GrowthSeconds ?? Growth; Maturity = b.MaturitySeconds ?? Maturity;
		}

		internal void Validate(string name)
		{
			if (!Custom) return;
			if (Sex != SexMode.MaleFemale || Count + 2 > Cap) throw new FormatException(name + " needs compatible sexes and room for the litter.");
			Group ??= name;
			Adult ??= name;
			if (Mode == BirthMode.EggLaying)
			{
				if (name != "Neck") throw new FormatException("Only the reviewed Neck egg profile is supported.");
				Offspring ??= "Kratyr_NeckYoung";
			}
			if (string.IsNullOrEmpty(Offspring)) throw new FormatException(name + " requires an offspring prefab.");
		}

		internal static BiologicalSex Choose(SexMode mode, float chance, long world, long creator, uint serial)
		{
			if (mode != SexMode.MaleFemale) return mode == SexMode.Sexless ? BiologicalSex.None : BiologicalSex.Unknown;
			// Stable SplitMix64 output. The owner can recover the same roll before the first save.
			ulong n = unchecked((ulong)world + (ulong)creator * 0x9e3779b97f4a7c15UL + serial);
			n = unchecked((n ^ (n >> 30)) * 0xbf58476d1ce4e5b9UL);
			n = unchecked((n ^ (n >> 27)) * 0x94d049bb133111ebUL);
			return ((n ^ (n >> 31)) >> 11) * (1.0 / 9007199254740992.0) < chance ? BiologicalSex.Male : BiologicalSex.Female;
		}
	}
}
