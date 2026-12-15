namespace Kratyr.Companions
{
	// Acquisition, immediate use, and progression are independent UI decisions.
	internal readonly struct AbilityCardState
	{
		internal readonly bool Acquired, CanUse, CanUpgrade;
		internal AbilityCardState(bool acquired,bool ready,int cost,int points)
		{
			Acquired=acquired;
			CanUse=acquired && ready;
			CanUpgrade=cost>0 && points>=cost;
		}
		internal string UpgradeLabel(int rank,int cost)
		{
			if(cost<=0) return Acquired ? "Maximum rank" : "Missing prerequisites";
			if(!CanUpgrade) return "Insufficient points";
			return Acquired ? $"Rank {rank+1} · {cost} pts" : $"Unlock · {cost} pts";
		}
	}
}
