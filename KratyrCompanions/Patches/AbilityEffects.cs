using UnityEngine;

namespace Kratyr.Companions
{
	internal static class AbilityEffects
	{
		private const string IntimidateRpc = "KC_IntimidateEffect_v1";
		private const string PackFirst = "KratyrCompanions.PackFirst";
		private static readonly int PackCast = "KratyrCompanions.PackTargetCast".GetStableHashCode(),
			PackExpiry = "KratyrCompanions.PackTargetExpiry".GetStableHashCode(), PackSpent = "KratyrCompanions.PackSpent".GetStableHashCode(),
			FearUntilMs = "KratyrCompanions.IntimidatedUntilMs".GetStableHashCode(), FearUntil = "KratyrCompanions.IntimidatedUntil".GetStableHashCode(), FearOrigin = "KratyrCompanions.IntimidatedFrom".GetStableHashCode();
		private static readonly int Troll = "Troll".GetStableHashCode();
		internal static void Register(ZRoutedRpc rpc) => rpc.Register<ZPackage>(IntimidateRpc, ReceiveIntimidation);

		internal static float DamageMultiplier(ZDO data, HitData hit, Character attacker)
		{
			if (!CompanionNetwork.CanUseAbilities) return 1f;
			float total = hit.GetTotalDamage();
			if (!TamedStatRules.Finite(total) || total <= 0f) return 1f;
			if (GameAccess.Tamed(data))
				return CompanionFading.Blocking(data) ? 1f : 1f - SummonActions.SpendWard(data, total) / total;
			return attacker && attacker.IsTamed() && !attacker.IsDead() ? 1f + CompanionNetwork.PackBonus(GameAccess.Data(attacker), data) : 1f;
		}

		internal static float PackStrike(ZDO target, long cast, ZDOID attacker, int rank)
		{
			long saved = target.GetLong(PackCast, 0L), now = Loyalty.Now;
			if (saved != cast)
			{
				if (target.GetLong(PackExpiry, 0L) > now) return 0f;
				target.Set(PackCast, cast);
				target.Set(PackFirst, attacker);
				target.Set(PackExpiry, now + 15L);
				return 0f;
			}
			if (target.GetLong(PackSpent, 0L) == cast || target.GetZDOID(PackFirst) == attacker) return 0f;
			target.Set(PackSpent, cast);
			return AbilityProgression.PackFollowupBonus(rank);
		}

		internal static bool FearActive(ZDO data)
		{
			long end = data?.GetLong(FearUntil, 0L) ?? 0L;
			bool active = end > Loyalty.Now || data != null && ZNet.instance && data.GetLong(FearUntilMs) > (long)(ZNet.instance.GetTimeSeconds() * 1000d);
			return active && CompanionNetwork.CanUseAbilities && !GameAccess.Tamed(data);
		}

		internal static bool UpdateFear(MonsterAI ai, ZDO data, float dt)
		{
			if (!FearActive(data)) return false;
			BehaviorPatches.FleeFrom(ai, dt, data.GetVec3(FearOrigin, Vector3.zero));
			return true;
		}

		internal static void Intimidate(ZRoutedRpc rpc, ZDOID worker, ZDOID selected, int rank)
		{
			var source = ZDOMan.instance?.GetZDO(worker);
			if (rpc == null || !GameAccess.Tamed(source)) return;
			var primary = ZDOMan.instance.GetZDO(selected);
			if (primary == null || GameAccess.Tamed(primary)) return;
			Send(primary);
			if (source.GetPrefab() != Troll) return;
			float range = AbilityProgression.FearRange(rank) * (1f + .1f * Warden.Commanded(source));
			int remaining = 5;
			foreach (var creature in Character.GetAllCharacters())
			{
				if (remaining == 0) break;
				if (!creature || creature.IsPlayer() || creature.IsBoss() || creature.IsDead() || creature.IsTamed()) continue;
				var data = GameAccess.Data(creature);
				if (data == null || data.m_uid == selected || (data.GetPosition() - source.GetPosition()).sqrMagnitude > range * range) continue;
				Send(data);
				remaining--;
			}
			void Send(ZDO data)
			{
				long owner = data.GetOwner();
				if (owner == 0L) return;
				var packet = new ZPackage();
				packet.Write(worker); packet.Write(data.m_uid); packet.Write(rank); packet.Write(data.m_uid == selected);
				rpc.InvokeRoutedRPC(owner, IntimidateRpc, packet);
			}
		}

		private static void ReceiveIntimidation(long sender, ZPackage packet)
		{
			bool host = CompanionNetwork.IsHost ? sender == ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid == sender;
			if (!host || packet == null || packet.Size() != 29 || !CompanionNetwork.CanUseAbilities) return;
			var worker = packet.ReadZDOID();
			var id = packet.ReadZDOID();
			int rank = packet.ReadInt();
			bool primary = packet.ReadBool();
			var source = GameAccess.Instance(worker)?.GetComponent<Character>();
			var target = GameAccess.Instance(id)?.GetComponent<Character>();
			if (rank < 1 || !source || !source.IsTamed() || source.IsDead() || !target || target.IsDead() || target.IsPlayer()
				|| target.IsBoss() || !BehaviorPatches.IsWildCombatTarget(target, GameAccess.Data(target))
				|| BehaviorPatches.IgnoresTarget(GameAccess.Data(source), target) || !primary && !BaseAI.IsEnemy(source, target)) return;
			var data = GameAccess.Data(target);
			if (data?.IsOwner() != true) return;
			Vector3 outward = target.transform.position - source.transform.position;
			float power = (1f + .1f * Warden.Commanded(GameAccess.Data(source)));
			float range = primary ? CompanionNetwork.WorkRange : AbilityProgression.FearRange(rank) * power;
			if (outward.sqrMagnitude > range * range) return;
			bool roar = GameAccess.Data(source)?.GetPrefab() == Troll;
			if (roar && target.GetMaxHealth() <= source.GetMaxHealth() * AbilityProgression.FearHealthRatio(rank) * power)
			{
				data.Set(FearOrigin, source.transform.position);
				data.Set(FearUntilMs, (long)((ZNet.instance.GetTimeSeconds() + AbilityProgression.FearDuration(rank) * power) * 1000d));
				target.Stagger(outward.normalized);
			}
			else if (primary) target.Stagger(outward.normalized);
		}
	}
}
