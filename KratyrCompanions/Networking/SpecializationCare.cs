using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const string SpecializationCareRpc = "KC_SpecializationCare_v1";
		private sealed class CareReceipt
		{
			internal ZDOID Creature;
			internal readonly long[] Last = new long[SpecializationRules.ActivityCount];
		}
		private sealed class CareBatch
		{
			internal float Due;
			internal readonly HashSet<ZDOID> Creatures = new HashSet<ZDOID>();
		}
		private static ConditionalWeakTable<ZDO, CareReceipt> careReceipts = new ConditionalWeakTable<ZDO, CareReceipt>();
		private static readonly Dictionary<(long Actor, CompanionKind Kind, SpecializationActivity Activity), CareBatch> careAwards
			= new Dictionary<(long, CompanionKind, SpecializationActivity), CareBatch>();
		private static readonly List<(long Actor, CompanionKind Kind, SpecializationActivity Activity)> finishedCare
			= new List<(long, CompanionKind, SpecializationActivity)>();

		internal static void ReportSpecializationCare(ZDO creature, long actor, SpecializationActivity activity)
		{
			if (!IsReady || !SpecializationEnabled || actor == 0L || creature == null || !creature.IsOwner()
				|| ActivityHandler(creature, activity) != actor) return;
			long stamp = Loyalty.Now;
			if (IsHost) CreditSpecializationCare(creature.GetOwner(), creature, actor, activity, stamp);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host)
			{
				var packet = new ZPackage();
				packet.Write(creature.m_uid); packet.Write(actor); packet.Write((int)activity); packet.Write(stamp);
				registered.InvokeRoutedRPC(host.m_uid, SpecializationCareRpc, packet);
			}
		}

		private static void ReceiveSpecializationCare(long sender, ZPackage packet)
		{
			if (!IsHost || !SpecializationEnabled || ZNet.instance.GetPeer(sender) == null) return;
			try
			{
				var creature = ZDOMan.instance.GetZDO(packet.ReadZDOID());
				long actor = packet.ReadLong();
				var activity = (SpecializationActivity)packet.ReadInt();
				long stamp = packet.ReadLong();
				CreditSpecializationCare(sender, creature, actor, activity, stamp);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Specialization care rejected. " + ex.Message); }
		}

		private static void CreditSpecializationCare(long sender, ZDO creature, long actor, SpecializationActivity activity, long stamp)
		{
			if (activity != SpecializationActivity.Feeding && activity != SpecializationActivity.Reassurance
				&& activity != SpecializationActivity.Breeding) return;
			long now = Loyalty.Now;
			if (creature == null || creature.GetOwner() != sender || actor == 0L || stamp <= 0L || stamp < now - 12L || stamp > now + 3L
				|| ActivityHandler(creature, activity) != actor || !HandlerInRange(actor, creature, activity == SpecializationActivity.Feeding ? 16f : 0f)) return;
			var kind = Specializations.Classify(creature);
			if (activity == SpecializationActivity.Breeding && kind != CompanionKind.Beast) return;
			var receipt = careReceipts.GetValue(creature, _ => new CareReceipt());
			if (receipt.Creature != creature.m_uid)
			{
				receipt.Creature = creature.m_uid;
				Array.Clear(receipt.Last, 0, receipt.Last.Length);
			}
			int index = (int)activity;
			if (stamp <= receipt.Last[index]) return;
			var key = (actor, kind, activity);
			if (!careAwards.TryGetValue(key, out var batch))
			{
				if (careAwards.Count >= 768) return;
				careAwards.Add(key, batch = new CareBatch { Due = Time.unscaledTime + 2f });
			}
			if (batch.Creatures.Count < 512) batch.Creatures.Add(creature.m_uid);
			receipt.Last[index] = stamp;
		}

		private static void TickSpecializationCare()
		{
			if (!SpecializationEnabled) { careAwards.Clear(); return; }
			float now = Time.unscaledTime;
			foreach (var pair in careAwards)
			{
				if (now < pair.Value.Due) continue;
				GrantSpecialization(pair.Key.Actor, pair.Key.Kind, pair.Key.Activity, 1f, pair.Value.Creatures.Count);
				finishedCare.Add(pair.Key);
			}
			foreach (var key in finishedCare) careAwards.Remove(key);
			finishedCare.Clear();
		}
	}
}
