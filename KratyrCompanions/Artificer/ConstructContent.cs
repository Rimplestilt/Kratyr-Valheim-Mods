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
				// Scale the clone around its ground-level placement pivot, including colliders.
				station.PiecePrefab.transform.localScale *= .8f;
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
				int missing = 0, unresolved = 0;
				foreach (var chassis in ConstructChassis.All)
				{
					try { RegisterChassis(prefabs, chassis); }
					catch (Exception error)
					{
						if (error.Message.StartsWith("Missing vanilla")) missing++;
						else unresolved++;
						Plugin.Log.LogWarning($"Golem form {chassis.Name} unavailable. {error.Message}");
					}
				}
				Ready = Registered(ConstructChassis.Greydwarf) && Specializations.Skill(CompanionKind.Construct) != Skills.SkillType.None;
				Plugin.Log.LogInfo($"Artificer registration ready={Ready}; skill={(int)Specializations.Skill(CompanionKind.Construct)}; form={registeredChassis.Count}/{ConstructChassis.All.Length}, missing sources={missing}, unsupported or unresolved attacks={unresolved}. Seeker flight requires a rider. Burrowing and native summons disabled.");
			}
			catch (Exception ex) { Plugin.Log.LogError($"Artificer registration failed. Restore the compatible profile before loading a prototype save. {ex}"); }
			finally { Uninstall(); }
		}

		private static void RegisterChassis(PrefabManager prefabs, ConstructChassis chassis)
		{
			var source = RequirePrefab(chassis.Source);
			if (!RequirePrefab(chassis.Catalyst).GetComponent<ItemDrop>() || (chassis.Source == "Seal" ? !source.GetComponent<AnimalAI>() : !source.GetComponent<Humanoid>() || !source.GetComponent<MonsterAI>()) || !source.GetComponent<ZNetView>() || !source.GetComponentInChildren<Animator>(true))
				throw new InvalidOperationException("Missing catalyst, creature AI, network view or animator for " + chassis.Source);

			var attacks = new List<CustomItem>();
			var equipment = chassis.Source == "Seal" ? new List<GameObject>() : AttackSet(prefabs, chassis, chassis.AttackSource, attacks);
			Humanoid.ItemSet[] variants = null;
			if (chassis.AlternateAttacks is string alternate)
			{
				var log = AttackSet(prefabs, chassis, alternate, attacks);
				// Humanoid selects one whole set from the creature's saved seed on every peer.
				variants = new[]
				{
					new Humanoid.ItemSet { m_name = "Unarmed", m_items = equipment.ToArray() },
					new Humanoid.ItemSet { m_name = "Log", m_items = log.ToArray() }
				};
				equipment.Clear();
			}
			// Keep visual equipment, without importing random weapons or summon actions.
			foreach (var gear in source.GetComponent<Humanoid>()?.m_defaultItems ?? Array.Empty<GameObject>())
				if (gear && (gear.name.StartsWith("DvergerSuit",StringComparison.Ordinal) ||
					gear.name is "DvergerArbalest" or "DvergerStaffFire" or "DvergerStaffIce" or "DvergerStaffHeal" or "Charred_HipCloth" or "Charred_MageCloths" or "GoblinLoin")) equipment.Add(gear);
			if (chassis.Source == "GoblinShaman") equipment.Add(RequirePrefab("GoblinShaman_Staff_Bones"));
			var prefab = prefabs.CreateClonedPrefab(chassis.Prefab, source);
			ConfigureConstruct(prefab, equipment.ToArray(), chassis);
			if (variants != null) prefab.GetComponent<Humanoid>().m_randomSets = variants;
			foreach (var item in attacks)
				if (!ItemManager.Instance.AddItem(item)) throw new InvalidOperationException("Could not register " + item.ItemPrefab.name);
			prefabs.AddPrefab(prefab);
			registeredChassis.Add(chassis.Id);
		}

		private static List<GameObject> AttackSet(PrefabManager prefabs, ConstructChassis chassis, string sources, List<CustomItem> attacks)
		{
			int start = attacks.Count;
			var tools = chassis.Troll ? new List<ItemDrop.ItemData.SharedData>() : null;
			float reference = 0;
			foreach (string id in sources.Split(' '))
			{
				var original = RequirePrefab(id).GetComponent<ItemDrop>();
				if (!original) throw new InvalidOperationException("Unresolved attack " + id);
				tools?.Add(original.m_itemData.m_shared);
				string key = attacks.Count == 0 ? chassis.Attack : chassis.Attack + "_" + attacks.Count;
				var item = new CustomItem(key, id);
				KratyrTamingIntegration.AttackSources[key]=id;
				var weapon = item.ItemDrop.m_itemData.m_shared;
				if (ReferenceEquals(weapon,original.m_itemData.m_shared)) throw new InvalidOperationException("Shared attack data " + id);
				MountedObjects.Register(weapon, original.m_itemData.m_shared);
				if (chassis.Id == 8)
				{
					var strike = weapon.m_attack = weapon.m_attack.Clone();
					strike.m_attackRange *= chassis.Scale;
					strike.m_attackHeight *= chassis.Scale;
					strike.m_attackOffset *= chassis.Scale;
					strike.m_attackRayWidth *= chassis.Scale;
					weapon.m_aiAttackRange *= chassis.Scale;
					weapon.m_aiAttackRangeMin *= chassis.Scale;
				}
				if (chassis.Id > 8)
				{
					var attack = weapon.m_attack = weapon.m_attack.Clone();
					if (string.IsNullOrEmpty(attack.m_attackAnimation)) throw new InvalidOperationException("Missing animation for " + id);
					weapon.m_damages.m_chop = weapon.m_damages.m_pickaxe = 0;
					weapon.m_damages.m_nonPlayer = 0;
					weapon.m_spawnOnHit = null;
					attack.m_spawnOnTrigger = attack.m_spawnOnHit = null;
					if (!chassis.Troll) attack.m_hitTerrain = false;
					attack.m_attackRange *= chassis.Scale;
					attack.m_attackHeight *= chassis.Scale;
					attack.m_attackOffset *= chassis.Scale;
					attack.m_attackRayWidth *= chassis.Scale;
					if (!attack.m_attackProjectile)
					{
						if (attack.m_attackType == Attack.AttackType.Projectile) throw new InvalidOperationException("Missing projectile for " + id);
						weapon.m_aiAttackRange *= chassis.Scale;
						weapon.m_aiAttackRangeMin *= chassis.Scale;
					}
					else
					{
						var shot = attack.m_attackProjectile.GetComponent<Projectile>();
						if (!shot) throw new InvalidOperationException("Unsupported projectile for " + id);
						// Fire patches carry their own unscaled damage. Keep the projectile and its attributed impact only.
						if (shot.m_spawnOnHit)
						{
							var clone = prefabs.CreateClonedPrefab(key + "_Shot", shot.gameObject);
							var impact = clone.GetComponent<Projectile>();
							impact.m_spawnOnHit = null;
							impact.m_aoe = Mathf.Max(impact.m_aoe, 2f);
							prefabs.AddPrefab(clone);
							attack.m_attackProjectile = clone;
						}
					}
					if (chassis.Source == "BlobLava")
					{
						// Native lava blobs kill themselves and explode via a separate death effect.
						attack.m_attackKillsSelf = false;
						attack.m_selfDamage = 0;
						weapon.m_aiAttackInterval = 12f;
						weapon.m_damages = new HitData.DamageTypes { m_blunt = 45f, m_fire = 20f };
					}
					if (weapon.m_damages.GetTotalDamage() <= 0) throw new InvalidOperationException("No attack damage for " + id);
				}
				reference += weapon.m_damages.GetTotalDamage();
				attacks.Add(item);
			}
			// Normalize each loadout separately. Tool damage is not combat damage.
			reference /= attacks.Count - start;
			var equipment = new List<GameObject>();
			for (int i = start; i < attacks.Count; i++)
			{
				var item = attacks[i];
				var weapon = item.ItemDrop.m_itemData.m_shared;
				// Native clip events can trigger several hits independently of projectile count.
				int hits = 1;
				if (chassis.Id > 8)
				{
					var attack = weapon.m_attack;
					hits = ConstructChassis.HitEvents(attack.m_attackAnimation);
					if (attack.m_attackProjectile) hits *= Mathf.Max(1,attack.m_projectiles) * Mathf.Max(1,attack.m_projectileBursts);
				}
				// Preserve both native Troll loadouts exactly. Drake damage is per projectile.
				if (!chassis.FullTroll)
				{
					if (reference > 0 && chassis != ConstructChassis.Greydwarf)
						weapon.m_damages.Modify(chassis.Damage / (reference * (chassis.Source is "Hatchling" or "Gjall" ? 1 : hits)));
					else weapon.m_damages = new HitData.DamageTypes { m_blunt = chassis.Damage };
				}
				if (chassis.Troll)
				{
					var native = tools[i - start];
					weapon.m_damages.m_chop = native.m_damages.m_chop;
					weapon.m_damages.m_pickaxe = native.m_damages.m_pickaxe;
					weapon.m_toolTier = native.m_toolTier;
				}
				weapon.m_damagesPerLevel = default;
				weapon.m_backstabBonus = 1f;
				equipment.Add(item.ItemPrefab);
			}
			return equipment;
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
				ConstructAppearance.MakeGrayscale(item.ItemPrefab, bright: true, tint: ConstructAppearance.KitGold);
				item.ItemPrefab.AddComponent<Deployment>();
				item.ItemDrop.m_autoPickup = false;
			}
			else
			{
				bool module = source == "BlackCore" || id == ConstructModules.Prefab(ModuleKind.Armor)
					|| id == ConstructModules.Prefab(ModuleKind.Attack) || id == ConstructModules.Prefab(ModuleKind.Speed);
				Color? tint = module ? ConstructAppearance.ModuleBlue : (Color?)null;
				ConstructAppearance.MakeGrayscale(item.ItemPrefab, bright: true, tint: tint);
				if (module && shared.m_icons?.Length > 0 && ConstructAppearance.GrayscaleIcon(shared.m_icons[0], bright: true, solidWhite: true, tint: tint) is Sprite moduleIcon)
					shared.m_icons = new[] { moduleIcon };
			}
			if (id == WoodGreydwarf.Core && LoadCoreIcon() is Sprite icon) shared.m_icons = new[] { icon };
			else if (id is WoodGreydwarf.Frame or WoodGreydwarf.Joints or WoodGreydwarf.Kit && shared.m_icons?.Length > 0
				&& ConstructAppearance.GrayscaleIcon(shared.m_icons[0], bright: true,
					tint: id == WoodGreydwarf.Kit ? ConstructAppearance.KitGold : (Color?)null) is Sprite brightIcon && brightIcon)
				shared.m_icons = new[] { brightIcon };
			return ItemManager.Instance.AddItem(item);
		}

		private static Sprite LoadCoreIcon()
		{
			if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
			using var stream = typeof(ConstructContent).Assembly.GetManifestResourceStream("Kratyr.Companions.AnimationCore.png");
			if (stream == null) return null;
			using var image = new MemoryStream();
			stream.CopyTo(image);
			var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = "Kratyr Anima Core", filterMode = FilterMode.Point };
			try
			{
				if (EmbeddedPng.Load(texture,image.ToArray()))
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

		private static void ConfigureConstruct(GameObject prefab, GameObject[] equipment, ConstructChassis chassis)
		{
			foreach (var drop in prefab.GetComponentsInChildren<CharacterDrop>(true)) UnityEngine.Object.DestroyImmediate(drop);
			// Native saddle controls require the Tameable we strip from the cloned chassis.
			foreach (var saddle in prefab.GetComponentsInChildren<Sadle>(true))
			{
				if (saddle.gameObject!=prefab) saddle.gameObject.SetActive(false);
				UnityEngine.Object.DestroyImmediate(saddle);
			}
			foreach (var tame in prefab.GetComponentsInChildren<Tameable>(true)) UnityEngine.Object.DestroyImmediate(tame);
			foreach (var breeding in prefab.GetComponentsInChildren<Procreation>(true)) UnityEngine.Object.DestroyImmediate(breeding);
			foreach (var growth in prefab.GetComponentsInChildren<Growup>(true)) UnityEngine.Object.DestroyImmediate(growth);
			var humanoid = prefab.GetComponent<Character>();
			if (chassis.Source == "Seal")
			{
				var passive = prefab.GetComponent<AnimalAI>();
				var brain = prefab.AddComponent<SealBrain>();
				foreach (var field in typeof(BaseAI).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public))
					if (!field.IsInitOnly && !field.IsNotSerialized && !typeof(Delegate).IsAssignableFrom(field.FieldType))
						field.SetValue(brain,field.GetValue(passive));
				UnityEngine.Object.DestroyImmediate(passive);
				humanoid.m_swimSpeed = 6f;
			}
			if (chassis.Source == "BlobLava") humanoid.m_deathEffects = new EffectList();
			humanoid.m_name = "$kc_artificer_wood_greydwarf";
			humanoid.m_health = chassis.Health;
			humanoid.m_faction = Character.Faction.PlayerSpawned;
			humanoid.m_damageModifiers = default;
			humanoid.m_speed *= chassis.Pace;
			humanoid.m_runSpeed = chassis.FullTroll ? 5.5f : humanoid.m_runSpeed * chassis.Pace;
			// Taming derives both rider cruise and boost from the body's slow flight speed.
			humanoid.m_flySlowSpeed *= chassis.FlightPace;
			humanoid.m_flyFastSpeed *= chassis.FlightPace;
			if (humanoid is Humanoid fighter)
			{
				fighter.m_defaultItems = equipment;
				fighter.m_randomWeapon = fighter.m_randomArmor = fighter.m_randomShield = Array.Empty<GameObject>();
				fighter.m_randomSets = Array.Empty<Humanoid.ItemSet>();
				fighter.m_randomItems = Array.Empty<Humanoid.RandomItem>();
			}
			var ai = prefab.GetComponent<MonsterAI>();
			ai.m_consumeItems = new List<ItemDrop>();
			ai.m_attackPlayerObjects = ai.m_aggravatable = ai.m_enableHuntPlayer = false;
			ai.m_alertedEffects = new EffectList();
			ai.m_fleeIfLowHealth = 0f;
			prefab.transform.localScale *= chassis.Scale;
			if (chassis.Source is "Troll" or "StoneGolem") ai.m_pathAgentType = Pathfinding.AgentType.HumanoidBig;
			if (chassis.Id > 8)
			{
				ai.m_sleeping = ai.m_avoidFire = false;
				if (!chassis.Airborne) ai.m_randomFly = humanoid.m_flying = false;
				if (chassis.Source == "Abomination") ai.m_pathAgentType = Pathfinding.AgentType.GoblinBruteSize;
				foreach (var damage in prefab.GetComponentsInChildren<MovementDamage>(true)) UnityEngine.Object.DestroyImmediate(damage);
				foreach (var talk in prefab.GetComponentsInChildren<RandomSpeak>(true)) UnityEngine.Object.DestroyImmediate(talk);
			}
			prefab.GetComponent<ZNetView>().m_persistent = true;
			var construct = prefab.AddComponent<Construct>();
			string support = chassis.Source switch
			{
				"Greydwarf_Shaman" => "Greydwarf_shaman_heal",
				"GoblinShaman" => "GoblinShaman_attack_protect",
				"DvergerMageSupport" => "DvergerStaffHeal_heal",
				_ => null
			};
			if (support != null)
			{
				construct.ShamanHeal = RequirePrefab(support).GetComponent<ItemDrop>();
				if (!construct.ShamanHeal || !construct.ShamanHeal.m_itemData.m_shared.m_attackStatusEffect)
					throw new InvalidOperationException("Unresolved support effect " + support);
			}
			ConstructAppearance.PrepareConstruct(prefab, chassis.Source is "Blob" or "BlobLava");
		}
	}
}
