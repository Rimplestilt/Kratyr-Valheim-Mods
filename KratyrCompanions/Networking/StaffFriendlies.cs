namespace Kratyr.Companions
{
	internal static class StaffFriendlies
	{
		internal static bool Supports(CompanionAbility ability) => ability is CompanionAbility.Guardian or CompanionAbility.RevivalDuty or CompanionAbility.Recharge;

		internal static bool FriendlyTo(Character observer, Character target)
		{
			if (!observer || !target || target.IsDead()) return false;
			if (target is Player || target.IsTamed() || Construct.Valid(GameAccess.Data(target))) return true;
			return target.GetBaseAI() && !BaseAI.IsEnemy(observer, target) && !BaseAI.IsEnemy(target, observer);
		}

		internal static bool GuardTarget(ZDO caster, ZDO guard, ZDOID id, bool requireLoaded)
		{
			var target = ZDOMan.instance.GetZDO(id);
			if (caster == null || guard == null || target == null || target == guard || target == caster || target.GetBool(ZDOVars.s_dead)
				|| !StaffEnemies.InReach(caster.GetPosition(), target.GetPosition()) || !StaffEnemies.InReach(guard.GetPosition(), target.GetPosition())
				|| Character.InInterior(guard.GetPosition()) != Character.InInterior(target.GetPosition())) return false;
			var body = GameAccess.Instance(id)?.GetComponent<Character>();
			var protector = GameAccess.Instance(guard.m_uid)?.GetComponent<Character>();
			// A dedicated host can route a distant order. The guard's simulation owner must see both creatures before committing it.
			if (!body || !protector) return !requireLoaded;
			return FriendlyTo(protector, body);
		}
	}
}
