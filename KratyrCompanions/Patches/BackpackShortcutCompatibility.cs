using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace Kratyr.Companions
{
	internal static class BackpackShortcutCompatibility
	{
		private static AccessTools.FieldRef<ConfigEntry<KeyboardShortcut>> openKey;
		private static FieldInfo outwardMode;

		internal static void Install(Harmony harmony)
		{
			if (!Chainloader.PluginInfos.TryGetValue(ProviderCompatibility.AdventureBackpacks, out var mod) ||
				mod.Metadata.Version.ToString() != "2.4.8") return;
			try
			{
				var assembly = mod.Instance.GetType().Assembly;
				var patches = assembly.GetType("AdventureBackpacks.Patches.InventoryGuiPatches", true);
				var registry = assembly.GetType("AdventureBackpacks.Configuration.ConfigRegistry", true);
				var show = AccessTools.DeclaredMethod(patches, "DetectInputToShow", new[] { typeof(Player), typeof(InventoryGui) });
				var open = AccessTools.DeclaredField(registry, "HotKeyOpen");
				outwardMode = AccessTools.DeclaredField(registry, "OutwardMode");
				if (show?.ReturnType != typeof(bool) || !show.IsStatic ||
					open?.FieldType != typeof(ConfigEntry<KeyboardShortcut>) || outwardMode?.FieldType != typeof(ConfigEntry<bool>))
					return;
				openKey = AccessTools.StaticFieldRefAccess<ConfigEntry<KeyboardShortcut>>(open);
				harmony.Patch(show, transpiler: new HarmonyMethod(typeof(BackpackShortcutCompatibility), nameof(DeferBackpackOpen)));
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Adventure Backpacks shortcut integration unavailable: " + ex.Message); }
		}

		private static IEnumerable<CodeInstruction> DeferBackpackOpen(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			bool AfterOpenCheck(CodeInstruction instruction) => instruction.opcode == OpCodes.Ldsfld && Equals(instruction.operand, outwardMode);
			int index = code.FindIndex(AfterOpenCheck);
			// This field starts the separate quick-drop check. The open-key result is already on the stack.
			if (index < 1 || code.Count(AfterOpenCheck) != 1 || code[index - 1].opcode != OpCodes.Ldc_I4_1)
			{
				Plugin.Log.LogWarning("Adventure Backpacks open-key layout changed.");
				return code;
			}
			var player = new CodeInstruction(OpCodes.Ldarg_0);
			code[index].MoveLabelsTo(player);
			code.Insert(index, player);
			code.Insert(index + 1, new CodeInstruction(OpCodes.Call,
				AccessTools.DeclaredMethod(typeof(BackpackShortcutCompatibility), nameof(AllowBackpackOpen))));
			return code;
		}

		private static bool AllowBackpackOpen(bool pressed, Player player)
			=> pressed && (openKey() == null || !CompanionMenu.HandlesSharedInspectKey(player, openKey().Value.MainKey));
	}
}
