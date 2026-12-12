using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{


	internal static class ConstructModules
	{
		internal static readonly ModuleKind[] Types = Enum.GetValues(typeof(ModuleKind)).Cast<ModuleKind>().Where(k => k != ModuleKind.Empty).ToArray();
		internal const string OffKey = "KC.Module.Off", ReadyKey = "KC.Module.Ready", UsedKey = "KC.Module.Used", ShieldKey = "KC.Module.Shield";
		internal static void Toggle(Player player, Construct creature, int slot)
		{
			if (!creature || !creature.CanService(player) || (uint)slot >= ConstructPockets.Available(creature.Data)) return;
			var data = creature.Data;
			if (!ModuleDefinition.All.TryGetValue(Kind(data,slot),out var def) || !def.Toggle) return;
			data.Set(OffKey+slot,!data.GetBool(OffKey+slot));
			data.Set(ShieldKey+slot,0f);
		}
		internal static void ClearSlot(ZDO data,int slot)
		{
			ConstructPockets.SetSlot(data,slot,0);
			data.Set(KindKey(slot),0);
			data.Set(GolemComponentSnapshot.Module(slot),"");
		}
		internal const string ItemTier = "KC.Module.Tier";
		internal static int Tier(ItemDrop.ItemData item) => ConstructPockets.ItemTier(item) is int storage && storage > 0 ? storage :
			item.m_customData.TryGetValue(ItemTier, out var raw) && int.TryParse(raw,out int tier) ? Mathf.Clamp(tier,1,5) : 1;
		internal static float Stat(ZDO data, ModuleKind kind)
		{
			if (data == null) return 0f;
			float total = 0;
			for (int i = 0; i < ConstructPockets.ModuleSlots; i++)
				if (Kind(data,i) == kind && Condition(data,i) > 0)
					total += ModuleDefinition.All[kind].Value(data.GetInt(ItemTier + i,1), IsGilded(data,i));
			return total / 100f;
		}
		internal static string CraftTier(Player player, CraftingStation bench, ModuleDefinition def, int tier)
		{
			string blocked = ConstructWorkbench.Block(player, bench);
			if (blocked != null) return blocked;
			if (tier < def.FirstTier || tier > 5 || tier > CompanionAbilities.LocalRank(CompanionAbility.StorageModule)) return "Module tier is locked.";
			ItemDrop.ItemData item;
			bool created = def.Kind == ModuleKind.Storage ? ConstructPockets.Create(tier, out item) : ConstructAssembly.TryCreate(Prefab(def.Kind),ItemTier,tier.ToString(),out item);
			if (!created || !ConstructAssembly.CraftModule(player, def.Recipe(tier).Select(c => (c.Key,c.Value)), item)) return "Materials, rank or inventory space unavailable.";
			return $"{(IsGilded(item) ? "Gilded " : "")}{Name(def.Kind)} {tier} crafted.";
		}
		private const string Receipt = "KC.Module.Materials";
		private const string KitKindKey = "KC.Module.KitType";
		internal static ModuleKind KitKind(ItemDrop.ItemData kit,int slot=0)
		{
			if (slot==0 && ConstructPockets.KitTier(kit) > 0) return ModuleKind.Storage;
			return kit.m_customData.TryGetValue(slot==0 ? KitKindKey : KitKindKey+slot, out var name) && Enum.TryParse(name, out ModuleKind kind)
				&& Array.IndexOf(Types, kind) >= 0 ? kind : ModuleKind.Empty;
		}
		internal static void PutInKit(ItemDrop.ItemData module, ItemDrop.ItemData kit,int slot)
		{
			kit.m_customData[GolemComponentSnapshot.Module(slot)] = GolemComponentSnapshot.Capture(module);
			kit.m_customData[slot==0 ? KitKindKey : KitKindKey+slot] = ItemKind(module).ToString();
			if(slot!=0) return;
			foreach (string key in new[] { Receipt, Gilded, ItemTier, InstanceId, ReadyKey, UsedKey, OffKey, "KC_Construct.PartCondition" })
				kit.m_customData.Remove(key);
			ConstructPockets.SetKitTier(kit, ConstructPockets.ItemTier(module));
			CopyReceipt(module, kit);
		}
		internal static void DeployKit(ItemDrop.ItemData kit, ZDO data)
		{
			foreach(int slot in Occupied(kit))
			{
				if(!Unpack(kit,out var module,slot)) throw new InvalidOperationException("A fitted module is unavailable.");
				var kind=ItemKind(module);
				if(kind==ModuleKind.Storage) ConstructPockets.SetSlot(data,slot,ConstructPockets.ItemTier(module));
				else data.Set(KindKey(slot),(int)kind);
				CopyToSlot(module,data,slot);
				data.Set(GolemComponentSnapshot.Module(slot),GolemComponentSnapshot.Capture(module));
			}
		}
		internal static IEnumerable<int> Occupied(ItemDrop.ItemData kit)
			=> Enumerable.Range(0,ConstructPockets.ModuleSlots).Where(i=>KitKind(kit,i)!=ModuleKind.Empty);

		internal static string KitSummary(ItemDrop.ItemData kit,ConstructChassis shape)
		{
			var slots=Occupied(kit).ToArray();
			string training = kit.m_customData.TryGetValue(Construct.KitTrainingKey, out var raw) && !string.IsNullOrEmpty(raw)
				&& CreatureTrainingRecord.Decode(raw) is CreatureTrainingRecord record
				? $"\nRetained training · Level {record.Level} · {record.TotalTrainingXP(CreatureTraining.Settings.LevelCurve):0.##} total XP" : "";
			return $"Module slots {slots.Length}/{ConstructPockets.Total(kit,shape,true)}" + training +
				string.Concat(slots.Select(i=>"\n"+Name(KitKind(kit,i))));
		}
		internal static bool Unpack(ItemDrop.ItemData kit, out ItemDrop.ItemData module,int slot)
		{
			var kind=KitKind(kit,slot);
			if(kit.m_customData.TryGetValue(GolemComponentSnapshot.Module(slot),out var saved) && saved.Length>0)
			{
				var inventory=new Inventory("Module",null,1,1);
				try { inventory.Load(new ZPackage(Convert.FromBase64String(saved))); }
				catch(Exception error) { Plugin.ReportFault("Load kit module",error); module=null; return false; }
				module=inventory.GetItemAt(0,0);
				return module!=null && ItemKind(module)==kind;
			}
			if(slot!=0) { module=null; return false; }
			bool available = kind == ModuleKind.Storage ? ConstructPockets.Create(ConstructPockets.KitTier(kit), out module)
				: ConstructAssembly.TryCreate(Prefab(kind), Receipt, "", out module);
			if (available && IsGilded(kit)) available = SetGildedAppearance(module,kind);
			if (available) { CopyReceipt(kit, module); if (kit.m_customData.TryGetValue(GolemComponentSnapshot.Module(0),out var snapshot)) GolemComponentSnapshot.Restore(snapshot,ref module); }
			return available;
		}
		internal const string Gilded = "KC.Module.Gilded", InstanceId = "KC.Module.ID";
		internal static bool IsGilded(ItemDrop.ItemData item) => item?.m_customData.ContainsKey(Gilded) == true;
		internal static bool IsGilded(ZDO data, int slot) => data.GetBool(Gilded + slot);
		private static readonly int[] KindKeys = Enumerable.Range(0, ConstructPockets.ModuleSlots)
			.Select(i => ("KC.Module.Type" + i).GetStableHashCode()).ToArray();
		private static int KindKey(int slot) => (uint)slot < KindKeys.Length ? KindKeys[slot] : ("KC.Module.Type" + slot).GetStableHashCode();
		private static readonly int[] HpKeys = Enumerable.Range(0, ConstructPockets.ModuleSlots)
			.Select(i => ("KC.Module.Condition" + i).GetStableHashCode()).ToArray();
		private static int HpKey(int slot) => (uint)slot < HpKeys.Length ? HpKeys[slot] : ("KC.Module.Condition" + slot).GetStableHashCode();
		private static string CostsKey(int slot) => "KC.Module.Materials" + slot;
		internal static string Name(ModuleKind kind) => kind == ModuleKind.Storage ? "Storage Module" : kind switch
		{
			ModuleKind.Repair => "Repair Vessel", ModuleKind.Maintenance => "Maintenance Vessel", ModuleKind.Sacrificial => "Sacrificial Seal",
			ModuleKind.Storm => "Storm Vessel", ModuleKind.Eitr => "Eitr Vessel", ModuleKind.HasteRune => "Haste Rune", ModuleKind.VitalityRune => "Vitality Rune",
			ModuleKind.Purification or ModuleKind.Treasure or ModuleKind.Efficiency or ModuleKind.Tempering or ModuleKind.Binding or ModuleKind.Weakening => kind + " Rune",
			ModuleKind.Thorns => "Thorn Plating", ModuleKind.Guardian => "Guardian Seal", ModuleKind.Safeguard => "Core Safeguard",
			ModuleKind.Ember or ModuleKind.Frost or ModuleKind.Venom or ModuleKind.Spirit or ModuleKind.Restoration or ModuleKind.Lubrication => kind + " Vessel",
			_ => kind + " Module" };
		internal static string Prefab(ModuleKind kind) => kind switch
		{
			ModuleKind.Storage => ConstructPockets.Prefab,
			ModuleKind.Armor => "KC_ConstructArmorModule",
			ModuleKind.Attack => "KC_ConstructAttackModule",
			ModuleKind.Speed => "KC_ConstructSpeedModule",
			_ => ModuleDefinition.All.ContainsKey(kind) ? "KC_Module_" + kind : ""
		};
		internal static string Effect(ModuleKind kind) => kind switch
		{
			ModuleKind.Armor => GolemStatText.Percent("armor", .10f) + " · " + GolemStatText.Percent("movement speed", -.05f),
			ModuleKind.Attack => GolemStatText.Percent("attack damage", .10f) + " · " + GolemStatText.Percent("max HP", -.05f),
			ModuleKind.Speed => GolemStatText.Percent("movement speed", .10f) + " · " + GolemStatText.Percent("attack damage", -.05f),
			_ => "Adds Pockets slots"
		};
		internal static ModuleKind Kind(ZDO data, int slot) => ConstructPockets.SlotTier(data, slot) > 0 ? ModuleKind.Storage : (ModuleKind)data.GetInt(KindKey(slot), 0);
		internal static int Count(ZDO data, ModuleKind kind, bool includeBroken = false)
		{
			int count = 0;
			for (int slot = 0; slot < ConstructPockets.ModuleSlots; slot++)
				if (Kind(data, slot) == kind && (includeBroken || Condition(data, slot) > 0f)) count++;
			return count;
		}
		private static readonly Dictionary<string,ModuleKind> names = PrefabNames();
		private static Dictionary<string,ModuleKind> PrefabNames()
		{
			var lookup=new Dictionary<string,ModuleKind>(StringComparer.Ordinal);
			foreach(var kind in Types)
			{
				var id=Prefab(kind);
				lookup[id]=kind;
				if(ModuleDefinition.All.ContainsKey(kind)) lookup[id+"_Gilded"]=kind;
			}
			return lookup;
		}
		internal static ModuleKind ItemKind(ItemDrop.ItemData item)
		{
			if(item?.m_dropPrefab && names.TryGetValue(item.m_dropPrefab.name,out var kind)
				&& (kind!=ModuleKind.Storage || ConstructPockets.ItemTier(item)>0)) return kind;
			return ModuleKind.Empty;
		}
		internal static float Condition(ZDO data, int slot) => Mathf.Clamp(data.GetFloat(HpKey(slot), 100f), 0f, 100f);
		internal static void ActivationWear(ZDO data,int slot,float wear) => data.Set(HpKey(slot),Mathf.Max(0,Condition(data,slot)-wear));
		internal static void Restore(ZDO data, int slot) => data.Set(HpKey(slot), 100f);
		internal static string Label(ZDO data, int slot) => ModuleDefinition.All.TryGetValue(Kind(data,slot), out var def) ? $"{(IsGilded(data,slot) ? "Gilded " : "")}{Name(def.Kind)} { (def.Kind == ModuleKind.Storage ? ConstructPockets.SlotTier(data,slot) : data.GetInt(ItemTier + slot,1))} · {def.Effect(def.Kind == ModuleKind.Storage ? ConstructPockets.SlotTier(data,slot) : data.GetInt(ItemTier + slot,1),IsGilded(data,slot))}" : (IsGilded(data, slot) ? "Gilded " : "") + Name(Kind(data, slot)) + (Kind(data, slot) == ModuleKind.Storage ? $" (tier {ConstructPockets.SlotTier(data, slot)})" : "");
		internal static bool Fits(ZDO data, ModuleKind kind, int slot)
		{
			if (kind == ModuleKind.Empty || (uint)slot >= ConstructPockets.Available(data)) return false;
			if (kind == ModuleKind.Storage && Kind(data,slot) != kind && ConstructPockets.Capacity(data) >= ConstructPockets.CargoLimit) return false;
			if (ModuleDefinition.All.TryGetValue(kind,out var def) && def.Unique)
				for (int i=0; i<ConstructPockets.Available(data); ++i)
					if (i != slot && Kind(data,i) == kind) return false;
			return true;
		}

		internal static string Install(Player player, Construct creature, int slot, ItemDrop.ItemData item)
		{
			if (!creature || !creature.CanService(player) || player.NoCostCheat()) return "Take service control first.";
			var data = creature.Data;
			var kind = ItemKind(item);
			if (!Fits(data,kind,slot)) return "Module or slot unavailable.";
			int tier = ConstructPockets.ItemTier(item);
			ItemDrop.ItemData old = null;
			if (Kind(data,slot) != ModuleKind.Empty)
			{
				if (!Recover(data,slot,out old)) return "Module unavailable.";
				if (CargoBlock(data,slot,item) is string reason) return reason;
			}
			if (!ConstructRepairSupplies.Exchange(player,item,old)) return "Module unavailable.";
			ClearSlot(data,slot);
			if (kind == ModuleKind.Storage) ConstructPockets.SetSlot(data, slot, tier);
			else data.Set(KindKey(slot), (int)kind);
			if (!item.m_customData.ContainsKey(InstanceId)) item.m_customData[InstanceId] = Guid.NewGuid().ToString("N");
			CopyToSlot(item, data, slot);
			data.Set(GolemComponentSnapshot.Module(slot),GolemComponentSnapshot.Capture(item));
			creature.RefreshTrainingEffects();
			return Label(data, slot) + " installed.";
		}

		internal static void CopyToSlot(ItemDrop.ItemData item, ZDO data, int slot)
		{
			data.Set(AugmentIntegrity.ModuleKey(slot), AugmentIntegrity.Read(item));
			data.Set(HpKey(slot), ConstructAssembly.PartCondition(item));
			data.Set(Gilded + slot, IsGilded(item));
			data.Set(ItemTier + slot, Tier(item));
			data.Set(OffKey + slot, item.m_customData.ContainsKey(OffKey));
			data.Set(ReadyKey + slot, item.m_customData.TryGetValue(ReadyKey,out var text) && long.TryParse(text,out long ready) ? ready : 0L);
			data.Set(UsedKey + slot, item.m_customData.TryGetValue(UsedKey,out var uses) && int.TryParse(uses,out int spent) ? spent : 0);
			data.Set(ShieldKey + slot, 0f);
			data.Set(CostsKey(slot), item.m_customData.TryGetValue(Receipt, out string receipt) ? receipt : "");
		}
		internal static bool SetGildedAppearance(ItemDrop.ItemData item, ModuleKind kind)
		{
			var prefab = ObjectDB.instance.GetItemPrefab(Prefab(kind) + "_Gilded");
			if (!prefab || !prefab.TryGetComponent<ItemDrop>(out var drop)) return false;
			item.m_dropPrefab = prefab;
			item.m_shared = drop.m_itemData.m_shared;
			item.m_customData[Gilded] = "1";
			return true;
		}
		internal static void CopyReceipt(ItemDrop.ItemData from, ItemDrop.ItemData to)
		{
			AugmentIntegrity.Write(to, AugmentIntegrity.Read(from));
			foreach (string key in new[] { Receipt, Gilded, ItemTier, InstanceId, ReadyKey, UsedKey, OffKey, "KC_Construct.PartCondition" })
				if (from.m_customData.TryGetValue(key, out string value)) to.m_customData[key] = value;
		}
		internal static string Encode(IEnumerable<(string Prefab, int Count)> costs) =>
			string.Join(",", costs.SelectMany(c => Enumerable.Repeat(Uri.EscapeDataString(c.Prefab), c.Count)));
		internal static void SetReceipt(ItemDrop.ItemData item, IEnumerable<(string Prefab, int Count)> costs) => item.m_customData[Receipt] = Encode(costs);
		internal static Dictionary<string,int> RepairCosts(ZDO data, int slot, long actor)
		{
			return Costs(data.GetString(CostsKey(slot), ""), ConstructPockets.SlotTier(data, slot), Condition(data, slot), actor);
		}
		internal static Dictionary<string,int> RepairCosts(ItemDrop.ItemData item, long actor) => Costs(
			item.m_customData.TryGetValue(Receipt, out string receipt) ? receipt : "", ConstructPockets.ItemTier(item), ConstructAssembly.PartCondition(item), actor);

		private static Dictionary<string,int> Costs(string receipt, int tier, float condition, long actor)
		{
			var costs = receipt.Length > 0 ? receipt.Split(',').Select(Uri.UnescapeDataString).GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count())
				: new Dictionary<string,int> { ["Wood"] = ConstructPockets.WoodCost(tier) };
			return ConstructAssembly.ScaleRepair(costs, condition, actor);
		}
		internal static string RepairItem(Player player, CraftingStation bench, ItemDrop.ItemData item)
		{
			var blocked = ConstructWorkbench.Block(player, bench);
			if (blocked != null) return blocked;
			if (!player.GetInventory().ContainsItem(item) || ItemKind(item) == ModuleKind.Empty) return "Select a module from your inventory.";
			var costs = RepairCosts(item, player.GetPlayerID());
			if (costs.Count == 0) return "Module is already at full durability.";
			if (!ConstructAssembly.Pay(player, costs.Select(c => (c.Key, c.Value)))) return "You need the listed materials.";
			item.m_customData.Remove("KC_Construct.PartCondition");
			return "Module repaired.";
		}

		internal static bool Recover(ZDO data, int slot, out ItemDrop.ItemData item)
		{
			item = null;
			var kind = Kind(data, slot);
			if (kind == ModuleKind.Empty) return false;
			if (kind == ModuleKind.Storage)
			{
				if (!ConstructPockets.Create(ConstructPockets.SlotTier(data, slot), out item)) return false;
			}
			else if (!ConstructAssembly.TryCreate(Prefab(kind), Receipt, "", out item)) return false;
			if (IsGilded(data,slot) && !SetGildedAppearance(item,kind)) return false;
			AugmentIntegrity.Write(item, data.GetInt(AugmentIntegrity.ModuleKey(slot), 100));
			item.m_customData[Receipt] = data.GetString(CostsKey(slot), "");
			item.m_customData["KC_Construct.PartCondition"] = Mathf.RoundToInt(Condition(data, slot) * 100f).ToString();
			GolemComponentSnapshot.Restore(data.GetString(GolemComponentSnapshot.Module(slot)),ref item);
			if (IsGilded(data,slot)) item.m_customData[Gilded] = "1";
			if (data.GetBool(OffKey+slot)) item.m_customData[OffKey] = "1"; else item.m_customData.Remove(OffKey);
			item.m_customData[ReadyKey] = data.GetLong(ReadyKey+slot).ToString();
			item.m_customData[UsedKey] = data.GetInt(UsedKey+slot).ToString();
			item.m_customData[ItemTier] = data.GetInt(ItemTier+slot,1).ToString();
			return true;
		}

		internal static void Wear(Construct creature, float loss)
		{
			var data = creature.Data;
			for (int slot = 0; slot < ConstructPockets.ModuleSlots; slot++)
			{
				var kind = Kind(data, slot);
				if (kind == ModuleKind.Empty || ModuleDefinition.All.ContainsKey(kind)) continue;
				float remaining = Mathf.Max(0f, Condition(data, slot) - loss);
				data.Set(HpKey(slot), remaining);
			}
		}

		internal static string CargoBlock(ZDO data, int slot, ItemDrop.ItemData incoming)
		{
			if (Kind(data,slot)==ModuleKind.Storage && WardenCargo.Count(data)>0)
			{
				var cargo=WardenCargo.Read(data);
				int limit = ConstructPockets.CapacityAfterSwap(data,slot,incoming);
				if(cargo==null || cargo.GetAllItems().Any(entry=>entry.m_gridPos.x>=limit))
					return $"Move items out of Pockets slots above {limit} before removing this module.";
			}
			return null;
		}

		internal static string Remove(Player player, Construct creature, int slot)
		{
			if (!creature || !creature.CanService(player) || player.NoCostCheat()) return "Take service control first.";
			var data = creature.Data;
			if ((uint)slot >= ConstructPockets.Available(data) || !Recover(data, slot, out var item)) return "Module unavailable.";
			if (CargoBlock(data,slot,null) is string reason) return reason;
			if (!player.GetInventory().AddItem(item)) return "Make room in your inventory.";
			ConstructPockets.SetSlot(data, slot, 0);
			data.Set(KindKey(slot), 0);
			data.Set(GolemComponentSnapshot.Module(slot), "");
			creature.RefreshTrainingEffects();
			return "Module removed.";
		}

		internal static bool Ingredients(Inventory pack, ModuleKind kind, out Dictionary<string,int> costs,
			List<(string Name,int Have,int Need)> rows=null)
		{
			var selected = new Dictionary<string,int>();
			costs = selected;
			int rank=CompanionAbilities.LocalRank(CompanionAbility.StorageModule);
			var stock=NearbyBenchCraft.Supplies(pack,ConstructWorkbench.MaterialBench,false)
				.SelectMany(inv=>inv.GetAllItems()).Where(i=>i.m_dropPrefab)
				.GroupBy(i=>Utils.GetPrefabName(i.m_dropPrefab)).ToArray();
			bool ready=true;
			void Take(string name,int count,Func<ItemDrop.ItemData,string,bool> accepts)
			{
				int have=0,need=0;
				foreach(var group in stock)
				{
					if (!accepts(group.First(),group.Key)) continue;
					int available=group.Sum(i=>i.m_stack);
					have+=available;
					if (count<=0) continue;
					int take=Math.Min(count,available);
					if (ModuleRules.Quantity(count,rank)<=available) take=count;
					selected[group.Key]=take;
					need+=ModuleRules.Quantity(take,rank);
					count-=take;
				}
				if(count>0) { ready=false; need+=ModuleRules.Quantity(count,rank); }
				rows?.Add((name,have,need));
			}
			void Raw(string name,int count,string key) => Take(name,count,(_,id)=>id==key);
			void Group(string name,int count,ConstructMaterialGroup group) => Take(name,count,(_,id)=>Array.Exists(ConstructMaterial.All,m=>m.Prefab==id && m.Group==group));
			if (kind==ModuleKind.Armor)
			{
				Group("Metal",10,ConstructMaterialGroup.Metal);
				Take("Wood",5,(_,id)=>ConstructPockets.IsWood(id));
				Group("Leather",10,ConstructMaterialGroup.Hide);
			}
			else if (kind==ModuleKind.Attack)
			{
				Raw("Bone fragments",10,"BoneFragments");
				Take("Trophies",2,(item,_)=>item.m_shared.m_itemType==ItemDrop.ItemData.ItemType.Trophy);
				Raw("Greydwarf eyes",10,"GreydwarfEye");
				Raw("Surtling Core",1,"SurtlingCore");
			}
			else if (kind==ModuleKind.Speed)
			{
				Group("Leather",10,ConstructMaterialGroup.Hide);
				Raw("Resin",5,"Resin");
				Raw("Dandelion",5,"Dandelion");
				Raw("Surtling Core",1,"SurtlingCore");
			}
			else return false;
			return ready;
		}
		internal static string Craft(Player player, CraftingStation bench, ModuleKind kind)
		{
			string blocked = ConstructWorkbench.Block(player, bench);
			if (blocked != null) return blocked;
			if (!Ingredients(player.GetInventory(), kind, out var costs)) return "Missing module materials.";
			var ingredients = costs.Select(c => (c.Key,c.Value));
			if (!ConstructAssembly.TryCreate(Prefab(kind), Receipt, Encode(ingredients), out var item) || !ConstructAssembly.CraftModule(player, ingredients, item))
				return "You need the listed materials and room for the module.";
			return Name(kind) + " crafted.";
		}
	}
}
