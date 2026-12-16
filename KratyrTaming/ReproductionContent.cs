using System;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class ReproductionContent
	{
		internal const string Egg = "Kratyr_NeckEgg", Young = "Kratyr_NeckYoung";
		private static GameObject eggPrefab, youngPrefab;
		internal static bool IsEgg(int hash) => eggPrefab && hash == Egg.GetStableHashCode();
		internal static bool IsYoung(int hash) => youngPrefab && hash == Young.GetStableHashCode();
		internal static void Register()
		{
			try
			{
				var pm = PrefabManager.Instance;
				if (pm.GetPrefab(Egg) || pm.GetPrefab(Young)) throw new InvalidOperationException("KT prefab name already registered.");
				var adult = pm.GetPrefab("Neck");
				var shell = pm.GetPrefab("ChickenEgg");
				if (!adult || !adult.GetComponent<MonsterAI>() || !shell || !shell.GetComponent<EggGrow>())
					throw new InvalidOperationException("Neck or ChickenEgg components unavailable.");
				var young = pm.CreateClonedPrefab(Young, adult);
				var body = young.GetComponent<Humanoid>();
				body.m_name = "Young Neck"; body.m_health = Mathf.Max(1f, body.m_health * .3f);
				body.m_defaultItems = body.m_randomWeapon = body.m_randomShield = Array.Empty<GameObject>();
				young.transform.localScale *= .55f;
				young.GetComponent<MonsterAI>().m_fleeIfNotAlerted = true;
				var drop = young.GetComponent<CharacterDrop>();
				if (drop) UnityEngine.Object.DestroyImmediate(drop);
				if (!young.GetComponent<Tameable>()) young.AddComponent<Tameable>();
				var grow = young.GetComponent<Growup>() ?? young.AddComponent<Growup>();
				grow.m_grownPrefab = adult;
				grow.m_growTime = 1800;
				grow.m_inheritTame = true;
				grow.m_altGrownPrefabs?.Clear();
				pm.AddPrefab(young);
				youngPrefab = young;

				var egg = pm.CreateClonedPrefab(Egg, shell);
				var item = egg.GetComponent<ItemDrop>().m_itemData;
				item.m_shared = (ItemDrop.ItemData.SharedData)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(item.m_shared, null);
				item.m_shared.m_name = "Neck Egg";
				item.m_shared.m_description = "A moss-green Neck egg. Keep a fertilized egg warm under cover.";
				item.m_shared.m_maxStackSize = 1;
				egg.transform.localScale *= 1.4f;
				var eggGrow = egg.GetComponent<EggGrow>();
				eggGrow.m_grownPrefab = young;
				eggGrow.m_requireNearbyFire = true;
				eggGrow.m_requireUnderRoof = true;
				var moss = new Color(.42f,.56f,.28f,1f);
				foreach (var renderer in egg.GetComponentsInChildren<Renderer>(true))
				{
					// Clone the materials on this new prefab so instances and runtime icons inherit the tint.
					var materials = renderer.sharedMaterials;
					for (int i = 0; i < materials.Length; i++)
					{
						if (!materials[i]) continue;
						var mat = new Material(materials[i]);
						foreach (var key in new[] { "_Color", "_BaseColor" })
							if (mat.HasProperty(key)) mat.SetColor(key, moss);
						materials[i] = mat;
					}
					renderer.sharedMaterials = materials;
				}
				if (!ItemManager.Instance.AddItem(new CustomItem(egg, false))) throw new InvalidOperationException("Egg item registration failed.");
				eggPrefab = egg;
				if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
				{
					var icon = RenderManager.Instance.Render(egg);
					if (icon) item.m_shared.m_icons = new[] { icon };
				}
			}
			catch (Exception ex) { Plugin.Log.LogError("KT reproductive prefabs unavailable: " + ex.GetBaseException().Message); }
			finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
		}

		internal static void Validate(BiologyProfile b, GameObject parent)
		{
			var scene = ZNetScene.instance;
			var juvenile = scene.GetPrefab(b.Offspring);
			var adult = scene.GetPrefab(b.Adult);
			if (SpeciesRegistry.ValidateCreature(parent) != null || !juvenile || juvenile.name != b.Offspring ||
				!adult || adult.name != b.Adult || SpeciesRegistry.ValidateCreature(adult) != null ||
				!juvenile.TryGetComponent<Growup>(out var grow) || grow.m_grownPrefab != adult ||
				!juvenile.TryGetComponent<Character>(out var child) || child.IsPlayer() || child.m_boss || !string.IsNullOrEmpty(child.m_bossEvent) ||
				!juvenile.GetComponent<ZNetView>() || juvenile == adult || adult.GetComponent<Growup>())
				throw new FormatException(parent.name + " requires a verified juvenile and its matching grown prefab.");
			if (b.Mode == BirthMode.EggLaying && (!eggPrefab || !youngPrefab || scene.GetPrefab(Egg) != eggPrefab ||
				juvenile != youngPrefab || eggPrefab.GetComponent<EggGrow>().m_grownPrefab != youngPrefab ||
				eggPrefab.GetComponent<ItemDrop>().m_itemData.m_shared.m_maxStackSize != 1 || b.Offspring != Young || b.Adult != "Neck"))
				throw new FormatException("Incomplete Neck egg lifecycle.");
		}
	}
}
