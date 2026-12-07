using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructRepairSupplies
	{
		private const string ChestRpc = "KC_ConstructRepairChest_v1";
		internal const float Range = 7f;
		internal static string MissingSupplies => $"The listed materials are not available on the ground or in accessible chests within {Range:0} m.";
		private static readonly int Layers = LayerMask.GetMask("item", "Default", "piece", "piece_nonsolid");
		private static readonly Action<ItemDrop> SaveDrop = AccessTools.MethodDelegate<Action<ItemDrop>>(
			AccessTools.DeclaredMethod(typeof(ItemDrop), "Save"));
		private static Job pending;
		internal static bool Pending => pending != null;

		private sealed class Job
		{
			internal Player Player;
			internal Construct Creature;
			internal ConstructPart Part;
			internal List<Component> Sources;
			internal float Next, Expires;
		}
		private readonly struct Payment
		{
			internal readonly Component Source;
			internal readonly ItemDrop.ItemData Item;
			internal readonly int Count;
			internal Payment(Component source, ItemDrop.ItemData item, int count) { Source = source; Item = item; Count = count; }
		}

		internal static void Register(ZRoutedRpc rpc) => rpc.Register<ZDOID, ZDOID, ZDOID>(ChestRpc, ShareChest);
		internal static void Reset() => pending = null;

		internal static void Request(Player player, Construct creature, ConstructPart part)
		{
			if (Pending || !creature || !creature.CanService(player) || player.NoCostCheat()) return;
			var data = creature.Data;
			var costs = ConstructAssembly.RepairCosts(creature.Materials, part, creature.Condition(part));
			if (costs.Count == 0 || creature.PartMissing(part)) return;
			var sources = new List<Component>();
			var seen = new HashSet<Component>();
			foreach (var collider in Physics.OverlapSphere(data.GetPosition(), Range, Layers, QueryTriggerInteraction.Ignore))
			{
				Component source = collider.GetComponentInParent<ItemDrop>();
				if (!source) source = collider.GetComponentInParent<Container>();
				if (!source || !seen.Add(source) || !Accessible(source, data, player.GetPlayerID())) continue;
				if (source is ItemDrop ground && MatchingPrefab(ground.m_itemData, costs) != null) sources.Add(ground);
				else if (source is Container chest)
				{
					ConstructStorage.Refresh(chest);
					if (chest.GetInventory()?.GetAllItems().Exists(item => MatchingPrefab(item, costs) != null) == true) sources.Add(chest);
				}
			}
			sources.Sort((first, second) =>
			{
				if ((first is ItemDrop) != (second is ItemDrop)) return first is ItemDrop ? -1 : 1;
				var point = data.GetPosition();
				return (first.transform.position - point).sqrMagnitude.CompareTo((second.transform.position - point).sqrMagnitude);
			});
			if (!Quote(player, creature, costs, sources, ownedOnly: false, out _))
			{
				Plugin.Notify(MissingSupplies);
				return;
			}
			pending = new Job { Player = player, Creature = creature, Part = part, Sources = sources, Expires = Time.unscaledTime + 4f };
			if (Quote(player, creature, costs, sources, ownedOnly: true, out _)) { Tick(); return; }
			var playerData = GameAccess.Data(player);
			foreach (var source in sources)
			{
				var sourceData = GameAccess.Data(source);
				if (sourceData == null || sourceData.IsOwner()) continue;
				if (source is ItemDrop drop) drop.RequestOwn();
				else if (sourceData.GetOwner() != 0L && playerData != null)
					ZRoutedRpc.instance.InvokeRoutedRPC(sourceData.GetOwner(), ChestRpc, data.m_uid, sourceData.m_uid, playerData.m_uid);
			}
			Plugin.Notify("Checking nearby repair supplies…");
		}

		internal static void Tick()
		{
			if (!Pending || Time.unscaledTime < pending.Next) return;
			var job = pending;
			if (!job.Creature || !job.Creature.CanService(job.Player) || job.Player.NoCostCheat()) { Reset(); return; }
			job.Next = Time.unscaledTime + 0.25f;
			var costs = ConstructAssembly.RepairCosts(job.Creature.Materials, job.Part, job.Creature.Condition(job.Part));
			if (Time.unscaledTime < job.Expires && !Quote(job.Player, job.Creature, costs, job.Sources, ownedOnly: true, out _)) return;
			Reset();
			Plugin.Notify(job.Creature.RepairPart(job.Player, job.Part, job.Sources));
		}

		private static bool Accessible(Component source, ZDO creature, long actor)
		{
			var data = source ? GameAccess.Data(source) : null;
			if (data == null || (data.GetPosition() - creature.GetPosition()).sqrMagnitude > Range * Range) return false;
			if (source is ItemDrop drop) return WardenCargo.AvailableDrop(drop) && AbilityWork.HasAccess(data.GetPosition(), actor);
			return source is Container chest && data.GetInt(ZDOVars.s_inUse, 0) == 0 && WardenCargo.CanAccessChest(chest, data, actor);
		}

		private static void ShareChest(long sender, ZDOID constructId, ZDOID chestId, ZDOID playerId)
		{
			var creature = ZDOMan.instance.GetZDO(constructId);
			var player = ZDOMan.instance.GetZDO(playerId);
			var chest = ZDOMan.instance.GetZDO(chestId);
			if (!ConstructFeature.Enabled || !Construct.Valid(creature) || creature.GetOwner() != sender
				|| player?.GetOwner() != sender || player.GetBool(ZDOVars.s_dead, false) || chest?.IsOwner() != true) return;
			long actor = GameAccess.PlayerId(player);
			var state = Construct.State(creature);
			float reach = CompanionNetwork.CommandRangeFor(Leadership.Level(player), creature, actor);
			var instance = GameAccess.Instance(chestId);
			if (state.Handler != actor || !state.CanControl(actor) || (player.GetPosition() - creature.GetPosition()).sqrMagnitude > reach * reach
				|| !instance || !instance.TryGetComponent<Container>(out var storage) || !Accessible(storage, creature, actor)) return;
			ZDOMan.instance.ForceSendZDO(sender, chestId);
			chest.SetOwner(sender);
		}

		private static string MatchingPrefab(ItemDrop.ItemData item, Dictionary<string, int> costs)
		{
			foreach (string prefab in costs.Keys)
				if (Deployment.IsItem(item, prefab)) return prefab;
			return null;
		}

		private static bool Quote(Player player, Construct creature, Dictionary<string, int> costs, IReadOnlyList<Component> sources,
			bool ownedOnly, out List<Payment> payments)
		{
			payments = new List<Payment>();
			var result = payments;
			var needed = new Dictionary<string, int>(costs);
			foreach (var source in sources)
			{
				if (!Accessible(source, creature.Data, player.GetPlayerID()) || ownedOnly && GameAccess.Data(source)?.IsOwner() != true) continue;
				if (source is ItemDrop drop)
				{
					drop.Load();
					Plan(drop.m_itemData);
				}
				else if (source is Container chest)
				{
					ConstructStorage.Refresh(chest);
					var pack = chest.GetInventory();
					if (pack != null) foreach (var item in pack.GetAllItems()) Plan(item);
				}
				if (needed.Count == 0) return true;

				void Plan(ItemDrop.ItemData item)
				{
					string prefab = MatchingPrefab(item, needed);
					if (prefab == null || item.m_stack <= 0 || item.m_equipped) return;
					int take = Math.Min(needed[prefab], item.m_stack);
					result.Add(new Payment(source, item, take));
					if (take == needed[prefab]) needed.Remove(prefab);
					else needed[prefab] -= take;
				}
			}
			return needed.Count == 0;
		}

		internal static bool Pay(Player player, Construct creature, Dictionary<string, int> costs, IReadOnlyList<Component> sources)
		{
			if (!Quote(player, creature, costs, sources, ownedOnly: true, out var payments)) return false;
			int spent = 0;
			bool committed = false;
			try
			{
				foreach (var payment in payments)
				{
					if (GameAccess.Data(payment.Source)?.IsOwner() != true || payment.Item.m_stack < payment.Count) return false;
					if (payment.Source is Container chest && !chest.GetInventory().RemoveItem(payment.Item, payment.Count)) return false;
					if (payment.Source is ItemDrop) payment.Item.m_stack -= payment.Count;
					spent++;
				}
				committed = true;
				return true;
			}
			finally
			{
				for (int index = 0; index < spent; index++)
				{
					var payment = payments[index];
					if (payment.Source is ItemDrop drop)
					{
						if (!committed) payment.Item.m_stack += payment.Count;
						if (payment.Item.m_stack == 0) GameAccess.View(drop).Destroy();
						else SaveDrop(drop);
					}
					else if (!committed && payment.Source is Container chest)
					{
						var refund = payment.Item.Clone();
						refund.m_stack = payment.Count;
						if (!chest.GetInventory().AddItem(refund))
							ItemDrop.DropItem(refund, refund.m_stack, chest.transform.position + Vector3.up, Quaternion.identity);
					}
				}
			}
		}
	}
}
