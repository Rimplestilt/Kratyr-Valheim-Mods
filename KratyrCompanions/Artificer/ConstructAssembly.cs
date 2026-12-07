using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructAssembly
	{
		private const string PartKey = "KC_Construct.PartMaterials";
		private const string NewCoreKey = "KC_Construct.CurrentCoreRecipe";
		private const string CoreVersionKey = "KC_Construct.CoreRecipeVersion", PlatingKey = "KC_Construct.Plating";
		private const string ResinJointsKey = "KC_Construct.ResinJoints", ConditionKey = "KC_Construct.PartCondition";
		private const string KitConditionKey = "KC_Construct.KitCondition";
		private const string ChassisTypeKey = "KC_Construct.ChassisType";
		private const string LegacyPartKey = "KC_Construct.LegacyPart";
		private const string LegacyExtraWoodKey = "KC_Construct.LegacyExtraWood";
		internal static readonly ConstructPart[] Parts = { ConstructPart.Chassis, ConstructPart.Core, ConstructPart.Joints };
		internal static string Prefab(ConstructPart part) => part == ConstructPart.Chassis ? WoodGreydwarf.Frame : part == ConstructPart.Core ? WoodGreydwarf.Core : WoodGreydwarf.Joints;
		internal static string Label(ConstructPart part) => part == ConstructPart.Chassis ? "Chassis" : part == ConstructPart.Core ? "Animation Core" : "Joints";
		internal static (string Prefab, int Count)[] Recipe(ConstructPart part) => part switch
		{
			ConstructPart.Core => CoreRecipe, ConstructPart.Joints => JointRecipe, _ => Array.Empty<(string, int)>()
		};
		private static readonly (string Prefab, int Count)[] JointRecipe = { ("Resin", ConstructMaterials.JointResin) };
		private static readonly (string Prefab, int Count)[] CoreRecipe = { ("SurtlingCore", 1), ("AncientSeed", 1), ("Resin", 5), ("Tin", 3) };
		private static readonly (string Prefab, int Count)[] LegacyCoreRecipe = { ("SurtlingCore", 1), ("AncientSeed", 1), ("Resin", 3), ("Tin", 1) };
		private static readonly (string Prefab, int Count)[] PrototypeCoreRecipe = { ("Resin", 3), ("Stone", 2), ("GreydwarfEye", 1) };

		internal static int CoreRecipeVersion(ItemDrop.ItemData item) => item.m_customData.TryGetValue(CoreVersionKey, out string version)
			&& int.TryParse(version, out int number) && (uint)number <= AnimationCoreMaterials.RecipeVersion ? number : item.m_customData.ContainsKey(NewCoreKey) ? 2
			: item.m_customData.ContainsKey(PartKey) ? 1 : 0;
		internal static ConstructChassis FrameShape(ItemDrop.ItemData item) => item == null || !item.m_customData.TryGetValue(ChassisTypeKey, out string id)
			? ConstructChassis.Greydwarf : int.TryParse(id, out int value) ? ConstructChassis.Find(value) : null;
		internal static int FrameUnits(ItemDrop.ItemData item) => item?.m_customData.ContainsKey(ChassisTypeKey) == true
			? FrameShape(item)?.Materials ?? 0 : ConstructMaterials.ChassisUnits;
		internal static string Plating(ItemDrop.ItemData item) => item != null && item.m_customData.TryGetValue(PlatingKey, out string value)
			&& value.Length == FrameShape(item)?.Plates && ConstructMaterials.OnlyGroup(value, ConstructMaterialGroup.Metal) ? value : "";
		internal static bool ImageKnown(Player player, ConstructChassis shape)
		{
			if (!player || !ConstructContent.Registered(shape)) return false;
			var trophy = ObjectDB.instance?.GetItemPrefab(shape.Trophy)?.GetComponent<ItemDrop>();
			return trophy && player.IsMaterialKnown(trophy.m_itemData.m_shared.m_name);
		}
		internal static bool ResinJoints(ItemDrop.ItemData item) => item?.m_customData.ContainsKey(ResinJointsKey) == true;
		internal static float PartCondition(ItemDrop.ItemData item) => item.m_customData.TryGetValue(ConditionKey, out string condition)
			&& int.TryParse(condition, out int hundredths) ? Mathf.Clamp(hundredths / 100f, 0f, 100f) : 100f;

		internal static Vector3 KitCondition(ItemDrop.ItemData item)
		{
			if (!item.m_customData.TryGetValue(KitConditionKey, out string text)) return Vector3.one * 100f;
			var parts = text.Split(',');
			if (parts.Length != Parts.Length) return Vector3.one * 100f;
			var result = Vector3.one * 100f;
			for (int i = 0; i < parts.Length; i++)
				if (int.TryParse(parts[i], out int value)) result[i] = Mathf.Clamp(value, 1, 10000) / 100f;
			return result;
		}

		internal static bool FinishedPart(ItemDrop.ItemData item, ConstructPart part)
			=> TryPart(item, part, out var fitted) && IsFullFit(item, part, fitted) && PartCondition(item) > 0f;

		private static bool IsFullFit(ItemDrop.ItemData item, ConstructPart part, string fitted)
			=> fitted.Length == ConstructMaterials.Units(part, FrameUnits(item))
				|| part == ConstructPart.Chassis && FrameUnits(item) == ConstructMaterials.ChassisUnits
					&& fitted.Length == 8 && LegacyPartFlags(item, part) != 0;

		internal static int LegacyPartFlags(ItemDrop.ItemData item, ConstructPart part)
		{
			if (item == null || (!item.m_customData.ContainsKey(LegacyPartKey) && LegacyExtraWood(item) == 0)) return 0;
			return (1 << (int)part) | (part == ConstructPart.Joints && LegacyExtraWood(item) == 0 ? 8 : 0);
		}
		private static int LegacyExtraWood(ItemDrop.ItemData item) => item.m_customData.TryGetValue(LegacyExtraWoodKey, out string text)
			&& int.TryParse(text, out int extra) ? Mathf.Clamp(extra, 0, 4) : 0;

		internal static bool TryKit(ItemDrop.ItemData kit, out ConstructMaterials materials)
		{
			materials = default;
			if (!Deployment.IsItem(kit, WoodGreydwarf.Kit) || kit.m_stack != 1) return false;
			return !kit.m_customData.TryGetValue(ConstructMaterials.SavedKey, out string value)
				|| ConstructMaterials.TryDecode(value, out materials);
		}

		internal static bool TryPart(ItemDrop.ItemData item, ConstructPart part, out string fitted)
		{
			fitted = null;
			if (!Deployment.IsItem(item, Prefab(part)) || item.m_stack <= 0) return false;
			if (!item.m_customData.TryGetValue(PartKey, out fitted))
			{
				// An Animation Core crafted before the workbench was redesigned keeps its original Wood stats.
				fitted = part == ConstructPart.Core ? "0000" : null;
			}
			return part == ConstructPart.Core && CoreRecipeVersion(item) == AnimationCoreMaterials.RecipeVersion
				? AnimationCoreMaterials.Valid(fitted)
				: (part != ConstructPart.Chassis || FrameShape(item) != null) && ConstructMaterials.ValidPart(part, fitted, FrameUnits(item));
		}

		internal static ConstructPart? PartType(ItemDrop.ItemData item)
		{
			foreach (var part in Parts)
				if (TryPart(item, part, out _)) return part;
			return null;
		}

		internal static int CountMaterial(Inventory pack, string prefab)
		{
			int count = 0;
			foreach (var item in pack.GetAllItems()) if (Deployment.IsItem(item, prefab)) count += item.m_stack;
			return count;
		}

		internal readonly struct PartInput
		{
			internal readonly ItemDrop.ItemData Item;
			internal readonly string Additions, Plates;
			private readonly ConstructChassis planShape;
			internal ConstructChassis Shape => Item == null ? planShape ?? ConstructChassis.Greydwarf : FrameShape(Item);
			internal int RawUnits => Item == null ? Shape.Materials : FrameUnits(Item);

			internal PartInput(ItemDrop.ItemData item, string additions, string plates = "", ConstructChassis shape = null)
			{
				Item = item;
				Additions = additions;
				Plates = plates;
				planShape = shape;
			}
		}

		internal static bool QuotePart(Inventory pack, ConstructPart part, PartInput input, Dictionary<string, int> costs, out string complete)
		{
			complete = null;
			if (part == ConstructPart.Core && input.Item == null)
			{
				if (!AnimationCoreMaterials.Valid(input.Additions)) return false;
				complete = input.Additions;
				foreach (var (prefab, count) in AnimationCoreMaterials.Costs(complete)) AddCost(prefab, count);
				return true;
			}
			string fitted = "";
			if (input.Item != null && input.Additions?.Length == 0 && string.IsNullOrEmpty(input.Plates))
			{
				if (!pack.ContainsItem(input.Item) || !FinishedPart(input.Item, part)) return false;
				return TryPart(input.Item, part, out complete);
			}
			if (input.Item != null && (!pack.ContainsItem(input.Item) || !TryPart(input.Item, part, out fitted)
				|| PartCondition(input.Item) < 100f || input.Plates?.Length > 0 || input.Additions?.Length > 0 && input.Item.m_stack != 1)) return false;
			if (part == ConstructPart.Core && CoreRecipeVersion(input.Item) == AnimationCoreMaterials.RecipeVersion)
			{
				if (input.Additions?.Length != 0) return false;
				complete = fitted;
			}
			else if (!ConstructMaterials.TryCompletePart(part, fitted, input.Additions, out complete, input.RawUnits)) return false;
			if (part == ConstructPart.Joints && (input.Item == null || ResinJoints(input.Item))
				&& !ConstructMaterials.OnlyGroup(complete, ConstructMaterialGroup.Hide)) return false;
			if (!string.IsNullOrEmpty(input.Plates) && (part != ConstructPart.Chassis
				|| input.Plates.Length != input.Shape.Plates || !ConstructMaterials.OnlyGroup(input.Plates, ConstructMaterialGroup.Metal))) return false;
			if (input.Item == null)
			{
				foreach (var (prefab, count) in Recipe(part)) AddCost(prefab, count);
				if (part == ConstructPart.Chassis) AddCost(input.Shape.Trophy, 1);
			}
			foreach (var (prefab, count) in ConstructMaterials.MaterialCosts(input.Additions)) AddCost(prefab, count);
			if (!string.IsNullOrEmpty(input.Plates))
				foreach (var (prefab, count) in ConstructMaterials.MaterialCosts(input.Plates)) AddCost(prefab, count);
			return true;

			void AddCost(string prefab, int count) => costs[prefab] = costs.TryGetValue(prefab, out int previous) ? previous + count : count;
		}

		internal static string CraftPart(Player player, CraftingStation station, ConstructPart part, PartInput input, out ItemDrop.ItemData result)
		{
			result = null;
			string blocked = ConstructWorkbench.Block(player, station);
			if (blocked != null) return blocked;
			if (part == ConstructPart.Chassis && input.Item == null && !ImageKnown(player, input.Shape)) return "Discover the required trophy Image first.";
			var pack = player.GetInventory();
			var costs = new Dictionary<string, int>();
			if (!QuotePart(pack, part, input, costs, out string complete)) return "Fill every material slot to finish this part.";
			if (!GatherCosts(pack, costs, out var spends)) return "Missing materials to finish this part.";
			var item = input.Item;
			if (item != null)
			{
				if (input.Additions.Length == 0) return "This part is already finished.";
				if (!Exchange(player, spends, null)) return "The required materials changed.";
				item.m_customData[PartKey] = complete;
			}
			else
			{
				if (!TryCreate(Prefab(part), PartKey, complete, out item)) return "This part recipe is unavailable.";
				if (part == ConstructPart.Core) item.m_customData[CoreVersionKey] = AnimationCoreMaterials.RecipeVersion.ToString();
				if (part == ConstructPart.Chassis) item.m_customData[ChassisTypeKey] = input.Shape.Id.ToString();
				if (part == ConstructPart.Joints) item.m_customData[ResinJointsKey] = "1";
				if (!string.IsNullOrEmpty(input.Plates)) item.m_customData[PlatingKey] = input.Plates;
				if (!Exchange(player, spends, item)) return "Could not fit this part in your inventory.";
			}
			result = item;
			return null;
		}

		internal static Dictionary<string, int> RepairCosts(ConstructMaterials materials, ConstructPart part, float condition)
		{
			var costs = new Dictionary<string, int>(StringComparer.Ordinal);
			AddPartCosts(costs, part, materials.Part(part), materials.CoreRecipeVersion, materials.Plating, materials.ResinJoints,
				materials.LegacyRepairWood(part));
			return ScaleRepair(costs, condition);
		}

		private static void AddPartCosts(Dictionary<string, int> costs, ConstructPart part, string fitted, int coreVersion, string plating,
			bool resinJoints, int extraWood)
		{
			if (part == ConstructPart.Core && coreVersion == AnimationCoreMaterials.RecipeVersion)
			{
				foreach (var (prefab, count) in AnimationCoreMaterials.Costs(fitted)) Add(prefab, count);
				return;
			}
			if (part != ConstructPart.Core || coreVersion != 0)
				foreach (var (prefab, count) in ConstructMaterials.MaterialCosts(fitted)) Add(prefab, count);
			if (part == ConstructPart.Core)
				foreach (var (prefab, count) in coreVersion switch { 0 => PrototypeCoreRecipe, 1 => LegacyCoreRecipe, _ => CoreRecipe }) Add(prefab, count);
			else if (part == ConstructPart.Chassis)
				foreach (var (prefab, count) in ConstructMaterials.MaterialCosts(plating)) Add(prefab, count);
			else if (resinJoints) Add("Resin", ConstructMaterials.JointResin);
			if (extraWood > 0) Add("Wood", extraWood);
			void Add(string prefab, int count) => costs[prefab] = costs.TryGetValue(prefab, out int old) ? old + count : count;
		}

		internal static Dictionary<string, int> InventoryPartCosts(ItemDrop.ItemData item, ConstructPart part, string fitted, bool salvage)
		{
			var costs = new Dictionary<string, int>(StringComparer.Ordinal);
			AddPartCosts(costs, part, fitted, CoreRecipeVersion(item), Plating(item), ResinJoints(item), LegacyExtraWood(item));
			if (salvage && part == ConstructPart.Chassis && item.m_customData.ContainsKey(ChassisTypeKey) && FrameShape(item) is ConstructChassis shape)
				costs[shape.Trophy] = 1;
			float condition = PartCondition(item);
			return salvage ? ConstructMaterials.Salvage(costs, condition) : ScaleRepair(costs, condition);
		}

		private static Dictionary<string, int> ScaleRepair(Dictionary<string, int> costs, float condition)
		{
			if (condition >= 100f) { costs.Clear(); return costs; }
			foreach (string key in new List<string>(costs.Keys))
				costs[key] = ConstructMaterials.RepairUnits(costs[key], condition);
			return costs;
		}

		internal static bool CreateRemovedPart(ConstructMaterials materials, ConstructPart part, float condition, out ItemDrop.ItemData item)
		{
			if (!TryCreate(Prefab(part), PartKey, materials.Part(part), out item)) return false;
			if (part == ConstructPart.Core) item.m_customData[CoreVersionKey] = materials.CoreRecipeVersion.ToString();
			if (part == ConstructPart.Chassis && materials.UsesImage) item.m_customData[ChassisTypeKey] = materials.Chassis.Id.ToString();
			if (part == ConstructPart.Chassis && materials.Plating.Length > 0) item.m_customData[PlatingKey] = materials.Plating;
			if (part == ConstructPart.Joints && materials.ResinJoints) item.m_customData[ResinJointsKey] = "1";
			if (materials.LegacyPart(part)) item.m_customData[LegacyPartKey] = "1";
			int extraWood = materials.LegacyRepairWood(part);
			if (extraWood > 0) item.m_customData[LegacyExtraWoodKey] = extraWood.ToString();
			if (condition < 100f) item.m_customData[ConditionKey] = Mathf.RoundToInt(condition * 100f).ToString();
			return true;
		}

		internal static string Disassemble(Player player, CraftingStation station, ItemDrop.ItemData kit)
		{
			string blocked = ConstructWorkbench.Block(player, station);
			if (blocked != null) return blocked;
			var pack = player.GetInventory();
			if (!pack.ContainsItem(kit) || !TryKit(kit, out var materials)) return "Select a Construct Kit from your inventory.";
			int tier = ConstructPockets.KitTier(kit);
			var parts = new ItemDrop.ItemData[Parts.Length + (tier > 0 ? 1 : 0)];
			var condition = KitCondition(kit);
			foreach (var part in Parts)
				if (!CreateRemovedPart(materials, part, condition[(int)part], out parts[(int)part]))
					return "A component is unavailable. Your kit is still in your inventory.";
			if (tier > 0 && !ConstructPockets.Create(tier, out parts[Parts.Length]))
				return "The Storage Module is unavailable. Your kit is still in your inventory.";
			if (!UnpackKit(pack, kit, parts, ConstructStorage.FindEmptySlot)) return $"The kit needs {parts.Length - 1} free inventory slots.";
			ConstructStorage.Changed(pack, true, false);
			return "Kit disassembled. Parts returned to your inventory.";
		}

		internal static bool UnpackKit(Inventory pack, ItemDrop.ItemData kit, ItemDrop.ItemData[] parts,
			Func<Inventory, bool, Vector2i> findEmptySlot)
		{
			var items = pack.GetAllItems();
			int kitIndex = items.IndexOf(kit);
			if (kitIndex < 0 || pack.GetEmptySlots() < parts.Length - 1) return false;
			int originalCount = items.Count;
			bool committed = false;
			try
			{
				// Reserve native inventory slots before consuming the kit. Notify inventory observers once, after the exchange.
				for (int i = 1; i < parts.Length; i++)
				{
					var slot = findEmptySlot(pack, false);
					if (slot.x < 0) return false;
					parts[i].m_gridPos = slot;
					parts[i].m_cheated |= kit.m_cheated;
					items.Add(parts[i]);
				}
				parts[0].m_gridPos = kit.m_gridPos;
				parts[0].m_cheated |= kit.m_cheated;
				items[kitIndex] = parts[0];
				committed = true;
			}
			finally
			{
				if (!committed) items.RemoveRange(originalCount, items.Count - originalCount);
			}
			return true;
		}

		internal static string ServiceInventoryPart(Player player, CraftingStation station, ItemDrop.ItemData item, ConstructPart part, bool salvage)
		{
			string blocked = ConstructWorkbench.Block(player, station);
			if (blocked != null) return blocked;
			var pack = player.GetInventory();
			if (item == null || !pack.ContainsItem(item) || item.m_stack != 1 || !TryPart(item, part, out string fitted))
				return "Select one component from your inventory.";
			var costs = InventoryPartCosts(item, part, fitted, salvage);
			if (!salvage)
			{
				if (costs.Count == 0) return "This part is already at full condition.";
				if (!Pay(player, costs.Select(cost => (cost.Key, cost.Value)))) return "You need the listed materials.";
				item.m_customData.Remove(ConditionKey);
				return "Component repaired.";
			}
			var returns = new List<ItemDrop.ItemData>(costs.Count);
			foreach (var cost in costs)
			{
				var prefab = ObjectDB.instance?.GetItemPrefab(cost.Key);
				var drop = prefab ? prefab.GetComponent<ItemDrop>() : null;
				if (!drop) return "One of the salvage materials is unavailable.";
				var stack = drop.m_itemData.Clone();
				stack.m_dropPrefab = prefab;
				stack.m_stack = cost.Value;
				returns.Add(stack);
			}
			if (!pack.RemoveItem(item, 1)) return "The component is no longer in your inventory.";
			foreach (var stack in returns)
				if (!pack.AddItem(stack)) ItemDrop.DropItem(stack, stack.m_stack, player.transform.position + Vector3.up, Quaternion.identity);
			return returns.Count == 0 ? "Component scrapped. No usable material recovered." : "Component scrapped.";
		}

		internal static bool Pay(Player player, IEnumerable<(string Prefab, int Count)> costs, ItemDrop.ItemData result = null)
		{
			var pack = player.GetInventory();
			var inputs = new List<Spend>();
			foreach (var (prefab, count) in costs)
				if (!Gather(pack, inputs, prefab, count)) return false;
			return Exchange(player, inputs, result);
		}

		internal static bool QuoteAssembly(Inventory pack, PartInput[] parts, Dictionary<string, int> costs, out ConstructMaterials materials)
		{
			materials = default;
			var core = parts[(int)ConstructPart.Core].Item;
			var chassis = parts[(int)ConstructPart.Chassis];
			var joints = parts[(int)ConstructPart.Joints];
			return QuotePart(pack, ConstructPart.Chassis, parts[(int)ConstructPart.Chassis], costs, out string frame)
				&& QuotePart(pack, ConstructPart.Core, parts[(int)ConstructPart.Core], costs, out string power)
				&& QuotePart(pack, ConstructPart.Joints, parts[(int)ConstructPart.Joints], costs, out string limbs)
				&& ConstructMaterials.TryAssemble(frame, power, limbs, out materials, core == null ? AnimationCoreMaterials.RecipeVersion : CoreRecipeVersion(core),
					chassis.Item == null ? chassis.Plates ?? "" : Plating(chassis.Item), joints.Item == null || ResinJoints(joints.Item),
					LegacyPartFlags(chassis.Item, ConstructPart.Chassis) | LegacyPartFlags(core, ConstructPart.Core) | LegacyPartFlags(joints.Item, ConstructPart.Joints),
					chassis.Shape, chassis.RawUnits);
		}

		internal static bool CanAfford(Inventory pack, Dictionary<string, int> costs)
		{
			foreach (var cost in costs)
				if (CountMaterial(pack, cost.Key) < cost.Value) return false;
			return true;
		}

		internal static string Assemble(Player player, CraftingStation station, PartInput[] parts, ItemDrop.ItemData storage = null)
		{
			string blocked = ConstructWorkbench.Block(player, station);
			if (blocked != null) return blocked;
			var chassis = parts[(int)ConstructPart.Chassis];
			if (chassis.Item == null && !ImageKnown(player, chassis.Shape)) return "Discover the required trophy Image first.";
			return CommitKit(player, parts, storage);
		}

		internal static string Tinker(Player player, PartInput[] parts, ItemDrop.ItemData storage = null)
		{
			string blocked = ConstructFeature.ConstructionBlock(player);
			if (blocked != null) return blocked;
			if (!CompanionNetwork.CanUseAbilities || CompanionAbilities.LocalRank(CompanionAbility.Tinker) == 0) return "Tinker is unavailable.";
			foreach (var part in Parts)
				if (!FinishedPart(parts[(int)part].Item, part)) return "Tinker requires three finished components.";
			return CommitKit(player, parts, storage);
		}

		private static string CommitKit(Player player, PartInput[] parts, ItemDrop.ItemData storage)
		{
			var pack = player.GetInventory();
			var costs = new Dictionary<string, int>();
			if (!QuoteAssembly(pack, parts, costs, out var materials)) return "Choose a complete plan or finished part for all three slots.";
			if (!ConstructContent.Registered(materials.Chassis)) return "This chassis is unavailable.";
			if (!GatherCosts(pack, costs, out var inputs)) return "Missing assembly materials.";
			if (!TryCreate(WoodGreydwarf.Kit, ConstructMaterials.SavedKey, materials.Code, out var result)) return "The construct kit is unavailable.";
			if (storage != null)
			{
				int tier = ConstructPockets.ItemTier(storage);
				if (tier == 0 || !pack.ContainsItem(storage)) return "The selected Storage Module is unavailable.";
				ConstructPockets.SetKitTier(result, tier);
				inputs.Add(new Spend(storage, 1));
			}
			var condition = parts.Select(part => part.Item == null ? 10000 : Mathf.Clamp(Mathf.FloorToInt(PartCondition(part.Item) * 100f + 0.01f), 1, 10000)).ToArray();
			if (Array.Exists(condition, value => value < 10000)) result.m_customData[KitConditionKey] = string.Join(",", condition);
			foreach (var part in parts)
				if (part.Item != null) inputs.Add(new Spend(part.Item, 1));
			return Exchange(player, inputs, result) ? null : "Could not fit the kit in your inventory.";
		}

		private static bool GatherCosts(Inventory pack, Dictionary<string, int> costs, out List<Spend> spends)
		{
			spends = new List<Spend>();
			foreach (var cost in costs)
				if (!Gather(pack, spends, cost.Key, cost.Value)) return false;
			return true;
		}

		private readonly struct Spend
		{
			internal readonly ItemDrop.ItemData Stack;
			internal readonly int Count;
			internal Spend(ItemDrop.ItemData stack, int count) { Stack = stack; Count = count; }
		}

		private static bool Gather(Inventory pack, List<Spend> inputs, string prefab, int count)
		{
			foreach (var stack in pack.GetAllItems())
			{
				if (stack.m_stack <= 0 || !Deployment.IsItem(stack, prefab)) continue;
				int taken = Math.Min(count, stack.m_stack);
				inputs.Add(new Spend(stack, taken));
				count -= taken;
				if (count == 0) return true;
			}
			return false;
		}

		internal static bool TryCreate(string prefab, string key, string value, out ItemDrop.ItemData item)
		{
			var drop = ObjectDB.instance?.GetItemPrefab(prefab)?.GetComponent<ItemDrop>();
			item = drop ? drop.m_itemData.Clone() : null;
			if (item == null) return false;
			item.m_dropPrefab = drop.gameObject;
			item.m_stack = 1;
			item.m_customData = new Dictionary<string, string>(item.m_customData) { [key] = value };
			return true;
		}

		private static bool Exchange(Player player, List<Spend> inputs, ItemDrop.ItemData result)
		{
			var pack = player.GetInventory();
			var refund = new List<ItemDrop.ItemData>(inputs.Count);
			bool committed = false;
			try
			{
				foreach (var input in inputs)
				{
					var copy = input.Stack.Clone();
					copy.m_stack = input.Count;
					if (!pack.ContainsItem(input.Stack) || input.Stack.m_stack < input.Count || !pack.RemoveItem(input.Stack, input.Count)) return false;
					refund.Add(copy);
				}
				committed = result == null || pack.AddItem(result);
				return committed;
			}
			finally
			{
				if (!committed)
					foreach (var item in refund)
						if (!pack.AddItem(item)) ItemDrop.DropItem(item, item.m_stack, player.transform.position + Vector3.up, Quaternion.identity);
			}
		}
	}
}
