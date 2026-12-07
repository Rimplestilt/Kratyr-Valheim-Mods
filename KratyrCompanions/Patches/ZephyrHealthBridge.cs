using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ZephyrHealthBridge
	{
		internal static readonly int BaseKey = "zf_sex_hp_base_v1".GetStableHashCode();
		internal static readonly int MaximumKey = "zf_sex_hp_cap_v1".GetStableHashCode();
		internal static bool Safe { get; private set; } = true;
		internal static bool Available => Safe && writeNative != null;
		private static Func<Character, float> healthFactor;
		private static Func<Component, bool> supports;
		private static AccessTools.FieldRef<bool> configReady;
		private static Action<Character, float, bool> writeNative;
		[ThreadStatic] private static Resize resize;

		private struct Resize
		{
			internal Character Creature;
			internal float Fraction, Previous, Native;
			internal bool Wrote, Repair, ManageKratyrHealth;
		}

		internal static void Install(Harmony harmony)
		{
			if (!Chainloader.PluginInfos.TryGetValue(ProviderCompatibility.Zephyrfit, out var zephyr))
			{
				Plugin.Log.LogInfo("Zephyrfit health bridge inactive: dependency absent.");
				return;
			}
			Safe = false;
			string version = zephyr.Metadata.Version.ToString();
			// These releases have the same Refresh, NativeHealth, HealthFactor and Supported IL.
			if (version != "0.1.67" && version != "0.1.70" && version != "0.1.71")
			{
				Plugin.Log.LogWarning($"Zephyrfit {version} health bridge unsupported; Kratyr HP bonuses paused.");
				return;
			}
			MethodInfo refresh = null, write = null;
			try
			{
				var pluginType = zephyr.Instance.GetType();
				var type = pluginType.Assembly.GetType("Zephyrfit.Taming.SexStats", true);
				refresh = AccessTools.DeclaredMethod(type, "Refresh", new[] { typeof(Character) });
				write = AccessTools.DeclaredMethod(type, "NativeHealth", new[] { typeof(Character), typeof(float), typeof(bool) });
				if (refresh?.IsStatic != true || write?.IsStatic != true || refresh.ReturnType != typeof(void) || write.ReturnType != typeof(void))
					throw new MissingMethodException("Zephyrfit health signatures changed.");
				healthFactor = AccessTools.MethodDelegate<Func<Character, float>>(AccessTools.DeclaredMethod(type, "HealthFactor", new[] { typeof(Character) }));
				supports = AccessTools.MethodDelegate<Func<Component, bool>>(AccessTools.DeclaredMethod(type, "Supported", new[] { typeof(Component) }));
				configReady = AccessTools.StaticFieldRefAccess<bool>(AccessTools.DeclaredField(pluginType, "ConfigReady"));
				harmony.Patch(write, prefix: Hook(nameof(ResizePrefix)), postfix: Hook(nameof(ResizePostfix)),
					transpiler: Hook(nameof(NativeHealthTranspiler)), finalizer: Hook(nameof(ResizeFinalizer)), ilmanipulator: null);
				harmony.Patch(refresh, transpiler: Hook(nameof(RefreshTranspiler)));
				writeNative = AccessTools.MethodDelegate<Action<Character, float, bool>>(write);
				Safe = true;
				Plugin.Log.LogInfo($"Zephyrfit {version} health bridge active.");
			}
			catch (Exception ex)
			{
				if (refresh != null) harmony.Unpatch(refresh, HarmonyPatchType.All, harmony.Id);
				if (write != null) harmony.Unpatch(write, HarmonyPatchType.All, harmony.Id);
				Plugin.Log.LogWarning($"Zephyrfit {version} health bridge disabled; Kratyr HP bonuses paused. {ex.Message}");
			}
		}

		private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(ZephyrHealthBridge), name);

		private static IEnumerable<CodeInstruction> RefreshTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			Replace(code, nameof(Character.GetMaxHealth), nameof(ReadRefreshMaximum));
			var getFloat = AccessTools.DeclaredMethod(typeof(ZDO), nameof(ZDO.GetFloat), new[] { typeof(string), typeof(float) });
			var capReads = code.Select((instruction, index) => (instruction, index))
				.Where(i => i.index >= 2 && i.instruction.Calls(getFloat) && Equals(code[i.index - 2].operand, "zf_sex_hp_cap_v1")).ToArray();
			if (capReads.Length != 1) throw new InvalidOperationException("Unexpected Zephyrfit saved health cap read.");
			int afterCapRead = capReads[0].index + 1;
			code.Insert(afterCapRead, new CodeInstruction(OpCodes.Ldarg_0));
			code.Insert(afterCapRead + 1, new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(ZephyrHealthBridge), nameof(ReadRefreshCap))));
			return code;
		}

		private static IEnumerable<CodeInstruction> NativeHealthTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			Replace(code, nameof(Character.GetMaxHealth), nameof(ReadNativeMaximum));
			Replace(code, nameof(Character.GetHealth), nameof(ReadNativeHealth));
			Replace(code, nameof(Character.SetMaxHealth), nameof(WriteNativeMaximum), typeof(float));
			Replace(code, nameof(Character.SetHealth), nameof(WriteNativeHealth), typeof(float));
			var factor = AccessTools.DeclaredMethod(typeof(ZephyrHealthBridge), nameof(EffectiveHealthFactor));
			var factors = code.Where(i => i.operand is MethodInfo method && method.DeclaringType?.FullName == "Zephyrfit.Taming.SexStats"
				&& method.Name == "HealthFactor" && i.Calls(method)).ToArray();
			if (factors.Length != 1) throw new InvalidOperationException("Unexpected Zephyrfit health factor call.");
			factors[0].operand = factor;
			return code;
		}

		private static void Replace(List<CodeInstruction> code, string originalName, string replacement, params Type[] args)
		{
			var original = AccessTools.DeclaredMethod(typeof(Character), originalName, args);
			var matches = code.Where(i => i.Calls(original)).ToArray();
			if (matches.Length != 1) throw new InvalidOperationException("Unexpected Zephyrfit health call " + originalName + ".");
			matches[0].opcode = OpCodes.Call;
			matches[0].operand = AccessTools.DeclaredMethod(typeof(ZephyrHealthBridge), replacement);
		}

		private static float ReadRefreshMaximum(Character creature)
			=> Safe && Plugin.Active && (TamedProgression.UsesHealth(creature) || TamedProgression.HasAppliedHealth(creature) || HasEpicHealth(creature))
				? TamedProgression.ZephyrRefreshMaximum(creature) : creature.GetMaxHealth();

		private static float ReadRefreshCap(float cap, Character creature)
			=> Safe && Plugin.Active ? cap / ProgressionPatches.EpicHealthFactor(creature) : cap;

		private static bool HasEpicHealth(Character creature)
		{
			var data = GameAccess.Data(creature);
			return data != null && data.IsOwner() && ProgressionPatches.EpicHealthFactor(creature) != 1f;
		}

		private static void ResizePrefix(Character __0, out Resize __state)
		{
			__state = resize;
			resize = default;
			if (!Safe || !Plugin.Active || __0.IsDead()) return;
			bool manage = TamedProgression.UsesHealth(__0);
			if (!manage && !HasEpicHealth(__0)) return;
			float maximum = __0.GetMaxHealth(), health = __0.GetHealth();
			bool repair = TamedProgression.NeedsZephyrRepair(__0);
			float fraction = repair ? TamedStatRules.RecoveredHealthFraction(health, maximum, TamedProgression.EngineMaximum(__0))
				: TamedStatRules.HealthFraction(health, maximum);
			if (fraction > 0f)
				resize = new Resize { Creature = __0, Fraction = fraction, Previous = maximum, Repair = repair, ManageKratyrHealth = manage };
		}

		private static float ReadNativeMaximum(Character creature)
			=> resize.Creature == creature && !resize.Repair ? TamedProgression.NativeMaximum(creature) : creature.GetMaxHealth();

		private static float ReadNativeHealth(Character creature)
			=> resize.Creature == creature && !resize.Repair ? ReadNativeMaximum(creature) * resize.Fraction : creature.GetHealth();

		private static float EffectiveHealthFactor(Character creature)
			=> healthFactor(creature) * (resize.Creature == creature ? ProgressionPatches.EpicHealthFactor(creature) : 1f);

		private static void WriteNativeMaximum(Character creature, float maximum)
		{
			if (resize.Creature != creature || resize.Fraction <= 0f)
			{
				creature.SetMaxHealth(maximum);
				return;
			}
			resize.Native = maximum;
			resize.Wrote = true;
		}

		private static void WriteNativeHealth(Character creature, float health)
		{
			if (resize.Creature != creature || !resize.Wrote) creature.SetHealth(health);
		}

		private static void ResizePostfix(Character __0)
		{
			if (!resize.Creature || resize.Creature != __0 || !resize.Wrote || resize.Fraction <= 0f) return;
			var creature = resize.Creature;
			if (resize.ManageKratyrHealth) TamedProgression.Refresh(creature, resize.Fraction, resize.Native);
			else
			{
				var data = GameAccess.Data(creature);
				// This cap includes the Epic Loot factor already. Writing it through SetMaxHealth would multiply it again.
				if (data == null || !data.IsOwner()) return;
				data.Set(ZDOVars.s_maxHealth, resize.Native);
				creature.SetHealth(resize.Native * resize.Fraction);
			}
			if (resize.Repair)
				Plugin.Log.LogInfo($"Repaired compounded health on {TamedProgression.PrefabName(creature.gameObject)} " +
					$"(level {creature.GetLevel()}): {resize.Previous:G5} to {creature.GetMaxHealth():0.##}.");
		}

		private static void ResizeFinalizer(Resize __state) => resize = __state;

		internal static bool TryApplyStarLevelMaximum(Character creature, float maximum)
		{
			if (!Available || !configReady() || !supports(creature)) return false;
			writeNative(creature, maximum, true);
			return true;
		}

		internal static bool HasUnscaledMaximum(Character creature, ZDO data, float native)
			=> Available && data != null && creature.GetLevel() > 1 && configReady() && supports(creature)
				&& TamedStatRules.UnscaledZephyrMaximum(creature.GetLevel(), creature.GetMaxHealthBase(), native,
					data.GetFloat(BaseKey, 0f), data.GetFloat(MaximumKey, 0f),
					healthFactor(creature) * ProgressionPatches.EpicHealthFactor(creature));

		internal static float RecoveredMaximum(Character creature, float engineMaximum)
			=> engineMaximum * ProviderFactor(creature);

		internal static float ProviderBaseMaximum(Character creature, float native)
			=> native / ProviderFactor(creature);

		private static float ProviderFactor(Character creature)
			=> (Available && supports(creature) ? healthFactor(creature) : 1f) * ProgressionPatches.EpicHealthFactor(creature);

		internal static void RecordRepairedMaximum(Character creature, ZDO data, float nativeMaximum)
		{
			if (!Safe || healthFactor == null) return;
			data.Set(BaseKey, ProviderBaseMaximum(creature, nativeMaximum));
			data.Set(MaximumKey, nativeMaximum);
		}
	}
}
