using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class BondSpeedPatches
	{
		internal static bool MovementAvailable { get; private set; }
		internal static bool AttackAvailable { get; private set; }
		private sealed class AnimationSpeed
		{
			internal float Original, Written;
		}
		private static readonly ConditionalWeakTable<CharacterAnimEvent, AnimationSpeed> Animations =
			new ConditionalWeakTable<CharacterAnimEvent, AnimationSpeed>();

		internal static void Install(Harmony harmony)
		{
			// Walking, swimming and flying all ask the character for this factor exactly once.
			foreach (var type in new[] { typeof(Character), typeof(Humanoid) })
			{
				var speed = AccessTools.DeclaredMethod(type, "GetAttackSpeedFactorMovement", Type.EmptyTypes);
				if (speed != null) harmony.Patch(speed, postfix: Patch(nameof(CargoMovement), Priority.Last));
			}
			var movement = AccessTools.DeclaredMethod(typeof(Character), "UpdateWalking", new[] { typeof(float) });
			var animation = AccessTools.DeclaredMethod(typeof(CharacterAnimEvent), "CustomFixedUpdate", new[] { typeof(float) });
			try
			{
				if (movement != null) harmony.Patch(movement, transpiler: Patch(nameof(MovementTranspiler), Priority.Last));
				else Plugin.Log.LogWarning("Bond move speed unavailable.");
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Bond move speed unavailable: " + ex.Message); }
			try
			{
				if (animation != null)
				{
					harmony.Patch(animation, prefix: Patch(nameof(AnimationPrefix), Priority.First), postfix: Patch(nameof(AnimationPostfix), Priority.Last));
					AttackAvailable = true;
				}
				else Plugin.Log.LogWarning("Bond attack speed unavailable.");
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Bond attack speed unavailable: " + ex.Message); }
		}

		private static HarmonyMethod Patch(string name, int priority)
			=> new HarmonyMethod(typeof(BondSpeedPatches), name) { priority = priority };

		private static IEnumerable<CodeInstruction> MovementTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var modifier = AccessTools.DeclaredMethod(typeof(SEMan), nameof(SEMan.ApplyStatusEffectSpeedMods));
			// The first use is linear movement. The second use is turn speed.
			MovementAvailable = modifier != null && code.Count(i => i.Calls(modifier)) == 2;
			if (!MovementAvailable)
			{
				Plugin.Log.LogWarning("Bond move speed unavailable: walking speed layout changed.");
				return code;
			}
			int index = code.FindIndex(i => i.Calls(modifier));
			var instruction = code[index];
			var actor = new CodeInstruction(OpCodes.Ldarg_0);
			instruction.MoveLabelsTo(actor);
			code.Insert(index, actor);
			instruction.opcode = OpCodes.Call;
			instruction.operand = AccessTools.DeclaredMethod(typeof(BondSpeedPatches), nameof(ModifyMovement));
			return code;
		}

		private static void ModifyMovement(SEMan effects, ref float speed, Vector3 direction, Character creature)
		{
			effects.ApplyStatusEffectSpeedMods(ref speed, direction);
			if (!Plugin.Active) return;
			speed *= Beastmaster.MoveFactor(creature);
			speed *= 1f + TamedProgression.BondSpeed(creature, false);
			DriveHesitation.Apply(creature,ref speed);
			if (!creature.IsPlayer() && creature.IsTamed())
			{
				int rank = CompanionNetwork.TrailRank(GameAccess.Data(creature));
				if (rank > 0) speed *= 1f + AbilityProgression.TrailSpeedBonus(rank) * Beastmaster.ExplorePower(GameAccess.Data(creature));
			}
		}

		private static void CargoMovement(Character __instance, ref float __result)
		{
			if (!Plugin.Active || !__instance.IsTamed()) return;
			var data=GameAccess.Data(__instance);
			if (WardenCargo.Overweight(data)) __result*=.2f;
			// The shared movement factor runs for walking and swimming, including ridden bodies.
			if (SpeciesPerks.Energized(data)) __result*=1f+SpeciesPerkRules.Speed;
		}

		private static void AnimationPrefix(CharacterAnimEvent __instance, Animator ___m_animator)
		{
			if (!___m_animator || !Animations.TryGetValue(__instance, out var state) || state.Written <= 0f) return;
			// Restore exactly our previous contribution before the native and SLS updates run.
			if (___m_animator.speed == state.Written) ___m_animator.speed = state.Original;
			state.Written = 0f;
		}

		private static void AnimationPostfix(CharacterAnimEvent __instance, Character ___m_character, Animator ___m_animator, float ___m_pauseTimer)
		{
			if (!Plugin.Active || !___m_character || !___m_animator || ___m_pauseTimer > 0f || !___m_character.InAttack()) return;
			float speed = TamedProgression.BondSpeed(___m_character, true) + ConstructPatches.AttackSpeed(___m_character);
			float factor = (1f + speed) * Beastmaster.AttackFactor(___m_character);
			if (factor == 1f || ___m_animator.speed <= 0.01f) return;
			var state = Animations.GetOrCreateValue(__instance);
			state.Original = ___m_animator.speed;
			state.Written = state.Original * factor;
			___m_animator.speed = state.Written;
		}
	}
}
