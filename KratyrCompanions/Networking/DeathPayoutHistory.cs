using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SoulEssence
	{
		private const string HistoryKey = "KC.Essence.Deaths.v1", HistoryQuery = "KC_DeathHistoryQuery_v1", HistoryReply = "KC_DeathHistoryReply_v1";
		private static readonly Dictionary<long,float> historyRequests = new();
		internal static List<DeathPayout> Payouts { get; private set; }

		private static string PayoutName(ZDO data)
		{
			try { return Construct.IsPrefab(data) ? Construct.DisplayName(data) : CompanionNetwork.RosterName(data); }
			catch (Exception) { return ""; } // A missing prefab must never prevent settlement.
		}

		private static void RecordGain(ZDO wallet, string source, int amount, bool dust)
		{
			RecordPayout(wallet,Guid.NewGuid().ToString("N"),source,amount,dust);
		}

		private static void RecordPayout(ZDO wallet, string identity, string name, int paid, bool dust, int pool = 0)
		{
			if (paid <= 0 || name == null) return;
			try
			{
				var entry = new DeathPayout(identity, name, DateTime.UtcNow.Ticks, paid, dust, pool);
				wallet.Set(HistoryKey, DeathPayout.Prepend(wallet.GetString(HistoryKey,""), entry));
			}
			catch (Exception e) { Plugin.Log.LogWarning("Could not record death payout: " + e.GetType().Name); }
		}

		// Optional host-only display records for verified losses predating the wallet history.
		// Require a matching receipt. No import path writes currency or edits save data.
		private static List<DeathPayout> LegacyPayouts(long actor, ZDO wallet)
		{
			var rows=new List<DeathPayout>();
			try
			{
				string path=System.IO.Path.Combine(BepInEx.Paths.ConfigPath,"KratyrCompanions",
					$"payouts-{ZNet.instance.GetWorldUID()}-{actor}.txt");
				if (System.IO.File.Exists(path) && new System.IO.FileInfo(path).Length<=24576)
				{
					string receipts=wallet.GetString(CreditKey,"|");
					foreach (var row in DeathPayout.Read(System.IO.File.ReadAllText(path)))
						if (HasDeathReceipt(receipts,row.Id,row.Id) || wallet.GetInt("KC.Resplit.v1."+row.Id)!=0) rows.Add(row);
				}
			}
			catch (Exception e) { Plugin.Log.LogWarning("Could not read older wallet history: "+e.GetType().Name); }
			return rows;
		}

		private static List<DeathPayout> HistoryFor(long actor)
		{
			var wallet=Wallet(actor,false);
			if (wallet==null) return new List<DeathPayout>();
			var rows = DeathPayout.Read(wallet.GetString(HistoryKey,""));
			// Older recovery snapshots have per-recipient amounts. Never send their
			// bodies, player IDs, or another player's share to a client.
			if (rows.Count < DeathPayout.Limit || rows.Any(x=>x.Pool==0 && x.Id.Contains(":")))
			{
				DeathPayout.MergeArchive(rows, LegacyPayouts(actor,wallet).Concat(
					Losses().Where(x => x.Owner == actor || x.Borrower == actor)
						.Select(x => new DeathPayout(x.Original.ToString(), x.Name, x.Time, x.Owner == actor ? x.First : x.Second, x.Dust, x.First+x.Second))));
			}
			// Apply the signed correction to the original only in this display copy.
			for (int i=rows.Count-1;i>=0;i--)
			{
				var row=rows[i];
				if (row.Dust || !row.Id.Contains(":")) continue;
				rows[i]=row.Adjusted(wallet.GetInt("KC.Resplit.v1."+row.Id));
				if (rows[i].Amount==0) rows.RemoveAt(i);
			}
			return rows;
		}

		internal static void RequestPayouts()
		{
			Payouts = null;
			if (!Ready || !Player.m_localPlayer || rpc == null) return;
			if (Host) Payouts = HistoryFor(Player.m_localPlayer.GetPlayerID());
			else if (ZNet.instance?.GetServerPeer() is ZNetPeer server) rpc.InvokeRoutedRPC(server.m_uid, HistoryQuery);
		}

		private static void ReceiveHistoryQuery(long sender)
		{
			if (!Host || !Ready || PlayerAt(sender) is not ZDO player) return;
			long actor = GameAccess.PlayerId(player);
			if (actor == 0 || historyRequests.TryGetValue(sender, out float next) && Time.unscaledTime < next) return;
			historyRequests[sender] = Time.unscaledTime + 0.5f;
			var packet = new ZPackage();
			packet.Write(actor);
			packet.Write(ZNet.instance.GetWorldUID());
			packet.Write(string.Join("\n", HistoryFor(actor).Select(x => x.Encode())));
			rpc.InvokeRoutedRPC(sender, HistoryReply, packet);
		}

		private static void ReceiveHistory(long sender, ZPackage packet)
		{
			if (Host || !Player.m_localPlayer || ZNet.instance?.GetServerPeer()?.m_uid != sender ||
				packet == null || packet.Size() < 17 || packet.Size() > 24576 ||
				packet.ReadLong() != Player.m_localPlayer.GetPlayerID() || packet.ReadLong() != ZNet.instance.GetWorldUID()) return;
			Payouts = DeathPayout.Read(packet.ReadString());
		}
	}
}
