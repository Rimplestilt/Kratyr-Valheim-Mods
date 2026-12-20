using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	[BepInPlugin(Guid, Name, Version)]
	[BepInDependency("com.jotunn.jotunn", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(Leadership.BalrondGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(ProviderCompatibility.LetMeTameYou, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(ProviderCompatibility.Zephyrfit, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(ProviderCompatibility.AdventureBackpacks, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("MidnightsFX.StarLevelSystem", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(CreaturePageModifiers.EliteGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(ProgressionPatches.EpicLootGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(RecallNetwork.GreatestPortalGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(MountMobility.BalrondGuid, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("blacks7ar.MagicPlugin", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("balrond.astafaraios.BalrondSecondChance", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(FeedingTroughCompatibility.Guid, BepInDependency.DependencyFlags.SoftDependency)]
	public sealed class Plugin : BaseUnityPlugin
	{
		public const string Guid = "com.kratyr.companions", Name = "Kratyr Companions", Version = "0.34.61";
		internal static CompanionConfig Settings;
		internal static ManualLogSource Log;
		internal static bool Active;
		private Harmony harmony;
		private float nextTick;
		private bool inWorld;
		private void Awake()
		{
			Log = Logger; Settings = new CompanionConfig(Config);
			if (!Settings.Enabled.Value) return;
			TamedProgression.Config = new TamedProgressionConfig(Config);
			CreatureTraining.Config = new CreatureTrainingConfig(Config);
			Specializations.Config = new SpecializationConfig(Config);
			PlayerResurrection.Config = new PlayerResurrectionConfig(Config);
			if (!GameAccess.Ready) { Logger.LogError("Companion API probe failed; no patches installed. Send LogOutput.log and the game assembly."); return; }
			try
			{
				harmony = new Harmony(Guid);
				CreaturePatches.Install(harmony);
				harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNetScene), "Awake"),
					postfix: new HarmonyMethod(typeof(Plugin), nameof(RegisterPrices)) { priority = Priority.Last });
				try { CompanionMenu.InstallPauseGuide(harmony); }
				catch(Exception ex) { Logger.LogWarning("Pause menu Compendium unavailable. "+ex.Message); }
				Chronicle.Install(harmony);
				CreatureNames.Install(harmony);
				RosterIndex.Install(harmony);
				NeckRecovery.Install(harmony);
				CompanionCollision.Install(harmony);
				StaffCastingPatches.Install(harmony);
				BehaviorPatches.Install(harmony);
				try { FollowerNavigation.InstallGates(harmony); }
				catch (Exception ex) { Logger.LogWarning("Open gate recovery unavailable: " + ex.Message); }
				try { CompanionVolume.Install(harmony); }
				catch (Exception ex) { Logger.LogWarning("Companion audio unavailable: " + ex.Message); }
				BeastUtilities.Install(harmony);
				AbilityWork.Probe();
				AbilityWork.InstallFollowWork(harmony);
				AbilityUi.Install(harmony);
				FollowerMap.Install(harmony);
				LeadershipAbilities.Install(harmony);
				WardenCargo.Install(harmony);
				FeedingTroughCompatibility.Install(harmony);
				ProviderCompatibility.Install(harmony);
				Leadership.Register(harmony);
				Specializations.Register();
				SpecializationPatches.Install(harmony);
				TamingExperience.Register(harmony);
				ProgressionPatches.Install(harmony);
				BondSpeedPatches.Install(harmony);
				Beastmaster.Install(harmony);
				CombatTraining.Install(harmony);
				SummonDamageTrace.Install(harmony);
				try { MountMobility.Install(harmony); }
				catch (Exception ex) { Logger.LogWarning("Mount mobility unavailable: " + ex.Message); }
				try { RecallNetwork.InstallFollowerTravel(harmony); }
				catch (Exception ex) { Logger.LogWarning("Follower travel unavailable: " + ex.Message); }
				CreaturePageSex.Probe();
				try { CreaturePageModifiers.Probe(); }
				catch (Exception ex) { Logger.LogWarning("Creature Page modifier integration unavailable. " + ex.Message); }
				if (Chainloader.PluginInfos.ContainsKey("com.jotunn.jotunn"))
				{
					try { PresentationText.Install(); } catch (Exception ex) { Logger.LogWarning("Temperament translations unavailable: " + ex.Message); }
					RecallContent.Install(harmony);
					CommandStaff.Install(harmony);
					ConstructFeature.Install(Config);
				}
				SummonLifetimePatches.Install(harmony);
				FadingPatches.Install(harmony);
				SoulEssence.Install(harmony);
				PlayerResurrectionPatches.Install(harmony);
				SoulWardVisual.Install(harmony);
				Active = true;
				Logger.LogInfo(Name + " " + Version + " loaded.");
			}
			catch (Exception ex) { harmony?.UnpatchSelf(); Logger.LogError("Initialization failed; disabled: " + ex); }
			if (Active)
			{
				try { GameAccess.InstallInspection(); }
				catch (Exception ex) { Logger.LogWarning("Creature inspection command unavailable: " + ex.Message); }
				try { CreatureTraining.InstallTestCommands(); KeeperTools.Install(Config); }
				catch (Exception ex) { Logger.LogWarning("Training test commands unavailable: " + ex.Message); }
				try { TamedProgression.InstallOffspringRepair(); }
				catch (Exception ex) { Logger.LogWarning("Offspring repair command unavailable: " + ex.Message); }
			}
		}
		private static void RegisterPrices(ZNetScene __instance)
		{
			var names = new List<string>();
			foreach (var prefab in __instance.m_prefabs)
				if (prefab && prefab.name.Contains("_Variant_")) names.Add(prefab.name);
			Settings.Costs.RegisterVariants(names);
		}
		private void Start() { if(Active) OriginRuntime.Probe(); }
		private void Update()
		{
			if (!Active) return;
			try
			{
				if (ZNet.instance == null)
				{
					if (inWorld) ResetWorld();
					return;
				}
				inWorld = true;
				Run(PerformanceTrace.Frame);
				Run(CompanionNetwork.Register);
				Run(SummonLifetime.UpdateRestSustain);
				if (Time.unscaledTime >= nextTick)
				{
					nextTick = Time.unscaledTime + 0.25f;
					Run(CreatureTraining.PollHost);
					if (CompanionNetwork.IsHost) Run(PollSpecializations);
					Run(Leadership.Tick);
					Run(Specializations.SyncLevels);
					Run(FollowerMapPicker.SyncColor);
					Run(CompanionVolume.Bind);
					Run(PlayerAbilityCooldowns.Bind);
					Run(CompanionAbilities.Tick);
					Run(LeadershipAbilities.Tick);
					Run(SummonActions.Tick);
					Run(CompanionNetwork.Tick);
					Run(BeastConditioning.Tick);
					Run(WardenRations.TickHandFeeding);
					Run(SummonLifetime.Tick);
					Run(Construct.CheckAutoCharge);
					Run(SoulEssence.Tick);
					Run(Deployment.Tick);
					Run(CompanionNetwork.TickCombatTraining);
					Run(CombatTraining.Tick);
					Run(RecallNetwork.Tick);
					Run(WardenCargo.UpdateCargoEdits);
					Run(CompanionInspection.Tick);
					Run(ExperienceArchive.Tick);
					Run(Construct.UpdatePendingService);
					Run(ConstructRepairSupplies.Tick);
					Run(TamedProgression.Tick);
					Run(ProgressionPatches.CheckStarPools);
				}
				Run(CompanionFading.Tick);
				if (Time.timeScale > 0f) Run(PlayerResurrection.Update);
				Run(Construct.OilInput);
				Run(StaffSocket.Tick);
				Run(LeadershipAbilities.CheckMountedHold);
				Run(CommandStaff.Update);
				Run(ConstructWorkbench.Update);
				Run(CompanionMenu.Update);
				Run(CompanionMenu.UpdateMilestoneToast);
				Run(AbilityUi.Update);
				Run(SubclassProgress.Tick);
				Run(FollowerHud.Update);
				Run(SummonAuras.Tick);
				Run(CompanionOverhead.Update);
				Run(FollowerMap.Update);
			}
			catch (Exception ex) { ReportFault("world update", ex); }
		}
		private static readonly Dictionary<Action, float> retry = new Dictionary<Action, float>();
		private static readonly Dictionary<string, float> lastFault = new Dictionary<string, float>();
		private static void PollSpecializations() => Specializations.Config.PollHost(Time.realtimeSinceStartup);

		private static void Run(Action step)
		{
			float next = 0f;
			if (retry.Count != 0 && retry.TryGetValue(step, out next) && Time.unscaledTime < next) return;
			try
			{
				if (PerformanceTrace.Sampling)
				{
					using (PerformanceTrace.MeasureStep(step)) step();
				}
				else step();
				if (next != 0f) retry.Remove(step);
			}
			catch (Exception ex)
			{
				retry[step] = Time.unscaledTime + 1f;
				ReportFault(step.Method.DeclaringType.Name + "." + step.Method.Name, ex);
			}
		}

		internal static void ReportFault(string system, Exception error, string context = "")
		{
			float now = Time.unscaledTime;
			if (lastFault.TryGetValue(system, out float last) && now - last < 30f) return;
			lastFault[system] = now;
			Log.LogError($"{system} {context}: {error}");
		}
		private void LateUpdate() { if (Active) ComponentStoragePanel.Tick(); if (Active && CompanionMenu.CapturesCursor) CompanionMenu.UnlockCursor(); }
		private void OnGUI()
		{
			if (!Active) return;
			FollowerHud.Draw();
			CommandStaff.DrawMarks();
			StaffSocket.Draw();
			CompanionMenu.Draw();
			CompanionMenu.DrawMilestoneToast();
			AbilityUi.Draw();
			ConstructWorkbench.Draw();
			PlayerResurrection.Draw();
			CompanionMenu.DrawStaffMenu();
		}
		private void OnDestroy() { Active = false; ResetWorld(); CompanionMenu.DisposePauseGuide(); CompanionMenu.DisposeStyles(); TemperamentIcons.Clear(); StaffMarkIcon.Clear(); SoulWardVisual.Dispose(); ConstructFeature.Uninstall(); harmony?.UnpatchSelf(); }
		private void ResetWorld()
		{
			inWorld = false;
			KeeperTools.Reset();
			Chronicle.Reset();
			retry.Clear();
			lastFault.Clear();
			PerformanceTrace.Reset();
			nextTick = 0f;
			CompanionMenu.Close();
			CompanionMenu.ResetGuideSession();
			ConstructWorkbench.Close();
			ConstructWorkbench.StopAssembly();
			PersonalGolemStorage.Reset();
			Construct.ClearPendingService();
			ConstructRepairSupplies.Reset();
			StaffSocket.Reset();
			CommandStaff.Reset();
			AbilityUi.Reset();
			RemovedCompanions.Reset();
			CompanionVolume.Reset();
			CompanionAbilities.Reset();
			FollowerHud.Reset();
			CompanionActivity.Clear();
			CompanionOverhead.Reset();
			FollowerMap.Reset();
			CompanionNetwork.Reset();
			RecallNetwork.Reset();
			TamedProgression.ResetWorld();
			MountMobility.Reset();
			FollowerNavigation.Reset();
		}
		internal static void Notify(string text, MessageHud.MessageType channel = MessageHud.MessageType.Center)
		{
			CompanionMenu.Status = text;
			Log.LogInfo(text);
			if (MessageHud.instance != null) MessageHud.instance.ShowMessage(channel, text);
		}
	}
}
