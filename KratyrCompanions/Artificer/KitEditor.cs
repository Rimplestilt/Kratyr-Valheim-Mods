using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Item = ItemDrop.ItemData;

namespace Kratyr.Companions
{
	internal static partial class ConstructWorkbench
	{
		// The shared bench view is a copy. Resolve its slots again under the write grant.
		private sealed class KitSelection
		{
			internal readonly Inventory Source;
			internal readonly Item Item;
			internal readonly bool Shared;
			private readonly int slot;
			private readonly string fingerprint;

			internal KitSelection(Inventory source, Item item)
			{
				Source = source;
				Item = item;
				Shared = source == ConstructStorage.Contents;
				slot = ConstructStorage.Slot(source,item);
				fingerprint = GolemComponentSnapshot.Capture(item);
			}

			internal Item Resolve(Inventory pack, Inventory storage, out Inventory source)
			{
				source = Shared ? storage : Source;
				if (SourceOf(pack,Item) != Source) return null;
				var live = ConstructStorage.At(source,slot);
				return live != null && live.m_stack == 1 && (Shared || live == Item)
					&& GolemComponentSnapshot.Capture(live) == fingerprint ? live : null;
			}
		}

		private sealed class KitDraft
		{
			internal readonly KitSelection Kit;
			internal readonly KitSelection[] Inputs;
			internal readonly bool[] Repairs;
			internal readonly Dictionary<string,int> Bill = new();
			internal readonly Dictionary<string,int>[] Costs;
			internal readonly Item[] Parts, Returns;
			internal readonly Item Preview;
			internal readonly int Capacity;
			internal readonly string Error, Summary;
			internal bool Edited => Inputs.Any(x => x != null) || Repairs.Any(x => x);
			internal bool Contains(Item item)
			{
				foreach (var input in Inputs) if (input?.Item == item) return true;
				return false;
			}

			internal KitDraft(KitSelection kit, KitDraft previous = null, int index = -1, KitSelection replacement = null, bool repair = false)
			{
				Kit = kit;
				int size = 3 + ConstructPockets.ModuleSlots;
				Inputs = previous?.Inputs.ToArray() ?? new KitSelection[size];
				Repairs = previous?.Repairs.ToArray() ?? new bool[size];
				Parts = new Item[size];
				Returns = new Item[size];
				Costs = new Dictionary<string,int>[size];
				if (index >= 0)
				{
					Inputs[index] = replacement;
					Repairs[index] = repair;
				}
				Preview = kit.Item.Clone();
				Preview.m_customData = new Dictionary<string,string>(kit.Item.m_customData);
				for (int i = 0; i < size; ++i)
				{
					if (Inputs[i] == null) continue;
					Error = ConstructAssembly.PreviewRefit(Preview, Inputs[i].Item,
						i < 3 ? (ConstructPart?)i : null, i-3, out Returns[i]);
					if (Error != null) return;
				}
				if (!ConstructAssembly.TryKit(Preview,out var materials)) { Error = "Invalid kit."; return; }
				int missing = ConstructAssembly.KitMissing(Preview);
				Capacity = (missing & 1) == 0 ? ConstructPockets.Total(Preview,materials.Chassis,true) : 0;
				var condition = ConstructAssembly.KitCondition(Preview);
				long actor = Player.m_localPlayer.GetPlayerID();
				foreach (var part in ConstructAssembly.Parts)
				{
					int i = (int)part;
					if ((missing & (1 << i)) != 0) continue;
					if (!ConstructAssembly.CreateRemovedPart(materials,part,condition[i],out Parts[i]))
					{ Error = "Unable to read the installed " + ConstructAssembly.Label(part); return; }
					GolemAugments.Write(Parts[i],GolemAugments.Read(Preview,GolemAugments.KeyFor(part)));
					AugmentIntegrity.Write(Parts[i],AugmentIntegrity.Read(Preview,AugmentIntegrity.PartKey(part)));
					if (part == ConstructPart.Chassis)
						Parts[i].m_customData[ConstructPockets.FormSlots] = ConstructPockets.Purchased(Preview,materials.Chassis).ToString();
					if (Preview.m_customData.TryGetValue(GolemComponentSnapshot.Key(part),out var raw))
						GolemComponentSnapshot.Restore(raw,ref Parts[i]);
					Costs[i] = ConstructAssembly.RepairCosts(materials,part,condition[i],actor);
				}
				for (int i = 0; i < Capacity; ++i)
				{
					if (ConstructModules.KitKind(Preview,i) == ModuleKind.Empty) continue;
					if (!ConstructModules.Unpack(Preview,out Parts[3+i],i)) { Error = "Unable to read the installed module."; return; }
					Costs[3+i] = ConstructModules.RepairCosts(Parts[3+i],actor);
				}
				for (int i = 0; i < size; ++i)
				{
					if (!Repairs[i]) continue;
					if (Costs[i] == null || Costs[i].Count == 0) { Error = "Repair selection changed."; return; }
					foreach (var cost in Costs[i])
					{
						Bill.TryGetValue(cost.Key,out int total);
						Bill[cost.Key] = total + cost.Value;
					}
					ConstructAssembly.RestoreKitCondition(Preview,i,Parts[i]);
				}
				Summary = KitStats.Compare(kit.Item,Preview);
			}

			internal int ModuleSlot(Item item)
			{
				var kind = ConstructModules.ItemKind(item);
				int empty = -1;
				for (int i = 0; i < Capacity; ++i)
				{
					if (Parts[3+i] == null && empty < 0) empty = i;
					if (ConstructModules.KitKind(Preview,i) == kind && ModuleDefinition.All.TryGetValue(kind,out var def) && def.Unique) return i;
				}
				if (empty >= 0) return empty;
				for (int i = 0; i < Capacity; ++i)
					if (ConstructModules.KitKind(Preview,i) == kind) return i;
				for (int i = 0; i < Capacity; ++i)
					if (Inputs[3+i] == null) return i;
				return Capacity > 0 ? 0 : -1;
			}

