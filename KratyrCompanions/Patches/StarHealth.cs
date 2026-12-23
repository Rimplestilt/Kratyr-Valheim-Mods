using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class ProgressionPatches
	{
		// Per loaded character, never a migration flag in the save. The peer owning
		// the ZDO recomputes from SLS on each load, level change or ownership handoff.
		private sealed class StarState
		{
			internal int Level;
			internal float Pool, Retry, Factor = 1f, Flat;
			internal bool CheckedElite, Special;
		}
		private static readonly ConditionalWeakTable<Character, StarState> starStates = new();
		private static readonly int StarPoolKey = "KratyrCompanions.StarPool".GetStableHashCode();
		private static int starCursor;
		private static MethodInfo readyElite, refreshElite;

		private static bool CanScaleStars(Character c, ZDO data)
			=> Plugin.Active && StarHealthActive && c && !c.IsPlayer() && c.GetLevel() > 1 &&
				data != null && data.IsOwner() && !Construct.IsPrefab(data) && !c.IsDead() &&
				c.GetHealth() > 0f && !TamedProgression.HealthWritesPaused(data);

		internal static float BookStarPool(Character c, ZDO data)
			=> StarHealthActive && c.GetLevel() > 1 && data != null ? data.GetFloat(StarPoolKey, 0f) : 0f;

		internal static void CheckStarPools()
		{
			if (!Plugin.Active || !StarHealthActive || starHealth == null) return;
			// Include wild characters without Tameable. Avoid a scene search or an
			// unbounded burst of reflection when a populated zone streams in.
			var all = Character.GetAllCharacters();
			int budget = Math.Min(24, all.Count);
			for (int i = 0; i < budget; i++)
			{
				if (starCursor >= all.Count) starCursor = 0;
				var c = all[starCursor++];
				if (!c || c.IsPlayer()) continue;
				if (c.GetLevel() <= 1)
				{
					starStates.Remove(c);
					continue;
				}
				var data = GameAccess.Data(c);
				if (data == null || !data.IsOwner())
				{
					starStates.Remove(c);
					continue;
				}
				var state = starStates.GetOrCreateValue(c);
				if (state.Level == c.GetLevel() || state.Retry > Time.unscaledTime || !CanScaleStars(c, data)) continue;
				state.Retry = Time.unscaledTime + 5f;
				RecheckStarHealth(c, data, TamedProgression.NativeMaximum(c));
			}
		}

		private static void AcceptStarPool(Character c, ZDO data, float pool)
		{
			var state = starStates.GetOrCreateValue(c);
			state.Level = c.GetLevel();
			state.Pool = pool;
			if (!state.CheckedElite && readyElite != null)
			{
				// A remote elite may have resolved before this peer became owner.
				state.CheckedElite = true;
				try
				{
					var elite = readyElite.Invoke(null, new object[] { c });
					if (elite != null)
					{
						refreshElite.Invoke(elite, null);
						if (state.Special || state.Factor != 1f || state.Flat != 0f) return;
					}
				}
				catch (TargetInvocationException ex)
				{
					readyElite = null;
					Plugin.Log.LogWarning("Elite owner refresh disabled: " + (ex.InnerException ?? ex).Message);
				}
			}
			ApplyStarPool(c, data, state);
		}

		private static void ApplyStarPool(Character c, ZDO data, StarState state)
		{
			if (state.Special) return;
			float pool = TamedStatRules.StarPool(state.Pool, state.Factor, state.Flat);
			float fraction = TamedStatRules.HealthFraction(c.GetHealth(), c.GetMaxHealth());
			if (pool <= 0f || fraction <= 0f) return;
			if (data.GetFloat(StarPoolKey, 0f) != state.Pool) data.Set(StarPoolKey, state.Pool);
			float native = pool * EpicHealthFactor(c);
			if (!TamedStatRules.Finite(native) || native <= 0f ||
				TamedStatRules.SameMaximum(TamedProgression.NativeMaximum(c), native)) return;
			if (ZephyrHealthBridge.TryApplyStarLevelMaximum(c, pool)) return;
			if (GameAccess.Tamed(data) && TamedProgression.UsesHealth(c))
				TamedProgression.Refresh(c, fraction, native);
			else
			{
				c.SetMaxHealth(pool);
				c.SetHealth(c.GetMaxHealth() * fraction);
			}
		}

		private static void InstallEliteScaling(Harmony harmony)
		{
			if (!Chainloader.PluginInfos.TryGetValue(CreaturePageModifiers.EliteGuid, out var plugin)) return;
			try
			{
				var asm = plugin.Instance.GetType().Assembly;
				var apply = AccessTools.DeclaredMethod(asm.GetType("EliteCreaturesReborn.Scaling.StatApplier"), "ApplyHealth");
				var ready = AccessTools.DeclaredMethod(asm.GetType("EliteCreaturesReborn.Runtime.ReadyElites"), "Of", new[] { typeof(Character) });
				var refresh = AccessTools.DeclaredMethod(ready.ReturnType, "RefreshHealth", Type.EmptyTypes);
				if (!apply.IsStatic || apply.ReturnType != typeof(void) || !ready.IsStatic || refresh == null ||
					plugin.Metadata.Version.ToString() != "3.37.0") throw new InvalidOperationException("Unsupported health contract");
				harmony.Patch(apply, transpiler: Patch(nameof(EliteStarTranspiler)));
				readyElite = ready;
				refreshElite = refresh;
				Plugin.Log.LogInfo("Elite Creatures Reborn star health bridge active.");
			}
			catch (Exception e)
			{
				Plugin.Log.LogWarning("Elite Creatures Reborn star health bridge unavailable: " + e.Message);
			}
		}

		private static IEnumerable<CodeInstruction> EliteStarTranspiler(IEnumerable<CodeInstruction> source, ILGenerator generator)
		{
			var code = source.ToList();
			// ECR 3.37.0: levelled base * mutation * aspect * horde, then
			// OutsideHealth (saved ratio to vanilla), then flat Devouring HP.
			// Capture the product before that saved ratio so it cannot double the
			// new star curve or reintroduce a previously applied companion bonus.
			int at = code.FindIndex(i => i.operand is MethodInfo m && m.Name == "Of" &&
				m.DeclaringType.FullName == "EliteCreaturesReborn.Scaling.OutsideHealth");
			int end = code.FindIndex(i => i.opcode == OpCodes.Stloc_3);
			var phantom = code.Select(i => i.operand).OfType<FieldInfo>().First(f => f.Name == "PhantomCopy");
			if (at < 2 || end <= at + 3 || code[at-2].opcode != OpCodes.Mul || code[at-1].opcode != OpCodes.Ldloc_0 ||
				code[at+1].opcode != OpCodes.Mul || code[at+2].opcode != OpCodes.Ldloc_1 || code[at+3].opcode != OpCodes.Add ||
				!code.Any(i => i.opcode == OpCodes.Stloc_2)) throw new InvalidOperationException("Unexpected elite HP calculation");
			var product = generator.DeclareLocal(typeof(float));
			var original = generator.DefineLabel();
			code[end+1].labels.Add(original);
			code.InsertRange(end+1, new[] {
				new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldloc, product),
				new CodeInstruction(OpCodes.Ldloc_2), new CodeInstruction(OpCodes.Ldloc_1),
				new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Ldfld, phantom),
				new CodeInstruction(OpCodes.Call, typeof(ProgressionPatches).GetMethod(nameof(EliteStarPool), BindingFlags.Static | BindingFlags.NonPublic)),
				new CodeInstruction(OpCodes.Brfalse_S, original), new CodeInstruction(OpCodes.Ret)
			});
			code.InsertRange(at-1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, product) });
			return code;
		}

		private static bool EliteStarPool(Character c, float product, float levelled, float flat, bool phantom)
		{
			if (!c || c.IsPlayer() || c.GetLevel() <= 1 || !Plugin.Active) return false;
			var data = GameAccess.Data(c);
			if (data == null || !data.IsOwner() || Construct.IsPrefab(data)) return false;
			var state = starStates.GetOrCreateValue(c);
			state.CheckedElite = true;
			state.Special = phantom || levelled <= 0f || product <= 0f;
			if (state.Special) return false;
			state.Factor = product / levelled;
			state.Flat = flat;
			// A returning tame can already have a saved scaled pool while providers are
			// still starting up. Do not replace it with a temporary elite maximum.
			bool savedTame = StarHealthActive && GameAccess.Tamed(data) && data.GetFloat(StarPoolKey, 0f) > 0f
				&& data.GetFloat(ZDOVars.s_maxHealth, 0f) > 0f;
			if (!CanScaleStars(c, data))
			{
				state.Level = 0;
				return savedTame;
			}
			if (state.Level != c.GetLevel())
			{
				// ECR can resolve first on load. Ask SLS for the configured pool
				// before vanilla elite HP can clamp an injured creature.
				RecheckStarHealth(c, data, TamedProgression.NativeMaximum(c));
				return savedTame || state.Level == c.GetLevel();
			}
			ApplyStarPool(c, data, state);
			return true;
		}
	}
}
