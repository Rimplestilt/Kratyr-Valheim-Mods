using System;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal enum RetreatReason : byte { None, Threat, Fire, Lava }

	internal static class FollowerRetreat
	{
		private static readonly int RetreatKey = "KratyrCompanions.NativeRetreat".GetStableHashCode();
		private static readonly MethodInfo AvoidFire = AccessTools.DeclaredMethod(typeof(BaseAI), "AvoidFire",
			new[] { typeof(float), typeof(Character), typeof(bool) });
		private static readonly MethodInfo WatchFlee = AccessTools.DeclaredMethod(typeof(FollowerRetreat), nameof(Flee));
		private static readonly MethodInfo WatchFire = AccessTools.DeclaredMethod(typeof(FollowerRetreat), nameof(Fire));
		private static MethodInfo nativeFlee;
		private static Func<BaseAI, float, Vector3, bool> flee;
		private static Func<BaseAI, float, Character, bool, bool> avoidFire;

		internal static void Init(MethodInfo fleeMethod)
		{
			nativeFlee = fleeMethod;
			flee = AccessTools.MethodDelegate<Func<BaseAI, float, Vector3, bool>>(fleeMethod);
			if (AvoidFire?.ReturnType == typeof(bool)) avoidFire = AccessTools.MethodDelegate<Func<BaseAI, float, Character, bool, bool>>(AvoidFire);
		}

		internal static bool TryNativeFlee(BaseAI ai,float dt,Vector3 origin)
		{
			if(flee==null) return false;
			flee(ai,dt,origin);
			return true;
		}

		internal static void Observe(CodeInstruction instruction)
		{
			if (nativeFlee != null && instruction.Calls(nativeFlee)) instruction.operand = WatchFlee;
			else if (avoidFire != null && instruction.Calls(AvoidFire)) instruction.operand = WatchFire;
			else return;
			instruction.opcode = OpCodes.Call;
		}

		private static bool Flee(BaseAI ai, float dt, Vector3 from)
		{
			if (Plugin.Active && ai.TryGetComponent<Character>(out var creature))
				Mark(ai, creature.InLava() ? RetreatReason.Lava : RetreatReason.Threat);
			return flee(ai, dt, from);
		}
		private static bool Fire(BaseAI ai, float dt, Character target, bool afraid)
		{
			bool avoids = avoidFire(ai, dt, target, afraid);
			if (avoids && Plugin.Active) Mark(ai, RetreatReason.Fire);
			return avoids;
		}
		private static void Mark(BaseAI ai, RetreatReason reason)
		{
			var data = GameAccess.Data(ai);
			if (data?.IsOwner() != true || !GameAccess.Tamed(data)
				|| data.GetLong(CompanionState.ControllerKey, 0L) == 0L || LeadershipAbilities.Holding(data)) return;
			long value = ((Loyalty.Now + 2L) << 2) | (byte)reason;
			if (data.GetLong(RetreatKey, 0L) != value) data.Set(RetreatKey, value);
		}

		internal static RetreatReason Current(ZDO data, long now)
		{
			long value = data.GetLong(RetreatKey, 0L);
			long until = value >> 2;
			return until > now && until - now <= 2L ? (RetreatReason)(value & 3L) : RetreatReason.None;
		}
		internal static void Clear(ZDO data)
		{
			if (data.GetLong(RetreatKey, 0L) != 0L) data.Set(RetreatKey, 0L);
		}
	}
}
