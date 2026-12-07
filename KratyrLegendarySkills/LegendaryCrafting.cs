using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Kratyr.LegendarySkills
{
	[HarmonyPatch(typeof(InventoryGui), "DoCrafting", typeof(Player))]
	internal static class LegendaryCrafting
	{
		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> source, MethodBase __originalMethod)
		{
			var code = source.ToList();
			const BindingFlags members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
			var upgrade = typeof(InventoryGui).GetField("m_craftUpgradeItem", members);
			var refresh = typeof(InventoryGui).GetMethod("UpdateCraftingPanel", members, null, new[] { typeof(bool) }, null);
			var refreshSites = code.Where(i => i.Calls(refresh)).ToArray();
			var stores = Enumerable.Range(0, code.Count - 1)
				.Where(index => code[index].operand is MethodInfo call && call.DeclaringType == typeof(Inventory)
					&& call.Name == nameof(Inventory.AddItem) && call.ReturnType == typeof(ItemDrop.ItemData))
				.Select(index => code[index + 1]).ToArray();
			// The native paths store the actual output in one local. The panel refresh is reached after resource consumption.
			if (upgrade == null || refreshSites.Length != 1 || stores.Length != 4
				|| stores[0].operand is not LocalBuilder output || output.LocalType != typeof(ItemDrop.ItemData)
				|| stores.Any(i => i.opcode != OpCodes.Stloc_S || !Equals(i.operand, output)))
			{
				KratyrLegendarySkills.Instance?.AdminWarn("Legendary crafting bonus did not match " + __originalMethod.Name + ".");
				return code;
			}
			int indexToInsert = code.IndexOf(refreshSites[0]);
			var loadPlayer = new CodeInstruction(OpCodes.Ldarg_1);
			loadPlayer.labels.AddRange(refreshSites[0].labels);
			refreshSites[0].labels.Clear();
			code.InsertRange(indexToInsert, new[]
			{
				loadPlayer, new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, upgrade),
				new CodeInstruction(OpCodes.Ldloc_S, output),
				new CodeInstruction(OpCodes.Call, typeof(LegendaryCrafting).GetMethod(nameof(AwardExtra), BindingFlags.Static | BindingFlags.NonPublic))
			});
			return code;
		}

		private static void AwardExtra(Player player, ItemDrop.ItemData upgrade, ItemDrop.ItemData crafted)
		{
			if (crafted == null || upgrade != null || !player ||
				!LegendaryBonuses.Roll(player, Skills.SkillType.Crafting, KratyrLegendarySkills.Policy.CraftingBonusPerLevel)) return;
			var inventory = player.GetInventory();
			if (!inventory.HaveEmptySlot() && (crafted.m_shared.m_maxStackSize <= 1 || !inventory.GetAllItems().Any(item =>
				item.m_shared.m_name == crafted.m_shared.m_name && item.m_quality == crafted.m_quality
				&& item.m_worldLevel == crafted.m_worldLevel && item.m_stack < item.m_shared.m_maxStackSize))) return;
			var extra = crafted.Clone();
			extra.m_stack = 1;
			extra.m_equipped = false;
			if (inventory.AddItem(extra)) player.Message(MessageHud.MessageType.TopLeft, "Legendary craft: +1 " + crafted.m_shared.m_name);
		}
	}
}
