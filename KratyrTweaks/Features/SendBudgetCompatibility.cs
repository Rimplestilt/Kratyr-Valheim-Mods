using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal enum SendBudgetMode
	{
		PreferNetworkPerformanceSystem,
		PreferSteadyFrame,
		UseModSettings
	}

	internal static class SendBudgetCompatibility
	{
		internal const string NetworkGuid = "MidnightsFX.NetworkPerformanceSystem";
		internal const string SteadyGuid = "ru.ivest.steadyframe";
		private static SendBudgetMode mode;
		private static ManualLogSource log;
		private static MethodInfo send, npsTranspiler, steadyTranspiler, steadyBudget, isMechanismActive, disableMechanism;
		private static FieldInfo ownReadMarked, steadyConfig, steadyBoost, networkWindow;
		private static object sendWindowMechanism;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource logger)
		{
			mode = config.Bind("Compatibility", "SendBudget", SendBudgetMode.PreferNetworkPerformanceSystem,
				"Select the ZDO send budget when NetworkPerformanceSystem and SteadyFrame are both installed. PreferNetworkPerformanceSystem keeps adaptive windows and SteadyFrame early delivery. PreferSteadyFrame lets its enabled portal boost use the vanilla budget. UseModSettings leaves both mods alone. Restart the host to apply.").Value;
			if (mode == SendBudgetMode.UseModSettings ||
				!Chainloader.PluginInfos.TryGetValue(NetworkGuid, out var network) || !network.Instance ||
				!Chainloader.PluginInfos.TryGetValue(SteadyGuid, out var steady) || !steady.Instance) return;

			log = logger;
			var nps = network.Instance.GetType().Assembly;
			var sf = steady.Instance.GetType().Assembly;
			const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
			var transpilerArgs = new[] { typeof(IEnumerable<CodeInstruction>) };
			var steadyPatch = sf.GetType("SteadyFrame.Transitions.Patch_ZDOMan_SendZDOs_Boost");
			var mechanism = nps.GetType("NetworkPerformanceSystem.Runtime.Mechanism");
			send = AccessTools.DeclaredMethod(typeof(ZDOMan), "SendZDOs", new[] { typeof(ZDOMan.ZDOPeer), typeof(bool) });
			npsTranspiler = nps.GetType("NetworkPerformanceSystem.Patches.SendWindowPatches")
				?.GetMethod("SizeWindowByRtt", all, null, transpilerArgs, null);
			steadyTranspiler = steadyPatch?.GetMethod("Transpiler", all, null,
				new[] { typeof(IEnumerable<CodeInstruction>), typeof(MethodBase) }, null);
			steadyBudget = sf.GetType("SteadyFrame.Transitions.SendBoost")
				?.GetMethod("Budget", all, null, new[] { typeof(int), typeof(object) }, null);
			ownReadMarked = nps.GetType("NetworkPerformanceSystem.Runtime.SendQueueView")?.GetField("OwnReadMarked", all);
			networkWindow = nps.GetType("NetworkPerformanceSystem.ValConfig")?.GetField("EnableSendWindowSizing", all);
			steadyConfig = steady.Instance.GetType().GetField("Cfg", all);
			steadyBoost = steadyConfig?.FieldType.GetField("PortalSendBoost", all);
			if (mechanism?.IsEnum == true && Enum.IsDefined(mechanism, "SendWindow"))
			{
				sendWindowMechanism = Enum.Parse(mechanism, "SendWindow");
				var guard = nps.GetType("NetworkPerformanceSystem.Runtime.PatchGuard");
				isMechanismActive = guard?.GetMethod("IsActive", all, null, new[] { mechanism }, null);
				disableMechanism = guard?.GetMethod("Disable", all, null, new[] { mechanism, typeof(string) }, null);
			}
			var processor = typeof(PatchClassProcessor);
			var patchClass = processor.GetMethod(nameof(PatchClassProcessor.Patch), Type.EmptyTypes);
			if (send == null || npsTranspiler == null || steadyTranspiler == null || steadyBudget == null ||
				ownReadMarked?.FieldType != typeof(bool) || networkWindow?.FieldType != typeof(ConfigEntry<bool>) ||
				steadyBoost?.FieldType != typeof(ConfigEntry<bool>) || isMechanismActive == null ||
				disableMechanism == null || patchClass == null ||
				processor.GetField("containerType", all)?.FieldType != typeof(Type) ||
				processor.GetField("instance", all)?.FieldType != typeof(Harmony))
			{
				log.LogWarning("Send budget compatibility could not resolve the installed patch APIs.");
				return;
			}
			harmony.Patch(patchClass,
				prefix: new HarmonyMethod(typeof(SendBudgetCompatibility), nameof(ChooseBudget)),
				finalizer: new HarmonyMethod(typeof(SendBudgetCompatibility), nameof(VerifySteadyBudget)));
		}

		private static bool ChooseBudget(Type ___containerType, Harmony ___instance,
			ref List<MethodInfo> __result, out Patch __state)
		{
			__state = null;
			if (___containerType != steadyTranspiler.DeclaringType ||
				!___instance.Id.StartsWith(SteadyGuid + ".", StringComparison.Ordinal)) return true;
			var nps = Harmony.GetPatchInfo(send)?.Transpilers.SingleOrDefault(p =>
				p.owner == NetworkGuid && p.PatchMethod == npsTranspiler);
			if (nps == null || !(bool)isMechanismActive.Invoke(null, new[] { sendWindowMechanism })) return true;

			var settings = steadyConfig.GetValue(null);
			bool steadyEnabled = settings != null && ((ConfigEntry<bool>)steadyBoost.GetValue(settings))?.Value == true;
			bool npsEnabled = ((ConfigEntry<bool>)networkWindow.GetValue(null))?.Value == true;
			if (!steadyEnabled || (mode == SendBudgetMode.PreferNetworkPerformanceSystem && npsEnabled))
			{
				__result = new List<MethodInfo>();
				log.LogInfo("Send budget compatibility skipped SteadyFrame's portal boost patch and kept NetworkPerformanceSystem's send window.");
				return false;
			}

			__state = nps;
			new Harmony(NetworkGuid).Unpatch(send, nps.PatchMethod);
			return true;
		}

		private static void VerifySteadyBudget(Patch __state, Exception __exception)
		{
			if (__state == null) return;
			try
			{
				if (__exception == null && PatchProcessor.GetCurrentInstructions(send).Any(i => i.Calls(steadyBudget)))
				{
					disableMechanism.Invoke(null, new[] { sendWindowMechanism, "Kratyr Tweaks selected SteadyFrame's portal send boost" });
					ownReadMarked.SetValue(null, false);
					log.LogInfo("Send budget compatibility selected SteadyFrame's portal boost. Other NetworkPerformanceSystem patches remain installed.");
					return;
				}
			}
			catch (Exception ex)
			{
				log.LogWarning("Could not verify SteadyFrame's send budget: " + ex.GetBaseException().Message);
			}

			new Harmony(SteadyGuid).Unpatch(send, steadyTranspiler);
			new Harmony(__state.owner).Patch(send, transpiler: new HarmonyMethod(__state.PatchMethod)
			{
				priority = __state.priority,
				before = __state.before,
				after = __state.after
			});
			log.LogWarning("SteadyFrame's portal boost could not be installed. Restored NetworkPerformanceSystem's send-window patch.");
		}
	}
}
