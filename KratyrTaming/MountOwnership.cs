using System;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace Kratyr.Taming
{
	internal static class MountOwnership
	{
		internal const string Id = "MidnightsFX.NetworkPerformanceSystem";

		internal static void Install(Harmony harmony)
		{
			if (!Chainloader.PluginInfos.TryGetValue(Id, out var info)) return;
			try
			{
				var policy = info.Instance?.GetType().Assembly.GetType("NetworkPerformanceSystem.Runtime.OwnershipPolicy");
				var check = policy == null ? null : AccessTools.DeclaredMethod(policy, "IsDirectlyControlled", new[] { typeof(ZDO) });
				if (check == null || !check.IsStatic || check.ReturnType != typeof(bool))
				{
					Plugin.Log.LogWarning("NetworkPerformanceSystem ownership check unavailable. Using ride recovery only.");
					return;
				}
				harmony.Patch(check, postfix: new HarmonyMethod(typeof(MountOwnership), nameof(Occupied)));
				Plugin.Log.LogInfo("NetworkPerformanceSystem active ride protection enabled.");
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("NetworkPerformanceSystem ride protection unavailable: " + ex.GetBaseException().Message);
			}
		}

		// Prefab classification misses creatures given a Tameable on their live instance.
		private static void Occupied(ZDO __0, ref bool __result)
		{
			if (__result || __0 == null) return;
			long rider = __0.GetLong(ZDOVars.s_user);
			if (rider != 0)
				__result = ProtectSession(rider, __0.GetOwner(), __0.GetBool(ZDOVars.s_haveSaddleHash), __0.GetString(GroundMount.Session));
		}

		internal static bool ProtectSession(long rider, long owner, bool saddle, string session) =>
			rider != 0 && rider == owner && saddle && Guid.TryParseExact(session, "N", out _);
	}
}
