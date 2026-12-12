using System;
using System.Collections.Generic;
using System.IO;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructContent
	{
		internal static bool Ready { get; private set; }
		private static readonly HashSet<int> registeredChassis = new HashSet<int>();
		internal static bool Registered(ConstructChassis chassis) => chassis != null && registeredChassis.Contains(chassis.Id);
		internal static EffectList CollapseEffects { get; private set; }
		internal static void AwardRepairExperience(Player player, float health)
		{
			if (CompanionNetwork.SpecializationEnabled && health > 0f)
				Specializations.Award(player.GetPlayerID(), CompanionKind.Construct, health / RepairProgress.MinimumHealth, Subclass.Mechanist);
		}

		internal static void Install()
		{
			LocalizationManager.Instance.GetLocalization().AddTranslation("English", ArtificerEnglish.Text);
			PrefabManager.OnVanillaPrefabsAvailable += Register;
		}

		internal static void Uninstall() => PrefabManager.OnVanillaPrefabsAvailable -= Register;

		private static void Register()
		{
			try
			{
				if (ConstructFeature.LegacyInstalled)
				{
					Plugin.Log.LogWarning("The standalone Artificer add-on is loaded. Remove it before using the integrated Artificer. The legacy add-on keeps its prefab registration for this session.");
					return;
				}
				Specializations.RegisterArtificer();
				var prefabs = PrefabManager.Instance;
				var workbenchSource = RequirePrefab("piece_workbench");
				// The workbench checks optional fittings against ObjectDB when displaying them.
				// Prefab registration only depends on the sources used to build the piece, items, and construct.
				foreach (string sourceItem in new[] { "Wood", "Stone", "Resin", "TrophyGreydwarf" }) RequirePrefab(sourceItem);
				if (!workbenchSource.GetComponent<CraftingStation>()) throw new InvalidOperationException("The native workbench prefab changed.");
				var station = new CustomPiece(WoodGreydwarf.Workbench, "piece_workbench", new PieceConfig
				{
					Name = "$kc_artificer_station", Description = "$kc_artificer_station_desc", PieceTable = PieceTables.Hammer,
					Category = "Crafting", CraftingStation = "piece_workbench",
					Requirements = new[] { new RequirementConfig("Wood", 20), new RequirementConfig("Stone", 10), new RequirementConfig("Resin", 5) }
				});
				station.PiecePrefab.GetComponent<CraftingStation>().m_name = "$kc_artificer_station";
				ConstructStorage.AddTo(station.PiecePrefab);
				ConstructAppearance.MakeGrayscale(station.PiecePrefab);
				var piece = station.PiecePrefab.GetComponent<Piece>();
				if (ConstructAppearance.GrayscaleIcon(piece.m_icon) is Sprite benchIcon) piece.m_icon = benchIcon;
				Deployment.LandingEffects = workbenchSource.GetComponent<Piece>()?.m_placeEffect;
				var collapseEffects = new List<EffectList.EffectData>();
				var flash = FindCosmeticEffect("vfx_BombBlob_explode_lava") ?? FindCosmeticEffect("fx_dynamite_explosion");
				if (flash) collapseEffects.Add(new EffectList.EffectData { m_prefab = flash, m_enabled = true });
				var burst = FindCosmeticEffect("sfx_bombdynamite_explosion");
				if (burst) collapseEffects.Add(new EffectList.EffectData { m_prefab = burst, m_enabled = true });
				if (collapseEffects.Count > 0) CollapseEffects = new EffectList { m_effectPrefabs = collapseEffects.ToArray() };
				GameObject FindCosmeticEffect(string id)
				{
					var effect = prefabs.GetPrefab(id);
					return effect && !effect.GetComponentInChildren<Aoe>(true) && !effect.GetComponentInChildren<Projectile>(true) ? effect : null;
				}
				if (!PieceManager.Instance.AddPiece(station)
					|| !RegisterComponent(WoodGreydwarf.Core, "SurtlingCore", "$kc_artificer_core", "$kc_artificer_core_desc")
					|| !RegisterComponent(WoodGreydwarf.Frame, "Wood", "$kc_artificer_frame", "$kc_artificer_frame_desc")
					|| !RegisterComponent(WoodGreydwarf.Joints, "Chain", "$kc_artificer_joints", "$kc_artificer_joints_desc")
					|| !RegisterComponent(ConstructModules.Prefab(ModuleKind.Armor), "Bronze", ConstructModules.Name(ModuleKind.Armor), ConstructModules.Effect(ModuleKind.Armor))
					|| !RegisterComponent(ConstructModules.Prefab(ModuleKind.Attack), "BoneFragments", ConstructModules.Name(ModuleKind.Attack), ConstructModules.Effect(ModuleKind.Attack))
					|| !RegisterComponent(ConstructModules.Prefab(ModuleKind.Speed), "Dandelion", ConstructModules.Name(ModuleKind.Speed), ConstructModules.Effect(ModuleKind.Speed))
					|| !RegisterComponent(ConstructPockets.Prefab, "BlackCore", "Storage Module", "Optional golem component that adds an inventory.")
					|| !RegisterComponent(WoodGreydwarf.Kit, "TrophyGreydwarf", "$kc_artificer_wood_kit", "$kc_artificer_wood_kit_desc"))
					throw new InvalidOperationException("An Artificer prefab could not be registered.");
				foreach (var def in ModuleDefinition.All.Values)
				{
					if (def.Kind != ModuleKind.Storage && !RegisterComponent(ConstructModules.Prefab(def.Kind), "BlackCore", ConstructModules.Name(def.Kind), def.Stat))
						throw new InvalidOperationException("Unavailable module " + def.Kind);
					if (!RegisterComponent(ConstructModules.Prefab(def.Kind) + "_Gilded", "BlackCore", "<color=#DDA64C>Gilded " + ConstructModules.Name(def.Kind) + "</color>", def.Stat))
						throw new InvalidOperationException("Unavailable Gilded module " + def.Kind);
				}
				foreach (var chassis in ConstructChassis.All)
				{
					try { RegisterChassis(prefabs, chassis); }
					catch (Exception error) { Plugin.Log.LogWarning($"Golem form {chassis.Name} unavailable. {error.Message}"); }
				}
				Ready = Registered(ConstructChassis.Greydwarf) && Specializations.Skill(CompanionKind.Construct) != Skills.SkillType.None;
				Plugin.Log.LogInfo($"Artificer registration ready={Ready}; skill={(int)Specializations.Skill(CompanionKind.Construct)}; form={registeredChassis.Count}/{ConstructChassis.All.Length}.");
			}
			catch (Exception ex) { Plugin.Log.LogError($"Artificer registration failed. Restore the compatible profile before loading a prototype save. {ex}"); }
			finally { Uninstall(); }
		}

		private static void RegisterChassis(PrefabManager prefabs, ConstructChassis chassis)
		{
			var source = RequirePrefab(chassis.Source);
			var attackSource = RequirePrefab(chassis.AttackSource);
			if (!RequirePrefab(chassis.Trophy).GetComponent<ItemDrop>() || !source.GetComponent<Humanoid>()
				|| !source.GetComponent<MonsterAI>() || !source.GetComponent<ZNetView>() || !attackSource.GetComponent<ItemDrop>())
				throw new InvalidOperationException("This form lacks the expected creature, trophy, or attack data.");
			var melee = new CustomItem(chassis.Attack, chassis.AttackSource);
			var attack = melee.ItemDrop.m_itemData.m_shared;
			var original = attack.m_damages.GetTotalDamage();
			if (original > 0f && chassis != ConstructChassis.Greydwarf) attack.m_damages.Modify(chassis.Damage / original);
			else attack.m_damages = new HitData.DamageTypes { m_blunt = chassis.Damage };
			attack.m_damagesPerLevel = default;
			attack.m_backstabBonus = 1f;
			var prefab = prefabs.CreateClonedPrefab(chassis.Prefab, source);
			ConfigureConstruct(prefab, melee.ItemPrefab, chassis);
			if (!ItemManager.Instance.AddItem(melee)) throw new InvalidOperationException("The form attack could not be registered.");
			prefabs.AddPrefab(prefab);
			registeredChassis.Add(chassis.Id);
		}

		private static bool RegisterComponent(string id, string source, string name, string description)
		{
			var item = new CustomItem(id, source, new ItemConfig { Name = name, Description = description });
			item.Recipe = null;
			var shared = item.ItemDrop.m_itemData.m_shared;
			shared.m_maxStackSize = 1;
			shared.m_itemType = ItemDrop.ItemData.ItemType.Material;
			if (id == WoodGreydwarf.Kit)
			{
				item.ItemPrefab.AddComponent<Deployment>();
				item.ItemDrop.m_autoPickup = false;
			}
			else
			{
				bool module = source == "BlackCore";
				bool gilded = id.EndsWith("_Gilded", StringComparison.Ordinal);
				Color? tint = module ? gilded ? new Color32(255,215,0,255) : new Color32(255,213,160,255) : (Color?)null;
				ConstructAppearance.MakeGrayscale(item.ItemPrefab, bright: true, tint: tint);
				if ((module || id == ConstructModules.Prefab(ModuleKind.Armor) || id == ConstructModules.Prefab(ModuleKind.Attack) || id == ConstructModules.Prefab(ModuleKind.Speed)) && shared.m_icons?.Length > 0 && ConstructAppearance.GrayscaleIcon(shared.m_icons[0], bright: true, solidWhite: true) is Sprite moduleIcon)
					shared.m_icons = new[] { moduleIcon };
			}
			if (id == WoodGreydwarf.Core && LoadCoreIcon() is Sprite icon) shared.m_icons = new[] { icon };
			else if (id is WoodGreydwarf.Frame or WoodGreydwarf.Joints && shared.m_icons?.Length > 0
				&& ConstructAppearance.GrayscaleIcon(shared.m_icons[0], bright: true) is Sprite brightIcon && brightIcon)
				shared.m_icons = new[] { brightIcon };
			return ItemManager.Instance.AddItem(item);
		}

		private static Sprite LoadCoreIcon()
		{
			if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
			var conversion = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule");
			var loadImage = conversion?.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
			if (loadImage == null) return null;
			using var stream = typeof(ConstructContent).Assembly.GetManifestResourceStream("Kratyr.Companions.AnimationCore.png");
			if (stream == null) return null;
			using var image = new MemoryStream();
			stream.CopyTo(image);
			var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Kratyr Anima Core", filterMode = FilterMode.Point };
			try
			{
				if (loadImage.Invoke(null, new object[] { texture, image.ToArray(), true }) is true)
					return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f));
			}
			catch (Exception error) { Plugin.Log.LogDebug("Anima Core image decode: " + (error.InnerException ?? error).Message); }
			UnityEngine.Object.Destroy(texture);
			Plugin.Log.LogWarning("The Anima Core icon could not be read. Using the original icon.");
			return null;
		}

		private static GameObject RequirePrefab(string name)
		{
			var prefab = PrefabManager.Instance.GetPrefab(name);
			return prefab ? prefab : throw new InvalidOperationException("Missing vanilla prefab " + name);
		}

		private static void ConfigureConstruct(GameObject prefab, GameObject melee, ConstructChassis chassis)
		{
			foreach (var drop in prefab.GetComponentsInChildren<CharacterDrop>(true)) UnityEngine.Object.DestroyImmediate(drop);
			foreach (var tame in prefab.GetComponentsInChildren<Tameable>(true)) UnityEngine.Object.DestroyImmediate(tame);
			foreach (var breeding in prefab.GetComponentsInChildren<Procreation>(true)) UnityEngine.Object.DestroyImmediate(breeding);
			foreach (var growth in prefab.GetComponentsInChildren<Growup>(true)) UnityEngine.Object.DestroyImmediate(growth);
			var humanoid = prefab.GetComponent<Humanoid>();
			humanoid.m_name = "$kc_artificer_wood_greydwarf";
			humanoid.m_health = chassis.Health;
			humanoid.m_faction = Character.Faction.PlayerSpawned;
			humanoid.m_damageModifiers = default;
			humanoid.m_speed *= WoodGreydwarf.MovementFactor;
			humanoid.m_runSpeed *= WoodGreydwarf.MovementFactor;
			humanoid.m_defaultItems = new[] { melee };
			humanoid.m_randomWeapon = humanoid.m_randomArmor = humanoid.m_randomShield = Array.Empty<GameObject>();
			humanoid.m_randomSets = Array.Empty<Humanoid.ItemSet>();
			humanoid.m_randomItems = Array.Empty<Humanoid.RandomItem>();
			var ai = prefab.GetComponent<MonsterAI>();
			ai.m_consumeItems = new List<ItemDrop>();
			ai.m_attackPlayerObjects = ai.m_aggravatable = ai.m_enableHuntPlayer = false;
			ai.m_alertedEffects = new EffectList();
			ai.m_fleeIfLowHealth = 0f;
			prefab.GetComponent<ZNetView>().m_persistent = true;
			var construct = prefab.AddComponent<Construct>();
			if (chassis.Source == "Greydwarf_Shaman")
				construct.ShamanHeal = RequirePrefab("Greydwarf_shaman_heal").GetComponent<ItemDrop>();
			ConstructAppearance.PrepareConstruct(prefab);
		}
	}
}
