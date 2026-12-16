using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CompanionLoss
	{
		private const string QueueKey = "KC.Loss.Outbox", SequenceKey = "KC.Loss.Sequence";
		private const string NoticeRpc = "KC.CompanionLoss", AckRpc = "KC.CompanionLossAck";
		private const int Batch = 16;
		private static readonly Dictionary<long, (long Sequence, float Retry)> sent = new();
		private static float nextLocal;

		internal struct Notice
		{
			internal long Owner, Sequence, When;
			internal ZDOID Id;
			internal string Name;
			internal Vector3 Position;
			internal void Write(ZPackage packet)
			{
				packet.Write(Sequence); packet.Write(When); packet.Write(Id); packet.Write(Name); packet.Write(Position);
			}
			internal static Notice Read(ZPackage packet) => new Notice { Sequence = packet.ReadLong(), When = packet.ReadLong(),
				Id = packet.ReadZDOID(), Name = packet.ReadString(), Position = packet.ReadVector3() };
		}

		internal static long Recipient(ZDO data)
		{
			if (data == null) return 0;
			if (Construct.IsPrefab(data)) return Construct.State(data).Owner;
			if (!GameAccess.Tamed(data) && data.GetLong(CompanionState.SummonKey, 0L) != 1) return 0;
			long owner = data.GetLong(CompanionState.OwnerKey, 0L);
			if (owner != 0L) return owner;
			long summoner = GameAccess.SummonerId(data);
			if (summoner != 0L) return summoner;
			return CompanionNetwork.ReadHandlingState(data).LossRecipient;
		}

		internal static Notice Describe(ZDO data)
		{
			long owner = Recipient(data);
			if (owner == 0) return default;
			return new Notice { Owner = owner, Id = data.m_uid, Position = data.GetPosition(), When = DateTime.UtcNow.Ticks,
				Name = Construct.IsPrefab(data) ? Construct.DisplayName(data) : CompanionNetwork.RosterName(data) };
		}

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZPackage>(NoticeRpc, Receive);
			rpc.Register<long>(AckRpc, Acknowledge);
		}

		internal static void Report(ZDO data) => Report(Describe(data));
		internal static void Report(Notice loss)
		{
			if (loss.Owner == 0 || !CompanionNetwork.IsHost) return;
			var ledger = SoulEssence.CargoJournal(loss.Owner);
			if (ledger == null) return;
			string saved = ledger.GetString(QueueKey, "");
			var pending = saved.Length == 0 ? new ZPackage() : new ZPackage(saved);
			pending.SetPos(pending.Size());
			loss.Sequence = ledger.GetLong(SequenceKey, 0L) + 1;
			loss.Write(pending);
			ledger.Set(QueueKey, pending.GetBase64());
			ledger.Set(SequenceKey, loss.Sequence);
			if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == loss.Owner) Deliver(loss.Owner, ZNet.GetUID());
			else if (Specializations.PlayerRecord(loss.Owner) is ZDO record && ZNet.instance.GetPeer(record.GetOwner()) is ZNetPeer peer
				&& peer.IsReady() && peer.m_characterID == record.m_uid) Deliver(loss.Owner, peer.m_uid);
		}

		internal static void PollLocal()
		{
			if (!Player.m_localPlayer || Time.unscaledTime < nextLocal) return;
			nextLocal = Time.unscaledTime + 2f;
			Deliver(Player.m_localPlayer.GetPlayerID(), ZNet.GetUID());
		}

		internal static void Deliver(long actor, long peer)
		{
			Chronicle.DeliverHall(actor,peer);
			if (actor == 0 || sent.TryGetValue(actor, out var flight) && flight.Retry > Time.unscaledTime) return;
			var ledger = SoulEssence.Wallet(actor, false);
			string saved = ledger?.GetString(QueueKey, "");
			if (string.IsNullOrEmpty(saved)) return;
			var pending = new ZPackage(saved);
			var packet = new ZPackage();
			packet.Write(actor); packet.Write(ZNet.instance.GetWorldUID());
			long last = 0;
			for (int i = 0; i < Batch && pending.GetPos() < pending.Size(); ++i)
			{
				var loss = Notice.Read(pending);
				loss.Write(packet);
				last = loss.Sequence;
			}
			sent[actor] = (last, Time.unscaledTime + 3f);
			if (peer == ZNet.GetUID()) { packet.SetPos(0); Receive(peer, packet); }
			else ZRoutedRpc.instance.InvokeRoutedRPC(peer, NoticeRpc, packet);
		}

		private static void Receive(long peer, ZPackage packet)
		{
			if (peer != (CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid)) return;
			var player = Player.m_localPlayer;
			if (!player || packet.ReadLong() != player.GetPlayerID() || packet.ReadLong() != ZNet.instance.GetWorldUID()) return;
			long last = 0;
			while (packet.GetPos() < packet.Size())
			{
				var loss = Notice.Read(packet);
				Chronicle.Loss(player, loss);
				CompanionLossPins.Receive(player, loss);
				last = loss.Sequence;
			}
			if (CompanionNetwork.IsHost) Acknowledge(peer, last);
			else ZRoutedRpc.instance.InvokeRoutedRPC(peer, AckRpc, last);
		}

		private static void Acknowledge(long peer, long sequence)
		{
			if (!CompanionNetwork.IsHost) return;
			long actor = peer == ZNet.GetUID() ? Player.m_localPlayer?.GetPlayerID() ?? 0L
				: ZNet.instance.GetPeer(peer) is ZNetPeer sender ? GameAccess.PlayerId(ZDOMan.instance.GetZDO(sender.m_characterID)) : 0L;
			if (!sent.TryGetValue(actor, out var flight) || sequence != flight.Sequence) return;
			var ledger = SoulEssence.Wallet(actor, false);
			if (ledger == null) return;
			var pending = new ZPackage(ledger.GetString(QueueKey));
			var remainder = new ZPackage();
			while (pending.GetPos() < pending.Size())
			{
				var loss = Notice.Read(pending);
				if (loss.Sequence > sequence) loss.Write(remainder);
			}
			ledger.Set(QueueKey, remainder.GetBase64());
			sent.Remove(actor);
		}

		internal static void Reset() { sent.Clear(); nextLocal = 0f; CompanionLossPins.Reset(); }
	}
}
