namespace Kratyr.Companions
{
	internal static partial class GameAccess
	{
		internal const string OriginalSummonerKey = "KratyrCompanions.OriginalSummoner";
		internal const string StaffCastLimitKey = "KratyrCompanions.StaffCastLimit";

		// Faction numbers and creature groups are configurable and do not identify a player companion.
		internal static bool IsCompanion(ZDO data) => (Tamed(data) || Construct.Valid(data)
			|| IsPlayerSummon(data)) && !Loyalty.BondBroken(data);

		internal static bool NewTreeImpact(float now, float victimCooldownUntil) => now >= victimCooldownUntil;

		internal static float EnemyDamageRate(float rate, ZDO attacker) =>
			attacker != null && IsCompanion(attacker) ? 1f : rate;

		// An absent level on an incoming record must not overwrite an existing visual level.
		internal static bool TryGetRemoteLevel(ZDO data, int current, out int level) =>
			data.GetInt(ZDOVars.s_level, out level) && level >= 1 && level != current
			&& !Construct.IsPrefab(data) && IsCompanion(data);

		internal static bool IsPlayerSummon(ZDO data) => data != null && (data.GetLong(OriginalSummonerKey, 0L) != 0L
			|| data.GetLong(CompanionState.SummonKey, 0L) == 1L || data.GetInt(StaffCastLimitKey, 0) > 0
			|| data.GetInt(ZDOVars.s_maxInstances, 0) > 0 && SavedFollow(data).Length != 0);
	}
}
