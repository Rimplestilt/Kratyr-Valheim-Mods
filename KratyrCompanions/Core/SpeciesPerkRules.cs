namespace Kratyr.Companions
{
	internal enum SpeciesPerk { None, StrongNose, WaterLover }

	internal static class SpeciesPerkRules
	{
		internal const int ExtraRange=5, Joy=10, Duration=300;
		internal const float Speed=.03f;
		internal static bool HasPerk(long user,uint id)
		{
			// Stable across clients. Mix sequential IDs before taking the percentile.
			unchecked
			{
				uint x=(uint)user^(uint)((ulong)user>>32)^id*2654435761u;
				x^=x>>16; x*=0x7feb352du; x^=x>>15; x*=0x846ca68bu; x^=x>>16;
				return x%100<95;
			}
		}
		internal static int Radius(int rank,SpeciesPerk perk) =>
			AbilityProgression.ForageRadius(rank)+(rank>0 && perk==SpeciesPerk.StrongNose?ExtraRange:0);
		internal static bool Active(long until,long now)=>until>now && until-now<=Duration;
		internal static long Refresh(long until,long now,bool wet,bool leaving)
		{
			if (wet && (!Active(until,now) || until-now<=Duration-120) || leaving) return now+Duration;
			return until;
		}
		internal static EmotionAxes AddJoy(EmotionAxes e,int amount)=>amount==0?e:
			new EmotionAxes(e.Happiness+amount,e.Anger,e.Fear,e.Stress,e.Excitement,e.Fatigue,e.Boredom,e.Loneliness,e.Confidence);
	}
}
