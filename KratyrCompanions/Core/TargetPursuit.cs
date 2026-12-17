namespace Kratyr.Companions
{
	internal sealed class TargetPursuit
	{
		internal const int Duration=12, Stall=5;
		private float best=float.PositiveInfinity, lastProgress, sample;
		internal bool Due(float now) => now>=sample;
		internal bool Continue(float now,float gap,bool attacking)
		{
			if (now<sample) return true;
			sample=now+.25f;
			if (attacking || gap<=1f || best-gap>=.5f)
			{
				best=gap;
				lastProgress=now;
			}
			return now-lastProgress<Stall;
		}

		internal static float Speed(int rank) => rank>0 ? .10f+.01f*(rank-1) : 0;
		internal static float Damage(int rank) => rank>0 ? .20f+.01f*(rank-1) : 0;
	}
}
