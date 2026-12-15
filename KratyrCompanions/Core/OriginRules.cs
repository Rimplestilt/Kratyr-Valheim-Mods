using System;

namespace Kratyr.Companions
{
	internal enum CompanionNature : byte { Living, Summoned, Undead, Spirit, Elemental, Machine }
	internal enum CoreDisposition : byte { Unknown, Precision, Aggressive, Efficient, Overclocked, Guardian, Autonomous, Adaptive, Unstable, Enduring }
	[Flags] internal enum ModifierAffinity : byte { None=0, Frost=1, Fire=2, Ward=4 }
	[Flags] internal enum OriginSources : byte { None=0, Stars=1, Elites=2, Magic=4, Wizardry=8 }

	internal static class OriginRules
	{
		internal static CompanionNature Nature(bool construct, bool summon, TemperamentProfile profile, string prefab, OriginSources sources)
		{
			if (construct) return CompanionNature.Machine;
			if (profile==TemperamentProfile.Spirit || prefab=="Wraith") return CompanionNature.Spirit;
			if (profile is TemperamentProfile.Elemental or TemperamentProfile.Stone || prefab is "StoneGolem" or "Surtling") return CompanionNature.Elemental;
			if (profile==TemperamentProfile.Skeleton || prefab is "Skeleton_Friendly" or "Skeleton" or "Skeleton_Poison" or "Draugr" or "Draugr_Elite") return CompanionNature.Undead;
			if (summon && (sources & OriginSources.Magic)!=0)
			{
				if (prefab is "BMP_CharredMeleeFriendly" or "BMP_CharredRangeFriendly") return CompanionNature.Undead;
				if (prefab is "BMP_FierySlime_Friendly" or "BMP_IcycleSlime_Friendly" or "BMP_LightningSlime_Friendly") return CompanionNature.Elemental;
			}
			if (summon && (sources & OriginSources.Wizardry)!=0 && prefab is "SummonedSurtling_TW" or "SummonedGolem_TW") return CompanionNature.Elemental;
			return summon ? CompanionNature.Summoned : CompanionNature.Living;
		}

		internal static bool Magical(CompanionNature nature) => nature is CompanionNature.Summoned or CompanionNature.Spirit or CompanionNature.Elemental or CompanionNature.Undead;

		internal static SpecificMood MagicalMood(EmotionAxes e, ShadowContext context, bool linked, bool conduit, bool anchored, bool lowTime, bool unbound)
		{
			if (unbound) return SpecificMood.Unbound;
			if ((context & (ShadowContext.Injury|ShadowContext.HandlerHit|ShadowContext.LowHealth))!=0) return SpecificMood.Disrupted;
			if (lowTime || e.Stress>=70 || e.Fear>=70) return SpecificMood.Unstable;
			if (conduit && e.Excitement>=65) return SpecificMood.Overcharged;
			if (conduit) return SpecificMood.Resonant;
			if (linked || anchored) return SpecificMood.Harmonized;
			if ((context & ShadowContext.NearHandler)!=0 && e.Stress<45 && e.Fear<45) return SpecificMood.Attuned;
			if (e.Loneliness>=55 && (context & ShadowContext.NearHandler)==0) return SpecificMood.Detached;
			return SpecificMood.Unknown;
		}

		internal static void Rates(CompanionNature nature, ShadowContext context, bool connected, bool cold, ModifierAffinity affinity,
			out double relief, out double confidence, out double excitement)
		{
			bool purpose=(context & (ShadowContext.Traveling|ShadowContext.Fighting))!=0;
			bool fighting=(context & ShadowContext.Fighting)!=0;
			relief=cold && (affinity & ModifierAffinity.Frost)!=0 ? .75 : 0;
			confidence=fighting && (affinity & ModifierAffinity.Ward)!=0 ? .5 : 0;
			excitement=fighting && (affinity & ModifierAffinity.Fire)!=0 ? .5 : 0;
			if (!Magical(nature)) return;
			if (connected) relief+=nature==CompanionNature.Spirit ? 1.25 : .65;
			if (purpose) confidence+=nature==CompanionNature.Undead ? 1 : .5;
			if (purpose && nature==CompanionNature.Elemental) excitement+=.75;
		}

		internal static CoreDisposition Disposition(long user,uint id)
		{
			unchecked
			{
				uint hash=(uint)user ^ (uint)((ulong)user>>32) ^ id*2654435761u;
				hash^=hash>>16; hash*=0x85ebca6bu; hash^=hash>>13;
				return (CoreDisposition)(1+hash%9);
			}
		}
		internal static int JointThreshold(CoreDisposition profile) => profile switch
		{
			CoreDisposition.Precision=>26, CoreDisposition.Aggressive=>29, CoreDisposition.Efficient=>20, CoreDisposition.Overclocked=>31,
			CoreDisposition.Guardian=>23, CoreDisposition.Autonomous=>25, CoreDisposition.Adaptive=>21, CoreDisposition.Unstable=>32,
			CoreDisposition.Enduring=>18, _=>0
		};
		internal static bool WithinDriveWindow(long now,long end) => now>0 && now<end && end-now<=4;
		internal static bool Hesitates(CoreDisposition profile,float joints,double roll) => joints>0 && joints<=JointThreshold(profile) && roll>=0 && roll<.15;
		internal static SpecificMood Operation(float form,float core,float joints,bool missing,bool overdrive,bool fueled,bool budgetEmpty,
			bool oiled,bool efficient,bool speedMode)
		{
			if (missing || Math.Min(form,Math.Min(core,joints))<=0) return SpecificMood.Degraded;
			if (core<25) return SpecificMood.Unstable;
			if (joints<30) return SpecificMood.Misaligned;
			if (form<35) return SpecificMood.Degraded;
			if (overdrive) return fueled ? SpecificMood.Overclocked : budgetEmpty ? SpecificMood.DepletedDrive : SpecificMood.Underpowered;
			if (speedMode) return efficient ? SpecificMood.Optimized : SpecificMood.Inefficient;
			if (oiled) return SpecificMood.Serviced;
			return Math.Min(form,Math.Min(core,joints))>=90 ? SpecificMood.Calibrated : SpecificMood.Stable;
		}
		internal static string Guidance(SpecificMood mood) => mood switch
		{
			SpecificMood.Attuned=>"Settled near the current handler.", SpecificMood.Harmonized=>"A soul bond or anchor is active.",
			SpecificMood.Resonant=>"A Conduit is active.", SpecificMood.Overcharged=>"Highly excited with an active Conduit.",
			SpecificMood.Disrupted=>"Recently injured or low on health.", SpecificMood.Detached=>"Lonely away from the handler.",
			SpecificMood.Unstable=>"High distress or little summon time remaining.", SpecificMood.Unbound=>"The summon bond is broken.", _=>null
		};
		internal static bool MachineLabel(SpecificMood mood) => mood==SpecificMood.Unstable || mood is >=SpecificMood.Calibrated and <=SpecificMood.DriveHesitation;
		internal static bool MagicLabel(SpecificMood mood) => mood is >=SpecificMood.Attuned and <=SpecificMood.Overcharged;
		internal static string Label(SpecificMood mood) => mood==SpecificMood.DepletedDrive ? "Depleted" : mood==SpecificMood.DriveHesitation ? "Drive hesitation" : mood.ToString();
	}
}
