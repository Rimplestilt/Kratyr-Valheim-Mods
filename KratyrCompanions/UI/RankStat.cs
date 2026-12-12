using System;

namespace Kratyr.Companions
{
	internal readonly struct RankStat
	{
		private readonly int rank, previous;
		internal RankStat(int rank, int previous) { this.rank = rank; this.previous = previous; }
		internal string Show(Func<int, double> value, string unit = "")
		{
			double current = value(rank);
			double change = previous > 0 ? current - value(previous) : 0d;
			return $"{current:0.###}{unit}" + (Math.Abs(change) >= .0005d ? $" ({change:+0.###;-0.###}{unit})" : "");
		}
	}
}
