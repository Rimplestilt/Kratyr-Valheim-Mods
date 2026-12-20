using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class ConstructAssembly
	{
		private const string PartKey = "KC_Construct.PartMaterials";
		private const string NewCoreKey = "KC_Construct.CurrentCoreRecipe";
		private const string CoreVersionKey = "KC_Construct.CoreRecipeVersion", PlatingKey = "KC_Construct.Plating";
		private const string ResinJointsKey = "KC_Construct.ResinJoints", ConditionKey = "KC_Construct.PartCondition";
		internal const string KitConditionKey = "KC_Construct.KitCondition";
		internal const string ChassisTypeKey = "KC_Construct.ChassisType";
		private const string LegacyPartKey = "KC_Construct.LegacyPart";
		private const string LegacyExtraWoodKey = "KC_Construct.LegacyExtraWood";
		internal static readonly ConstructPart[] Parts = { ConstructPart.Chassis, ConstructPart.Core, ConstructPart.Joints };
		internal static string Prefab(ConstructPart part) => part == ConstructPart.Chassis ? WoodGreydwarf.Frame : part == ConstructPart.Core ? WoodGreydwarf.Core : WoodGreydwarf.Joints;
		internal static string Label(ConstructPart part) => part == ConstructPart.Chassis ? "Form" : part == ConstructPart.Core ? "Core" : "Joints";
		internal static (string Prefab, int Count)[] Recipe(ConstructPart part) => part switch
		{
			ConstructPart.Core => CoreRecipe, _ => Array.Empty<(string, int)>()
		};
		
		private static readonly (string Prefab, int Count)[] CoreRecipe = { ("SurtlingCore", 1), ("AncientSeed", 1), ("Resin", 5), ("Tin", 3) };
		private static readonly (string Prefab, int Count)[] LegacyCoreRecipe = { ("SurtlingCore", 1), ("AncientSeed", 1), ("Resin", 3), ("Tin", 1) };
		private static readonly (string Prefab, int Count)[] PrototypeCoreRecipe = { ("Resin", 3), ("Stone", 2), ("GreydwarfEye", 1) };

		private const string QualityKey = "KC_Construct.Tinkerer";
		internal static int QualityRank(ItemDrop.ItemData item) => item != null && item.m_customData.TryGetValue(QualityKey, out string value)
			&& int.TryParse(value, out int rank) ? Math.Max(0, Math.Min(SubclassRules.MaxRank, rank)) : 0;
		private static int Tinkerer(Player player) => PlayerClasses.Has(GameAccess.Data(player), Subclass.Tinkerer)
			? (int)SubclassProgress.Read(player, Subclass.Tinkerer) : 0;

		internal static int CoreRecipeVersion(ItemDrop.ItemData item) => item.m_customData.TryGetValue(CoreVersionKey, out string version)
			&& int.TryParse(version, out int number) && (uint)number <= AnimationCoreMaterials.RecipeVersion ? number : item.m_customData.ContainsKey(NewCoreKey) ? 2
			: item.m_customData.ContainsKey(PartKey) ? 1 : 0;
		internal static ConstructChassis FrameShape(ItemDrop.ItemData item) => item == null || !item.m_customData.TryGetValue(ChassisTypeKey, out string id)
			? ConstructChassis.Greydwarf : int.TryParse(id, out int value) ? ConstructChassis.Find(value) : null;
		internal static int FrameUnits(ItemDrop.ItemData item) => item?.m_customData.ContainsKey(ChassisTypeKey) == true
			? FrameShape(item)?.Materials ?? 0 : ConstructMaterials.ChassisUnits;
		internal static string Plating(ItemDrop.ItemData item) => item != null && item.m_customData.TryGetValue(PlatingKey, out string value)
			&& value.Length == FrameShape(item)?.Plates && ConstructMaterials.ValidPlating(value) ? value : "";
		internal static bool ImageKnown(Player player, ConstructChassis shape)
		{
			if (!player || shape == null || !ConstructContent.Registered(shape)) return false;
			return Known(shape.Catalyst) || shape.Catalyst == ConstructChassis.ForestTrophy && Known(ConstructChassis.FrostTrophy);
			bool Known(string id)
			{
				var trophy = ObjectDB.instance?.GetItemPrefab(id)?.GetComponent<ItemDrop>();
				return trophy && player.IsMaterialKnown(trophy.m_itemData.m_shared.m_name);
			}
		}

		internal static string CatalystFor(Inventory pack, ConstructChassis shape, bool preview=false)
		{
			if (shape.Catalyst != ConstructChassis.ForestTrophy || pack == null) return shape.Catalyst;
			int Count(string id) => preview ? ConstructWorkbench.PackCount(pack,id) : CountMaterial(pack,id);
			int forest = Count(ConstructChassis.ForestTrophy), frost = Count(ConstructChassis.FrostTrophy);
			var bench = forest == 0 && frost == 0 ? ConstructWorkbench.MaterialBench : null;
			return shape.SelectCatalyst(forest, frost, NearbyBenchCraft.Count(bench, ConstructChassis.ForestTrophy),
				NearbyBenchCraft.Count(bench, ConstructChassis.FrostTrophy));
		}
		private const string JointExtrasKey = "KC_Construct.JointMaterials";
		internal static string JointExtras(ItemDrop.ItemData item) => item != null && item.m_customData.TryGetValue(JointExtrasKey, out var extras) ? extras : null;
		internal static bool ResinJoints(ItemDrop.ItemData item) => item?.m_customData.ContainsKey(ResinJointsKey) == true;
		internal static float PartCondition(ItemDrop.ItemData item) => item.m_customData.TryGetValue(ConditionKey, out string condition)
			&& int.TryParse(condition, out int hundredths) ? Mathf.Clamp(hundredths / 100f, 0f, 100f) : 100f;

		internal static string DurabilityText(float condition)
		{
			float percent = Mathf.Clamp(condition, 0f, 100f);
			Color red = new Color32(255, 109, 100, 255), amber = new Color32(255, 202, 89, 255), green = new Color32(142, 223, 132, 255);
			var color = percent < 50f ? Color.Lerp(red, amber, percent / 50f) : Color.Lerp(amber, green, (percent - 50f) / 50f);
			string value = percent == 0f ? "0% (BROKEN)" : $"{percent:0.##}%";
			return $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{value}</color>";
		}

		internal static int KitMissing(ItemDrop.ItemData kit) =>
			kit.m_customData.TryGetValue(Construct.MissingPartsKey, out var value) && int.TryParse(value, out var mask)
				? mask & ((1 << (int)ConstructPart.Chassis) | (1 << (int)ConstructPart.Joints)) : 0;

		internal static Vector3 KitCondition(ItemDrop.ItemData item)
		{
			if (!item.m_customData.TryGetValue(KitConditionKey, out string text)) return Vector3.one * 100f;
			var parts = text.Split(',');
			if (parts.Length != Parts.Length) return Vector3.one * 100f;
			var result = Vector3.one * 100f;
			for (int i = 0; i < parts.Length; i++)
				if (int.TryParse(parts[i], out int value)) result[i] = Mathf.Clamp(value, 0, 10000) / 100f;
			return result;
		}

		internal static bool FinishedPart(ItemDrop.ItemData item, ConstructPart part)
			=> TryPart(item, part, out var fitted) && IsFullFit(item, part, fitted) && PartCondition(item) > 0f;

		internal static bool IsFullFit(ItemDrop.ItemData item, ConstructPart part, string fitted)
			=> part == ConstructPart.Core && CoreRecipeVersion(item) == AnimationCoreMaterials.RecipeVersion && AnimationCoreMaterials.Valid(fitted) || fitted.Length == ConstructMaterials.Units(part, FrameUnits(item))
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
			if (part == ConstructPart.Joints && JointExtras(item) is string extras && !ConstructMaterials.ValidJointExtras(extras)) return false;
			if (!Deployment.IsItem(item, Prefab(part)) || item.m_stack <= 0) return false;
			if (!item.m_customData.TryGetValue(PartKey, out fitted))
			{
				// An Animation Core crafted before the workbench was redesigned keeps its original Wood stats.
				fitted = part == ConstructPart.Core ? "0000" : null;
			}
			if (part == ConstructPart.Core && CoreRecipeVersion(item) == AnimationCoreMaterials.RecipeVersion)
			{
				fitted = AnimationCoreMaterials.Migrate(fitted);
				return AnimationCoreMaterials.Valid(fitted);
			}
			return (part != ConstructPart.Chassis || FrameShape(item)?.AcceptsFrame(fitted) == true) && ConstructMaterials.ValidPart(part, fitted, FrameUnits(item));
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
			internal readonly Inventory Source;
			internal readonly string Additions, Plates, JointExtras;
			internal readonly int Paint;
			internal readonly int Slots;
			private readonly ConstructChassis planShape;
			internal ConstructChassis Shape => Item == null ? planShape ?? ConstructChassis.Greydwarf : FrameShape(Item);
			internal int RawUnits => Item == null ? Shape.Materials : FrameUnits(Item);

			internal PartInput(ItemDrop.ItemData item, string additions, string plates = "", ConstructChassis shape = null, int slots = 0, Inventory source = null, string jointExtras = null, int paint = 0)
			{
				Slots = slots;
				Source = source;
				Item = item;
				Additions = additions;
				Plates = plates;
				planShape = shape;
				JointExtras = jointExtras;
				Paint = item == null ? paint : FormPaint.Read(item);
			}
		}

		internal static bool QuotePart(Inventory pack, ConstructPart part, PartInput input, Dictionary<string, int> costs, out string complete,Dictionary<string,int> slotBill=null,bool includeSlots=true)
		{
			complete = null;
			pack = input.Source ?? pack;
			if (part == ConstructPart.Core && input.Item == null)
			{
				if (!CoreFabrication.Valid(input.Additions)) return false;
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
				|| input.Plates.Length != input.Shape.Plates || !ConstructMaterials.ValidPlating(input.Plates))) return false;
			if (part == ConstructPart.Chassis && !input.Shape.AcceptsFrame(complete)) return false;
			if (part == ConstructPart.Chassis && input.Item == null && (input.Slots < 0 || input.Slots > input.Shape.MaxSlots)) return false;
			if (input.Item == null)
			{
				if (part == ConstructPart.Joints)
				{
					string extras = input.JointExtras ?? JointMaterials.DefaultBindings;
					if (!ConstructMaterials.ValidJointExtras(extras)) return false;
					foreach (string prefab in JointMaterials.Extras(extras.Substring(0, ConstructMaterials.JointResin), extras.Substring(ConstructMaterials.JointResin))) AddCost(prefab, 1);
				}
				else foreach (var (prefab, count) in Recipe(part)) AddCost(prefab, count);
				if (part == ConstructPart.Chassis)
				{
					var shape = input.Shape;
					if (input.Paint != 0)
					{
						string dye = BenchRecipe.Dye(input.Paint);
						if (dye == null) return false;
						AddCost(dye,1);
					}
					if (!shape.FullTroll) AddCost(CatalystFor(pack, shape), shape.CatalystCount);
					else
					{
						var bench = ConstructWorkbench.MaterialBench;
						int frost = shape.FrostCount(CountMaterial(pack, shape.Catalyst), CountMaterial(pack, ConstructChassis.FrostTrophy),
							NearbyBenchCraft.Count(bench, shape.Catalyst), NearbyBenchCraft.Count(bench, ConstructChassis.FrostTrophy));
						if (frost > 0) AddCost(ConstructChassis.FrostTrophy, frost);
						if (frost < shape.CatalystCount) AddCost(shape.Catalyst, shape.CatalystCount - frost);
					}
				}
			}
			foreach (var (prefab, count) in ConstructMaterials.MaterialCosts(input.Additions + input.Plates)) AddCost(prefab,count);
			if(includeSlots && part==ConstructPart.Chassis && input.Item==null) AddSlotCosts(costs,pack,0,input.Slots,slotBill);
			return true;

			void AddCost(string prefab, int count)
			{

				costs.TryGetValue(prefab, out int previous);
				costs[prefab] = previous + count;
			}
		}

		private static readonly (int Count,string Options)[][] SlotRecipes = {
			new[]{(20,"Wood"),(20,"Stone"),(5,"LeatherScraps"),(3,"TrollHide")},
			new[]{(20,"FineWood"),(10,"ElderBark"),(20,"Stone"),(5,"Bloodbag")},
			new[]{(20,"ElderBark"),(5,"Bloodbag"),(5,"WolfPelt"),(10,"Resin")},
			new[]{(20,"YggdrasilWood"),(20,"BlackMarble"),(10,"WolfPelt"),(10,"Resin")},
			new[]{(20,"Blackwood/Frostwood"),(20,"Grausten/Ice"),(10,"AskHide/SealHide/MooseHide"),(10,"Resin")},
			new[]{(25,"Blackwood/Frostwood"),(25,"Grausten/Ice"),(13,"AskHide/SealHide/MooseHide"),(13,"Resin")}
		};
		internal static void AddSlotCosts(Dictionary<string,int> costs,Inventory pack,int from,int to,Dictionary<string,int> slotBill=null)
		{
			AllocateSlotCosts(costs,from,to,id=>CountMaterial(pack,id)+NearbyBenchCraft.Count(ConstructWorkbench.MaterialBench,id),slotBill);
		}

		internal static void AllocateSlotCosts(Dictionary<string,int> costs,int from,int to,Func<string,int> available,Dictionary<string,int> slotBill)
		{
			for(int tier=from;tier<to;tier++)
				foreach(var line in SlotRecipes[tier])
				{
					var options=line.Options.Split('/');
					int needed=line.Count;
					foreach(var id in options)
					{
						costs.TryGetValue(id,out int reserved);
						int take=options.Length==1 ? needed : Math.Min(needed,Math.Max(0,available(id)-reserved));
						if(take>0) Charge(id,reserved,take);
						needed-=take;
						if(needed==0) break;
					}
					if(needed>0)
					{
						costs.TryGetValue(options[0],out int reserved);
						Charge(options[0],reserved,needed);
					}
				}
			void Charge(string id,int reserved,int count)
			{
				costs[id]=reserved+count;
				if(slotBill==null) return;
				slotBill.TryGetValue(id,out int prior);
				slotBill[id]=prior+count;
			}
		}

		internal static string ExpandForm(Player player, CraftingStation station, ItemDrop.ItemData item,int next)
		{
			string blocked = ConstructWorkbench.Block(player, station);
			if (blocked != null) return blocked;
			var pack=player.GetInventory();
			if (item == null || item.m_stack != 1 || !pack.ContainsItem(item) || !FinishedPart(item,ConstructPart.Chassis)) return "Select a finished Form.";
			var shape=FrameShape(item);
			int current=ConstructPockets.Purchased(item,shape);
			if(next<=current || next>shape.MaxSlots) return "Select an available slot tier.";
			var costs=new Dictionary<string,int>();
			AddSlotCosts(costs,pack,current,next);
			if(!GatherCosts(pack,costs,out var spends,ConstructWorkbench.MaterialBench) || !Exchange(player,spends,null)) return "Missing expansion materials.";
			item.m_customData[ConstructPockets.FormSlots] = next.ToString();
			foreach (var spend in spends)
			{
				string key = "KC.Form.Extra." + Utils.GetPrefabName(spend.Stack.m_dropPrefab);
				int total = item.m_customData.TryGetValue(key, out string text) && int.TryParse(text, out int previous) ? previous : 0;
				item.m_customData[key] = (total + spend.Count).ToString();
			}
			return $"Expanded Form to {next} module slots.";
		}

		internal static int InfusionLimit(Player player) => CompanionNetwork.CanUseAbilities
			? CompanionAbilities.Rank(GameAccess.Data(player), CompanionAbility.CoreInfusion) : 0;

		private static bool CoreRecipeKnown(Player player, string code)
		{
			if (!CoreFabrication.WithinInfusionRank(code, InfusionLimit(player))) return false;
			foreach (var ingredient in CoreFabrication.Ingredients(code))
			{
				var item = ObjectDB.instance?.GetItemPrefab(ingredient.Material.Prefab)?.GetComponent<ItemDrop>();
				if (!item || !player.IsMaterialKnown(item.m_itemData.m_shared.m_name)) return false;
			}
			return true;
		}

		private static bool JointRecipeKnown(Player player, string hides, string extras)
		{
			extras ??= JointMaterials.DefaultBindings;
			if (!ConstructMaterials.ValidJointExtras(extras)) return false;
			var materials = JointMaterials.Extras(extras.Substring(0, ConstructMaterials.JointResin), extras.Substring(ConstructMaterials.JointResin))
				.Concat(ConstructMaterials.MaterialCosts(hides).Select(cost => cost.Prefab));
			foreach (string prefab in materials.Distinct())
			{
				var item = ObjectDB.instance?.GetItemPrefab(prefab)?.GetComponent<ItemDrop>();
				if (!item || !player.IsMaterialKnown(item.m_itemData.m_shared.m_name)) return false;
			}
			return true;
		}

		internal static string CraftPart(Player player, CraftingStation station, ConstructPart part, PartInput input, out ItemDrop.ItemData result)
		{
			result = null;
			string blocked = ConstructWorkbench.Block(player, station);
			if (blocked != null) return blocked;
			if (part == ConstructPart.Chassis && input.Item == null && !ImageKnown(player, input.Shape)) return "Discover the required catalyst first.";
			var pack = player.GetInventory();
			var costs = new Dictionary<string, int>();
			var slotBill=new Dictionary<string,int>();
			if (!QuotePart(pack, part, input, costs, out string complete,slotBill)) return "Fill every material slot to finish this part.";
			if (part == ConstructPart.Core && input.Item == null && !CoreRecipeKnown(player, complete)) return "Check your Core Infusion rank and material discoveries.";
			if (part == ConstructPart.Joints && input.Item == null && !JointRecipeKnown(player, complete, input.JointExtras)) return "Discover the selected Joint materials first.";
			if (part == ConstructPart.Chassis && input.Item == null) { ReserveCatalyst(slotBill, input.Shape, costs); ReserveFinish(input,slotBill); }
			if (!GatherCraftCosts(player, costs, out var spends,slotBill,ConstructWorkbench.MaterialBench)) return "Missing materials to finish this part.";
			var item = input.Item;
			if (item != null)
			{
				if (input.Additions.Length == 0) return "This part is already finished.";
				if (!Exchange(player, spends, null)) return "The required materials changed.";
				item.m_customData[PartKey] = complete;
				int rank = Tinkerer(player);
				if (rank > 0) item.m_customData[QualityKey] = rank.ToString();
			}
			else
			{
				if (!TryCreate(Prefab(part), PartKey, complete, out item)) return "This part recipe is unavailable.";
				int rank = Tinkerer(player);
				if (rank > 0) item.m_customData[QualityKey] = rank.ToString();
				if (part == ConstructPart.Core) item.m_customData[CoreVersionKey] = AnimationCoreMaterials.RecipeVersion.ToString();
				if (part == ConstructPart.Chassis) { FormPaint.Set(item,input.Paint); item.m_customData[ChassisTypeKey] = input.Shape.Id.ToString(); item.m_customData[ConstructPockets.FormSlots] = input.Slots.ToString(); }
				if (part == ConstructPart.Joints)
				{
					item.m_customData[ResinJointsKey] = "1";
					if (input.JointExtras != null) item.m_customData[JointExtrasKey] = input.JointExtras;
				}
				if (!string.IsNullOrEmpty(input.Plates)) item.m_customData[PlatingKey] = input.Plates;
				if (part == ConstructPart.Chassis) RecordFormBill(item, costs, costs, spends);
				GolemAugments.Write(item,GolemAugments.Fabricate(part,player));
				if (!Exchange(player, spends, item)) return "Could not fit this part in your inventory.";
			}
			if (part == ConstructPart.Core && input.Item == null) RecordCoreInfusion(player, complete);
			result = item;
			return null;
		}

		private static void RecordCoreInfusion(Player player, string code)
		{
			if (CoreFabrication.Valid(code) && !CoreFabrication.WithinInfusionRank(code, 0))
				Chronicle.LocalActivity(player, "artificer.core_infusions");
		}

		internal static Dictionary<string, int> RepairCosts(ConstructMaterials materials, ConstructPart part, float condition, long repairer = 0)
		{
			var costs = new Dictionary<string, int>(StringComparer.Ordinal);
			AddPartCosts(costs, part, materials.Part(part), materials.CoreRecipeVersion, materials.Plating, materials.ResinJoints,
				materials.LegacyRepairWood(part), materials.JointBindings + materials.Reinforcement);
			return ScaleRepair(costs, condition, repairer);
		}

		private static void AddPartCosts(Dictionary<string, int> costs, ConstructPart part, string fitted, int coreVersion, string plating,
			bool resinJoints, int extraWood, string jointExtras)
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
			else if (resinJoints)
			{
				var extras = jointExtras ?? JointMaterials.DefaultBindings;
				if (ConstructMaterials.ValidJointExtras(extras))
					foreach (var prefab in JointMaterials.Extras(extras.Substring(0, ConstructMaterials.JointResin), extras.Substring(ConstructMaterials.JointResin))) Add(prefab, 1);
			}
			if (extraWood > 0) Add("Wood", extraWood);
			void Add(string prefab, int count) => costs[prefab] = costs.TryGetValue(prefab, out int old) ? old + count : count;
		}

		internal static Dictionary<string, int> InventoryPartCosts(ItemDrop.ItemData item, ConstructPart part, string fitted, bool salvage, long repairer = 0)
		{
			var costs = new Dictionary<string, int>(StringComparer.Ordinal);
			AddPartCosts(costs, part, fitted, CoreRecipeVersion(item), Plating(item), ResinJoints(item), LegacyExtraWood(item), JointExtras(item));
			if (salvage && part == ConstructPart.Chassis && item.m_customData.ContainsKey(ChassisTypeKey) && FrameShape(item) is ConstructChassis shape)
				costs[shape.Catalyst] = (costs.TryGetValue(shape.Catalyst, out int used) ? used : 0) + shape.CatalystCount;
			if (salvage && part == ConstructPart.Chassis)
				foreach (var field in item.m_customData)
					if (field.Key.StartsWith(PaidPrefix, StringComparison.Ordinal) && int.TryParse(field.Value,out int actual) && actual >= 0)
					{
						string key = field.Key.Substring(PaidPrefix.Length);
						if (actual == 0) costs.Remove(key);
						else costs[key] = actual;
					}
			if (salvage && part == ConstructPart.Chassis)
				foreach (var field in item.m_customData)
					if (field.Key.StartsWith("KC.Form.Extra.", StringComparison.Ordinal) && int.TryParse(field.Value, out int paid) && paid > 0)
					{
						string material = field.Key.Substring("KC.Form.Extra.".Length);
						costs.TryGetValue(material,out int baseCount);
						costs[material]=baseCount+paid;
					}
			float condition = PartCondition(item);
			return salvage ? ConstructMaterials.Salvage(costs, condition) : ScaleRepair(costs, condition, repairer);
		}

		internal static Dictionary<string, int> ScaleRepair(Dictionary<string, int> costs, float condition, long repairer)
		{
			if (condition >= 100f) { costs.Clear(); return costs; }
			condition = 100f - (100f - condition) / (1f + .1f * Beastmaster.Strength(repairer, Subclass.Mechanist));
			foreach (string key in new List<string>(costs.Keys))
				costs[key] = ConstructMaterials.RepairUnits(costs[key], condition);
			return costs;
		}

		internal static bool CreateRemovedPart(ConstructMaterials materials, ConstructPart part, float condition, out ItemDrop.ItemData item)
		{
			if (!TryCreate(Prefab(part), PartKey, materials.Part(part), out item)) return false;
			if (materials.Enhanced(part)) item.m_customData[QualityKey] = materials.QualityRank(part).ToString();
			if (part == ConstructPart.Core) item.m_customData[CoreVersionKey] = materials.CoreRecipeVersion.ToString();
			if (part == ConstructPart.Chassis && materials.UsesImage) item.m_customData[ChassisTypeKey] = materials.Chassis.Id.ToString();
			if (part == ConstructPart.Chassis && materials.Plating.Length > 0) item.m_customData[PlatingKey] = materials.Plating;
			if (part == ConstructPart.Joints && materials.ResinJoints)
			{
				item.m_customData[ResinJointsKey] = "1";
				item.m_customData[JointExtrasKey] = materials.JointBindings + materials.Reinforcement;
			}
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
			if (!pack.ContainsItem(kit) || !TryKit(kit, out var materials)) return "Select a Golem Kit from your inventory.";
			var occupied=ConstructModules.Occupied(kit).ToArray();
			var parts = new ItemDrop.ItemData[Parts.Length + occupied.Length];
			var condition = KitCondition(kit);
			int missing = KitMissing(kit);
			foreach (var part in Parts)
				if ((missing & (1 << (int)part)) == 0 && !CreateRemovedPart(materials, part, condition[(int)part], out parts[(int)part]))
					return "A component is unavailable. Your kit is still in your inventory.";
			foreach (var part in Parts)
			{
				if (parts[(int)part] == null) continue;
				AugmentIntegrity.Write(parts[(int)part], AugmentIntegrity.Read(kit, AugmentIntegrity.PartKey(part)));
				GolemAugments.Write(parts[(int)part], GolemAugments.Read(kit, GolemAugments.KeyFor(part)));
				if (kit.m_customData.TryGetValue(GolemComponentSnapshot.Key(part),out var snapshot)) GolemComponentSnapshot.Restore(snapshot,ref parts[(int)part]);
			}
			var form = parts[(int)ConstructPart.Chassis];
			if (form != null)
			{
				foreach (var pair in kit.m_customData)
					if (pair.Key.StartsWith("KC.Form.Extra.", StringComparison.Ordinal)) form.m_customData[pair.Key] = pair.Value;
				form.m_customData[ConstructPockets.FormSlots] = ConstructPockets.Purchased(kit, materials.Chassis).ToString();
			}
			for(int i=0;i<occupied.Length;i++) if (!ConstructModules.Unpack(kit,out parts[Parts.Length+i],occupied[i]))
				return "The module is unavailable. Your kit is still in your inventory.";
			parts = parts.Where(item => item != null).ToArray();
			if (!UnpackKit(pack, kit, parts, ConstructStorage.FindEmptySlot)) return $"The kit needs {parts.Length - 1} free inventory slots.";
			ConstructStorage.Changed(pack, true, false);
			return "Kit disassembled. Parts returned to your inventory.";
		}

		// Build the replacement on a copy. Commit only once the outgoing part can be restored.
		internal static string PreviewRefit(ItemDrop.ItemData kit, ItemDrop.ItemData item, ConstructPart? part, int slot,
			out ItemDrop.ItemData prior)
		{
			prior = null;
			if (!TryKit(kit,out var materials) || item == null || item.m_stack != 1) return "Selection changed.";
			if (part is ConstructPart kind)
			{
				if (!FinishedPart(item,kind) || !TryPart(item,kind,out var mix)
					|| !Construct.Refit(materials,kind,item,mix,out var replacement,kind == ConstructPart.Chassis ? FrameShape(item) : null)) return "Choose a compatible finished part.";
				var condition = KitCondition(kit);
				int missing = KitMissing(kit), bit = 1 << (int)kind;
				string snapshot = GolemComponentSnapshot.Key(kind), aug = GolemAugments.KeyFor(kind), integrity = AugmentIntegrity.PartKey(kind);
				if ((missing & bit) == 0)
				{
					if (!CreateRemovedPart(materials,kind,condition[(int)kind],out prior)) return "Could not recover the installed part.";
					AugmentIntegrity.Write(prior,AugmentIntegrity.Read(kit,integrity));
					GolemAugments.Write(prior,GolemAugments.Read(kit,aug));
					if (kit.m_customData.TryGetValue(snapshot,out var raw)) GolemComponentSnapshot.Restore(raw,ref prior);
				}
				if (kind == ConstructPart.Chassis)
				{
					if (!ConstructContent.Registered(replacement.Chassis)) return "This Form is unavailable.";
					if (ConstructModules.Occupied(kit).Any(i => i >= ConstructPockets.Total(item,replacement.Chassis)))
						return "The new Form needs enough slots for every installed module.";
					if (prior != null) prior.m_customData[ConstructPockets.FormSlots] = ConstructPockets.Purchased(kit,materials.Chassis).ToString();
					foreach (var pair in kit.m_customData.Where(p => p.Key.StartsWith("KC.Form.Extra.",StringComparison.Ordinal)).ToArray())
					{
						if (prior != null) prior.m_customData[pair.Key] = pair.Value;
						kit.m_customData.Remove(pair.Key);
					}
					kit.m_customData[ConstructPockets.FormSlots] = ConstructPockets.Purchased(item,replacement.Chassis).ToString();
				}
				kit.m_customData[ConstructMaterials.SavedKey] = replacement.Code;
				kit.m_customData[Construct.MissingPartsKey] = (missing & ~bit).ToString();
				kit.m_customData[snapshot] = GolemComponentSnapshot.Capture(item);
				AugmentIntegrity.Write(kit,AugmentIntegrity.Read(item),integrity);
				GolemAugments.Write(kit,GolemAugments.Read(item),aug);
				condition[(int)kind] = PartCondition(item);
				kit.m_customData[KitConditionKey] = string.Join(",",Parts.Select(p => Mathf.RoundToInt(condition[(int)p]*100f)));
			}
			else
			{
				var type = ConstructModules.ItemKind(item);
				if (type == ModuleKind.Empty || slot < 0 || slot >= ConstructPockets.Total(kit,materials.Chassis,true)
					|| slot >= ConstructPockets.ModuleSlots || (KitMissing(kit) & (1 << (int)ConstructPart.Chassis)) != 0)
					return "Choose an available module slot.";
				if (ModuleDefinition.All.TryGetValue(type,out var def) && def.Unique &&
					ConstructModules.Occupied(kit).Any(i => i != slot && ConstructModules.KitKind(kit,i) == type)) return "Only one of this module is allowed.";
				if (ConstructModules.KitKind(kit,slot) != ModuleKind.Empty && !ConstructModules.Unpack(kit,out prior,slot))
					return "Could not recover the installed module.";
				ConstructModules.PutInKit(item,kit,slot);
			}
			return null;
		}

		internal static bool PayKitRepairs(Player player, Dictionary<string,int> costs)
			=> costs.Count == 0 || GatherCosts(player.GetInventory(), costs, out var spends, ConstructWorkbench.MaterialBench)
				&& Exchange(player, spends, null);

		internal static void RestoreKitCondition(ItemDrop.ItemData kit, int index, ItemDrop.ItemData component)
		{
			component.m_customData.Remove(ConditionKey);
			if (index >= 3)
			{
				ConstructModules.PutInKit(component, kit, index - 3);
				return;
			}
			var condition = KitCondition(kit);
			condition[index] = 100f;
			kit.m_customData[KitConditionKey] = string.Join(",", Parts.Select(p => Mathf.RoundToInt(condition[(int)p]*100f)));
			kit.m_customData[GolemComponentSnapshot.Key((ConstructPart)index)] = GolemComponentSnapshot.Capture(component);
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
			var costs = InventoryPartCosts(item, part, fitted, salvage, player.GetPlayerID());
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

		internal static bool QuoteAssembly(Player player, Inventory pack, PartInput[] parts, Dictionary<string, int> costs, out ConstructMaterials materials, Dictionary<string,int> slotBill=null)
		{
			materials = default;
			var core = parts[(int)ConstructPart.Core].Item;
			var chassis = parts[(int)ConstructPart.Chassis];
			var joints = parts[(int)ConstructPart.Joints];
			bool complete = QuotePart(pack, ConstructPart.Chassis, parts[(int)ConstructPart.Chassis], costs, out string frame,includeSlots:false)
				&& QuotePart(pack, ConstructPart.Core, parts[(int)ConstructPart.Core], costs, out string power)
				&& QuotePart(pack, ConstructPart.Joints, parts[(int)ConstructPart.Joints], costs, out string limbs)
				&& ConstructMaterials.TryAssemble(frame, power, limbs, out materials, core == null ? AnimationCoreMaterials.RecipeVersion : CoreRecipeVersion(core),
					chassis.Item == null ? chassis.Plates ?? "" : Plating(chassis.Item), joints.Item == null || ResinJoints(joints.Item),
					LegacyPartFlags(chassis.Item, ConstructPart.Chassis) | LegacyPartFlags(core, ConstructPart.Core) | LegacyPartFlags(joints.Item, ConstructPart.Joints),
					chassis.Shape, chassis.RawUnits, joints.Item == null ? joints.JointExtras : JointExtras(joints.Item));
			if (!complete || core == null && !CoreRecipeKnown(player, materials.Part(ConstructPart.Core)) || joints.Item == null && !JointRecipeKnown(player, materials.Part(ConstructPart.Joints), joints.JointExtras)) return false;
			if(chassis.Item==null) AddSlotCosts(costs,pack,0,chassis.Slots,slotBill);
			ReserveFinish(chassis,slotBill);
			int craftingRank = Tinkerer(player);
			foreach (var part in Parts)
			{
				var input = parts[(int)part];
				int rank = QualityRank(input.Item);
				if (input.Item == null || input.Additions.Length > 0) rank = Math.Max(rank, craftingRank);
				materials = materials.WithRank(part, rank);
			}
			return true;
		}

		internal static bool CanAfford(Inventory pack, Dictionary<string, int> costs)
		{
			foreach (var cost in costs)
				if (CountMaterial(pack, cost.Key) < cost.Value) return false;
			return true;
		}

		internal static string Assemble(Player player, CraftingStation station, PartInput[] parts, ItemDrop.ItemData[] modules, Inventory[] sources)
		{
			string blocked = ConstructWorkbench.Block(player, station);
			if (blocked != null) return blocked;
			var chassis = parts[(int)ConstructPart.Chassis];
			if (chassis.Item == null && !ImageKnown(player, chassis.Shape)) return "Discover the required catalyst first.";
			return CommitKit(player,parts,modules,sources);
		}

		internal static string Tinker(Player player, PartInput[] parts, ItemDrop.ItemData[] modules, Inventory[] sources)
		{
			string blocked = ConstructFeature.ConstructionBlock(player);
			if (blocked != null) return blocked;
			if (!CompanionNetwork.CanUseAbilities || CompanionAbilities.LocalRank(CompanionAbility.Tinker) == 0) return "Tinker is unavailable.";
			foreach (var part in Parts)
				if (!FinishedPart(parts[(int)part].Item, part)) return "Tinker requires three finished components.";
			return CommitKit(player, parts, modules, sources, CompanionAbilities.LocalRank(CompanionAbility.Tinker));
		}

		private static string CommitKit(Player player, PartInput[] parts, ItemDrop.ItemData[] modules, Inventory[] sources,int tinkerRank = 0)
		{
			var pack = player.GetInventory();
			var costs = new Dictionary<string, int>();
			var slotBill=new Dictionary<string,int>();
			if (!QuoteAssembly(player, pack, parts, costs, out var materials,slotBill)) return "Choose a complete plan or finished part for all three slots.";
			if (!ConstructContent.Registered(materials.Chassis)) return "This form is unavailable.";
			if (parts[(int)ConstructPart.Chassis].Item == null) ReserveCatalyst(slotBill, materials.Chassis, costs);
			if (!GatherCraftCosts(player,costs,out var inputs,slotBill,tinkerRank==0 ? ConstructWorkbench.MaterialBench : null)) return "Missing assembly materials.";

			if (!TryCreate(WoodGreydwarf.Kit, ConstructMaterials.SavedKey, materials.Code, out var result)) return "The golem kit is unavailable.";
			var form = parts[(int)ConstructPart.Chassis];
			result.m_customData[ConstructPockets.FormSlots] = (form.Item == null ? form.Slots : ConstructPockets.Purchased(form.Item, form.Shape)).ToString();
			ItemDrop.ItemData plannedForm = null;
			if(form.Item == null)
			{
				if(!CreateRemovedPart(materials,ConstructPart.Chassis,100f,out plannedForm)) return "The planned Form is unavailable.";
				var formCosts = new Dictionary<string,int>();
				if (!QuotePart(pack,ConstructPart.Chassis,form,formCosts,out _,includeSlots:false)) return "Invalid Form plan.";
				foreach (var pair in slotBill)
				{
					formCosts.TryGetValue(pair.Key,out int amount);
					formCosts[pair.Key] = amount + pair.Value - form.Shape.FixedTrophies(pair.Key, costs) - (pair.Key == BenchRecipe.Dye(form.Paint) ? 1 : 0);
				}
				FormPaint.Set(plannedForm,form.Paint);
				RecordFormBill(plannedForm, formCosts, costs, inputs);
				result.m_customData[GolemComponentSnapshot.Key(ConstructPart.Chassis)]=GolemComponentSnapshot.Capture(plannedForm);
			}
			int capacity=form.Item==null ? form.Slots : ConstructPockets.Total(form.Item,form.Shape);
			var seen=new HashSet<ItemDrop.ItemData>();
			var unique=new HashSet<ModuleKind>();
			for(int i=0;i<modules.Length;i++)
			{
				var module=modules[i];
				if(module==null) continue;
				var source=sources?[i] ?? pack;
				var kind=ConstructModules.ItemKind(module);
				if(i>=capacity || kind==ModuleKind.Empty || !source.ContainsItem(module) || !seen.Add(module)) return "A fitted module or slot is unavailable.";
				if(ModuleDefinition.All.TryGetValue(kind,out var def) && def.Unique && !unique.Add(kind)) return "Only one "+ConstructModules.Name(kind)+" can be fitted.";
				ConstructModules.PutInKit(module,result,i);
				inputs.Add(new Spend(module,1,source));
			}
			foreach (var part in Parts)
				{
				if (parts[(int)part].Item != null) result.m_customData[GolemComponentSnapshot.Key(part)] = GolemComponentSnapshot.Capture(parts[(int)part].Item);
				AugmentIntegrity.Write(result, AugmentIntegrity.Read(parts[(int)part].Item), AugmentIntegrity.PartKey(part));
				GolemAugments.Write(result, parts[(int)part].Item == null ? GolemAugments.Fabricate(part,player) : GolemAugments.Read(parts[(int)part].Item), GolemAugments.KeyFor(part));
			}
			var condition = parts.Select(part => part.Item == null ? 10000 : Mathf.Clamp(Mathf.FloorToInt(PartCondition(part.Item) * 100f + 0.01f), 1, 10000)).ToArray();
			if (Array.Exists(condition, value => value < 10000)) result.m_customData[KitConditionKey] = string.Join(",", condition);
			int spared = -1;
			if (tinkerRank > 0 && UnityEngine.Random.value < ConstructOperationRules.SaveChance(tinkerRank))
			{
				var eligible = Enumerable.Range(0,parts.Length).Where(i => parts[i].Item != null
					&& (i != (int)ConstructPart.Chassis || ConstructPockets.Purchased(parts[i].Item, parts[i].Shape) == 1)
					&& GolemAugments.Read(parts[i].Item).Length == 0 && AugmentIntegrity.Read(parts[i].Item) == 100).ToArray();
				if (eligible.Length > 0) spared = eligible[UnityEngine.Random.Range(0,eligible.Length)];
			}
			for (int i = 0; i < parts.Length; i++)
				if (parts[i].Item != null && i != spared) inputs.Add(new Spend(parts[i].Item, 1,parts[i].Source));
			if (!Exchange(player, inputs, result)) return "Could not fit the kit in your inventory.";
			var core = parts[(int)ConstructPart.Core];
			if (core.Item == null) RecordCoreInfusion(player, core.Additions);
			RecordAssembly(player,result,null);
			if(!player.NoCostCheat() && TryKit(result,out var assembled))
				Chronicle.Record(player)?.Observe(1,1,0,assembled.Chassis.Id+1,ChronicleFact.Designs);
			return null;
		}

		internal static void RecordAssembly(Player player,ItemDrop.ItemData kit,ItemDrop.ItemData[] replacements)
		{
			if(!Chronicle.Enabled || player.NoCostCheat() || KitMissing(kit)!=0) return;
			int highest=0,sevens=0;
			bool installedSeven=false;
			foreach(var part in Parts)
			{
				if(!GolemAugments.Decode(GolemAugments.Read(kit,GolemAugments.KeyFor(part)),out var rolls)) return;
				bool installed=replacements==null || replacements[(int)part]!=null;
				foreach(var roll in rolls)
				{
					if(installed) highest=Math.Max(highest,roll.Tier);
					if(roll.Tier==7){sevens++;installedSeven|=installed;}
				}
			}
			if(highest>0) Chronicle.LocalActivity(player,"peak.augment",highest);
			if(installedSeven && sevens>=3) Chronicle.LocalActivity(player,"mythic.perfection_stone");
		}

		private static bool GatherCraftCosts(Player player, Dictionary<string, int> costs, out List<Spend> spends,Dictionary<string,int> fixedCosts=null,CraftingStation nearby=null)
		{
			var pack = player.GetInventory();
			if (!GatherCosts(pack, costs, out spends,nearby)) return false;
			float strength = SubclassRules.Strength(Tinkerer(player));
			if (strength == 0f) return true;

			var discounted = new Dictionary<string, int>();
			foreach (var cost in costs)
			{
				int fixedCount=0;
				fixedCosts?.TryGetValue(cost.Key,out fixedCount);
				int keep = ConstructOperationRules.MaterialsSaved(Math.Max(0,cost.Value-fixedCount), () => UnityEngine.Random.value, strength);
				if (cost.Value > keep) discounted.Add(cost.Key, cost.Value - keep);
			}
			return GatherCosts(pack, discounted, out spends,nearby);
		}

		internal static bool CraftModule(Player player, IEnumerable<(string Prefab, int Count)> ingredients, ItemDrop.ItemData module)
		{
			var costs = ingredients.ToDictionary(cost => cost.Prefab, cost => cost.Count);
			int rank = CompanionAbilities.LocalRank(CompanionAbility.StorageModule);
			if (!CompanionNetwork.CanUseAbilities || rank < 1) return false;
			foreach (var key in costs.Keys.ToArray()) costs[key] = ModuleRules.Quantity(costs[key], rank);
			if (!GatherCraftCosts(player,costs,out var inputs,nearby:ConstructWorkbench.MaterialBench)) return false;
			ConstructModules.SetReceipt(module, inputs.GroupBy(s => Utils.GetPrefabName(s.Stack.m_dropPrefab)).Select(g => (g.Key, g.Sum(s => s.Count))));
			module.m_customData[ConstructModules.InstanceId] = Guid.NewGuid().ToString("N");
			var kind = ConstructModules.ItemKind(module);
			if (ModuleDefinition.All.ContainsKey(kind) && UnityEngine.Random.Range(0,100) < ModuleRules.GoldChance(rank)
				&& !ConstructModules.SetGildedAppearance(module,kind)) return false;
			if (!Exchange(player, inputs, module)) return false;
			Chronicle.LocalActivity(player, "artificer.modules_crafted");
			if(!player.NoCostCheat() && ModuleDefinition.All.ContainsKey(kind))
				Chronicle.Record(player)?.Observe(1,1,0,(int)kind,ChronicleFact.Modules);
			return true;
		}

		private static bool GatherCosts(Inventory pack, Dictionary<string, int> costs, out List<Spend> spends,CraftingStation nearby=null)
		{
			spends = new List<Spend>();
			var sources=NearbyBenchCraft.Supplies(pack,nearby,true).ToArray();
			foreach(var cost in costs)
			{
				int remaining=cost.Value;
				foreach(var source in sources)
				{
					if(remaining==0) break;
					foreach(var stack in source.GetAllItems())
					{
						if(stack.m_equipped || !Deployment.IsItem(stack,cost.Key)) continue;
						int count=Math.Min(remaining,stack.m_stack);
						if(count<=0) continue;
						spends.Add(new Spend(stack,count,source));
						remaining-=count;
						if(remaining==0) break;
					}
				}
				if(remaining>0) return false;
			}
			return true;
		}

		private readonly struct Spend
		{
			internal readonly ItemDrop.ItemData Stack;
			internal readonly int Count;
			internal readonly Inventory Source;
			internal Spend(ItemDrop.ItemData stack, int count, Inventory source=null) { Stack = stack; Count = count; Source=source; }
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

		private static void ReserveCatalyst(Dictionary<string,int> reserved, ConstructChassis shape, Dictionary<string,int> costs)
		{
			Reserve(shape.Catalyst);
			if (shape.Troll) Reserve(ConstructChassis.FrostTrophy);
			void Reserve(string catalyst)
			{
				int amount = shape.FixedTrophies(catalyst, costs);
				if (amount == 0) return;
				reserved.TryGetValue(catalyst, out int count);
				reserved[catalyst] = count + amount;
			}
		}

		// The owner of the crafting inventory commits the result. Attribute shared material
		// savings to the planned frame first, never to fixed catalyst or slot purchases.
		private const string PaidPrefix = "KC.Form.Paid.";
		private static void ReserveFinish(PartInput form, Dictionary<string,int> bill)
		{
			if (bill == null || form.Item != null || form.Paint == 0) return;
			string dye = BenchRecipe.Dye(form.Paint);
			bill.TryGetValue(dye,out int prior);
			bill[dye] = prior + 1;
		}

		private static void RecordFormBill(ItemDrop.ItemData item, Dictionary<string,int> form,
			Dictionary<string,int> combined, List<Spend> spends)
		{
			var raw = ConstructMaterials.MaterialCosts(item.m_customData[PartKey] + Plating(item)).ToDictionary(x=>x.Prefab,x=>x.Count);
			// Salvage seeds the historical default. Override it before recording the actual trophy.
			if (FrameShape(item)?.BilledCatalyst(form) == ConstructChassis.FrostTrophy)
				item.m_customData[PaidPrefix + ConstructChassis.ForestTrophy] = "0";
			foreach (var line in form)
			{
				int spent = spends.Where(x => Deployment.IsItem(x.Stack,line.Key)).Sum(x=>x.Count);
				raw.TryGetValue(line.Key,out int eligible);
				int saved = Math.Min(eligible, Math.Max(0,combined[line.Key]-spent));
				int paid = line.Value - saved - (line.Key == BenchRecipe.Dye(FormPaint.Read(item)) ? 1 : 0);
				if (paid > 0 || eligible > 0) item.m_customData[PaidPrefix + line.Key] = paid.ToString();
			}
		}

		private static bool Exchange(Player player, List<Spend> inputs, ItemDrop.ItemData result, Action finalize = null)
		{
			var pack = player.GetInventory();
			var refund = new List<(Inventory Source, ItemDrop.ItemData Stack, int Count, Vector2i Position)>(inputs.Count);
			bool committed = false;
			try
			{
				foreach (var input in inputs)
				{
					var source=input.Source ?? pack;
					int count=input.Stack.m_stack;
					var position=input.Stack.m_gridPos;
					if (!source.ContainsItem(input.Stack) || count<input.Count || !source.RemoveItem(input.Stack,input.Count)) return false;
					refund.Add((source,input.Stack,count,position));
				}
				finalize?.Invoke();
				committed = result == null || pack.AddItem(result);
				if (committed && result != null) SubclassProgress.PersonalPractice(player, CompanionKind.Construct, Subclass.Tinkerer);
				return committed;
			}
			finally
			{
				if (!committed)
					for(int i=refund.Count-1;i>=0;i--)
					{
						var original=refund[i];
						original.Stack.m_stack=original.Count;
						original.Stack.m_gridPos=original.Position;
						if(!original.Source.ContainsItem(original.Stack)) original.Source.GetAllItems().Add(original.Stack);
						ConstructStorage.Changed(original.Source,true,false);
					}
			}
		}
	}
}
