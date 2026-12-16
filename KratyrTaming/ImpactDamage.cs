using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;

// Keep the game's death, damage display and fading hooks. Only the exact hit
// created by this owner has already been normalized against maximum health.
namespace Kratyr.Taming
{
	[HarmonyPatch(typeof(Character),"ApplyDamage",typeof(HitData),typeof(bool),typeof(bool),typeof(HitData.DamageModifier))]
	internal static class ImpactDamage
	{
		internal static float Scalar(float original,HitData hit)=>hit!=null && ReferenceEquals(hit,Landings.Active)?1:original;
		internal static float Threshold(float original,HitData hit)=>hit!=null && ReferenceEquals(hit,Landings.Active)?0:original;
		private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
		{
			var modifier=AccessTools.Method(typeof(HitData),nameof(HitData.ApplyModifier),new[]{typeof(float)});
			int calls=0,limits=0;
			foreach (var op in instructions)
			{
				if (op.Calls(modifier))
				{
					calls++;
					yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(op);
					yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(ImpactDamage),nameof(Scalar)));
				}
				yield return op;
				if (op.opcode==OpCodes.Ldc_R4 && (float)op.operand==.1f)
				{
					limits++;
					yield return new CodeInstruction(OpCodes.Ldarg_1);
					yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(ImpactDamage),nameof(Threshold)));
				}
			}
			if (calls!=3 || limits!=1) Plugin.Log.LogWarning("Unexpected creature damage IL. Verify fall difficulty and tiny hit behavior.");
		}
	}
}
