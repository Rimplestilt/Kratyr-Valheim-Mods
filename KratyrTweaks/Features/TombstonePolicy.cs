using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	[Flags]
	internal enum EquipPolicy
	{
		Off = 0,
		Enabled = 1,
		WornGear = 2,
		HeldGear = 4,
		ManualTakeAll = 8,
		CarryWeightGear = 16,
		All = Enabled | WornGear | HeldGear | ManualTakeAll | CarryWeightGear
	}

	internal static class TombstonePolicy
	{
		private const string RequestRpc = "KratyrTweaks_TombstonePolicyRequest_v1";
		private const string PolicyRpc = "KratyrTweaks_TombstonePolicy_v1";
		private static ConfigEntry<bool> enabled, wornGear, heldGear, manualTakeAll, carryWeightGear;
		private static readonly HashSet<long> subscribers = new HashSet<long>();
		private static ZRoutedRpc router;
		private static ZNet session;
		private static EquipPolicy remote;
		private static long requestedHost;
		private static volatile bool settingsChanged;
		private static bool available;

		internal static EquipPolicy Effective
		{
			get
			{
				var net = ZNet.instance;
				if (!available || !net || net != session) return EquipPolicy.Off;
				if (net.IsServer()) return HostPolicy;
				return requestedHost != 0 && net.GetServerPeer()?.m_uid == requestedHost ? remote : EquipPolicy.Off;
			}
		}

		private static EquipPolicy HostPolicy => !enabled.Value ? EquipPolicy.Off : EquipPolicy.Enabled
			| (wornGear.Value ? EquipPolicy.WornGear : EquipPolicy.Off)
			| (heldGear.Value ? EquipPolicy.HeldGear : EquipPolicy.Off)
			| (manualTakeAll.Value ? EquipPolicy.ManualTakeAll : EquipPolicy.Off)
			| (carryWeightGear.Value ? EquipPolicy.CarryWeightGear : EquipPolicy.Off);

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			const string section = "Tombstone Auto Equip";
			enabled = config.Bind(section, "Enabled", false, "Host: restore previously equipped gear on recovery of your own tombstone.");
			wornGear = config.Bind(section, "RestoreWornGear", true, "Host: restore armor, capes, utility items and trinkets.");
			heldGear = config.Bind(section, "RestoreHeldGear", false, "Host: restore previously equipped weapons, shields and tools.");
			carryWeightGear = config.Bind(section, "EquipCarryWeightGear", true, "Host: equip recovered carry-weight gear even when it was not worn at death.");
			manualTakeAll = config.Bind(section, "IncludeManualTakeAll", true, "Host: apply the same policy to the Take All button in an open tombstone.");

			var awake = AccessTools.DeclaredMethod(typeof(ZNet), "Awake", Type.EmptyTypes);
			var peerInfo = AccessTools.DeclaredMethod(typeof(ZNet), "RPC_PeerInfo", new[] { typeof(ZRpc), typeof(ZPackage) });
			var destroy = AccessTools.DeclaredMethod(typeof(ZNet), "OnDestroy", Type.EmptyTypes);
			if (awake == null || peerInfo == null || destroy == null)
			{
				log.LogWarning("Tombstone auto-equip disabled: network lifecycle methods unavailable.");
				return;
			}
			try
			{
				harmony.Patch(awake, postfix: Hook(nameof(NetworkAwake)));
				harmony.Patch(peerInfo, postfix: Hook(nameof(PeerReady)));
				harmony.Patch(destroy, prefix: Hook(nameof(NetworkDestroy)));
				enabled.SettingChanged += Changed;
				wornGear.SettingChanged += Changed;
				heldGear.SettingChanged += Changed;
				manualTakeAll.SettingChanged += Changed;
				carryWeightGear.SettingChanged += Changed;
				available = true;
				log.LogInfo("Tombstone auto-equip available. Configure it under [Tombstone Auto Equip] on the host.");
			}
			catch (Exception ex) { log.LogWarning("Tombstone auto-equip policy unavailable: " + ex.Message); }
		}

		private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(TombstonePolicy), name);
		private static void Changed(object sender, EventArgs args) => settingsChanged = true;

		private static void NetworkAwake(ZNet __instance)
		{
			if (!available || ZRoutedRpc.instance == null || ReferenceEquals(router, ZRoutedRpc.instance)) return;
			session = __instance;
			router = ZRoutedRpc.instance;
			router.Register(RequestRpc, ReceiveRequest);
			router.Register<int>(PolicyRpc, ReceivePolicy);
		}

		private static void PeerReady(ZNet __instance)
		{
			if (!available || __instance.IsServer()) return;
			var host = __instance.GetServerPeer();
			if (host == null || !host.IsReady() || host.m_uid == 0 || host.m_uid == requestedHost) return;
			NetworkAwake(__instance);
			if (router == null || session != __instance) return;
			remote = EquipPolicy.Off;
			requestedHost = host.m_uid;
			router.InvokeRoutedRPC(requestedHost, RequestRpc);
		}

		private static void ReceiveRequest(long sender)
		{
			var net = ZNet.instance;
			if (!available || !net || net != session || !net.IsServer() || net.GetPeer(sender)?.IsReady() != true) return;
			subscribers.Add(sender);
			router.InvokeRoutedRPC(sender, PolicyRpc, (int)HostPolicy);
		}

		private static void ReceivePolicy(long sender, int flags)
		{
			var net = ZNet.instance;
			if (!available || !net || net != session || net.IsServer() ||
				sender != requestedHost || net.GetServerPeer()?.m_uid != sender) return;
			if ((flags & ~(int)EquipPolicy.All) == 0) remote = (EquipPolicy)flags;
		}

		internal static void FlushSettingsChange()
		{
			if (!settingsChanged) return;
			settingsChanged = false;
			var net = ZNet.instance;
			if (!available || !net || net != session || !net.IsServer() || router == null) return;
			subscribers.RemoveWhere(id => net.GetPeer(id)?.IsReady() != true);
			int flags = (int)HostPolicy;
			foreach (long id in subscribers) router.InvokeRoutedRPC(id, PolicyRpc, flags);
		}

		private static void NetworkDestroy(ZNet __instance)
		{
			if (ReferenceEquals(session, __instance)) Reset();
		}

		internal static void Reset()
		{
			session = null;
			router = null;
			requestedHost = 0;
			remote = EquipPolicy.Off;
			subscribers.Clear();
		}
	}
}
