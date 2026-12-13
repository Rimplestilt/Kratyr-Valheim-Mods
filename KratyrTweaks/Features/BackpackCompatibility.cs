using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Item = ItemDrop.ItemData;

namespace KratyrTweaks.Features
{
	internal static class BackpackCompatibility
	{
		internal const string Guid = "vapok.mods.adventurebackpacks";
		private static readonly ConditionalWeakTable<Item, Item.SharedData> privateData = new();
		private static readonly MethodInfo clone = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
		private static Func<string, bool> isBag;
		private static PropertyInfo componentItem;
		private static Action<Inventory> recalculate;
		private static readonly HashSet<Inventory> changed = new();
		private static Inventory pending;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || !plugin.Instance ||
				!config.Bind("Compatibility", "AdventureBackpackWeight", true,
					"Isolate backpack equipment effects per item and refresh carried weight after backpack changes. Restart to apply.").Value) return;

			var assembly = plugin.Instance.GetType().Assembly;
			var bags = assembly.GetType("AdventureBackpacks.Assets.Backpacks", true);
			var component = assembly.GetType("AdventureBackpacks.Components.BackpackComponent", true);
			var effects = AccessTools.DeclaredMethod(bags, "UpdateStatusEffects", new[] { typeof(Item) });
			var save = AccessTools.DeclaredMethod(component, "Save", Type.EmptyTypes);
			var load = AccessTools.DeclaredMethod(component, "Load", Type.EmptyTypes);
			var deserialize = AccessTools.DeclaredMethod(component, "Deserialize", new[] { typeof(string) });
			componentItem = AccessTools.Property(component, "Item");
			if (effects == null || save == null || load == null || deserialize == null ||
				AccessTools.DeclaredField(component, "_backpackInventory")?.FieldType != typeof(Inventory) ||
				 componentItem?.PropertyType != typeof(Item) || clone == null)
			{
				log.LogWarning("Adventure Backpacks hooks unavailable. Skipping backpack weight compatibility.");
				return;
			}
			isBag = (Func<string,bool>)AccessTools.DeclaredMethod(bags, "IsBackpackType", new[] { typeof(string) })
				.CreateDelegate(typeof(Func<string,bool>));
			recalculate = (Action<Inventory>)AccessTools.DeclaredMethod(typeof(Inventory), "UpdateTotalWeight", Type.EmptyTypes)
				.CreateDelegate(typeof(Action<Inventory>));
			harmony.Patch(effects, prefix: new HarmonyMethod(typeof(BackpackCompatibility), nameof(BeforeEffects)));
			var refresh = new HarmonyMethod(typeof(BackpackCompatibility), nameof(AfterContents));
			foreach (var method in new[] { save, load, deserialize }) harmony.Patch(method, postfix: refresh);
			log.LogInfo("Adventure Backpacks per-item effects and carried weight refresh enabled.");
		}

		private static void BeforeEffects(Item __0)
		{
			if (__0?.m_shared != null && isBag(__0.m_shared.m_name)) Isolate(__0);
		}

		// Adventure Backpacks replaces the equip effect on SharedData before its own
		// teleportability check. Two different qualities can still share that object.
		private static void Isolate(Item item)
		{
			if (privateData.TryGetValue(item, out var previous) && ReferenceEquals(previous, item.m_shared)) return;
			var copy = (Item.SharedData)clone.Invoke(item.m_shared, null);
			privateData.Remove(item);
			privateData.Add(item, copy);
			item.m_shared = copy;
		}

		// This callback runs after both deserialization and saves. Wait until the
		// inventory transaction finishes, including any nested weight calculations.
		private static void AfterContents(object __instance, Inventory ____backpackInventory)
		{
			var player = Player.m_localPlayer;
			if (!player || ____backpackInventory == null) return;
			var pack = player.GetInventory();
			if (pack == null || ReferenceEquals(pack, ____backpackInventory) ||
				!(componentItem.GetValue(__instance) is Item item) || !pack.ContainsItem(item)) return;
			if (!ReferenceEquals(pending, pack)) changed.Clear();
			changed.Add(____backpackInventory);
			pending = pack;
		}

		internal static void Flush()
		{
			if (pending == null) return;
			var pack = pending;
			pending = null;
			var player = Player.m_localPlayer;
			var contents = new Inventory[changed.Count];
			changed.CopyTo(contents);
			changed.Clear();
			if (!player || !ReferenceEquals(pack, player.GetInventory())) return;
			RefreshWeights(pack, contents, recalculate);
		}

		// Rebuild inner totals first. The normal item weight method applies the
		// configured multiplier, so never add a separate backpack charge.
		private static void RefreshWeights(Inventory pack, Inventory[] contents, Action<Inventory> update)
		{
			foreach (var inventory in contents) update(inventory);
			update(pack);
		}
	}
}
