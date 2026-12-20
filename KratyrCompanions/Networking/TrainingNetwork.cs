using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const string TrainingRequestRpc = "KC_TrainingRequest_v3", TrainingApplyRpc = "KC_TrainingApply_v3", TrainingResultRpc = "KC_TrainingResult_v3";
		private const string FocusPracticeRpc = "KC_FocusPractice_v1";
		private const string TrainingAwardRpc = "KC_TrainingAward_v1";
		private sealed class PendingTraining
		{
			internal ZDOID Victim;
			internal long Receipt, VictoryHandler;
			internal float Amount, Deadline, Retry, Ranged;
			internal bool Kill, Boss, VerifiedVictory, Focus;
		}
		private static readonly Dictionary<ZDOID, Queue<PendingTraining>> trainingAwards = new Dictionary<ZDOID, Queue<PendingTraining>>();
		private static readonly List<ZDOID> trainingFinished = new List<ZDOID>();
		private static readonly Dictionary<ZDOID, (long Sender, int Request, int[] Expected, int Total, int Option, long Receipt, float Deadline)> trainingSpends =
			new Dictionary<ZDOID, (long, int, int[], int, int, long, float)>();
		private static long nextReceipt;
		private static int pendingTrainingCount;

		private static void RegisterTraining(ZRoutedRpc rpc)
		{
			rpc.Register<ZPackage>(TrainingRequestRpc, ReceiveTrainingRequest);
			rpc.Register<ZPackage>(TrainingApplyRpc, ReceiveTrainingApply);
			rpc.Register<ZPackage>(TrainingResultRpc, ReceiveTrainingResult);
			rpc.Register<ZPackage>(TrainingAwardRpc, ReceiveTrainingAward);
			rpc.Register<ZPackage>(FocusPracticeRpc, ReceiveFocusPractice);
		}

		internal static void RequestTraining(ZDOID id, int[] allocation, int revision, int request, int option = CreatureTraining.AllocatePoints)
		{
			var player = Player.m_localPlayer;
			if (!player || !IsReady || id == ZDOID.None)
			{
				ShowTrainingResult(id, request, false, "Companion network is unavailable.");
				return;
			}
			if (IsHost) HandleTraining(0, GameAccess.Data(player), player.GetPlayerID(), id, allocation, revision, request, option);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer server)
			{
				var packet = new ZPackage();
				packet.Write(Protocol); packet.Write(id); packet.Write(revision); packet.Write(request); packet.Write(option);
				if (allocation != null)
					foreach (int count in allocation) packet.Write(count);
				registered.InvokeRoutedRPC(server.m_uid, TrainingRequestRpc, packet);
			}
			else ShowTrainingResult(id, request, false, "Host connection is unavailable.");
		}
		private static void ReceiveTrainingRequest(long sender, ZPackage packet)
		{
			if (!IsHost || !Plugin.Active) return;
			try
			{
				var peer = ZNet.instance.GetPeer(sender);
				if (peer == null || packet.ReadInt() != Protocol) return;
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				var id = packet.ReadZDOID();
				int revision = packet.ReadInt(), request = packet.ReadInt(), option = packet.ReadInt();
				bool allocation = option == CreatureTraining.AllocatePoints;
				if (!allocation && packet.GetPos() != packet.Size()) return;
				HandleTraining(sender, player, GameAccess.PlayerId(player), id, allocation ? ReadAllocation(packet) : null, revision, request, option);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Attribute request rejected. " + ex.Message); }
		}

		private static void HandleTraining(long sender, ZDO player, long actor, ZDOID id, int[] allocation, int revision, int request, int option)
		{
			if (!BeginCommand(sender, notify: false))
			{
				ReportTraining(sender, id, request, false, "Please wait between commands.");
				return;
			}
			var data = ZDOMan.instance.GetZDO(id);
			bool construct = Construct.Valid(data);
			if (data?.GetLong(CompanionState.LostKey, 0L) == 1)
			{
				ReportTraining(sender, id, request, false, "Recover this follower before spending its TP.");
				return;
			}
			if (player == null || player.GetBool(ZDOVars.s_dead, false) || actor == 0 || data == null || data.GetBool(ZDOVars.s_dead, false)
				|| CompanionFading.Blocking(data) || !CreatureTraining.Allowed(data)
				|| (construct ? Construct.State(data).Owner : data.GetLong(CompanionState.OwnerKey, 0L)) != actor)
			{
				ReportTraining(sender, id, request, false, "Only the registered owner can spend this creature's TP.");
				return;
			}
			float range = CommandRangeFor(sender == 0 ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player), data, actor);
			if ((player.GetPosition() - data.GetPosition()).sqrMagnitude > range * range || RecallNetwork.TargetBusy(id))
			{
				ReportTraining(sender, id, request, false, "Move within range and wait for recall to finish before spending TP.");
				return;
			}
			var record = CreatureTraining.Read(data);
			bool attributes = option == CreatureTraining.AllocatePoints;
			int total = 0, level = construct ? Construct.TrainedLevel(data) : Math.Max(1, data.GetInt(ZDOVars.s_level, 1));
			if (record == null || record.Revision != revision || (attributes ? !record.CanSpend(allocation, revision, out total)
				: (total = CreatureTraining.SpecialSpendCost(data, record, option, level)) == 0 || total > record.Points))
			{
				ReportTraining(sender, id, request, false, "The training record changed. Review the available TP and try again.");
				return;
			}
			if (trainingSpends.ContainsKey(id) || trainingSpends.Count >= 128)
			{
				ReportTraining(sender, id, request, false, "An allocation is still pending. Try again shortly.");
				return;
			}
			long receipt = 0;
			if (!attributes)
			{
				if (record.LastSpecialSpend >= DateTime.MaxValue.Ticks) return;
				receipt = nextReceipt = Math.Max(DateTime.UtcNow.Ticks, Math.Max(nextReceipt, record.LastSpecialSpend) + 1L);
			}
			if (data.IsOwner())
			{
				bool applied = attributes ? CreatureTraining.TrySpend(data, actor, allocation, revision)
					: CreatureTraining.TrySpecialSpend(data, actor, option, revision, receipt, level);
				ReportTraining(sender, id, request, applied, SpendMessage(applied, total, option));
				return;
			}
			var owner = ZNet.instance.GetPeer(data.GetOwner());
			if (owner == null || !TamedProgression.SupportsPeer(owner))
			{
				ReportTraining(sender, id, request, false, "The creature's simulation owner is unavailable.");
				return;
			}
			var packet = new ZPackage();
			packet.Write(id); packet.Write(actor); packet.Write(revision); packet.Write(option);
			var expected = attributes ? new int[CreatureTrainingRecord.AttributeCount] : null;
			if (attributes)
				for (int i = 0; i < allocation.Length; i++)
				{
					packet.Write(allocation[i]);
					if (allocation[i] > 0) expected[i] = record.Attributes[i].Allocated + allocation[i];
				}
			else { packet.Write(receipt); packet.Write(level); }
			trainingSpends.Add(id, (sender, request, expected, total, option, receipt, Time.unscaledTime + 8f));
			registered.InvokeRoutedRPC(owner.m_uid, TrainingApplyRpc, packet);
		}
		private static void ReceiveTrainingApply(long sender, ZPackage packet)
		{
			if (IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			try
			{
				var data = ZDOMan.instance.GetZDO(packet.ReadZDOID());
				long actor = packet.ReadLong();
				int revision = packet.ReadInt(), option = packet.ReadInt();
				if (option == CreatureTraining.AllocatePoints)
					CreatureTraining.TrySpend(data, actor, ReadAllocation(packet), revision);
				else if (packet.Size() - packet.GetPos() == sizeof(long) + sizeof(int))
					CreatureTraining.TrySpecialSpend(data, actor, option, revision, packet.ReadLong(), packet.ReadInt());
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Could not apply attribute point. " + ex.Message); }
		}

		private static int[] ReadAllocation(ZPackage packet)
		{
			if (packet.Size() - packet.GetPos() != CreatureTrainingRecord.AttributeCount * sizeof(int)) return null;
			var allocation = new int[CreatureTrainingRecord.AttributeCount];
			for (int i = 0; i < allocation.Length; i++) allocation[i] = packet.ReadInt();
			return allocation;
		}

		private static string SpendMessage(bool applied, int total, int option)
		{
			if (!applied) return "The training change could not be confirmed. Review your creature's TP.";
			if (option == CreatureTraining.UpgradeStar) return $"Added a star for {total} TP.";
			if (option == CreatureTraining.AddTrait) return $"Added a trait for {total} TP.";
			if (option == CreatureTraining.ImproveReliability) return $"Improved Reliability for {total} TP.";
			return option >= 0 ? $"Rerolled the trait for {total} TP." : $"Spent {total} TP.";
		}

		private static void ReportTraining(long sender, ZDOID id, int request, bool clearDraft, string message)
		{
			if (sender == 0) { ShowTrainingResult(id, request, clearDraft, message); return; }
			var packet = new ZPackage();
			packet.Write(id); packet.Write(request); packet.Write(clearDraft); packet.Write(message);
			registered?.InvokeRoutedRPC(sender, TrainingResultRpc, packet);
		}

		private static void ReceiveTrainingResult(long sender, ZPackage packet)
		{
			if (IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			try { ShowTrainingResult(packet.ReadZDOID(), packet.ReadInt(), packet.ReadBool(), packet.ReadString()); }
			catch (Exception ex) { Plugin.Log.LogWarning("Could not read allocation result. " + ex.Message); }
		}

		private static void ShowTrainingResult(ZDOID id, int request, bool clearDraft, string message)
			=> CompanionMenu.TrainingResult(id, request, clearDraft, message);

		internal static void QueueCombatTraining(ZDO data, float amount, bool kill, bool boss, long handler, bool verifiedVictory, float ranged,ZDOID victim)
			=> QueueTraining(data, amount, kill, boss, handler, verifiedVictory, ranged, false,victim);

		internal static void QueueFocusPractice(ZDO data, float amount)
		{
			var settings = CreatureTraining.Settings;
			if (!settings.Natural || !CreatureTraining.EarnsExperience(data) ||
				CreatureTraining.Read(data) is not CreatureTrainingRecord record ||
				record.Attributes[(int)CreatureAttribute.Focus].Natural >= settings.NaturalCap) return;
			QueueTraining(data, amount, false, false, 0L, false, 0f, true);
		}

		private static void QueueTraining(ZDO data, float amount, bool kill, bool boss, long handler, bool verifiedVictory, float ranged, bool focus,ZDOID victim=default)
		{
			if (!IsReady || !IsHost || data == null || pendingTrainingCount >= 1024) return;
			if (!trainingAwards.TryGetValue(data.m_uid, out var queue))
				trainingAwards.Add(data.m_uid, queue = new Queue<PendingTraining>());
			long saved = CreatureTraining.Read(data)?.LastCombatAward ?? 0L;
			if (saved >= DateTime.MaxValue.Ticks) return;
			nextReceipt = Math.Max(DateTime.UtcNow.Ticks, Math.Max(nextReceipt, saved) + 1L);
			queue.Enqueue(new PendingTraining
			{
				Victim=victim, Receipt = nextReceipt, Focus = focus, Amount = amount, Ranged = ranged, Kill = kill, Boss = boss, VerifiedVictory=verifiedVictory, VictoryHandler = kill && (CompanionCare.Enabled || ExperienceArchive.Enabled) ? handler : 0L,
				Deadline = Time.unscaledTime + 15f
			});
			pendingTrainingCount++;
		}
		internal static void TickCombatTraining()
		{
			if (!IsHost || ZDOMan.instance == null) return;
			float now = Time.unscaledTime;
			foreach (var entry in trainingSpends)
			{
				var request = entry.Value;
				var data = ZDOMan.instance.GetZDO(entry.Key);
				var record = data == null ? null : CreatureTraining.Read(data);
				bool applied = record != null && (request.Expected != null || record.LastSpecialSpend == request.Receipt);
				if (request.Expected != null)
					for (int i = 0; applied && i < request.Expected.Length; i++)
						applied = record.Attributes[i].Allocated >= request.Expected[i];
				if (!applied && now < request.Deadline && data != null) continue;
				ReportTraining(request.Sender, entry.Key, request.Request, true, SpendMessage(applied, request.Total, request.Option));
				trainingFinished.Add(entry.Key);
			}
			foreach (var id in trainingFinished) trainingSpends.Remove(id);
			trainingFinished.Clear();
			foreach (var entry in trainingAwards)
			{
				var data = ZDOMan.instance.GetZDO(entry.Key);
				var queue = entry.Value;
				while (queue.Count != 0)
				{
					var pending = queue.Peek();
					bool recorded=data!=null && CreatureTraining.Read(data)?.LastCombatAward >= pending.Receipt;
					if (data == null || pending.Deadline <= now || recorded)
					{
						if(recorded && !pending.Focus) Chronicle.HistoryChanged(data);
						queue.Dequeue();
						pendingTrainingCount--;
						continue;
					}
					if (now < pending.Retry) break;
					pending.Retry = now + 0.7f;
					if (!CreatureTraining.EarnsExperience(data)) break;
					if (data.IsOwner())
						CreatureTraining.Award(data, pending.Amount, pending.Focus ? TrainingActivity.FocusPractice : TrainingActivity.Combat, pending.Receipt, pending.Kill, pending.Boss, pending.VictoryHandler,pending.VerifiedVictory,pending.Ranged,pending.Victim);
					else if (ZNet.instance.GetPeer(data.GetOwner()) is ZNetPeer peer && TamedProgression.SupportsPeer(peer))
					{
						var packet = new ZPackage(); packet.Write(entry.Key); packet.Write(pending.Receipt);
						packet.Write(pending.Amount);
						if (pending.Focus)
						{
							registered.InvokeRoutedRPC(peer.m_uid, FocusPracticeRpc, packet);
							break;
						}
						packet.Write(pending.Kill); packet.Write(pending.Boss); packet.Write(pending.Ranged);
						if (pending.VictoryHandler != 0 || pending.VerifiedVictory) packet.Write(pending.VictoryHandler);
						if(pending.VerifiedVictory) { packet.Write(true); packet.Write(pending.Victim); }
						registered.InvokeRoutedRPC(peer.m_uid, TrainingAwardRpc, packet);
					}
					break;
				}
				if (queue.Count == 0) trainingFinished.Add(entry.Key);
			}
			foreach (var id in trainingFinished) trainingAwards.Remove(id);
			trainingFinished.Clear();
		}
		private static void ReceiveFocusPractice(long sender, ZPackage packet)
		{
			if (IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			try
			{
				var data = ZDOMan.instance.GetZDO(packet.ReadZDOID());
				float amount = ReadAmount(packet, out long receipt);
				if (data != null && receipt > 0 && packet.GetPos() == packet.Size() && GameAccess.SummonerId(data) != 0L)
					CreatureTraining.Award(data, amount, TrainingActivity.FocusPractice, receipt);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Could not apply Focus practice. " + ex.Message); }
		}

		private static void ReceiveTrainingAward(long sender, ZPackage packet)
		{
			if (IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender) return;
			try
			{
				var data = ZDOMan.instance.GetZDO(packet.ReadZDOID());
				if (data == null) return;
				float amount = ReadAmount(packet,out long receipt);
				bool kill = packet.ReadBool(), boss = packet.ReadBool();
				float ranged = packet.ReadSingle();
				if (!(ranged >= 0 && ranged <= 1)) return;
				int tail = packet.Size() - packet.GetPos();
				if (tail != 0 && tail != sizeof(long) && tail < sizeof(long)+1) return;
				long handler = tail == 0 ? 0L : packet.ReadLong();
				bool verified=boss && tail>sizeof(long) && packet.ReadBool();
				var victim=verified && tail>sizeof(long)+1 ? packet.ReadZDOID() : ZDOID.None;
				if(packet.GetPos()!=packet.Size()) return;
				CreatureTraining.Award(data,amount,TrainingActivity.Combat,receipt,kill,boss,handler,verified,ranged,victim);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Could not apply combat training. " + ex.Message); }
		}
		private static float ReadAmount(ZPackage packet, out long receipt) { receipt = packet.ReadLong(); return packet.ReadSingle(); }
		private static void ClearTrainingNetwork()
		{
			trainingAwards.Clear(); trainingSpends.Clear(); trainingFinished.Clear(); pendingTrainingCount = 0;
		}
	}
}
