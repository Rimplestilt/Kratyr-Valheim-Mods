using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class Chronicle
	{
		private const string TotalsRpc = "KC_ChronicleTotals_v1", AckRpc = "KC_ChronicleTotalsAck_v1";
		private static readonly int[] totalsKeys = Array.ConvertAll(ChronicleActivity.Keys, k => ("KC.Chronicle.Total." + k).GetStableHashCode());
		private static readonly int revisionKey = "KC.Chronicle.TotalsRevision".GetStableHashCode();
		private static readonly HashSet<long> pendingActors = new();
		private static readonly List<long> removeActors = new();
		private static float nextFlush;
		private sealed class Sent { internal long Actor, Revision, Acknowledged; internal float Retry; internal bool Interested = true; }
		private static ConditionalWeakTable<ZNetPeer, Sent> sent = new();

		internal static void NoteInterest(ZNetPeer peer, bool interested)
		{
			var marker = sent.GetOrCreateValue(peer);
			if (marker.Interested == interested) return;
			marker.Interested = interested;
			if (interested && marker.Actor != 0)
			{
				marker.Acknowledged = 0;
				marker.Retry = 0;
				pendingActors.Add(marker.Actor);
			}
		}
		internal static void Account(ZDO wallet, long actor, string key, long amount)
		{
			if (!Enabled || wallet == null || !wallet.IsOwner() || !CompanionNetwork.IsHost || actor == 0 || amount <= 0) return;
			int id = ChronicleActivity.Id(key), hash = totalsKeys[id];
			long previous = wallet.GetLong(hash);
			if (previous < 0 || previous == long.MaxValue) return;
			bool mask=ChronicleActivity.Mask(id);
			if(mask && (previous&amount)==amount) return;
			bool peak=ChronicleActivity.Peak(id);
			if(peak && previous>=amount) return;
			wallet.Set(hash, mask ? previous|amount : peak ? amount : ChronicleActivityTotals.Add(previous, amount));
			wallet.Set(revisionKey, wallet.GetLong(revisionKey) + 1);
			pendingActors.Add(actor);
		}
		internal static bool HasActivity(long actor,string key)
			=> SoulEssence.Wallet(actor,false)?.GetLong(totalsKeys[ChronicleActivity.Id(key)])>0;
		internal static void HostActivity(long actor, string key, long amount = 1)
		{
			if (Enabled && CompanionNetwork.IsHost && actor != 0 && amount > 0)
				Account(SoulEssence.Wallet(actor, true), actor, key, amount);
		}
		internal static void LocalActivity(Player player, string key, long amount = 1)
			=> Record(player)?.Local(ChronicleActivity.Id(key), amount);

		// For events committed by a distributed simulation owner, record only when
		// the host or the actual handler can witness the accepted quantity directly.
		internal static void WorkerActivity(long actor, string key, long amount)
		{
			if (!Enabled || actor == 0 || amount <= 0) return;
			if (CompanionNetwork.IsHost) HostActivity(actor, key, amount);
			else if (Player.m_localPlayer is Player player && player.GetPlayerID() == actor) LocalActivity(player, key, amount);
		}
		internal static void Healing(long actor, string key, float effective)
		{
			if (Enabled && effective > 0f && !float.IsInfinity(effective) && effective <= int.MaxValue)
				WorkerActivity(actor, key, (long)Math.Round(effective * 1000d));
		}
		private static readonly Dictionary<CompanionAbility, (string Uses, string Targets)> castMetrics = new()
		{
			{ CompanionAbility.Rest, ("ability.rest.activations", "ability.rest.targets") },
			{ CompanionAbility.WorkDetail, ("ability.work_detail.activations", "ability.work_detail.targets") },
			{ CompanionAbility.Trailblaze, ("ability.trailblaze.activations", "ability.trailblaze.targets") },
			{ CompanionAbility.PackHunt, ("ability.pack_hunt.activations", "ability.pack_hunt.targets") },
			{ CompanionAbility.Haul, ("ability.haul.activations", "ability.haul.targets") },
			{ CompanionAbility.Stockpile, ("ability.stockpile.activations", "ability.stockpile.targets") },
			{ CompanionAbility.TreasureHunter, ("ability.treasure_hunter.activations", "ability.treasure_hunter.targets") },
			{ CompanionAbility.IronClimb, ("ability.iron_climb.activations", "ability.iron_climb.targets") },
			{ CompanionAbility.Intimidate, ("ability.intimidate.activations", "ability.intimidate.targets") },
			{ CompanionAbility.Rally, ("ability.rally.activations", "ability.rally.targets") },
			{ CompanionAbility.BloodScent, ("ability.blood_scent.activations", "ability.blood_scent.targets") },
			{ CompanionAbility.Cripple, ("ability.cripple.activations", "ability.cripple.targets") },
			{ CompanionAbility.Forage, ("ability.forage.activations", "ability.forage.targets") },
			{ CompanionAbility.PreventBreeding, ("ability.prevent_breeding.activations", "ability.prevent_breeding.targets") },
			{ CompanionAbility.SoulLink, ("ability.soul_link.activations", "ability.soul_link.targets") },
			{ CompanionAbility.SoulWard, ("ability.soul_ward.activations", "ability.soul_ward.targets") },
			{ CompanionAbility.BindCircle, ("ability.bind_circle.activations", "ability.bind_circle.targets") },
			{ CompanionAbility.Subsume, ("ability.subsume.activations", "ability.subsume.targets") },
			{ CompanionAbility.SpiritRecall, ("ability.spirit_recall.activations", "ability.spirit_recall.targets") },
			{ CompanionAbility.Soulbond, ("ability.soulbond.activations", "ability.soulbond.targets") },
			{ CompanionAbility.Conduit, ("ability.conduit.activations", "ability.conduit.targets") },
			{ CompanionAbility.CallFollower, ("ability.call_follower.activations", "ability.call_follower.targets") },
			{ CompanionAbility.Hold, ("ability.hold.activations", "ability.hold.targets") },
			{ CompanionAbility.Sleep, ("ability.sleep.activations", "ability.sleep.targets") },
			{ CompanionAbility.ClearOrders, ("ability.clear_orders.activations", "ability.clear_orders.targets") },
			{ CompanionAbility.Enrage, ("ability.enrage.activations", "ability.enrage.targets") },
			{ CompanionAbility.Regroup, ("ability.regroup.activations", "ability.regroup.targets") },
			{ CompanionAbility.FocusFire, ("ability.focus_fire.activations", "ability.focus_fire.targets") },
			{ CompanionAbility.Console, ("ability.console.activations", "ability.console.targets") },
			{ CompanionAbility.Conditioning, ("ability.conditioning.activations", "ability.conditioning.targets") },
			{ CompanionAbility.Guardian, ("ability.guardian.activations", "ability.guardian.targets") },
		};
		internal static void Cast(long actor, CompanionAbility ability, int targets)
		{
			if (!Enabled || !CompanionNetwork.IsHost || actor == 0 || targets <= 0 || !castMetrics.TryGetValue(ability, out var keys)) return;
			var wallet = SoulEssence.Wallet(actor, true);
			Account(wallet, actor, keys.Uses, 1);
			Account(wallet, actor, keys.Targets, targets);
		}
		private static void FlushTotals()
		{
			if (pendingActors.Count == 0 || Time.unscaledTime < nextFlush) return;
			nextFlush = Time.unscaledTime + 5f;
			foreach (long actor in pendingActors)
			{
				var wallet = SoulEssence.Wallet(actor, false);
				var local = Player.m_localPlayer;
				if (local && local.GetPlayerID() == actor) SyncLocal(local, wallet);
				else if (Specializations.PlayerRecord(actor) is ZDO data && GameAccess.PlayerId(data) == actor
					&& ZNet.instance.GetPeer(data.GetOwner()) is ZNetPeer peer && peer.m_characterID == data.m_uid
					&& SyncTotals(peer, actor, wallet)) continue;
				removeActors.Add(actor);
			}
			foreach (long actor in removeActors) pendingActors.Remove(actor);
			removeActors.Clear();
		}
		internal static void SyncLocal(Player player, ZDO wallet)
		{
			if (!Enabled || wallet == null || wallet.GetLong(revisionKey) == 0 || Record(player) is not ChronicleRecord record) return;
			long world = ZNet.instance.GetWorldUID();
			for (int i = 0; i < totalsKeys.Length; i++) record.Accept(world, i, wallet.GetLong(totalsKeys[i]));
		}
		internal static bool SyncTotals(ZNetPeer peer, long actor, ZDO wallet)
		{
			if (!Enabled || !peer.IsReady() || wallet == null) return false;
			long revision = wallet.GetLong(revisionKey);
			if (revision <= 0) return false;
			var marker = sent.GetOrCreateValue(peer);
			if (marker.Actor != actor) { marker.Actor = actor; marker.Acknowledged = 0; marker.Retry = 0; }
			if (!marker.Interested || marker.Acknowledged == revision) return false;
			pendingActors.Add(actor);
			if (Time.unscaledTime < marker.Retry) return true;
			marker.Retry = Time.unscaledTime + 5f;
			marker.Revision = revision;
			var packet = new ZPackage();
			packet.Write(ZNet.instance.GetWorldUID()); packet.Write(actor); packet.Write(revision);
			for (int i = 0; i < totalsKeys.Length; i++)
			{
				long total = wallet.GetLong(totalsKeys[i]);
				if (total > 0) { packet.Write(i); packet.Write(total); }
			}
			ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, TotalsRpc, packet);
			return true;
		}
		private static void ReceiveTotals(long sender, ZPackage packet)
		{
			if (!Enabled || CompanionNetwork.IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender || packet == null) return;
			int bytes = packet.Size() - 24;
			if (bytes < 12 || bytes > totalsKeys.Length * 12 || bytes % 12 != 0) return;
			long world = packet.ReadLong(), actor = packet.ReadLong(), revision = packet.ReadLong();
			var player = Player.m_localPlayer;
			if (!player || player.GetPlayerID() != actor || world != ZNet.instance.GetWorldUID() || revision <= 0) return;
			int last = -1;
			while (packet.GetPos() < packet.Size())
			{
				int id = packet.ReadInt();
				if (id <= last || !ChronicleActivity.Valid(id) || packet.ReadLong() <= 0) return;
				last = id;
			}
			if (Record(player) is not ChronicleRecord record) return;
			packet.SetPos(24);
			while (packet.GetPos() < packet.Size()) record.Accept(world, packet.ReadInt(), packet.ReadLong());
			ZRoutedRpc.instance.InvokeRoutedRPC(sender, AckRpc, actor, revision);
		}
		private static void ReceiveAck(long sender, long actor, long revision)
		{
			if (CompanionNetwork.IsHost && ZNet.instance.GetPeer(sender) is ZNetPeer peer && sent.TryGetValue(peer, out var marker)
				&& marker.Actor == actor && marker.Revision == revision && revision > 0
				&& GameAccess.PlayerId(ZDOMan.instance.GetZDO(peer.m_characterID)) == actor) marker.Acknowledged = revision;
		}
	}
}
