using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class SummonStaffCatalog
	{
		internal sealed class Family
		{
			internal int Id, PrefabHash, MaxQuality;
			internal string Provider, Prefab, AbilityName;
			internal SpawnAbility Ability;

			internal bool AcceptsLimit(int quality, int reported)
			{
				if (quality < 1 || quality > MaxQuality || reported <= 0) return false;
				if (StaffCastingPatches.UsesQuality(Ability, Id)) return reported == quality;
				if (reported == Ability.m_maxSpawned) return true;
				return Ability.m_levelUpSettings != null && Ability.m_levelUpSettings.Exists(level => level.m_maxSpawns == reported);
			}
		}

		internal const string FamilyKey = "KratyrCompanions.SummonStaffFamily";
		private static readonly Dictionary<int, Family> families = new Dictionary<int, Family>();
		private static readonly Dictionary<int, Family> legacy = new Dictionary<int, Family>();
		private static readonly HashSet<int> ambiguous = new HashSet<int>();
		private static readonly HashSet<int> logged = new HashSet<int>();
		private static ObjectDB database;
		private static int itemCount;
		private static float nextIndex;

		internal static void Reset()
		{
			database = null; itemCount = 0; nextIndex = 0f;
			families.Clear(); legacy.Clear(); ambiguous.Clear(); logged.Clear();
		}

		internal static Family FromCast(SpawnAbility ability, ItemDrop.ItemData weapon)
		{
			var family = Find(weapon.m_shared.m_name.GetStableHashCode());
			return family != null && PrefabName(ability.gameObject) == family.AbilityName ? family : null;
		}

		internal static Family ForCreature(ZDO data)
		{
			int stamp = data.GetInt(FamilyKey, 0);
			if (stamp != 0)
			{
				var family = Find(stamp);
				return family != null && family.PrefabHash == data.GetPrefab() ? family : null;
			}
			if (data.GetInt(GameAccess.StaffCastLimitKey, data.GetInt(ZDOVars.s_maxInstances, 0)) <= 0) return null;
			Index();
			return legacy.TryGetValue(data.GetPrefab(), out var known) ? known : null;
		}

		internal static Family Find(int id)
		{
			Index();
			return families.TryGetValue(id, out var family) ? family : null;
		}

		internal static void LogUnsupported(int prefab, string detail)
		{
			if (logged.Add(prefab)) Plugin.Log.LogInfo("Summon sustain skipped " + detail + ". Its existing lifecycle remains active.");
		}

		private static void Index()
		{
			var current = ObjectDB.instance;
			if (!current || !ZNetScene.instance || current.m_items.Count == 0) return;
			if (current == database && current.m_items.Count == itemCount && (families.Count != 0 || Time.realtimeSinceStartup < nextIndex)) return;
			database = current; itemCount = current.m_items.Count; nextIndex = Time.realtimeSinceStartup + 5f;
			families.Clear(); legacy.Clear(); ambiguous.Clear();
			foreach (var item in current.m_items)
			{
				var drop = item ? item.GetComponent<ItemDrop>() : null;
				var shared = drop ? drop.m_itemData.m_shared : null;
				string itemName = shared?.m_name;
				if (string.IsNullOrEmpty(itemName)) continue;
				string provider = item.name == "StaffSkeleton" ? "Valheim" : itemName.StartsWith("$bmp_", StringComparison.Ordinal) ? "MagicPlugin" : "Modded";
				var first = AbilityFor(shared.m_attack);
				var second = AbilityFor(shared.m_secondaryAttack);
				if (first && second && first != second) continue;
				var ability = first ? first : second;
				if (!ability || ability.m_spawnOnAwake || !ability.m_commandOnSpawn || ability.m_spawnPrefab?.Length != 1) continue;
				int id = itemName.GetStableHashCode();
				if (ability.m_maxSpawned <= 0 && !StaffCastingPatches.UsesQuality(ability, id)
					&& (ability.m_levelUpSettings == null || !ability.m_levelUpSettings.Exists(level => level.m_maxSpawns > 0))) continue;
				var prefab = ability.m_spawnPrefab[0];
				if (!PersistentCompanion(prefab)) continue;
				if (provider == "Modded" && !GameAccess.IsSummon(prefab.GetComponent<Tameable>()) &&
					!prefab.GetComponent<Tameable>().m_startsTamed) continue;
				int hash = prefab.name.GetStableHashCode();
				var family = new Family
				{
					Id = id, PrefabHash = hash, MaxQuality = Math.Max(1, shared.m_maxQuality), Provider = provider,
					Prefab = prefab.name, AbilityName = ability.gameObject.name, Ability = ability
				};
				families[id] = family;
				if (ambiguous.Contains(hash)) continue;
				if (legacy.TryGetValue(hash, out var previous) && previous.Id != id)
				{
					legacy.Remove(hash);
					ambiguous.Add(hash);
				}
				else legacy[hash] = family;
			}
		}

		internal static bool Casts(ItemDrop.ItemData weapon,bool secondary,Family family)
			=> AbilityFor(secondary ? weapon.m_shared.m_secondaryAttack : weapon.m_shared.m_attack)==family.Ability;

		private static SpawnAbility AbilityFor(Attack attack)
		{
			if (attack == null) return null;
			var direct = SpawnOn(attack.m_spawnOnTrigger) ?? SpawnOn(attack.m_spawnOnHit) ?? SpawnOn(attack.m_attackProjectile);
			if (direct) return direct;
			var projectile = attack.m_attackProjectile ? attack.m_attackProjectile.GetComponent<Projectile>() : null;
			return projectile ? SpawnOn(projectile.m_spawnOnHit) : null;
		}

		private static SpawnAbility SpawnOn(GameObject prefab) => prefab ? prefab.GetComponent<SpawnAbility>() : null;
		private static bool PersistentCompanion(GameObject prefab)
		{
			if (!prefab || prefab.GetComponent<CharacterTimedDestruction>() || prefab.GetComponent<TimedDestruction>()) return false;
			var view = prefab.GetComponent<ZNetView>();
			var tame = prefab.GetComponent<Tameable>();
			return view && view.m_persistent && GameAccess.Eligible(tame);
		}

		private static string PrefabName(GameObject instance)
		{
			const string clone = "(Clone)";
			string name = instance.name;
			return name.EndsWith(clone, StringComparison.Ordinal) ? name.Substring(0, name.Length - clone.Length) : name;
		}
	}
}
