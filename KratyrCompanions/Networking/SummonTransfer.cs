using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const string TransferQueryRpc = "KC_GiftCapacity_v1", TransferAnswerRpc = "KC_GiftCapacityReply_v1";
		private sealed class CapacityCheck
		{
			internal long Requester, Owner, Borrower, Revision, Peer, Ticket;
			internal ZDOID PlayerId;
			internal int Family;
			internal string Name;
			internal float Deadline;
		}
		private static long transferTicket;
		private static readonly Dictionary<ZDOID, CapacityCheck> transferChecks = new();

		// Inventory and skill thresholds are local to the borrower. The host validates the
		// family, sender and revision, then repeats claim, bond and live roster checks.
		private static void RequestTransferCheck(long sender, ZDO player, string name, ZDOID id, long borrower, long revision, int family)
		{
			if (transferChecks.ContainsKey(id)) { Reply(sender, "Already checking summon capacity."); return; }
			var peer = ZNet.instance.GetPeers().FirstOrDefault(p => GameAccess.PlayerId(ZDOMan.instance.GetZDO(p.m_characterID)) == borrower);
			if (peer == null) { Reply(sender, "Borrower unavailable."); return; }
			var check = new CapacityCheck { Requester=sender, Owner=GameAccess.PlayerId(player), PlayerId=player.m_uid,
				Name=name, Borrower=borrower, Revision=revision, Peer=peer.m_uid, Ticket=++transferTicket,
				Family=family, Deadline=Time.realtimeSinceStartup+8f };
			transferChecks.Add(id, check);
			var packet = new ZPackage();
			packet.Write(id); packet.Write(check.Ticket); packet.Write(family);
			registered.InvokeRoutedRPC(peer.m_uid, TransferQueryRpc, packet);
		}

		private static void ReceiveTransferQuery(long sender, ZPackage packet)
		{
			if (IsHost || !Player.m_localPlayer || packet == null || sender != ZNet.instance.GetServerPeer()?.m_uid) return;
			ZDOID id;
			long ticket;
			int familyId;
			try
			{
				id = packet.ReadZDOID();
				ticket = packet.ReadLong();
				familyId = packet.ReadInt();
				if (packet.GetPos() != packet.Size()) return;
			}
			catch (System.Exception) { return; }
			var family = SummonStaffCatalog.Find(familyId);
			if (family == null) return;
			int limit = StaffCastingPatches.TransferLimit(family, Player.m_localPlayer, out int quality);
			var response = new ZPackage();
			response.Write(id); response.Write(ticket); response.Write(quality); response.Write(limit);
			registered.InvokeRoutedRPC(sender, TransferAnswerRpc, response);
		}

		private static void ReceiveTransferAnswer(long sender, ZPackage packet)
		{
			if (!IsHost || packet == null || transferChecks.Count == 0) return;
			try
			{
				var id = packet.ReadZDOID();
				if (!transferChecks.TryGetValue(id, out var check) || check.Peer != sender ||
					check.Ticket != packet.ReadLong() || Time.realtimeSinceStartup >= check.Deadline) return;
				int quality = packet.ReadInt(), limit = packet.ReadInt();
				if (packet.GetPos() != packet.Size()) return;
				transferChecks.Remove(id);
				var player = ZDOMan.instance.GetZDO(check.PlayerId);
				var borrower = ZNet.instance.GetPeer(sender);
				if (player == null || GameAccess.PlayerId(player) != check.Owner || borrower == null ||
					GameAccess.PlayerId(ZDOMan.instance.GetZDO(borrower.m_characterID)) != check.Borrower ||
					(check.Requester == 0 ? !Player.m_localPlayer || Player.m_localPlayer.GetPlayerID() != check.Owner :
						ZNet.instance.GetPeer(check.Requester)?.m_characterID != check.PlayerId)) return;
				Handle(check.Requester, player, check.Name, id, Command.Transfer, 0, check.Borrower,
					check.Revision, false, check.Family, quality, limit);
			}
			catch (System.Exception ex) { Plugin.Log.LogWarning("Summon transfer check failed: " + ex.Message); }
		}

		private static void ExpireTransferChecks()
		{
			if (transferChecks.Count == 0) return;
			foreach (var pair in transferChecks)
			{
				if (Time.realtimeSinceStartup < pair.Value.Deadline) continue;
				transferChecks.Remove(pair.Key);
				Reply(pair.Value.Requester, "Borrower did not confirm staff capacity. Check both Companions versions.");
				break;
			}
		}
	}
}
