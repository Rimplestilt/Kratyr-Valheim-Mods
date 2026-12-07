using System;
using System.Collections.Generic;
using HarmonyLib;

namespace Kratyr.Companions
{
	internal static class RosterIndex
	{
		private static readonly HashSet<ZDOID> candidates = new HashSet<ZDOID>();
		private static Dictionary<ZDOID, ZDO> indexedWorld;

		internal static void Install(Harmony harmony)
		{
			var set = AccessTools.DeclaredMethod(typeof(ZDO), nameof(ZDO.Set), new[] { typeof(int), typeof(int), typeof(bool) });
			var receive = AccessTools.DeclaredMethod(typeof(ZDO), "Deserialize", new[] { typeof(ZPackage) });
			var load = AccessTools.DeclaredMethod(typeof(ZDOMan), "LoadChunks");
			var destroy = AccessTools.DeclaredMethod(typeof(ZDOMan), "HandleDestroyedZDO", new[] { typeof(ZDOID) });
			if (set == null || receive == null || destroy == null || load == null) return;
			harmony.Patch(load, postfix: new HarmonyMethod(typeof(RosterIndex), nameof(Reset)));
			harmony.Patch(set, postfix: new HarmonyMethod(typeof(RosterIndex), nameof(OnSet)));
			harmony.Patch(receive, postfix: new HarmonyMethod(typeof(RosterIndex), nameof(OnReceive)));
			harmony.Patch(destroy, postfix: new HarmonyMethod(typeof(RosterIndex), nameof(OnDestroy)));
			available = true;
		}

		private static bool available;
		internal static bool Available => available;
		internal static IEnumerable<ZDO> Entries(Dictionary<ZDOID, ZDO> world)
		{
			if (!available)
			{
				PerformanceTrace.Roster(world.Count);
				foreach (var data in world.Values) yield return data;
				yield break;
			}
			if (!ReferenceEquals(indexedWorld, world))
			{
				candidates.Clear();
				indexedWorld = world;
				foreach (var data in world.Values) OnReceive(data);
			}
			PerformanceTrace.Roster(candidates.Count);
			foreach (var id in candidates)
				if (world.TryGetValue(id, out var data)) yield return data;
		}

		private static void OnSet(ZDO __instance, int __0)
		{
			if (__0 == ZDOVars.s_tamed || __0 == Loyalty.BrokenHash) OnReceive(__instance);
		}

		private static void OnReceive(ZDO __instance)
		{
			if (indexedWorld == null) return;
			var id = __instance.m_uid;
			if (GameAccess.Tamed(__instance) || Loyalty.RogueSummon(__instance)
				|| Construct.IsPrefab(__instance) && Construct.HasIdentity(__instance)) candidates.Add(id);
			else candidates.Remove(id);
		}

		internal static void TrackConstruct(ZDO data) => OnReceive(data);

		private static void OnDestroy(ZDOID __0) => candidates.Remove(__0);

		internal static void Reset()
		{
			indexedWorld = null;
			candidates.Clear();
		}
	}
}
