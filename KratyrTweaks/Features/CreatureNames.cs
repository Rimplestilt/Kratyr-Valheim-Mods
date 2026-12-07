using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class CreatureNames
	{
		internal const string ZephyrGuid = "Zephyrfit.Taming";
		internal const string StarGuid = "MidnightsFX.StarLevelSystem";
		internal const string EliteGuid = "gglasgow.elitecreaturesreborn";
		private enum NameMode { SexSpecific, SpeciesWithSex, OriginalSpecies }
		private static NameMode mode;
		private static Harmony patches;
		private static Func<bool> configReady;
		private static Func<Component, bool> isDeer;
		private static Func<Component, int> sexMode;
		private static Func<int, string> deerKey;
		private static Func<string, string> localize;
		private static Func<Character, TMP_Text, string> sexGlyph;
		private static Func<Tameable, string> vanillaTameName;
		private static AccessTools.FieldRef<Character, ZNetView> view;
		private static AccessTools.FieldRef<object, Character> hudCharacter;
		private static AccessTools.FieldRef<object, TextMeshProUGUI> hudName;
		private static MethodInfo sexMethod, tameNameMethod;
		private static Func<Character, object> findStarEntry;
		private static Func<object, string> starSource;
		private static Func<Character, object, string> buildStarName;
		private static readonly ConditionalWeakTable<Character, StarName> StarNames = new ConditionalWeakTable<Character, StarName>();
		[ThreadStatic] private static (Character Creature, string Name, bool Custom) starBase;

		private sealed class StarName
		{
			internal object Entry;
			internal string Source, Name, Display;
			internal bool Custom;
			internal int Level;
		}

		internal static void Install(ConfigFile config, ManualLogSource log)
		{
			const string section = "Creature Name Compatibility";
			var enabled = config.Bind(section, "Enabled", true, "Compose Zephyrfit names with creature modifiers. Requires restart.");
			mode = config.Bind(section, "Mode", NameMode.SexSpecific,
				"SexSpecific uses Zephyrfit species variants where available, SpeciesWithSex uses the species and a sex glyph, "
				+ "OriginalSpecies uses the species alone. Requires restart.").Value;
			if (!enabled.Value)
			{
				log.LogInfo("Creature name compatibility inactive by configuration.");
				return;
			}
			if (!Chainloader.PluginInfos.TryGetValue(ZephyrGuid, out var zephyr) || zephyr.Instance == null)
			{
				log.LogInfo("Creature name compatibility inactive: Zephyrfit dependency absent.");
				return;
			}
			var zephyrType = zephyr.Instance.GetType();
			var assembly = zephyrType.Assembly;
			string dependencies = $"Zephyrfit {zephyr.Metadata.Version}, StarLevelSystem {Version(StarGuid)}, Elite Creatures Reborn {Version(EliteGuid)}";
			try
			{
				var characterName = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.GetHoverName), Type.EmptyTypes);
				var tameHover = AccessTools.DeclaredMethod(typeof(Tameable), nameof(Tameable.GetHoverText), Type.EmptyTypes);
				var deerHover = Require(assembly, "Zephyrfit.Taming.DeerHoverName", "Postfix", typeof(void), typeof(Character), typeof(string).MakeByRefType());
				var deerTame = Require(assembly, "Zephyrfit.Taming.DeerTameName", "Postfix", typeof(void), typeof(Tameable), typeof(string).MakeByRefType());
				var overhead = Require(assembly, "Zephyrfit.Taming.OverheadSex", "Postfix", typeof(void), typeof(EnemyHud));
				var hover = Require(assembly, "Zephyrfit.Taming.BreedingPresentation", "Hover", typeof(string), typeof(Character), typeof(string));
				sexMethod = Require(assembly, "Zephyrfit.Taming.BreedingPresentation", "Sex", typeof(string), typeof(Character), typeof(TMP_Text));
				tameNameMethod = AccessTools.DeclaredMethod(typeof(Tameable), "GetName", Type.EmptyTypes);
				var ready = AccessTools.StaticFieldRefAccess<bool>(AccessTools.DeclaredField(zephyrType, "ConfigReady"));
				configReady = () => ready();
				isDeer = Delegate<Func<Component, bool>>(assembly, "Zephyrfit.Taming.DeerState", "IsDeer", typeof(bool), typeof(Component));
				deerKey = Delegate<Func<int, string>>(assembly, "Zephyrfit.Taming.DeerTraits", "NameKey", typeof(string), typeof(int));
				localize = Delegate<Func<string, string>>(assembly, "Zephyrfit.Taming.Texts", "L", typeof(string), typeof(string));
				sexGlyph = AccessTools.MethodDelegate<Func<Character, TMP_Text, string>>(sexMethod);
				vanillaTameName = AccessTools.MethodDelegate<Func<Tameable, string>>(tameNameMethod);
				view = AccessTools.FieldRefAccess<Character, ZNetView>("m_nview");
				var sexModeMethod = AccessTools.DeclaredMethod(assembly.GetType("Zephyrfit.Taming.AnimalSexState"), "Mode", new[] { typeof(Component) });
				if (sexModeMethod?.IsStatic != true || !sexModeMethod.ReturnType.IsEnum) throw new MissingMethodException("Zephyrfit sex mode getter changed.");
				var component = Expression.Parameter(typeof(Component));
				sexMode = Expression.Lambda<Func<Component, int>>(Expression.Convert(Expression.Call(sexModeMethod, component), typeof(int)), component).Compile();
				CheckCall(deerHover, Require(assembly, "Zephyrfit.Taming.DeerTraits", "NameKey", typeof(string), typeof(int)), 1);
				CheckCall(deerTame, Require(assembly, "Zephyrfit.Taming.DeerTraits", "NameKey", typeof(string), typeof(int)), 1);
				CheckCall(overhead, sexMethod, 1);
				CheckCall(hover, sexMethod, 1);
				CheckCall(tameHover, tameNameMethod, 1);

				patches = new Harmony(Core.Plugin.PluginGuid + ".CreatureNames");
				InstallStarNames();
				patches.Patch(deerHover, prefix: Hook(nameof(SkipDeerOverwrite)));
				if (mode != NameMode.SexSpecific) patches.Patch(deerTame, prefix: Hook(nameof(SkipDeerOverwrite)));
				var nameHook = Hook(nameof(ComposeHoverName));
				nameHook.priority = Priority.First;
				nameHook.before = new[] { EliteGuid };
				patches.Patch(characterName, postfix: nameHook);
				patches.Patch(tameHover, transpiler: Hook(nameof(ReplaceTameHoverName)));
				patches.Patch(overhead, transpiler: Hook(nameof(ReplaceGlyph)));
				patches.Patch(hover, transpiler: Hook(nameof(ReplaceGlyph)));
				log.LogInfo($"Creature name compatibility active ({mode}) with {dependencies}.");
			}
			catch (Exception ex)
			{
				Uninstall();
				log.LogWarning($"Creature name compatibility disabled for {dependencies}. {ex.Message}");
			}
		}

		private static void InstallStarNames()
		{
			if (!Chainloader.PluginInfos.TryGetValue(StarGuid, out var star) || star.Instance == null) return;
			var assembly = star.Instance.GetType().Assembly;
			var modifiers = assembly.GetType("StarLevelSystem.modules.Modifiers.CreatureModifiers", true);
			var baseName = Require(assembly, modifiers.FullName, "CustomOrDefaultName", typeof(string), typeof(Character));
			var modifierType = assembly.GetType("StarLevelSystem.common.DataObjects+ModifierType", true);
			var build = Require(assembly, modifiers.FullName, "BuildCreatureLocalizableName", typeof(string),
				typeof(Character), typeof(Dictionary<,>).MakeGenericType(typeof(string), modifierType));
			CheckCall(build, baseName, 2);
			var cacheType = assembly.GetType("StarLevelSystem.common.DataObjects+CharacterCacheEntry", true);
			var lookup = Require(assembly, "StarLevelSystem.Data.CompositeLazyCache", "GetCacheEntry", cacheType, typeof(Character));
			var getSource = AccessTools.DeclaredMethod(cacheType, "get_CreatureNameLocalizable", Type.EmptyTypes);
			var getModifiers = AccessTools.DeclaredMethod(cacheType, "get_CreatureModifiers", Type.EmptyTypes);
			var creature = Expression.Parameter(typeof(Character));
			var entry = Expression.Parameter(typeof(object));
			var cache = Expression.Convert(entry, cacheType);
			findStarEntry = Expression.Lambda<Func<Character, object>>(Expression.Convert(Expression.Call(lookup, creature), typeof(object)), creature).Compile();
			starSource = Expression.Lambda<Func<object, string>>(Expression.Call(cache, getSource), entry).Compile();
			buildStarName = Expression.Lambda<Func<Character, object, string>>(
				Expression.Call(build, creature, Expression.Call(cache, getModifiers)), creature, entry).Compile();
			var hudData = AccessTools.Inner(typeof(EnemyHud), "HudData") ?? throw new TypeLoadException("EnemyHud.HudData");
			var hud = Require(assembly, "StarLevelSystem.modules.UI.UIHudControl", "UpdateHudForAllLevels", typeof(void), hudData);
			hudCharacter = AccessTools.FieldRefAccess<Character>(hudData, "m_character");
			hudName = AccessTools.FieldRefAccess<TextMeshProUGUI>(hudData, "m_name");
			patches.Patch(baseName, postfix: Hook(nameof(ComposeStarBaseName)));
			patches.Patch(hud, postfix: Hook(nameof(ComposeStarHudName)));
		}

		private static string Version(string guid) => Chainloader.PluginInfos.TryGetValue(guid, out var plugin)
			? plugin.Metadata.Version.ToString() : "absent";

		private static MethodInfo Require(Assembly assembly, string typeName, string name, Type result, params Type[] parameters)
		{
			var type = assembly.GetType(typeName, true);
			var method = AccessTools.DeclaredMethod(type, name, parameters);
			if (method?.IsStatic != true || method.ReturnType != result) throw new MissingMethodException(typeName, name);
			return method;
		}

		private static T Delegate<T>(Assembly assembly, string type, string name, Type result, params Type[] parameters) where T : System.Delegate
			=> AccessTools.MethodDelegate<T>(Require(assembly, type, name, result, parameters));

		private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(CreatureNames), name);

		internal static void Uninstall()
		{
			patches?.UnpatchSelf();
			patches = null;
		}

		private static bool SkipDeerOverwrite() => false;

		private static ZDO Data(Character creature)
		{
			var network = creature ? view(creature) : null;
			return network && network.IsValid() ? network.GetZDO() : null;
		}

		private static bool HasCustomName(ZDO data) => data != null
			&& (!string.IsNullOrWhiteSpace(data.GetString(ZDOVars.s_tamedName, ""))
				|| !string.IsNullOrWhiteSpace(data.GetString(ZDOVars.s_overrideHoverName, "")));

		private static bool DeerHasSpeciesName(Character creature, ZDO data)
			=> data != null && configReady() && isDeer(creature) && !HasCustomName(data);

		private static void ComposeStarBaseName(Character __0, ref string __result)
		{
			if (ReferenceEquals(starBase.Creature, __0) && (starBase.Custom || __result == __0.m_name))
				__result = starBase.Name;
		}

		private static void ComposeHoverName(Character __instance, ref string __result)
		{
			if (!configReady() || sexMode(__instance) == 0) return;
			var data = Data(__instance);
			if (data == null) return;
			bool custom = HasCustomName(data);
			bool deer = isDeer(__instance);
			if (!custom && (mode != NameMode.SexSpecific || !deer)) return;
			string name;
			if (custom)
			{
				var tame = __instance.GetComponent<Tameable>();
				name = tame ? tame.GetHoverName() : data.GetString(ZDOVars.s_overrideHoverName, "");
				if (string.IsNullOrWhiteSpace(name)) return;
			}
			else name = deerKey(__instance.GetLevel());
			var entry = findStarEntry?.Invoke(__instance);
			if (entry != null && starSource(entry) is string source)
				__result = LocalizeStarName(__instance, entry, source, name, custom);
			else if (!custom && __result == localize(__instance.m_name)) __result = localize(name);
		}

		private static string LocalizeStarName(Character creature, object entry, string source, string name, bool custom)
		{
			var memo = StarNames.GetValue(creature, _ => new StarName());
			int level = creature.GetLevel();
			if (!ReferenceEquals(memo.Entry, entry) || memo.Source != source || memo.Name != name || memo.Custom != custom || memo.Level != level)
			{
				var previous = starBase;
				starBase = (creature, name, custom);
				try { memo.Display = buildStarName(creature, entry); }
				finally { starBase = previous; }
				memo.Entry = entry;
				memo.Source = source;
				memo.Name = name;
				memo.Custom = custom;
				memo.Level = level;
			}
			return localize(memo.Display);
		}

		private static void ComposeStarHudName(object __0)
		{
			if (__0 == null || !hudName(__0)) return;
			var creature = hudCharacter(__0);
			if (!creature || sexMode(creature) == 0) return;
			var label = hudName(__0);
			string name = localize(creature.GetHoverName());
			if (!string.IsNullOrEmpty(name) && label.text != name) label.text = name;
		}

		private static string ComposeTameHoverName(Tameable tame)
		{
			var creature = tame.GetComponent<Character>();
			return creature && sexMode(creature) != 0 ? localize(creature.GetHoverName()) : vanillaTameName(tame);
		}

		private static string DisplayGlyph(Character creature, TMP_Text label)
		{
			if (mode == NameMode.OriginalSpecies || mode == NameMode.SexSpecific && DeerHasSpeciesName(creature, Data(creature)))
				return "";
			return sexGlyph(creature, label);
		}

		private static IEnumerable<CodeInstruction> ReplaceTameHoverName(IEnumerable<CodeInstruction> source)
			=> ReplaceCall(source, tameNameMethod, nameof(ComposeTameHoverName));

		private static IEnumerable<CodeInstruction> ReplaceGlyph(IEnumerable<CodeInstruction> source)
			=> ReplaceCall(source, sexMethod, nameof(DisplayGlyph));

		private static void CheckCall(MethodBase target, MethodInfo method, int count)
		{
			if (target == null || method == null || PatchProcessor.GetOriginalInstructions(target).Count(i => i.Calls(method)) != count)
				throw new InvalidOperationException($"Unexpected naming call in {target}.");
		}

		private static IEnumerable<CodeInstruction> ReplaceCall(IEnumerable<CodeInstruction> source, MethodInfo method, string replacement)
		{
			var code = source.ToList();
			var calls = code.Where(i => i.Calls(method)).ToArray();
			if (calls.Length != 1) throw new InvalidOperationException($"Unexpected patched naming call {method}.");
			calls[0].opcode = OpCodes.Call;
			calls[0].operand = AccessTools.DeclaredMethod(typeof(CreatureNames), replacement);
			return code;
		}
	}
}
