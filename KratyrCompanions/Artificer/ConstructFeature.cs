using System;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using HarmonyLib;

namespace Kratyr.Companions
{
	internal static class ConstructFeature
	{
		internal const string LegacyPlugin = "com.kratyr.artificer";
		private static ConfigEntry<bool> enabled;
		private static ConfigEntry<float> passiveHealing;
		private static Harmony patches;
		internal static bool LocalEnabled => enabled?.Value == true;
		internal static float LocalPassiveHealing => passiveHealing?.Value ?? 0f;
		internal static bool Enabled => CompanionNetwork.ConstructBuilding;
		internal static float PassiveHealing => CompanionNetwork.ConstructRecovery;
		internal static bool Available => Plugin.Active && ConstructContent.Ready && ZNet.instance && CompanionNetwork.HasMovementSettings;

		internal static void Install(ConfigFile config)
		{
			AugmentBalance.Bind(config);
			enabled = config.Bind("Artificer (WIP)", "EnableConstruction", true,
				"Allow Artificer workbench fabrication and deployment. Saved golems stay registered when this is off.");
			passiveHealing = config.Bind("Artificer (WIP)", "PassiveHealingPercentPerMinute", 0f,
				new ConfigDescription("Percent of maximum HP restored per loaded minute outside combat. Zero requires active healing.",
					new AcceptableValueRange<float>(0f, 10f)));
			patches = new Harmony(Plugin.Guid + ".artificer");
			try
			{
				ConstructPatches.Install(patches);
				ConstructCommands.Install();
				ConstructContent.Install();
			}
			catch (Exception ex)
			{
				Uninstall();
				Plugin.Log.LogWarning("Artificer initialization failed: " + ex.Message);
			}
		}

		internal static void Uninstall()
		{
			if (patches == null) return;
			ConstructContent.Uninstall();
			patches.UnpatchSelf();
			patches = null;
		}

		internal static bool LegacyInstalled => Chainloader.PluginInfos.ContainsKey(LegacyPlugin);

		internal static bool CanOperate(Player player) => Available
			&& player && player == Player.m_localPlayer && player.GetPlayerID() != 0 && !player.IsDead()
			&& !PlayerResurrection.Downed(player) && !player.InIntro() && !player.IsTeleporting();

		internal static string ConstructionBlock(Player player)
		{
			if (!ConstructContent.Ready) return "$kc_artificer_build_baseline";
			if (!Available) return "Waiting for Companions host settings.";
			if (!CanOperate(player)) return "$kc_artificer_build_player";
			if (!Enabled) return "$kc_artificer_build_disabled";
			return player.NoCostCheat() ? "$kc_artificer_build_cost" : null;
		}
	}
}
