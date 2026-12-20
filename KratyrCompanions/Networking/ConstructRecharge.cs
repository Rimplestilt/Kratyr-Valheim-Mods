using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	internal static partial class SummonLifetime
	{
		private const string RechargeRpc = "KC.Construct.Recharge";
		private static readonly Dictionary<ZDOID, (long Actor, long Stamp, int Rank)> charges = new();
		private static readonly List<ZDOID> completedCharges = new();

		internal static void StartRecharge(ZDO source)
		{
			long stamp = source.GetLong(Construct.ChargeReady, 0L);
			if (CompanionNetwork.IsHost) QueueRecharge(0, source.m_uid, stamp);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer peer)
				ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, RechargeRpc, source.m_uid, stamp);
		}

		private static void QueueRecharge(long sender, ZDOID id, long stamp)
		{
			if (!CompanionNetwork.IsHost || !active || !CompanionNetwork.CanUseAbilities ) return;
			if (charges.ContainsKey(id))
			{
				FinishCharges();
				if (charges.ContainsKey(id)) return;
			}
			var source = ZDOMan.instance.GetZDO(id);
			var peer = ZNet.instance.GetPeer(sender);
			var player = sender == 0 ? GameAccess.Data(Player.m_localPlayer) : peer != null && peer.IsReady() ? ZDOMan.instance.GetZDO(peer.m_characterID) : null;
			if (player == null || !Construct.Valid(source)) return;
			long actor = GameAccess.PlayerId(player);
			var state = Construct.State(source);
			int rank = CompanionAbilities.Rank(player, CompanionAbility.Recharge);
			double delay = stamp * 0.001d - ZNet.instance.GetTimeSeconds();
			if (delay <= 0 || delay > 7 || rank <= 0 || state.Handler != actor || !state.CanControl(actor)) return;
			charges[id] = (actor, stamp, rank);
		}

		private static void FinishCharges()
		{
			if (charges.Count == 0) return;
			double world = ZNet.instance.GetTimeSeconds();
			foreach (var pair in charges)
			{
				var (actor, stamp, rank) = pair.Value;
				double delay = stamp * 0.001d - world;
				if (delay > 0 && delay <= 7) continue;
				completedCharges.Add(pair.Key);
				var source = ZDOMan.instance.GetZDO(pair.Key);
				if (delay > 7 || delay < -5 || !CompanionNetwork.CanUseAbilities || !Construct.Valid(source) || Construct.State(source).Handler != actor
					|| source.GetLong(Construct.ChargeReady, 0L) != stamp && source.GetLong(Construct.PreviousCharge, 0L) != stamp) continue;
				ConstructMaterials.TryDecode(source.GetString(ConstructMaterials.SavedKey, ""), out var materials);
				double radius = 10d * (1d + materials.Core(CoreStat.Range));
				double now = Now;
				foreach (var entry in records)
				{
					var target = ZDOMan.instance.GetZDO(entry.Key);
					if (target == null || (source.GetPosition() - target.GetPosition()).sqrMagnitude > radius * radius || !CanBind(target, actor)) continue;
					var record = entry.Value;
					var family = SummonStaffCatalog.ForCreature(target);
					if (family == null) continue;
					double remaining = record.Clock.At(now);
					double cap = LifetimeProfile(family, target).Full(record.LastLevel, LifetimeBond(target));
					double extended = Math.Min(cap, remaining + (30d + 10d * (rank - 1)) * (1d + materials.Core(CoreStat.Power)));
					if (remaining <= 0 || extended <= remaining) continue;
					TrainFocus(record, target, now, extended - remaining);
					record.Clock.Remaining = extended;
					record.Clock.Anchor = now;
					record.Warnings &= SummonLifetimeRules.WarningMask(extended);
					Save(record, now);
					revision++;
				}
			}
			foreach (var id in completedCharges) charges.Remove(id);
			completedCharges.Clear();
		}
	}
}
