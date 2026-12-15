using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Kratyr.Companions
{
	internal static class SummonLifetimePatches
	{
		internal static bool Available { get; private set; }
		internal static bool SaveHookActive { get; private set; }
		internal static void Install(Harmony harmony)
		{
			try
			{
				harmony.Patch(AccessTools.DeclaredMethod(typeof(ZDOMan), "PrepareSave"),
					prefix: new HarmonyMethod(typeof(SummonLifetimePatches), nameof(PrepareSave)) { priority = Priority.First });
				SaveHookActive=true;
				harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNet), "Disconnect", new[] { typeof(ZNetPeer) }),
					postfix: new HarmonyMethod(typeof(SummonLifetimePatches), nameof(Disconnected)));
				harmony.Patch(AccessTools.DeclaredMethod(typeof(Tameable), "UpdateSavedFollowTarget"),
					transpiler: new HarmonyMethod(typeof(SummonLifetimePatches), nameof(NativeLogoutTranspiler)));
				if (!Available) Plugin.Log.LogWarning("Summon sustain could not verify the native logout timer.");
			}
			catch (System.Exception ex) { Available = false; Plugin.Log.LogWarning("Summon lifetime hooks: " + ex.Message); }
			try
			{
				harmony.Patch(AccessTools.DeclaredMethod(typeof(ZDO), nameof(ZDO.SetOwner), new[] { typeof(long) }),
					prefix: new HarmonyMethod(typeof(SummonLifetimePatches), nameof(BeforeOwnerChange)));
			}
			catch (System.Exception ex) { Plugin.Log.LogWarning("Shadow checkpoint on ownership release unavailable: " + ex.Message); }
		}
		private static void BeforeOwnerChange(ZDO __instance, long __0)
		{
			if (!TamedProgression.ShadowEnabled || !__instance.IsOwner() || __instance.GetOwner() == __0
				|| !ZNetScene.instance || TemperamentStorage.Read(__instance) == null) return;
			CompanionCare.Cancel(__instance);
			var obj = ZNetScene.instance.FindInstance(__instance.m_uid);
			if (obj) TamedProgression.FlushShadow(obj.GetComponent<Character>());
		}

		private static void PrepareSave()
		{
			if (!Plugin.Active) return;
			SummonLifetime.Checkpoint();
			SummonActions.Checkpoint();
			CompanionFading.Checkpoint();
			TamedProgression.CheckpointShadow();
			ExperienceArchive.PreparingWorldSave();
		}
		private static void Disconnected(ZNetPeer __0) { if (Plugin.Active && CompanionNetwork.IsHost) SummonLifetime.PeerDisconnected(__0.m_uid); }

		internal static IEnumerable<CodeInstruction> NativeLogoutTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var calls = code.Where(i => i.operand is MethodInfo method && method.DeclaringType == typeof(Tameable) && method.Name == "UnSummon").ToArray();
			Available = calls.Length == 1;
			if (!Available) return code;
			calls[0].opcode = OpCodes.Call;
			calls[0].operand = typeof(SummonLifetimePatches).GetMethod(nameof(NativeLogout), BindingFlags.Static | BindingFlags.NonPublic);
			return code;
		}
		private static void NativeLogout(Tameable tame)
		{
			if (!Plugin.Active || !SummonLifetime.ManagesNativeTimer(GameAccess.Data(tame))) BehaviorPatches.Unsummon.Invoke(tame, null);
		}
	}
}
