using System;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using KratyrTweaks.Core;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class HudVisibility
	{
		// Resolve private game members at startup, avoiding a publicized game assembly.
		private static readonly int Visible = Animator.StringToHash("Visible");

		internal static int Install(Harmony harmony, ManualLogSource log)
		{
			Type hud = AccessTools.TypeByName("Hud");
			if (hud == null)
			{
				log.LogWarning("Valheim Hud type not found; HUD tweaks disabled.");
				return 0;
			}

			int installed = 0;
			if (InstallOne(harmony, log, hud, "UpdateStamina", "m_staminaAnimator", nameof(StaminaPostfix)))
				installed++;
			if (InstallOne(harmony, log, hud, "UpdateEitr", "m_eitrAnimator", nameof(EitrPostfix)))
				installed++;
			return installed;
		}

		private static bool InstallOne(Harmony harmony, ManualLogSource log, Type hud, string methodName,
			string animatorName, string postfixName)
		{
			try
			{
				MethodInfo original = AccessTools.DeclaredMethod(hud, methodName, new[] { typeof(Player), typeof(float) });
				FieldInfo animator = AccessTools.Field(hud, animatorName);
				if (original == null || animator == null || animator.FieldType != typeof(Animator))
				{
					log.LogWarning($"HUD tweak skipped: {methodName} or {animatorName} unavailable.");
					return false;
				}

				MethodInfo postfix = AccessTools.Method(typeof(HudVisibility), postfixName);
				harmony.Patch(original, postfix: new HarmonyMethod(postfix) { priority = Priority.Last });
				return true;
			}
			catch (Exception ex)
			{
				log.LogWarning($"HUD tweak skipped: {methodName}: {ex}");
				return false;
			}
		}

		// Harmony supplies the existing private Animator fields by name.
		private static void StaminaPostfix(Animator ___m_staminaAnimator)
		{
			if (Plugin.AlwaysShowStamina.Value)
				KeepVisible(___m_staminaAnimator);
		}

		private static void EitrPostfix(Player __0, Animator ___m_eitrAnimator)
		{
			if (Plugin.AlwaysShowEitr.Value && __0 && __0.GetMaxEitr() > 0f)
				KeepVisible(___m_eitrAnimator);
		}

		private static void KeepVisible(Animator animator)
		{
			// Never activate disabled HUD objects or override the parent HUD's visibility.
			if (animator != null && animator.isActiveAndEnabled && animator.runtimeAnimatorController != null)
				animator.SetBool(Visible, true);
		}
	}
}
