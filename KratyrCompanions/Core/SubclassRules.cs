using System;

namespace Kratyr.Companions
{
	internal static class SubclassRules
	{
		internal const int MaxRank = 100, Price = 750;
		internal const int AugmentExperience = 5;
		internal static int ExperiencePerHour(int kinds, int group, bool specialtyPractice)
		{
			if (specialtyPractice) return 156;
			if ((kinds & (1 << group)) != 0) return 40;
			return kinds != 0 ? 12 : 5;
		}

		internal static double FollowerXpMultiplier(int nearbyFollowers) => nearbyFollowers switch
		{
			<= 1 => 1d,
			2 => 1.05d,
			3 => 1.08d,
			_ => 1.10d
		};

		internal static float DisobedienceFactor(float strength) => 1f - .1f * strength;
		internal static float Strength(int rank) => rank <= 0 ? 0f : 1f + (Math.Min(rank, MaxRank) - 1) / 99f;
		internal static double Grant(double progress, int ranks) => Math.Min(MaxRank, progress + ranks);
		internal static double Earn(double progress, double xp)
		{
			while (xp > 0 && progress < MaxRank)
			{
				int rank = (int)progress;
				double cost = 100 + 3 * (rank - 1);
				double needed = (rank + 1 - progress) * cost;
				if (xp < needed) return progress + xp / cost;
				xp -= needed;
				progress = rank + 1;
			}
			return progress;
		}
	}
}
