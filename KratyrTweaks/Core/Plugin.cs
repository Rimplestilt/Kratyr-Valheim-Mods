using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using KratyrTweaks.Features;

namespace KratyrTweaks.Core
{
	[BepInDependency(BackpackCompatibility.Guid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(GrowthCoats.FurGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(ComfortHud.OtherGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInPlugin(PluginGuid, PluginName, PluginVersion)]
	[BepInDependency(CreatureNames.ZephyrGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(CreatureNames.StarGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(CreatureNames.EliteGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(SendBudgetCompatibility.NetworkGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(SendBudgetCompatibility.SteadyGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(FurnitureCompatibility.FurnitureGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(SkeletonArsenalCompatibility.RandomizerGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(SkeletonArsenalCompatibility.PackGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(MagicSupremacyCompatibility.MagicGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(PapayonCompatibility.Guid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(TweakStatsCompatibility.Guid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(FlooringCompatibility.FlooringGuid, BepInDependency.DependencyFlags.SoftDependency)]
	public sealed class Plugin : BaseUnityPlugin
	{
		public const string PluginGuid = "com.kratyr.tweaks";
		public const string PluginName = "Kratyr Tweaks";
		public const string PluginVersion = "0.4.3";

		internal static ConfigEntry<bool> AlwaysShowStamina { get; private set; }
		internal static ConfigEntry<bool> AlwaysShowEitr { get; private set; }
		private Harmony harmony;

		private void Awake()
		{
			AlwaysShowStamina = Config.Bind("HUD", "AlwaysShowStamina", true,
				"Keep the vanilla stamina bar visible, even when full. Disable for normal visibility.");
			AlwaysShowEitr = Config.Bind("HUD", "AlwaysShowEitr", true,
				"Keep the vanilla Eitr bar visible when available. Disable for normal visibility.");

			harmony = new Harmony(PluginGuid);
			int installed = HudVisibility.Install(harmony, Logger);
			Logger.LogInfo($"{PluginName} {PluginVersion}: {installed}/2 HUD patches installed.");
			if (TombstoneEquip.Install(harmony, Logger))
				TombstonePolicy.Install(Config, harmony, Logger);
			CreatureNames.Install(Config, Logger);
			InstallCompatibility(SendBudgetCompatibility.Install);
			InstallCompatibility(FurnitureCompatibility.Install);
			InstallCompatibility(SkeletonArsenalCompatibility.Install);
			InstallCompatibility(MagicSupremacyCompatibility.Install);
			InstallCompatibility(FlooringCompatibility.Install);
			InstallCompatibility(PapayonCompatibility.Install);
			InstallCompatibility(TweakStatsCompatibility.Install);
			InstallCompatibility(ZephyrfitMountRegistryCompatibility.Install);
			InstallCompatibility(GrowthCoats.Install);
			InstallCompatibility(ItemAudio.Install);
			InstallCompatibility(StationUpgrades.Install);
			InstallCompatibility(ContainerReach.Install);
			InstallCompatibility(PickupEquip.Install);
			InstallCompatibility(BackpackCompatibility.Install);
			InstallCompatibility(BossWeaponDrops.Install);
			InstallCompatibility(ComfortHud.Install);
			try { AllKeybinds.Install(Config,harmony,Logger); }
			catch (Exception ex) { Logger.LogWarning("All Keybinds unavailable. " + ex.Message); }
			try { PortalPins.Configure(Config, harmony); }
			catch (Exception ex) { Logger.LogWarning("Portal pins unavailable: " + ex.Message); }
		}

		private void InstallCompatibility(Action<ConfigFile, Harmony, ManualLogSource> install)
		{
			try { install(Config, harmony, Logger); }
			catch (Exception ex) { Logger.LogWarning($"{install.Method.DeclaringType.Name} unavailable: {ex.GetBaseException().Message}"); }
		}

		private void Update()
		{
			TombstonePolicy.FlushSettingsChange();
			PickupEquip.Update();
			BackpackCompatibility.Flush();
			PortalPins.Update();
			ComfortHud.Update();
		}

		private void OnDestroy()
		{
			TombstonePolicy.Reset();
			PickupEquip.Reset();
			PortalPins.Reset();
			ComfortHud.Reset();
			AllKeybinds.Reset();
			CreatureNames.Uninstall();
			if (harmony != null)
			{
				harmony.UnpatchSelf();
				harmony = null;
			}
		}
	}
}
