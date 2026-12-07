using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CompanionCollision
	{
		private static int solidLayer, ghostLayer;

		internal static void Install(Harmony harmony)
		{
			var update = AccessTools.DeclaredMethod(typeof(Character), "UpdateLayer", Type.EmptyTypes);
			if (update?.ReturnType != typeof(void)) throw new MissingMethodException("Character collision API probe failed.");
			solidLayer = LayerMask.NameToLayer("character");
			ghostLayer = LayerMask.NameToLayer("character_ghost");
			harmony.Patch(update, postfix: new HarmonyMethod(typeof(CompanionCollision), nameof(RepairBody)),
				transpiler: new HarmonyMethod(typeof(CompanionCollision), nameof(UseSolidLayer)));
		}

		private static IEnumerable<CodeInstruction> UseSolidLayer(IEnumerable<CodeInstruction> instructions)
		{
			var owner = AccessTools.DeclaredMethod(typeof(ZNetView), nameof(ZNetView.IsOwner), Type.EmptyTypes);
			var solid = AccessTools.DeclaredMethod(typeof(CompanionCollision), nameof(KeepSolid));
			foreach (var instruction in instructions)
			{
				yield return instruction;
				if (!instruction.Calls(owner)) continue;
				// Keep the stock attachment check. Only extend the normal character-layer rule to replicated tames.
				yield return new CodeInstruction(OpCodes.Ldarg_0);
				yield return new CodeInstruction(OpCodes.Call, solid);
			}
		}

		private static bool KeepSolid(bool owner, Character creature) => owner || ShouldKeepSolid(creature);

		private static bool ShouldKeepSolid(Character creature) =>
			Plugin.Active && Plugin.Settings.KeepFollowerCollision.Value && !creature.IsPlayer() && creature.IsTamed();

		private static void RepairBody(Character __instance)
		{
			if (!ShouldKeepSolid(__instance)) return;
			var body = __instance.GetCollider();
			if (!body) return;
			bool ghostBody = solidLayer >= 0 && body.gameObject.layer == ghostLayer;
			if (body.enabled && !body.isTrigger && !ghostBody || __instance.IsAttached() || __instance.IsDead()) return;
			body.isTrigger = false;
			body.enabled = true;
			if (ghostBody) body.gameObject.layer = solidLayer;
		}
	}
}
