using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class SpeciesProfile
	{
		internal string Name;
		internal TamingRules Rules;
		internal List<ItemDrop> Wild, Maintenance;
		internal string WildLabel, MaintenanceLabel;
		internal bool NativeTameable;
	}

	internal static class SpeciesRegistry
	{
		private static Dictionary<int, SpeciesProfile> profiles = new();
		private static Dictionary<string, string> diagnostics = new();
		internal static Dictionary<int, BiologyProfile> Biology { get; private set; } = new();
		private static HashSet<int> latePrefabs = new();
		internal static bool FirstUnresolvedSpawn(int hash) => latePrefabs.Remove(hash);
		internal static IEnumerable<string> CatalogIds => diagnostics.Keys.Concat(profiles.Values.Select(p=>p.Name));
		internal static int Count => profiles.Count;
		internal static BreedingPolicy Mating {get; private set;}
		internal static bool FullyResolved { get; private set; }
		internal static bool UsesSkillGate { get; private set; }
		internal static bool TryGet(int hash, out SpeciesProfile profile) => profiles.TryGetValue(hash, out profile);
		internal static string Signature { get; private set; } = "";

		private static string Fingerprint(string yaml, Dictionary<int, SpeciesProfile> entries, Dictionary<int,BiologyProfile> biology)
		{
			using var bytes = new MemoryStream();
			using (var writer = new BinaryWriter(bytes, Encoding.UTF8, true))
			{
				writer.Write(yaml);
				writer.Write(biology.Count);
				foreach (var id in biology.Keys.OrderBy(id => id)) writer.Write(id);
				foreach (var p in entries.Values.OrderBy(e => e.Name, StringComparer.Ordinal))
				{
					writer.Write(p.Name);
					writer.Write(p.NativeTameable);
					writer.Write(p.Rules.PassiveAnimal);
					var prefab = ZNetScene.instance.GetPrefab(p.Name);
					var tame = prefab.GetComponent<Tameable>();
					writer.Write(p.Rules.DurationSeconds ?? (tame ? tame.m_tamingTime : 1800f));
					writer.Write(p.Rules.FedSeconds ?? (tame ? tame.m_fedDuration : 30f));
					writer.Write(p.Rules.SearchIntervalSeconds ?? prefab.GetComponent<MonsterAI>()?.m_consumeSearchInterval ?? 10f);
					foreach (var diet in new[] { p.Wild, p.Maintenance })
					{
						writer.Write(diet.Count);
						foreach (var food in diet) writer.Write(food.name);
					}
				}
			}
			bytes.Position = 0;
			using var hash = SHA256.Create();
			return Convert.ToBase64String(hash.ComputeHash(bytes));
		}

		internal static void Clear()
		{
			profiles.Clear();
			Biology.Clear();
			Mating=null;
			diagnostics.Clear();
			latePrefabs.Clear();
			UsesSkillGate = false;
			FullyResolved = false;
			Signature = "";
		}

		internal static void Resolve(string yaml, bool strict, string expectedIds = null, bool late = false)
		{
			var policies = SpeciesDocument.Parse(yaml, out var speciesBiology);
			var biology = new Dictionary<int, BiologyProfile>();
			foreach (var entry in speciesBiology)
			{
				var prefab = ZNetScene.instance.GetPrefab(entry.Key);
				if (!prefab || prefab.name != entry.Key || !prefab.TryGetComponent<Character>(out var body) || body is Player || body.m_boss)
				{
					if (entry.Value.Custom) throw new FormatException("Missing or unsupported breeding parent " + entry.Key);
					continue;
				}
				if (entry.Value.Custom) ReproductionContent.Validate(entry.Value, prefab);
				biology.Add(entry.Key.GetStableHashCode(), entry.Value);
			}
			var next = new Dictionary<int, SpeciesProfile>();
			var diets = new DietCache();
			var issues = new Dictionary<string, string>();
			foreach (var pair in policies)
			{
				var prefab = ZNetScene.instance.GetPrefab(pair.Key);
				var reason = ValidateCreature(prefab, pair.Value.PassiveAnimal);
				if (prefab && prefab.name != pair.Key) reason = "prefab hash collision";
				if (pair.Value.Policy == "inherit") continue;
				if (reason != null) { issues.Add(pair.Key, reason); continue; }
				var rules = pair.Value;
				var native = prefab.GetComponent<Tameable>();
				var nativeDiet = prefab.GetComponent<MonsterAI>()?.m_consumeItems ?? new List<ItemDrop>();
				try
				{
					var wild = diets.Resolve(rules.WildFoods, nativeDiet);
					var maintenance = diets.Resolve(rules.MaintenanceFoods, nativeDiet);
					if (!native && rules.Policy == "enable" && wild.Count == 0)
						throw new FormatException("a new tameable requires at least one wild food");
					next.Add(pair.Key.GetStableHashCode(), new SpeciesProfile
					{
						Name = pair.Key, Rules = rules, Wild = wild, Maintenance = maintenance,
						WildLabel = Describe(wild), MaintenanceLabel = Describe(maintenance), NativeTameable = native
					});
				}
				catch (FormatException ex) { issues.Add(pair.Key, ex.Message); }
			}
			if (strict && issues.Count != 0)
				throw new FormatException(string.Join(", ", issues.Select(p => p.Key + ": " + p.Value)));
			var mating = new BreedingPolicy(biology);
			string fingerprint = Fingerprint(yaml+"\n# "+mating.Signature, next, biology);
			if (expectedIds != null && fingerprint != expectedIds)
				throw new FormatException("Resolved species differ from the host. Check installed creature and food mods.");
			if (Plugin.Ready && (profiles.Any(p => !next.TryGetValue(p.Key, out var replacement) ||
				replacement.Rules.PassiveAnimal != p.Value.Rules.PassiveAnimal || replacement.Rules.Policy != p.Value.Rules.Policy) || next.Count != profiles.Count && !late))
				throw new FormatException("Species or policy mode changed. Reload the world to apply this structural edit.");
			if (!late) latePrefabs = new HashSet<int>(issues.Where(p => p.Value == "prefab missing").Select(p => p.Key.GetStableHashCode()));
			if (Plugin.Ready && (Biology.Any(p => p.Value.Mode != BirthMode.Native &&
				(!biology.TryGetValue(p.Key, out var b) || b.Mode != p.Value.Mode || b.Adult != p.Value.Adult || b.Offspring != p.Value.Offspring)) ||
				biology.Any(p => p.Value.Mode != BirthMode.Native && (!Biology.TryGetValue(p.Key, out var b) || b.Mode != p.Value.Mode))))
				throw new FormatException("Reload the world to change reproductive lifecycle ownership.");
			Mating=mating;
			Biology = biology;
			Signature = fingerprint;
			profiles = next;
			diagnostics = issues;
			FullyResolved = issues.Count == 0;
			UsesSkillGate = next.Values.Any(p => p.Rules.MinimumSkill > 0);
			foreach (var issue in issues) Plugin.Log.LogWarning(issue.Key + ": " + issue.Value);
		}

		internal static string ValidateCreature(GameObject prefab, bool allowPassive = false)
		{
			if (!prefab) return "prefab missing";
			if (!prefab.TryGetComponent<Character>(out var c) || !prefab.GetComponent<ZNetView>()) return "not a networked creature";
			if (c is Player || c.m_boss || !string.IsNullOrEmpty(c.m_bossEvent)) return "player / boss / encounter";
			if (prefab.TryGetComponent<AnimalAI>(out var animal))
			{
				if (!allowPassive) return "passive AI requires species opt-in";
				if (!Plugin.Passive && !PassiveAnimals.Ready) return "passive hooks unavailable";
				if (animal.GetType() != typeof(AnimalAI) || !animal.enabled || animal.m_randomFly ||
					prefab.GetComponents<BaseAI>().Length != 1 || prefab.GetComponent<Tameable>() ||
					prefab.GetComponent<Growup>() || !prefab.GetComponent<ZSyncAnimation>())
					return "unsupported passive AI, juvenile or existing provider";
			}
			else if (!(c is Humanoid)) return "requires Humanoid for combat AI";
			else if (!prefab.GetComponent<MonsterAI>() || allowPassive) return "unsupported AI";
			var tame = prefab.GetComponent<Tameable>();
			if (tame && (tame.m_startsTamed || tame.m_unsummonDistance > 0 || tame.m_unsummonOnOwnerLogoutSeconds > 0))
				return "starts tamed / summon";
			return null;
		}

		// Rules inherited from the same group share the same array. Cache within one
		// resolution pass only. CreatureState always copies the result into its own AI list.
		internal sealed class DietCache
		{
			private readonly Dictionary<string[],List<ItemDrop>> resolved = new();
			internal List<ItemDrop> Resolve(string[] ids, List<ItemDrop> native)
			{
				if (ids == null) return ResolveFood(null, native);
				if (!resolved.TryGetValue(ids, out var items))
					resolved.Add(ids, items = ResolveFood(ids, native));
				return items;
			}
		}

		private static List<ItemDrop> ResolveFood(string[] ids, List<ItemDrop> native)
		{
			if (ids == null) return native.Where(item => item && item.m_itemData?.m_shared != null).ToList();
			var items = new List<ItemDrop>(ids.Length);
			foreach (string id in ids)
			{
				var prefab = ZNetScene.instance.GetPrefab(id);
				if (!prefab || prefab.name != id || !prefab.TryGetComponent<ItemDrop>(out var item) || item.m_itemData?.m_shared == null)
					throw new FormatException("unresolved food " + id);
				items.Add(item);
			}
			return items;
		}

		private static string Describe(List<ItemDrop> items) =>
			items.Count == 0 ? "none" : string.Join(", ", items.Where(i => i).Select(i => i.m_itemData.m_shared.m_name));

		internal static void WriteCatalog()
		{
			try
			{
				var animals = new StringBuilder("Prefab\tPreset\tPassive adapter\tGround fit\tBody\n");
				var text = new StringBuilder("Prefab\tNative AI\tNative tameable\tKT status\tWild foods\tMaintenance foods\tSex\tReproduction\n");
				foreach (string name in ZNetScene.instance.GetPrefabNames().OrderBy(n => n, StringComparer.Ordinal))
				{
					var obj = ZNetScene.instance.GetPrefab(name);
					if (!obj || !obj.GetComponent<Character>()) continue;
					var ai = obj.GetComponent<BaseAI>();
					if (ai is AnimalAI || Standalone.PassiveCandidate(name))
					{
						string issue = ValidateCreature(obj,true);
						string fit = "";
						if (issue == null && name == "Deer")
						{
							try { fit = PackReview.Fit(name,"Horizontal").Bone; }
							catch (Exception ex) { fit = ex.GetBaseException().Message; }
						}
						animals.Append(name).Append('\t').Append(Standalone.PassiveCandidate(name) ? "known" : "manual")
							.Append('\t').Append(issue ?? "reference OK").Append('\t').Append(fit).Append('\t').AppendLine(obj.GetComponent<Character>().GetType().Name);
					}
					profiles.TryGetValue(name.GetStableHashCode(), out var profile);
					Biology.TryGetValue(name.GetStableHashCode(), out var bio);
					string status = Plugin.Passive ? "catalog only (legacy provider)" :
						diagnostics.TryGetValue(obj.name, out var problem) ? problem :
						profile != null ? profile.Rules.Policy : ValidateCreature(obj) ?? "inherit";
					text.Append(obj.name).Append('\t').Append(ai ? ai.GetType().Name : "none").Append('\t')
						.Append(obj.GetComponent<Tameable>() ? "yes" : "no").Append('\t').Append(status).Append('\t')
						.Append(profile == null ? "" : string.Join(", ", profile.Wild.Select(f => f.name))).Append('\t')
						.Append(profile == null ? "" : string.Join(", ", profile.Maintenance.Select(f => f.name))).Append('\t')
						.Append(Plugin.Passive ? "" : (bio?.Sex ?? SexMode.Unassigned).ToString()).Append('\t')
						.AppendLine(Plugin.Passive ? "" : (bio?.Mode ?? BirthMode.Native).ToString());
				}
				Plugin.WriteFile(Path.Combine(Plugin.DirectoryPath, "SpeciesCatalog.tsv"), text.ToString());
				Plugin.WriteFile(Path.Combine(Plugin.DirectoryPath, "PassiveAnimals.tsv"), animals.ToString());
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Could not write species catalog: " + ex.Message); }
		}
	}
}
