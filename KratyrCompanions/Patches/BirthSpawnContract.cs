using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class BirthSpawnContract
	{
		internal static readonly Type[] Signature = { typeof(GameObject), typeof(Vector3), typeof(Quaternion) };

		internal static bool IsNativeSpawn(CodeInstruction instruction)
			=> instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo method
				&& method.DeclaringType == typeof(UnityEngine.Object) && method.Name == nameof(UnityEngine.Object.Instantiate)
				&& method.IsGenericMethod && method.GetGenericArguments()[0] == typeof(GameObject)
				&& method.ReturnType == typeof(GameObject) && method.GetParameters().Select(p => p.ParameterType).SequenceEqual(Signature);

		internal static bool InsertCapture(List<CodeInstruction> code, MethodInfo wrapper, MethodInfo callback,
			out int count, out CodeInstruction spawn)
		{
			var matches = code.Where(i => IsNativeSpawn(i) || wrapper != null && i.Calls(wrapper)).ToArray();
			count = matches.Length;
			spawn = count == 1 ? matches[0] : null;
			if (spawn == null) return false;
			int index = code.IndexOf(spawn) + 1;
			code.Insert(index, new CodeInstruction(OpCodes.Ldarg_0));
			code.Insert(index + 1, new CodeInstruction(OpCodes.Call, callback));
			return true;
		}
	}
}
