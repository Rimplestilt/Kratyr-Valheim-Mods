using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class ContainerReach
	{
		private static ConfigEntry<bool> enabled;
		private static Container pending, opened;
		private static float clickedAt, pendingDistance, openingDistance;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			enabled = config.Bind("Containers", "MatchOpenPrompt", true,
				"Keep a chest open at the distance you clicked its prompt, with 25 cm of movement tolerance. Does not extend targeting range.");
			var interact = AccessTools.DeclaredMethod(typeof(Container), "Interact", new[] { typeof(Humanoid), typeof(bool), typeof(bool) });
			var show = AccessTools.DeclaredMethod(typeof(InventoryGui), "Show", new[] { typeof(Container), typeof(int) });
			var update = AccessTools.DeclaredMethod(typeof(InventoryGui), "UpdateContainer", new[] { typeof(Player) });
			var close = AccessTools.DeclaredMethod(typeof(InventoryGui), "CloseContainer", Type.EmptyTypes);
			if (interact == null || show == null || update == null || close == null ||
				AccessTools.Field(typeof(InventoryGui), "m_autoCloseDistance")?.FieldType != typeof(float) ||
				AccessTools.Field(typeof(InventoryGui), "m_currentContainer")?.FieldType != typeof(Container))
			{
				log.LogWarning("Container reach unavailable for this game version.");
				return;
			}
			HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(ContainerReach), name);
			harmony.Patch(interact, prefix: Hook(nameof(Click)));
			harmony.Patch(show, prefix: Hook(nameof(Opening)));
			harmony.Patch(close, postfix: Hook(nameof(Closed)));
			harmony.Patch(update, prefix: Hook(nameof(BeginUpdate)), finalizer: Hook(nameof(EndUpdate)));
		}

		private static void Click(Container __instance, Humanoid __0, bool __1)
		{
			var player = Player.m_localPlayer;
			if (__1 || !enabled.Value || !player || __0 != player) return;
			pending = null;
			var hover = player.GetHoverObject();
			if (!hover || hover.GetComponentInParent<Container>() != __instance || __instance.GetComponent<TombStone>()) return;
			pending = __instance;
			clickedAt = Time.unscaledTime;
			pendingDistance = Vector3.Distance(player.transform.position, __instance.transform.position);
		}

		// Opening can arrive asynchronously. Never sample distance after the player walks away.
		private static void Opening(Container __0)
		{
			opened = null;
			if (!__0 || __0 != pending || Time.unscaledTime - clickedAt > 5f) return;
			opened = __0;
			openingDistance = pendingDistance;
			pending = null;
		}

		private static void Closed() => opened = null;

		// Scope the adjustment to the vanilla distance check, including exception paths.
		private static void BeginUpdate(Container ___m_currentContainer, ref float ___m_autoCloseDistance, out float? __state)
		{
			__state = null;
			if (!opened || opened != ___m_currentContainer || !enabled.Value) return;
			float limit = ContainerReachRules.Limit(___m_autoCloseDistance, openingDistance);
			if (limit <= ___m_autoCloseDistance) return;
			__state = ___m_autoCloseDistance;
			___m_autoCloseDistance = limit;
		}

		private static void EndUpdate(ref float ___m_autoCloseDistance, float? __state)
		{
			if (__state.HasValue) ___m_autoCloseDistance = __state.Value;
		}
	}
}
