using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;

namespace Kratyr.Companions
{
	internal static class StarLevelNameCompatibility
	{
		private static Func<Character, string> baseName;

		internal static void Install(Harmony harmony)
		{
			var names = AccessTools.TypeByName("StarLevelSystem.modules.UI.UIPatches+DisplayCreatureNameChanges");
			if (names == null) return;
			try
			{
				var patch = AccessTools.DeclaredMethod(names, "Prefix", new[] { typeof(Character), typeof(string).MakeByRefType() });
				var modifiers = names.Assembly.GetType("StarLevelSystem.modules.Modifiers.CreatureModifiers");
				var getName = modifiers == null ? null : AccessTools.DeclaredMethod(modifiers, "CustomOrDefaultName", new[] { typeof(Character) });
				if (patch?.ReturnType != typeof(bool) || getName?.ReturnType != typeof(string) || !getName.IsStatic)
					throw new MissingMethodException("StarLevelSystem's hover-name contract changed.");
				baseName = (Func<Character, string>)getName.CreateDelegate(typeof(Func<Character, string>));
				harmony.Patch(patch, transpiler: new HarmonyMethod(typeof(StarLevelNameCompatibility), nameof(PreserveModifiers)));
			}
			catch (Exception ex) { Plugin.Log.LogWarning("StarLevelSystem nickname integration unavailable. " + ex.Message); }
		}

		internal static IEnumerable<CodeInstruction> PreserveModifiers(IEnumerable<CodeInstruction> instructions)
		{
			var code = instructions.ToList();
			var name = typeof(ZDOVars).GetField(nameof(ZDOVars.s_tamedName));
			var get = typeof(ZDO).GetMethod(nameof(ZDO.GetString), new[] { typeof(int), typeof(string) });
			int index = code.FindIndex(i => Equals(i.operand, get));
			if (name == null || code.Count(i => Equals(i.operand, get)) != 1 || index < 3 || !Equals(code[index - 3].operand, name))
				throw new InvalidOperationException("Expected the single nickname read in the StarLevelSystem hover patch.");
			var previous = code[index];
			var character = new CodeInstruction(OpCodes.Ldarg_0);
			character.labels.AddRange(previous.labels);
			previous.labels.Clear();
			previous.opcode = OpCodes.Call;
			previous.operand = typeof(StarLevelNameCompatibility).GetMethod(nameof(ReadDecoratedNickname), BindingFlags.Static | BindingFlags.NonPublic);
			code.Insert(index, character);
			return code;
		}

		private static string ReadDecoratedNickname(ZDO data, int key, string decorated, Character creature)
		{
			string raw = data.GetString(key, "");
			if (string.IsNullOrWhiteSpace(raw)) return decorated;
			if (!Plugin.Active || !GameAccess.Tamed(data) || baseName == null) return raw;
			string original = baseName(creature);
			if (!string.IsNullOrEmpty(original) && Localization.instance != null) original = Localization.instance.Localize(original);
			var tame = creature.GetComponent<Tameable>();
			string nickname = (tame ? tame.GetText() : raw)?.RemoveRichTextTags();
			return CreatureDisplayName.WithNickname(decorated, original, nickname);
		}
	}
}