			internal void Confirm()
			{
				if (draft != this || page != Page.Repair) return;
				status = Kit.Shared || Inputs.Any(x => x?.Shared == true) ? ConstructStorage.QueueWrite(Commit) : Commit(null);
			}

			private string Commit(Inventory storage)
			{
				const string changed = "Selection changed. Reopen the kit and try again.";
				var player = Player.m_localPlayer;
				if (draft != this || page != Page.Repair || Block(player,bench) != null) return changed;
				var pack = player.GetInventory();
				var kit = Kit.Resolve(pack,storage,out var original);
				if (kit == null) return changed;
				var sources = new Inventory[Inputs.Length];
				var incoming = new Item[Inputs.Length];
				var touched = new HashSet<Inventory> { original };
				for (int i = 0; i < Inputs.Length; ++i)
				{
					if (Inputs[i] == null) continue;
					var live = Inputs[i].Resolve(pack,storage,out var source);
					if (live == null) return changed;
					sources[i] = source;
					incoming[i] = live;
					touched.Add(source);
				}
				if (!ExchangeKit(kit,Preview,sources,incoming,Returns,() => ConstructAssembly.PayKitRepairs(player,Bill)))
					return "Parts or repair materials unavailable. Check storage.";
				ConstructAssembly.RecordAssembly(player,Preview,incoming);
				SelectService(null);
				foreach (var source in touched) ConstructStorage.Changed(source,true,false);
				return "Golem Kit updated.";
			}
		}

		// No free slots are required. Payment only consumes raw materials and
		// can reorder the pack, so look up each validated component again by reference.
		internal static bool ExchangeKit(Item kit, Item preview, Inventory[] sources, Item[] incoming, Item[] outgoing, Func<bool> pay)
		{
			var seen = new HashSet<Item> { kit };
			for (int i = 0; i < incoming.Length; ++i)
				if (incoming[i] != null && (!seen.Add(incoming[i]) || !sources[i].ContainsItem(incoming[i]))) return false;
			if (!pay()) return false;
			for (int i = 0; i < incoming.Length; ++i)
			{
				if (incoming[i] == null) continue;
				var items = sources[i].GetAllItems();
				if (outgoing[i] == null) items.Remove(incoming[i]);
				else
				{
					outgoing[i].m_gridPos = incoming[i].m_gridPos;
					items[items.IndexOf(incoming[i])] = outgoing[i];
				}
			}
			kit.m_customData = preview.m_customData;
			return true;
		}

		private static void EditKit(int index, KitSelection input, bool repair)
		{
			if (draft == null || index < 0 || index >= 3 + draft.Capacity) return;
			if (input != null && input != draft.Inputs[index] && draft.Contains(input.Item)) { status = "Already fitted."; return; }
			var next = new KitDraft(draft.Kit,draft,index,input,repair);
			if (next.Error == null) draft = next;
			status = next.Error ?? "";
		}

		private static void DrawKitEditor(Inventory pack)
		{
			var current = draft;
			if (current == null || current.Error != null) { GUILayout.Label(current?.Error ?? "Select the kit again.",label); return; }
			Divider();
			GUILayout.Label("Kit components",heading);
			GUILayout.Label("Drop a part onto its row or Ctrl-click to fit it. Confirm to exchange parts and pay for repairs.",label);
			foreach (var part in CraftTabs) Row((int)part,ConstructAssembly.Label(part));
			for (int i = 0; i < current.Capacity; ++i) Row(3+i,"Module " + (i+1));
			Divider();
			GUILayout.Label("Kit stats",heading);
			GUILayout.Label(current.Summary,label);
			if (current.Bill.Count > 0) GUILayout.Label("Total repair cost · " + CostText(pack,current.Bill,crafting:true),label);
			using (new GUILayout.HorizontalScope())
			{
				if (Button("Confirm",current.Edited && !ConstructStorage.Opening && CanCraft(pack,current.Bill)))
					QueueCraft(current.Bill,current.Confirm);
				if (Button("Cancel",true)) pending = () => { SelectService(null); personalHeld = null; status = ""; };
			}

			void Row(int index,string title)
			{
				var part = current.Parts[index];
				var costs = current.Costs[index];
				if (part != null && index >= 3) title += " · " + ConstructModules.Name(ConstructModules.ItemKind(part)) + " T" + ConstructModules.Tier(part);
				if (index == 0 && part != null) title = ConstructAssembly.FrameShape(part).Name + " Form";
				if (current.Inputs[index] != null) title += "  <color=#FFD45A>Swap</color>";
				title += " · " + (part == null ? "Empty" : ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(part)));
				using (new GUILayout.HorizontalScope())
				{
					ServiceRow(pack,part,title,index < 3 ? (ConstructPart?)index : null,index-3);
					if (current.Inputs[index] != null && Button("Undo",true,GUILayout.Width(62)))
						pending = () => EditKit(index,null,false);
					bool repair = current.Repairs[index];
					bool affordable = costs != null && costs.Count > 0 && costs.All(c =>
						MaterialCount(pack,c.Key,true) >= c.Value + (current.Bill.TryGetValue(c.Key,out int sum) ? sum : 0));
					if (ChoiceButton(repair ? "Undo repair" : "Repair",repair || affordable,repair,GUILayout.Width(102)))
						pending = () => EditKit(index,current.Inputs[index],!repair);
				}
				if (costs?.Count > 0) GUILayout.Label("Repair · " + CostText(pack,costs,crafting:true),label);
			}
		}
	}
}
