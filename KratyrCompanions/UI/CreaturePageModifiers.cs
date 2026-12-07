using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using BepInEx.Bootstrap;

namespace Kratyr.Companions
{
	internal static class CreaturePageModifiers
	{
		internal const string EliteGuid = "gglasgow.elitecreaturesreborn";
		private const string StarLevelGuid = "MidnightsFX.StarLevelSystem";
		private const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
		private static readonly Regex WordBoundary = new Regex(@"(?<=[a-z0-9])(?=[A-Z])|[_-]+", RegexOptions.CultureInvariant);
		private static Func<Character, Dictionary<string, int>> starModifiers;
		private static FieldInfo starDefinitions;
		private static PropertyInfo starPrefix, starSuffix;
		private static MethodInfo eliteLookup, eliteTraits, eliteActive, eliteName;
		private static bool starReadFailed, eliteReadFailed;

		internal static void Probe()
		{
			if (Chainloader.PluginInfos.TryGetValue(StarLevelGuid, out var star) && star.Instance)
			{
				var assembly = star.Instance.GetType().Assembly;
				var api = assembly.GetType("StarLevelSystem.API");
				var get = api?.GetMethod("GetCreaturesModifiers", Static, null, new[] { typeof(Character) }, null);
				if (get?.ReturnType == typeof(Dictionary<string, int>))
					starModifiers = (Func<Character, Dictionary<string, int>>)get.CreateDelegate(typeof(Func<Character, Dictionary<string, int>>));
				else Plugin.Log.LogInfo("Creature Page could not find the StarLevelSystem modifier API.");
				starDefinitions = assembly.GetType("StarLevelSystem.Data.CreatureModifiersData")?.GetField("ModifierDefinitions", Static);
				var definition = assembly.GetType("StarLevelSystem.common.DataObjects+CreatureModifierDefinition");
				starPrefix = definition?.GetProperty("NamePrefix");
				starSuffix = definition?.GetProperty("NameSuffix");
			}
			if (Chainloader.PluginInfos.TryGetValue(EliteGuid, out var elite) && elite.Instance)
			{
				var assembly = elite.Instance.GetType().Assembly;
				var mutation = assembly.GetType("EliteCreaturesReborn.Traits.Mutation");
				var lookup = assembly.GetType("EliteCreaturesReborn.Runtime.ReadyElites")?.GetMethod("Of", Static, null, new[] { typeof(Character) }, null);
				var traits = lookup?.ReturnType.GetProperty("Traits")?.GetGetMethod();
				var active = traits?.ReturnType.GetMethod("Active", Type.EmptyTypes);
				var name = mutation == null ? null : assembly.GetType("EliteCreaturesReborn.Traits.MutationCatalog")
					?.GetMethod("Name", Static, null, new[] { mutation }, null);
				if (mutation?.IsEnum == true && active != null && typeof(IEnumerable).IsAssignableFrom(active.ReturnType) && name?.ReturnType == typeof(string))
				{
					eliteLookup = lookup;
					eliteTraits = traits;
					eliteActive = active;
					eliteName = name;
				}
				else Plugin.Log.LogInfo("Creature Page could not find the Elite Creatures Reborn mutation reader.");
			}
		}

		internal static (string[] StarLevel, string[] Elite) Read(Character creature)
			=> (ReadStarLevel(creature), ReadElite(creature));

		private static string[] ReadStarLevel(Character creature)
		{
			if (starModifiers == null) return null;
			try
			{
				var modifiers = starModifiers(creature);
				if (modifiers == null || modifiers.Count == 0) return Array.Empty<string>();
				var definitions = starDefinitions?.GetValue(null) as IDictionary;
				var names = new List<string>(modifiers.Count);
				foreach (string key in modifiers.Keys)
				{
					if (string.IsNullOrWhiteSpace(key) || key.Equals("None", StringComparison.OrdinalIgnoreCase)) continue;
					object definition = definitions?[key];
					string label = definition == null ? null : starPrefix?.GetValue(definition) as string;
					if (definition != null && string.IsNullOrWhiteSpace(label)) label = starSuffix?.GetValue(definition) as string;
					if (!string.IsNullOrWhiteSpace(label) && Localization.instance != null) label = Localization.instance.Localize(label).Trim();
					if (string.IsNullOrWhiteSpace(label) || label.StartsWith("$", StringComparison.Ordinal) || label.StartsWith("[", StringComparison.Ordinal))
						label = WordBoundary.Replace(key, " ");
					names.Add(label);
				}
				names.Sort(StringComparer.CurrentCultureIgnoreCase);
				return names.ToArray();
			}
			catch (Exception ex)
			{
				if (!starReadFailed) Plugin.Log.LogWarning("Could not read StarLevelSystem modifiers. " + (ex.InnerException ?? ex).Message);
				starReadFailed = true;
				return null;
			}
		}

		private static string[] ReadElite(Character creature)
		{
			if (eliteLookup == null) return null;
			try
			{
				if (!(eliteLookup.Invoke(null, new object[] { creature }) is UnityEngine.Component controller) || !controller)
					return Array.Empty<string>();
				var traits = eliteTraits.Invoke(controller, null);
				if (traits == null || !(eliteActive.Invoke(traits, null) is IEnumerable mutations)) return Array.Empty<string>();
				var names = new List<string>();
				var args = new object[1];
				foreach (object mutation in mutations)
				{
					args[0] = mutation;
					var name = eliteName.Invoke(null, args) as string;
					names.Add(string.IsNullOrWhiteSpace(name) ? mutation.ToString() : name);
				}
				return names.ToArray();
			}
			catch (Exception ex)
			{
				if (!eliteReadFailed) Plugin.Log.LogWarning("Could not read Elite Creatures Reborn mutations. " + (ex.InnerException ?? ex).Message);
				eliteReadFailed = true;
				return null;
			}
		}
	}
}
