using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class WardenRations
	{
		private const string AutoEatRequest = "KC_RationsAutoEatRequest_v1", AutoEatSetting = "KC_RationsAutoEatSetting_v1",
			AutoEatApply = "KC_RationsAutoEatSettingOwner_v1";
		private static readonly int AutoEatKey = "KratyrCompanions.RationsAutoEat".GetStableHashCode();
		private static float remoteAutoEatThreshold = RationRules.DefaultAutoEatThreshold;
		internal static float AutoEatThreshold => CompanionNetwork.IsHost
			? RationRules.AutoEatThreshold(Plugin.Settings.Rations.AutoEatHealthFraction.Value) : remoteAutoEatThreshold;
		internal static float AutoEatAt(int rank) => RationRules.AutoEatAt(AutoEatThreshold, rank);
		internal static float AutoEatFor(ZDO data) => AutoEatAt(CompanionAbilities.Rank(Specializations.PlayerRecord(AutoEatHandler(data)), CompanionAbility.Rations));
		internal static bool AutoEatEnabled(ZDO data) => data.GetBool(AutoEatKey, false);
		internal static void ResetAutoEat(ZDO data) { if (AutoEatEnabled(data)) data.Set(AutoEatKey, false); }

		private static void RegisterAutoEat(ZRoutedRpc rpc)
		{
			remoteAutoEatThreshold = RationRules.DefaultAutoEatThreshold;
			rpc.Register<ZDOID>(AutoEatRequest, ReceiveAutoEat);
			rpc.Register<ZDOID, bool>(AutoEatSetting, ReceiveAutoEatSetting);
			rpc.Register<ZDOID, long, bool>(AutoEatApply, ApplyAutoEatSetting);
		}

		internal static void SetAutoEat(ZDOID id, bool enabled)
		{
			if (!CompanionNetwork.CanUseAbilities || !Player.m_localPlayer || Player.m_localPlayer.IsDead()) return;
			long host = AutoEatHost();
			if (host != 0L) ZRoutedRpc.instance.InvokeRoutedRPC(host, AutoEatSetting, id, enabled);
		}

		private static void ReceiveAutoEatSetting(long sender, ZDOID id, bool enabled)
		{
			if (!CompanionNetwork.IsHost || !CompanionNetwork.CanUseAbilities) return;
			var player = sender == ZNet.GetUID() ? GameAccess.Data(Player.m_localPlayer)
				: ZNet.instance.GetPeer(sender) is ZNetPeer peer && peer.IsReady() ? ZDOMan.instance.GetZDO(peer.m_characterID) : null;
			long actor = GameAccess.PlayerId(player);
			var data = ZDOMan.instance.GetZDO(id);
			if (actor == 0L || player.GetOwner() != sender || player.GetBool(ZDOVars.s_dead, false)
				|| data == null || data.GetOwner() == 0L || data.GetLong(CompanionState.OwnerKey, 0L) != actor
				|| !WardenCargo.CanView(data, actor) || CompanionFading.Blocking(data)
				|| CompanionAbilities.Rank(player, CompanionAbility.Rations) <= 0) return;
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player), data, actor);
			if ((data.GetPosition() - player.GetPosition()).sqrMagnitude <= range * range)
				ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), AutoEatApply, id, actor, enabled);
		}

		private static void ApplyAutoEatSetting(long sender, ZDOID id, long actor, bool enabled)
		{
			if (sender == 0L || sender != AutoEatHost()) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data?.IsOwner() != true || data.GetLong(CompanionState.OwnerKey, 0L) != actor
				|| !WardenCargo.CanView(data, actor) || CompanionFading.Blocking(data) || AutoEatEnabled(data) == enabled) return;
			data.Set(AutoEatKey, enabled);
			ZDOMan.instance.ForceSendZDO(id);
		}

		private static void TryAutoEat(Character creature, ZDO data)
		{
			if (!data.IsOwner() || !CompanionNetwork.CanUseAbilities || creature.IsDead() || CompanionFading.Blocking(data)
				|| WardenCargo.Count(data) == 0) return;
			var clock = clocks.GetOrCreateValue(creature);
			double now = Time.unscaledTimeAsDouble;
			if (now < clock.NextAutoEat) return;
			clock.NextAutoEat = now + 1d;
			long actor = AutoEatHandler(data);
			var player = Specializations.PlayerRecord(actor);
			int rank = CompanionAbilities.Rank(player, CompanionAbility.Rations);
			if (rank <= 0 || player == null || player.GetBool(ZDOVars.s_dead, false)
				|| !RationRules.ShouldAutoEat(creature.GetHealth(), creature.GetMaxHealth(), AutoEatAt(rank))
				|| AvailableFood(data).Tier == 0) return;
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player), data, actor);
			if ((data.GetPosition() - player.GetPosition()).sqrMagnitude > range * range) return;
			long host = AutoEatHost();
			if (host != 0L) ZRoutedRpc.instance.InvokeRoutedRPC(host, AutoEatRequest, data.m_uid);
		}

		private static long AutoEatHost() => CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;
		private static void ReceiveAutoEat(long sender, ZDOID id)
		{
			if (!CompanionNetwork.IsHost || !CompanionNetwork.CanUseAbilities) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data == null || data.GetOwner() != sender || !AutoEatEnabled(data)) return;
			var creature = Creature(data);
			long actor = AutoEatHandler(data);
			var player = Specializations.PlayerRecord(actor);
			if (player == null || player.GetBool(ZDOVars.s_dead, false) || GameAccess.PlayerId(player) != actor) return;
			if (player != GameAccess.Data(Player.m_localPlayer)
				&& (ZNet.instance.GetPeer(player.GetOwner()) is not ZNetPeer peer || !peer.IsReady() || peer.m_characterID != player.m_uid)) return;
			int rank = CompanionAbilities.Rank(player, CompanionAbility.Rations);
			if (rank > 0 && RationRules.ShouldAutoEat(Health(data, creature), Maximum(data, creature), AutoEatAt(rank)))
				Dispatch(player, data, actor, rank, CompanionNetwork.CommandRangeFor(Leadership.Level(player), data, actor), automatic: true);
		}

		private static long AutoEatHandler(ZDO data)
		{
			long borrower = data.GetLong(CompanionState.BorrowerKey, 0L);
			return borrower != 0L ? borrower : data.GetLong(CompanionState.OwnerKey, 0L);
		}
	}
}
