using System;
using System.Collections;
using System.Collections.Generic;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class FeedingTroughCompatibility
	{
		internal const string Guid = "cartur.feedingtrough";
		private static readonly int BaitKey = "KratyrCompanions.FeedingTroughBait".GetStableHashCode();
		private static IList troughs;
		private static readonly HashSet<string> displayEggs = new HashSet<string>();
		private static Vector3 baitPosition;

		internal static void Install(Harmony harmony)
		{
			if (!Chainloader.PluginInfos.TryGetValue(Guid, out var plugin) || !plugin.Instance) return;
			try
			{
				var assembly = plugin.Instance.GetType().Assembly;
				var trough = assembly.GetType("CarturFeedingTrough.Trough");
				if (trough == null || !typeof(Component).IsAssignableFrom(trough)) return;
				troughs = AccessTools.DeclaredField(trough, "All")?.GetValue(null) as IList;
				if (AccessTools.DeclaredField(trough, "BaitLocalPosition")?.GetValue(null) is Vector3 position)
					baitPosition = position;
				else troughs = null;
				var strip = AccessTools.DeclaredMethod(trough, "Strip", new[] { typeof(GameObject) });
				if (strip?.IsStatic == true && strip.ReturnType == typeof(void))
					harmony.Patch(strip, postfix: new HarmonyMethod(typeof(FeedingTroughCompatibility), nameof(DisableDisplayEggGrowth)));
				var feeding = assembly.GetType("CarturFeedingTrough.TroughFeeding");
				var take = feeding == null ? null : AccessTools.DeclaredMethod(feeding, "TakeBait",
					new[] { trough, typeof(Container), typeof(Inventory), typeof(ItemDrop.ItemData) });
				if (take?.IsStatic == true && take.ReturnType == typeof(ItemDrop))
					harmony.Patch(take, postfix: new HarmonyMethod(typeof(FeedingTroughCompatibility), nameof(MarkBait)));
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Feeding trough compatibility unavailable: " + ex.Message); }
		}

		private static void DisableDisplayEggGrowth(GameObject __0)
		{
			// Strip has removed the network view and item from the trough's display copy.
			foreach (var egg in __0.GetComponentsInChildren<EggGrow>(true))
			{
				if (egg.GetComponent<ZNetView>() || egg.GetComponent<ItemDrop>()) continue;
				egg.CancelInvoke("GrowUpdate");
				egg.enabled = false;
				string prefab = Utils.GetPrefabName(egg.gameObject);
				if (displayEggs.Add(prefab)) Plugin.Log.LogInfo($"Disabled breeding on trough display copy of {prefab} at {egg.transform.position}.");
			}
		}

		private static void MarkBait(ItemDrop __result)
		{
			var data = GameAccess.Data(__result);
			if (data?.IsOwner() == true) data.Set(BaitKey, true);
		}

		internal static bool IsBait(ZDO data, ItemDrop drop)
		{
			if (data?.GetBool(BaitKey, false) == true) return true;
			if (troughs == null || !drop) return false;
			// Protect bait that was already in a save before the spawn hook marked new offerings.
			var position = drop.transform.position;
			for (int i = 0; i < troughs.Count; i++)
			{
				if (troughs[i] is not Component trough || !trough || (trough.transform.position - position).sqrMagnitude > 2.25f) continue;
				Vector3 local = trough.transform.InverseTransformPoint(position) - baitPosition;
				if (Mathf.Abs(local.x) <= 0.85f && Mathf.Abs(local.z) <= 0.24f && local.y is >= -0.09f and <= 0.25f) return true;
			}
			return false;
		}
	}
}
