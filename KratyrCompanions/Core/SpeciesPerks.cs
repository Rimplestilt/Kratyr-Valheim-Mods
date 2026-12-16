namespace Kratyr.Companions
{
	internal static class SpeciesPerks
	{
		internal static readonly int Boar="Boar".GetStableHashCode(), Neck="Neck".GetStableHashCode();
		private static readonly int Roll="KC.SpeciesPerk.v1".GetStableHashCode();
		internal static readonly int Until="KC.WaterLover.Until".GetStableHashCode();

		internal static SpeciesPerk Get(ZDO data,bool initialize=false)
		{
			if (data==null || !CreatureTraining.Settings.SpeciesPerks) return SpeciesPerk.None;
			int prefab=data.GetPrefab();
			if ((prefab!=Boar && prefab!=Neck) || GameAccess.IsSummon(data) || !CreatureTraining.TraitsEnabled(data))
				return SpeciesPerk.None;
			int roll=data.GetInt(Roll);
			if (roll==0)
			{
				var identity=Chronicle.Identity(data);
				roll=SpeciesPerkRules.HasPerk(identity.UserID,identity.ID)?1:-1;
				if (initialize && data.IsOwner()) data.Set(Roll,roll);
			}
			return roll==1 ? prefab==Boar?SpeciesPerk.StrongNose:SpeciesPerk.WaterLover : SpeciesPerk.None;
		}
		internal static int Radius(ZDO data,int rank)=>SpeciesPerkRules.Radius(rank,Get(data));
		internal static bool Energized(ZDO data)=>data!=null && data.GetPrefab()==Neck &&
			CreatureTraining.Settings.SpeciesPerks && CreatureTraining.Settings.TameTraits &&
			SpeciesPerkRules.Active(data.GetLong(Until),Loyalty.Now) && data.GetInt(Roll)==1;
		internal static string Status(ZDO data)
		{
			if (!Energized(data)) return "";
			long left=System.Math.Max(0,data.GetLong(Until)-Loyalty.Now);
			return $" Energized ({left/60}:{left%60:00}).";
		}
	}
}
