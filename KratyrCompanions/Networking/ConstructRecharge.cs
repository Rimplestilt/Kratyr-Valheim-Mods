using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		// Dedicated servers can have a synchronized golem without a loaded model.
		internal static void RechargeStats(ZDO source, int learned, out double amount, out double radius)
		{
			var health = Integrity(source);
			bool Works(ConstructPart part) => health[(int)part] > 0 && !PartMissing(source, part);
			float bonus = 0;
			foreach (var part in ConstructAssembly.Parts)
			{
				if (!Works(part) || !GolemAugments.Decode(source.GetString(augmentKeys[(int)part], ""), out var rolls)) continue;
				foreach (var roll in rolls)
					if (roll.Def.Id + roll.Binding == "attunedRecharge")
						bonus += (float)roll.Def.Values[roll.Tier - 1];
			}
			ConstructMaterials.TryDecode(source.GetString(ConstructMaterials.SavedKey, ""), out var materials);
			bool core = Works(ConstructPart.Core);
			radius = 10d * (1d + (core ? materials.Core(CoreStat.Range) : 0f));
			amount = SummonLifetimeRules.RechargeAmount(Math.Min(64, learned + Mathf.RoundToInt(bonus)), core ? materials.Core(CoreStat.Power) : 0f);
		}
	}

	internal static partial class SummonLifetime
	{
		private const string RechargeRpc = "KC.Construct.Recharge2", ChargeStatusRpc = "KC.Construct.ChargeStatus";
		private readonly struct Charge
		{
			internal readonly long Sender, Actor;
			internal readonly bool Automatic;
			internal readonly double End;
			internal readonly int Generation;
			internal Charge(long sender, long actor, bool automatic, double end, int generation)
			{ Sender = sender; Actor = actor; Automatic = automatic; End = end; Generation = generation; }
		}
		private static readonly Dictionary<ZDOID, Charge> charges = new();
		private static readonly Dictionary<ZDOID, double> remoteCharges = new();
		private static readonly List<ZDOID> completedCharges = new();
		internal static bool Charging(ZDO data) => data != null && (CompanionNetwork.IsHost ? charges.ContainsKey(data.m_uid)
			: remoteCharges.TryGetValue(data.m_uid, out double end) && end > Now);

		internal static void StartRecharge(ZDO source, bool automatic)
		{
			if (CompanionNetwork.IsHost) QueueRecharge(0, source.m_uid, automatic);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer peer)
				ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, RechargeRpc, source.m_uid, automatic);
			else if (!automatic) Plugin.Notify("Recharge unavailable · no host connection");
		}

		private static void ReceiveChargeStatus(long sender, ZDOID id, float duration)
		{
			if (CompanionNetwork.IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			if (duration <= 0) remoteCharges.Remove(id);
			else remoteCharges[id] = Now + duration;
		}

		private static ZDO ChargePlayer(long sender)
		{
			if (sender == 0) return GameAccess.Data(Player.m_localPlayer);
			var peer = ZNet.instance.GetPeer(sender);
			return peer != null && peer.IsReady() ? ZDOMan.instance.GetZDO(peer.m_characterID) : null;
		}

		private static void QueueRecharge(long sender, ZDOID id, bool automatic)
		{
			if (!CompanionNetwork.IsHost) return;
			if (charges.ContainsKey(id)) { if (!automatic) Notify(sender, "Already recharging summons"); return; }
			var player = ChargePlayer(sender);
			var source = ZDOMan.instance.GetZDO(id);
			float delay = Construct.Valid(source) ? Mathf.Max(.1f, 5f * (1f - CreatureTraining.Focus(source))) : 5f;
			var cast = new Charge(sender, GameAccess.PlayerId(player), automatic, Now + delay, source?.GetInt(Construct.CancelChargeKey) ?? 0);
			string issue = TryRecharge(source, player, cast, false);
			if (issue != null) { if (!automatic) Notify(sender, issue); return; }
			charges.Add(id, cast);
			ZRoutedRpc.instance.InvokeRoutedRPC(ZNetView.Everybody, ChargeStatusRpc, id, delay);
		}

		private static void FinishCharges()
		{
			if (charges.Count == 0) return;
			foreach (var pair in charges)
				if (pair.Value.End <= Now || ZDOMan.instance.GetZDO(pair.Key)?.GetInt(Construct.CancelChargeKey) != pair.Value.Generation)
					completedCharges.Add(pair.Key);
			foreach (var id in completedCharges)
			{
				if (!charges.TryGetValue(id, out var cast)) continue;
				charges.Remove(id);
				ZRoutedRpc.instance.InvokeRoutedRPC(ZNetView.Everybody, ChargeStatusRpc, id, 0f);
				var issue = TryRecharge(ZDOMan.instance.GetZDO(id), ChargePlayer(cast.Sender), cast, true);
				if (issue != null && !cast.Automatic) Notify(cast.Sender, issue);
			}
			completedCharges.Clear();
		}

		private static string TryRecharge(ZDO source, ZDO player, Charge cast, bool finish)
		{
			long actor = cast.Actor;
			if (!active || !CompanionNetwork.CanUseAbilities || !Construct.Valid(source) || CompanionFading.Blocking(source)
				|| actor == 0 || GameAccess.PlayerId(player) != actor || player.GetBool(ZDOVars.s_dead, false))
				return "Recharge unavailable";
			var state = Construct.State(source);
			var escort = Construct.Escort(source,actor);
			if (cast.Generation != source.GetInt(Construct.CancelChargeKey)) return "Recharge cancelled";
			if (!SummonLifetimeRules.ChargeAllowed(cast.Automatic, Construct.HighCharge(source), source.GetBool(ZDOVars.s_haveTargetHash) ||
				Construct.Find(source.m_uid) is Construct golem && golem && golem.ChargeCombat())) return "In combat";
			if (state.Handler != actor || !state.CanControl(actor) || cast.Automatic && !Construct.AutoCharge(source, actor) && escort == ZDOID.None)
				return "Recharge cancelled · handler changed";
			if (ConstructPockets.Tier(source) == 0) return "Recharge requires Pockets";
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player), source, actor);
			if ((source.GetPosition() - player.GetPosition()).sqrMagnitude > range * range) return "Golem outside command range";
			int rank = CompanionAbilities.Rank(player, CompanionAbility.Recharge);
			if (rank <= 0) return "Recharge locked";
			Construct.RechargeStats(source, rank, out double amount, out double radius);
			double now = Now;
			var gains = new List<(Record Record, ZDO Target, double Remaining, double Gain)>();
			bool due = !cast.Automatic;
			foreach (var entry in records)
			{
				var target = ZDOMan.instance.GetZDO(entry.Key);
				if (target == null || (source.GetPosition() - target.GetPosition()).sqrMagnitude > radius * radius ||
					!SummonActions.LiveSummon(target) || !SummonLifetimeRules.RechargeEligible(FadingRules.CanRevive(actor, GameAccess.SummonerId(target), target.GetLong(CompanionState.BorrowerKey)), entry.Key == escort)
					|| !SyncCaster(target)) continue;
				var record = entry.Value;
				if (ZDOMan.instance.GetZDO(record.LedgerId) == null) continue;
				double left = record.Clock.At(now);
				double cap = LifetimeProfile(SummonStaffCatalog.ForCreature(target), target).Full(record.LastLevel, LifetimeBond(target));
				double gain = SummonLifetimeRules.RechargeGain(left, cap, amount);
				if (gain <= 0 || WholeSeconds(left + gain) <= WholeSeconds(left)) continue;
				due |= SummonLifetimeRules.AutoRechargeDue(left, cap, amount, Math.Max(0, cast.End - now));
				gains.Add((record, target, left, gain));
			}
			if (!due || gains.Count == 0) return "No nearby summons need time · no fuel used";
			if (CompanionNetwork.BlockOrderFor(player, cast.Sender)) return "Recharge blocked by command limit";
			var bag = WardenCargo.Read(source);
			if (bag == null || !Construct.RemoveFuel(bag, "Coal", 1) && !Construct.RemoveFuel(bag, "Resin", 3))
				return "Requires 1 coal or 3 resin in Pockets";
			if (!finish) return null;
			if (!WardenCargo.Encode(bag, out var encoded, out var count)) return "Pockets unavailable · no fuel used";

			// No network wait between the final target check, ledger updates and one pocket debit.
			double total = 0;
			foreach (var (record, target, remaining, gain) in gains)
			{
				TrainFocus(record, target, now, gain);
				record.Clock.Remaining = remaining + gain;
				record.Clock.Anchor = now;
				record.Warnings &= SummonLifetimeRules.WarningMask(remaining + gain);
				Save(record, now);
				total += gain;
			}
			revision++;
			long previous = source.GetOwner();
			if (!source.IsOwner()) source.SetOwner(ZNet.GetUID());
			try
			{
				WardenCargo.Store(source, encoded, count);
				CreatureHistory.Add(source,CreatureHistory.Fuel,(int)Math.Round(total*1000));
				CreatureTraining.PracticeCooldown(source);
			}
			finally
			{
				if (source.GetOwner() != previous) source.SetOwner(previous);
				ZDOMan.instance.ForceSendZDO(source.m_uid);
			}
			string message = gains.Count == 1 ? $"Recharged 1 summon · +{total:0.##}s"
				: $"Recharged {gains.Count} summons · +{total:0.##}s total";
			Notify(cast.Sender, message);
			Plugin.Log.LogInfo($"Recharge {source.m_uid} by {actor} (auto={cast.Automatic}): {message}");
			return null;
		}
	}
}
