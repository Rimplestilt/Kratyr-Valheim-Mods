using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		internal const string UseEscortKey = "KC.Recharge.UseMark", EscortKey = "KC.Recharge.Target",
			EscortActorKey = "KC.Recharge.Handler", PriorityKey = "KC.Recharge.High";
		internal const string CancelChargeKey = "KC.Recharge.Cancel";
		internal static bool HighCharge(ZDO data) => data.GetBool(PriorityKey);
		internal static ZDOID Escort(ZDO data, long actor) => actor != 0 && data.GetLong(EscortActorKey) == actor
			? data.GetZDOID(EscortKey) : ZDOID.None;
		internal static bool HasEscort(ZDO data, long actor) => Escort(data,actor) != ZDOID.None;
		internal static bool HasRechargeOrder(ZDO data, long actor) => Valid(data) && State(data).Handler == actor &&
			(HasEscort(data,actor) || AutoCharge(data,actor) || SummonLifetime.Charging(data));

		internal static void CancelRecharge(ZDO data)
		{
			data.Set(EscortKey, ZDOID.None);
			data.Set(EscortActorKey, 0L);
			data.Set(AutoChargeKey, 0L);
			data.Set(CancelChargeKey, data.GetInt(CancelChargeKey) + 1);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		internal bool ChargeCombat() => ai && (BehaviorPatches.HasCombatTarget(ai) || Body && Body.InAttack());

		private void AssignEscort(Player player, ZDOID id)
		{
			if (!CanOrder(player) || CompanionNetwork.BlockLocalOrder() || CompanionAbilities.LocalRank(CompanionAbility.Recharge) == 0 ||
				!SummonLifetime.Enabled || ConstructPockets.Tier(Data) == 0) return;
			var target = ZDOMan.instance.GetZDO(id);
			if (id == Data.m_uid || target == null || !(GameAccess.Tamed(target) || Valid(target)) ||
				!StaffFriendlies.GuardTarget(GameAccess.Data(player), Data, id, true) || !InRange(player, target))
			{ Plugin.Notify("Mark a different nearby companion with middle click"); return; }
			if (LeadershipAbilities.Holding(Data) || CompanionActivity.SleepRequested(Data) || Data.GetLong(ZDOVars.s_user) != 0)
			{ Plugin.Notify("Release Hold, wake or dismount this golem first"); return; }
			if (!Data.IsOwner()) { QueueService(player, null, false, operation: () => AssignEscort(player, id)); return; }
			if (CompanionNetwork.HasGroundOrderFrom(Data, player.GetPlayerID())) CompanionNetwork.CancelStaffTravel(Data);
			if (HasModuleOrder(Data,player.GetPlayerID())) CancelModuleOrder(Data);
			Data.Set(UseEscortKey, true);
			Data.Set(EscortActorKey, player.GetPlayerID());
			Data.Set(EscortKey, id);
			Data.Set(CancelChargeKey, Data.GetInt(CancelChargeKey) + 1);
			ZDOMan.instance.ForceSendZDO(Data.m_uid);
			Plugin.Notify("Recharge escort assigned · Clear Orders to stop");
		}

		private void DrawRechargeSettings(Player player, GUIStyle button, Action<Action> queue, Action<Action> change)
		{
			bool high = HighCharge(Data);
			if (GUILayout.Button(high ? "Recharge priority · High" : "Recharge priority · Low", button))
				queue(() => change(() => Data.Set(PriorityKey, !high)));
			GUILayout.Label(high ? "Prioritize approaching and charging over combat." : "Fight first. Automatically recharge when idle.");
			var mark = CommandStaff.TargetFor(CompanionAbility.Recharge, ZDOID.None);
			bool use = Data.GetBool(UseEscortKey, true);
			if (GUILayout.Toggle(use, "Follow yellow target on Recharge") != use)
				queue(() => change(() => {
					Data.Set(UseEscortKey,!use);
					if (use && HasEscort(Data,player.GetPlayerID())) CancelRecharge(Data);
				}));
			if (use && mark != ZDOID.None && GUILayout.Button("Assign yellow target", button))
				queue(() => AssignEscort(player, mark));
			if (HasEscort(Data,player.GetPlayerID()))
			{
				var target = GameAccess.Instance(Escort(Data,player.GetPlayerID()))?.GetComponent<Character>();
				GUILayout.Label("Escorting " + (target ? Localization.instance.Localize(target.GetHoverName()) : "marked companion") + " · Auto Charge active · Clear Orders to stop");
			}
			else GUILayout.Label("Middle click a companion with the staff, then use Recharge to escort it and automatically restore time.");
		}

		internal static bool ChargeBeforeCombat(ZDO data)
		{
			if (!IsPrefab(data) || !HighCharge(data) || data.GetLong(ZDOVars.s_user) != 0 || LeadershipAbilities.Holding(data)) return false;
			if (SummonLifetime.Charging(data)) return true;
			var id = Escort(data,State(data).Handler);
			if (id == ZDOID.None) return false;
			var target = GameAccess.Instance(id);
			return target && (target.transform.position - data.GetPosition()).sqrMagnitude > 16f;
		}

		internal bool RunRechargeEscort(float dt)
		{
			var data = Data;
			if (data.GetZDOID(EscortKey) == ZDOID.None || !data.IsOwner() || CompanionFading.Blocking(data)) return false;
			long actor = State(data).Handler;
			var id = Escort(data,actor);
			if (id == ZDOID.None) { CancelRecharge(data); return false; }
			var target = ZDOMan.instance.GetZDO(id);
			if (target == null && !CompanionNetwork.IsHost) return false;
			if (target == null || target.GetBool(ZDOVars.s_dead) || !(GameAccess.Tamed(target) || Valid(target)))
			{ CancelRecharge(data); return false; }
			var obj = GameAccess.Instance(id);
			if (!obj || !GameAccess.FindPlayer(actor) || CompanionActivity.SleepRequested(data) || data.GetLong(ZDOVars.s_user) != 0 ||
				Character.InInterior(data.GetPosition()) != Character.InInterior(target.GetPosition())) return false;
			bool priority = ChargeBeforeCombat(data);
			if (ChargeCombat() && !priority) return false;
			if (priority && BehaviorPatches.HasCombatTarget(ai)) BehaviorPatches.ClearTargets(ai);
			var destination = obj.transform.position;
			var delta = destination - transform.position;
			float horizontal = delta.x * delta.x + delta.z * delta.z;
			if (horizontal <= 9f && (!Body.IsFlying() || Mathf.Abs(delta.y) < 3f)) ai.StopMoving();
			else if (!BehaviorPatches.MoveToStaffMark(ai, destination, data, dt))
				BehaviorPatches.MoveForMood(ai,dt,destination,2.5f, horizontal > 36f);
			return true;
		}
	}
}
