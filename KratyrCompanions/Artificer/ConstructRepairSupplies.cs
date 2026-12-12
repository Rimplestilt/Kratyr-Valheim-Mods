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
			internal int Slot;
			internal ModuleKind Module;
			internal bool Changing;
			internal Inventory Source;
			internal ItemDrop.ItemData Incoming;
			internal string Fingerprint, Installed;
			internal int Position;
			internal string Label => Slot >= 0 ? ConstructModules.Name(Module) : ConstructAssembly.Label(Part);
			internal Dictionary<string, int> Costs() => Slot >= 0 ? ConstructModules.RepairCosts(Creature.Data, Slot, Player.GetPlayerID())
				: ConstructAssembly.RepairCosts(Creature.Materials, Part, Creature.Condition(Part), Player.GetPlayerID());
			internal string Materials;
			internal List<Component> Sources;
			internal float Next, Ready, Expires;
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

		internal static void Request(Player player, Construct creature, ConstructPart part, bool nearby = true, int slot = -1)
		{
			if (Pending || !creature || !creature.CanService(player) || player.NoCostCheat()) return;
			var data = creature.Data;
			if (slot >= 0 ? ConstructModules.Kind(data, slot) == ModuleKind.Empty : creature.PartMissing(part)) return;
			float ready = Time.time + ConstructOperationRules.RepairSeconds(CompanionAbilities.LocalRank(CompanionAbility.Repair));
			var job = new Job { Player = player, Creature = creature, Part = part, Materials = creature.Materials.Code, Ready = ready, Expires = ready + 4f, Slot = slot, Module = slot >= 0 ? ConstructModules.Kind(data, slot) : ModuleKind.Empty };
			var costs = job.Costs();
			if (costs.Count == 0) return;
			creature.LogService("requested repair of " + job.Label);
			if (!nearby)
			{
				if (!ConstructAssembly.CanAfford(player.GetInventory(), costs)) { Plugin.Notify("You need the listed materials."); return; }
				pending = job;
				Plugin.Notify("Repairing " + job.Label);
				return;
			}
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
			job.Sources = sources;
			pending = job;
			Plugin.Notify("Repairing " + job.Label);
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

		internal const float SwapSeconds = 5f;
		internal static void StartChange(Player player, Construct creature, ConstructPart part, int slot, ItemDrop.ItemData item)
		{
			if (Pending || !creature || !creature.CanService(player) || player.NoCostCheat()) return;
			var source = Source(player,item);
			if (item != null && source == null || slot < 0 && !creature.Replacement(source,part,item,out _)) return;
			var data = creature.Data;
			if (slot >= 0 && ConstructModules.CargoBlock(data,slot,item) is string blocked) { Plugin.Notify(blocked); return; }
			pending = new Job {
				Changing = true, Player = player, Creature = creature, Part = part, Slot = slot,
				Materials = creature.Materials.Code, Ready = Time.time + SwapSeconds,
				Source = source, Position = item == null ? -1 : ConstructStorage.Slot(source,item), Incoming = item, Fingerprint = GolemComponentSnapshot.Capture(item),
				Module = slot < 0 ? ModuleKind.Empty : ConstructModules.Kind(data,slot),
				Installed = data.GetString(slot < 0 ? GolemComponentSnapshot.Key(part) : GolemComponentSnapshot.Module(slot))
			};
			Plugin.Notify("Changing " + ChangeLabel(pending) + " · 5s");
		}

		internal static bool Exchange(Player player, ItemDrop.ItemData incoming, ItemDrop.ItemData outgoing)
		{
			var source = Source(player,incoming);
			if (source == null) return false;
			var items = source.GetAllItems();
			int index = items.IndexOf(incoming);
			if (index < 0) return false;
			if (outgoing == null) items.RemoveAt(index);
			else
			{
				outgoing.m_gridPos = incoming.m_gridPos;
				items[index] = outgoing;
			}
			ConstructStorage.Changed(source,true,false);
			return true;
		}

		internal static Inventory Source(Player player, ItemDrop.ItemData item)
		{
			if (item == null || item.m_stack != 1 || item.m_equipped) return null;
			var pack = player.GetInventory();
			if (pack.ContainsItem(item)) return pack;
			return PersonalGolemStorage.Bag?.ContainsItem(item) == true ? PersonalGolemStorage.Bag : null;
		}

		private static string ChangeLabel(Job job) => job.Slot < 0 ? job.Label : "module " + (job.Slot+1);
		internal static bool Changing(Construct creature) => pending?.Changing == true && pending.Creature == creature;
		internal static void CancelChange(Construct creature)
		{
			if (Changing(creature)) Reset();
		}

		private static void FinishChange(Job job)
		{
			var data = job.Creature.Data;
			var snapshot = job.Slot < 0 ? GolemComponentSnapshot.Key(job.Part) : GolemComponentSnapshot.Module(job.Slot);
			if (job.Incoming != null && ConstructStorage.At(job.Source,job.Position) != job.Incoming
				|| job.Materials != job.Creature.Materials.Code || job.Installed != data.GetString(snapshot)
				|| job.Slot >= 0 && (job.Slot >= ConstructPockets.Available(data) || ConstructModules.Kind(data,job.Slot) != job.Module)
				|| Source(job.Player,job.Incoming) != job.Source || GolemComponentSnapshot.Capture(job.Incoming) != job.Fingerprint)
			{
				Plugin.Notify("Swap interrupted. The selected components changed.");
				return;
			}
			string result = job.Slot < 0 ? job.Creature.ReplacePart(job.Player,job.Part,job.Incoming)
				: job.Incoming == null ? ConstructModules.Remove(job.Player,job.Creature,job.Slot)
				: ConstructModules.Install(job.Player,job.Creature,job.Slot,job.Incoming);
			job.Creature.LogService(result);
			Plugin.Notify(result);
		}

		internal static void Interrupt(Character damaged)
		{
			if (pending == null || damaged != pending.Player && (!pending.Creature || damaged != pending.Creature.Body)) return;
			bool swap = pending.Changing;
			Reset();
			Plugin.Notify(swap ? "Swap interrupted by damage." : "Repair interrupted by damage.");
		}

		internal static string Progress(Construct creature) => pending != null && pending.Creature == creature
			? (pending.Changing ? "Changing " + ChangeLabel(pending) : "Repairing " + pending.Label) + $"  {Mathf.Max(0f, pending.Ready - Time.time):0.0}s" : null;

		internal static void Tick()
		{
			if (!Pending || Time.unscaledTime < pending.Next) return;
			var job = pending;
			if (!job.Player || job.Player.IsDead() || job.Player.IsTeleporting() || !job.Creature || job.Player.NoCostCheat()) { Reset(); return; }
			if (!job.Creature.CanService(job.Player) || !job.Creature.Body || job.Creature.Body.IsDead())
			{
				Reset();
				Plugin.Notify("Service interrupted. Control or access was lost.");
				return;
			}
			if (job.Changing && (job.Player != Player.m_localPlayer || PlayerResurrection.Downed(job.Player)
				|| job.Player.IsStaggering() || job.Creature.Body.IsStaggering()))
			{
				Reset();
				Plugin.Notify("Swap interrupted.");
				return;
			}
			if (Time.time < job.Ready) return;
			if (job.Changing) { Reset(); FinishChange(job); return; }
			job.Next = Time.unscaledTime + 0.25f;
			if (job.Slot >= 0 ? ConstructModules.Kind(job.Creature.Data, job.Slot) != job.Module : job.Creature.PartMissing(job.Part) || job.Creature.Materials.Code != job.Materials)
			{
				Reset();
				Plugin.Notify("Repair interrupted by a component change.");
				return;
			}
			var costs = job.Costs();
			if (job.Sources != null && Time.time < job.Expires && !Quote(job.Player, job.Creature, costs, job.Sources, ownedOnly: true, out _)) return;
			Reset();
			string result = job.Creature.RepairPart(job.Player, job.Part, job.Sources, job.Slot);
			job.Creature.LogService(result);
			Plugin.Notify(result);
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

		internal static bool Pay(Player player, Construct creature, Dictionary<string, int> costs, IReadOnlyList<Component> sources, bool save)
		{
			if (!Quote(player, creature, costs, sources, ownedOnly: true, out var payments)) return false;
			if (save) return true;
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
