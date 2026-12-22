using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	// Seal has a Character and no native combat animations. Retain MonsterAI follow and travel.
	internal sealed class SealBrain : MonsterAI
	{
		protected override void OnDamaged(float damage, Character attacker) { }
	}

	internal static class ConstructPatches
	{
		private static bool SealWeapon(MonsterAI __instance,ref ItemDrop.ItemData __result)
		{
			if (__instance is not SealBrain) return true;
			__result = null;
			return false;
		}

		private static bool SealTarget(MonsterAI __instance,ref bool __2,ref bool __3)
		{
			if (__instance is not SealBrain) return true;
			__2 = __3 = false;
			return false;
		}

		internal static void Install(Harmony harmony)
		{
			ConstructAppearance.ExcludeExternalColors(harmony);
			harmony.Patch(AccessTools.Method(typeof(MonsterAI),"SelectBestAttack"),prefix:Hook(nameof(SealWeapon)));
			harmony.Patch(AccessTools.Method(typeof(MonsterAI),"UpdateTarget"),prefix:Hook(nameof(SealTarget)));
			ConstructStorage.Install(harmony);
			MountedObjects.Install(harmony);
			harmony.Patch(Method(typeof(Humanoid), nameof(Humanoid.StartAttack), new[] { typeof(Character), typeof(bool) }),
				postfix: Hook(nameof(RecordSwing)));
			// MobFriendlyFire treats the untamed construct as wild and enables ally hits.
			// Let the native cast skip allies before they can stop a ray at the rider.
			var swing = Hook(nameof(BeginSwing), Priority.Last);
			swing.after = new[] { "hergey.MobFriendlyFire" };
			foreach (var name in new[] { "DoMeleeAttack", "DoAreaAttack" })
				harmony.Patch(Method(typeof(Attack), name, Type.EmptyTypes),
					prefix: swing, finalizer: Hook(nameof(EndSwing), Priority.Last));
			PersonalGolemStorage.Install(harmony);
			Before(typeof(Humanoid), nameof(Humanoid.UseItem), new[] { typeof(Inventory), typeof(ItemDrop.ItemData), typeof(bool) }, nameof(UseKit));
			harmony.Patch(Method(typeof(Inventory), "TopFirst", new[] { typeof(ItemDrop.ItemData) }), postfix: Hook(nameof(PreferKitHotbar)));
			Before(typeof(ItemDrop), nameof(ItemDrop.CanPickup), new[] { typeof(bool) }, nameof(CanPickupKit));
			Before(typeof(ItemDrop), nameof(ItemDrop.Interact), new[] { typeof(Humanoid), typeof(bool), typeof(bool) }, nameof(InteractKit));
			Before(typeof(CraftingStation), nameof(CraftingStation.Interact), new[] { typeof(Humanoid), typeof(bool), typeof(bool) }, nameof(Interact));
			harmony.Patch(Method(typeof(Player), nameof(Player.InMinorActionSlowdown), Type.EmptyTypes), postfix: Hook(nameof(AssemblySlowdown)));
			Before(typeof(Player), nameof(Player.PlacePiece), new[] { typeof(Piece), typeof(UnityEngine.Vector3), typeof(UnityEngine.Quaternion), typeof(bool), typeof(bool) }, nameof(PlacePiece));
			Before(typeof(WearNTear), nameof(WearNTear.Damage), new[] { typeof(HitData) }, nameof(ProtectStructures));
			Before(typeof(Character), nameof(Character.SetTamed), new[] { typeof(bool) }, nameof(SetTamed));
			Before(typeof(Character), nameof(Character.SetLevel), new[] { typeof(int) }, nameof(SetLevel));
			harmony.Patch(Method(typeof(Character), nameof(Character.GetLevel), Type.EmptyTypes), postfix: Hook(nameof(GetLevel), Priority.Last));
			Before(typeof(Character), "SetupMaxHealth", Type.EmptyTypes, nameof(AllowPrefabHealth));
			Before(typeof(Character), nameof(Character.OnDeath), Type.EmptyTypes, nameof(Death));
			harmony.Patch(Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }), prefix: Hook(nameof(Damage), Priority.First), postfix: Hook(nameof(TraceDispatch), Priority.Last));
			harmony.Patch(Method(typeof(Character), "RPC_Damage", new[] { typeof(long), typeof(HitData) }), prefix: Hook(nameof(ReceiveDamage), Priority.First));
			harmony.Patch(Method(typeof(Character), nameof(Character.ApplyDamage), new[] { typeof(HitData), typeof(bool), typeof(bool), typeof(HitData.DamageModifier) }),
				prefix: Hook(nameof(BeforeAppliedDamage), Priority.First), postfix: Hook(nameof(AfterAppliedDamage)));
			harmony.Patch(Method(typeof(SEMan), nameof(SEMan.AddStatusEffect),
				new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) }),
				prefix: Hook(nameof(BeforeStatus)), postfix: Hook(nameof(AfterStatus)));
			Before(typeof(BaseAI), "UpdateRegeneration", new[] { typeof(float) }, nameof(Regenerate));
			harmony.Patch(Method(typeof(MonsterAI), nameof(MonsterAI.UpdateAI), new[] { typeof(float) }),
				prefix: Hook(nameof(UpdateConstruct)), postfix: Hook(nameof(FinishConstructUpdate)));
			harmony.Patch(Method(typeof(Character), nameof(Character.GetHoverName), Type.EmptyTypes), postfix: Hook(nameof(HoverName)));
			harmony.Patch(Method(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetIcon), Type.EmptyTypes), postfix: Hook(nameof(KitIcon)));
			harmony.Patch(Method(typeof(ItemDrop.ItemData), nameof(ItemDrop.ItemData.GetTooltip),
				new[] { typeof(ItemDrop.ItemData), typeof(int), typeof(bool), typeof(float), typeof(int), typeof(bool) }),
				postfix: Hook(nameof(ItemTooltip)));

			harmony.Patch(Method(typeof(SEMan),"ApplyStatusEffectSpeedMods",new[]{typeof(float).MakeByRefType(),typeof(Vector3)}),postfix:new HarmonyMethod(typeof(ModuleAuras),nameof(ModuleAuras.Speed)));
			harmony.Patch(Method(typeof(Character),"CustomFixedUpdate",new[]{typeof(float)}),postfix:new HarmonyMethod(typeof(ModuleAuras),nameof(ModuleAuras.Regenerate)));

			harmony.Patch(Method(typeof(InventoryGrid),"UpdateGui",new[]{typeof(Player),typeof(ItemDrop.ItemData)}),
				postfix:new HarmonyMethod(typeof(ModuleSlotBorder),nameof(ModuleSlotBorder.Refresh)));
			void Before(Type type, string method, Type[] signature, string hook) => harmony.Patch(Method(type, method, signature), prefix: Hook(hook));
		}

		private static MethodInfo Method(Type type, string name, Type[] signature) => AccessTools.DeclaredMethod(type, name, signature)
			?? throw new MissingMethodException(type.FullName, name);

		private static HarmonyMethod Hook(string name, int priority = Priority.Normal) => new HarmonyMethod(typeof(ConstructPatches), name) { priority = priority };

		private static void PreferKitHotbar(Inventory __instance, ItemDrop.ItemData __0, ref bool __result)
		{
			if (!__result && Player.m_localPlayer && __instance == Player.m_localPlayer.GetInventory()
				&& Deployment.IsItem(__0, WoodGreydwarf.Kit)) __result = true;
		}

		private static bool CanPickupKit(ItemDrop __instance) => !Deployment.IsItem(__instance.m_itemData, WoodGreydwarf.Kit)
			|| !Deployment.InFlight(GameAccess.Data(__instance));

		private static bool InteractKit(ItemDrop __instance, Humanoid __0, bool __1, ref bool __result)
		{
			if (CanPickupKit(__instance)) return true;
			if (!__1 && __0 is Player player && player == Player.m_localPlayer)
			{
				Deployment.RequestPickup(player, __instance);
				__result = true;
			}
			return false;
		}

		private static bool UseKit(Humanoid __instance, Inventory __0, ItemDrop.ItemData __1)
		{
			if (!Deployment.IsItem(__1, WoodGreydwarf.Kit)) return true;
			if (__instance is Player player && player == Player.m_localPlayer) Deployment.UseKit(player, __0, __1);
			return false;
		}

		private static bool Interact(CraftingStation __instance, Humanoid __0, bool __1, ref bool __result)
		{
			if (__instance.m_name != ConstructWorkbench.StationName || ConstructFeature.LegacyInstalled) return true;
			__result = !__1 && __0 is Player player && player == Player.m_localPlayer && ConstructWorkbench.Open(player, __instance);
			return false;
		}

		private sealed class IconPrefab
		{
			internal readonly bool Frame, Kit;
			internal IconPrefab(GameObject prefab)
			{
				string name = prefab.name;
				Frame = name == WoodGreydwarf.Frame;
				Kit = name == WoodGreydwarf.Kit;
			}
		}
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<GameObject, IconPrefab> iconPrefabs = new();
		private static readonly System.Collections.Generic.Dictionary<(int Shape, bool Kit), (Sprite Source, Sprite Light)> formIcons = new();

		internal static Sprite FormIcon(ConstructChassis shape)
		{
			if (shape == null || !ObjectDB.instance) return null;
			string iconId = shape.Id switch {20 => "CrossbowArbalest",21 => "StaffFireball",22 => "StaffIceShards",23 => "StaffShield",_ => shape.Catalyst};
			var trophy = ObjectDB.instance.GetItemPrefab(iconId) ?? ObjectDB.instance.GetItemPrefab(shape.Catalyst);
			return trophy && trophy.TryGetComponent<ItemDrop>(out var drop) ? drop.m_itemData.GetIcon() : null;
		}

		private sealed class CachedKitIcon { internal string Materials; internal bool Kit; internal Sprite Icon; }
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemDrop.ItemData, CachedKitIcon> kitIcons =
			new System.Runtime.CompilerServices.ConditionalWeakTable<ItemDrop.ItemData, CachedKitIcon>();

		private static void KitIcon(ItemDrop.ItemData __instance, ref Sprite __result)
		{
			if (!ObjectDB.instance) return;
			var prefab = __instance?.m_dropPrefab;
			if (!prefab) return;
			var type = iconPrefabs.GetValue(prefab, key => new IconPrefab(key));
			if (!type.Frame && !type.Kit) return;
			bool frame = type.Frame;
			var shape = frame ? ConstructAssembly.FrameShape(__instance) : null;
			if (frame && shape == null) return;
			string code = frame ? shape.Prefab : null;
			if (!frame) __instance.m_customData.TryGetValue(ConstructMaterials.SavedKey,out code);
			var cached = kitIcons.GetValue(__instance, _ => new CachedKitIcon());
			if (cached.Icon && cached.Kit == type.Kit && cached.Materials == code) { __result = cached.Icon; return; }
			if (!frame)
			{
				if (!ConstructAssembly.TryKit(__instance,out var materials)) return;
				shape = materials.Chassis;
			}
			var icon = FormIcon(shape);
			if (!icon) return;
			var key = (shape.Id, type.Kit);
			if (!formIcons.TryGetValue(key, out var pair) || pair.Source != icon || !pair.Light)
			{
				var light = ConstructAppearance.GrayscaleIcon(icon, bright: true, tint: type.Kit ? ConstructAppearance.KitGold : (Color?)null);
				if (!light) return;
				if (pair.Light)
				{
					UnityEngine.Object.Destroy(pair.Light.texture);
					UnityEngine.Object.Destroy(pair.Light);
				}
				formIcons[key] = pair = (icon, light);
			}
			cached.Kit = type.Kit;
			cached.Materials = code;
			__result = cached.Icon = pair.Light;
		}

		private static void ItemTooltip(ItemDrop.ItemData __0, ref string __result)
		{
			if (ConstructFeature.LegacyInstalled) return;
			if (ModuleDefinition.All.TryGetValue(ConstructModules.ItemKind(__0),out var moduleDef))
				__result += $"\n{(ConstructModules.IsGilded(__0) ? "<color=#FFD700>Gilded</color> " : "")}{ConstructModules.Name(moduleDef.Kind)} {ConstructModules.Tier(__0)} · {moduleDef.PreviewEffect(ConstructModules.Tier(__0), ConstructModules.IsGilded(__0))}";
			if (ConstructModules.ItemKind(__0) != ModuleKind.Empty) __result += "\nDurability " + ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(__0));
			if (ConstructModules.ItemKind(__0) != ModuleKind.Empty || ConstructAssembly.PartType(__0).HasValue)
				__result += $"\nIntegrity {AugmentIntegrity.Read(__0)}%" + GolemAugments.Details(GolemAugments.Read(__0));
			int module = ConstructPockets.ItemTier(__0);
			if (module > 0)
			{
				__result += $"\n\nTier {module} · {ConstructPockets.Slots(module)} Pockets slots";
				return;
			}
			if (Deployment.IsItem(__0, WoodGreydwarf.Kit) && ConstructAssembly.TryKit(__0, out var materials))
			{
				__result += GolemAugments.KitDetails(__0);
				var condition = ConstructAssembly.KitCondition(__0);
				__result += $"\n\n{materials.ChassisName} Kit\n{materials.MixText}\n"
					+ $"{materials.Chassis.Health * materials.HealthFactor:0.#} HP · {materials.Chassis.Damage * materials.DamageFactor:0.#} attack · {materials.SpeedFactor:0.##}× base movement"
					+ "\n" + GolemAugments.KitPreview(materials,__0);
				__result += $"\nPart condition · Form {ConstructAssembly.DurabilityText(condition.x)} · Core {ConstructAssembly.DurabilityText(condition.y)} · Joints {ConstructAssembly.DurabilityText(condition.z)}";
				__result+="\n"+ConstructModules.KitSummary(__0,materials.Chassis);
				return;
			}
			foreach (var part in ConstructAssembly.Parts)
			{
				if (!ConstructAssembly.TryPart(__0, part, out string fitted)) continue;
				float condition = ConstructAssembly.PartCondition(__0);
				bool complete = ConstructAssembly.IsFullFit(__0, part, fitted);
				__result += $"\n\n{ConstructWorkbench.DescribePart(__0, part)}\n"
					+ (complete ? "Fully fitted" : $"{fitted.Length}/{ConstructMaterials.Units(part, ConstructAssembly.FrameUnits(__0))} fitted")
					+ $" · Durability {ConstructAssembly.DurabilityText(condition)}"
					+ $"\n{ConstructWorkbench.DescribePartStats(__0, part, fitted)}";
				return;
			}
		}

		private static bool PlacePiece(Player __instance, Piece __0)
		{
			if (!__0 || !Matches(__0.name, WoodGreydwarf.Workbench)) return true;
			string blocked = ConstructFeature.ConstructionBlock(__instance);
			if (blocked == null) return true;
			Deployment.Tell(__instance, blocked);
			return false;
		}

		private static bool Matches(string instance, string prefab) => instance == prefab || instance == prefab + "(Clone)";

		private static void AssemblySlowdown(Player __instance, ref bool __result)
			=> __result |= ConstructWorkbench.IsAssembling(__instance);

		private static Construct Identify(Character character) => character && character.m_name == "$kc_artificer_wood_greydwarf"
			? character.GetComponent<Construct>() : null;
		internal static float AttackSpeed(Character character) => Identify(character) is Construct construct ? construct.AttackSpeedFactor - 1f : 0f;

		// Manual StartAttack has no AI target. Auto supplies the target approved by MonsterAI.DoAttack.
		// Match the actual attack clone so a cancelled animation cannot authorize a later strike.
		private static int starts, swings, outgoing, applied, dispatched;
		[ThreadStatic] private static Construct striking;
		private static void RecordSwing(Humanoid __instance, Character __0, Attack ___m_currentAttack, bool __result)
		{
			if (!__result) return;
			MountedObjects.RecordManual(__instance, __0, ___m_currentAttack);
			if (Construct.Loaded == 0 || Identify(__instance) is not Construct g) return;
			var data = g.Data;
			g.RiddenSwing = null;
			g.RiddenTarget = null;
			if (!Construct.Valid(data) || !data.IsOwner() || data.GetLong(ZDOVars.s_user) == 0) return;
			g.SwingRider = data.GetLong(ZDOVars.s_user);
			g.RiddenSwing = ___m_currentAttack;
			g.RiddenTarget = __0;
			MountedObjects.RestoreTerrain(___m_currentAttack, __instance.GetCurrentWeapon());
			if (starts < 16)
			{
				starts++;
				Plugin.Log.LogInfo($"Mounted golem start {data.m_uid} target={(__0 ? __0.name : "manual")}.");
			}
		}

		private static void FilterAllies(Attack attack) => attack.m_hitFriendly = false;

		private static string SwingGeometry(Construct g)
		{
			var origin = g.transform.position;
			var target = g.RiddenTarget;
			bool manual = !target;
			if (manual)
			{
				float closest = 25f;
				foreach (var other in Character.GetAllCharacters())
				{
					if (!other || other == g.Body) continue;
					var delta = other.transform.position - origin;
					if (delta.sqrMagnitude >= closest || Vector3.Dot(delta,g.transform.forward) < 0 ||
						!BehaviorPatches.IsWildCombatTarget(other,GameAccess.Data(other))) continue;
					closest = delta.sqrMagnitude;
					target = other;
				}
			}
			if (!target) return "no wild candidate ahead within 5m";
			var offset = target.transform.position - origin;
			float height = offset.y;
			offset.y = 0f;
			float angle = Vector3.Angle(Vector3.ProjectOnPlane(g.transform.forward,Vector3.up),offset);
			return $"{(manual ? "nearest" : "auto")}={target.name} distance={offset.magnitude:0.00}m height={height:0.00}m angle={angle:0.#}deg";
		}

		private static void BeginSwing(Attack __instance, Humanoid ___m_character, out Construct __state)
		{
			__state = striking;
			striking = null;
			if (Construct.Loaded == 0 || Identify(___m_character) is not Construct g || g.RiddenSwing != __instance ||
				g.Data?.IsOwner() != true || g.SwingRider != g.Data.GetLong(ZDOVars.s_user)) return;
			striking = g;
			bool friendly = __instance.m_hitFriendly;
			FilterAllies(__instance);
			if (swings < 16)
			{
				swings++;
				Plugin.Log.LogInfo($"Mounted golem melee {g.Data.m_uid} friendlyBefore={friendly} multiplier={__instance.m_damageMultiplier:0.###} reach={__instance.m_attackRange:0.##}m {SwingGeometry(g)}.");
			}
		}

		private static void EndSwing(Construct __state) => striking = __state;

		private static void TraceDispatch(Character __instance, HitData __0, bool __runOriginal)
		{
			if (ReferenceEquals(striking, null) || dispatched >= 24 || __0 == null || __0.GetAttacker() != striking.Body) return;
			dispatched++;
			Plugin.Log.LogInfo($"Mounted golem dispatch {striking.Data?.m_uid} target={__instance.name} sent={__runOriginal} damage={__0.GetTotalDamage():0.##}.");
		}


		internal static bool RiddenHit(ZDO data, Character target)
		{
			if (ReferenceEquals(striking, null) || striking.Data != data || !target || target.IsTamed()) return false;
			if (!ReferenceEquals(striking.RiddenTarget, null) && striking.RiddenTarget != target) return false;
			return BehaviorPatches.IsWildCombatTarget(target, GameAccess.Data(target));
		}


		// A deployed construct has a material-derived cap. SetLevel and loading a Character
		// can otherwise replace it with prefab HP and immediately clamp the saved current HP.
		internal static bool AllowPrefabHealth(Character __instance)
		{
			if (!Identify(__instance)) return true;
			var data = GameAccess.Data(__instance);
			return !Construct.Valid(data) || !(data.GetFloat(ZDOVars.s_maxHealth, 0f) > 0f);
		}

		private static bool SetTamed(Character __instance, bool __0) => !__0 || !Identify(__instance);
		private static void SetLevel(Character __instance, ref int __0)
		{
			if (__0 != 1 && Identify(__instance)) __0 = 1;
		}
		private static void GetLevel(Character __instance, ref int __result)
		{
			if (Identify(__instance) is Construct construct && construct) __result = Construct.TrainedLevel(construct.Data);
		}
		private static void Death(Character __instance, bool __runOriginal) { if (__runOriginal) Identify(__instance)?.RecordDeath(); }
		private static void HoverName(Character __instance, ref string __result)
		{
			var construct = Identify(__instance);
			if (construct) __result = construct.GetHoverName();
		}

		internal static bool AlliedPair(Character first, Character second)
		{
			if (Construct.Loaded == 0 || !first || !second) return false;
			if (Identify(first)) return IsAlly(second);
			return Identify(second) && IsAlly(first);
		}

		private static bool IsAlly(Character creature)
		{
			if (creature.IsPlayer() || creature.IsTamed()) return true;
			var data = GameAccess.Data(creature);
			return GameAccess.IsCompanion(data) || Construct.IsPrefab(data);
		}

		private static bool AllowsHit(Character victim, Character attacker)
		{
			if (!AlliedPair(victim, attacker)) return true;
			return attacker is Player player && ConstructOperationRules.AllowsPlayerHit(player.GetPlayerID(),
				Construct.State(GameAccess.Data(victim)).Owner, player.IsPVPEnabled(), OwnerPvp);
		}

		private static bool OwnerPvp(long owner)
		{
			var loaded = GameAccess.FindPlayer(owner);
			if (loaded) return loaded.IsPVPEnabled();
			if (ZNet.instance && ZDOMan.instance != null)
				foreach (var peer in ZNet.instance.GetPlayerList())
				{
					var record = ZDOMan.instance.GetZDO(peer.m_characterID);
					if (GameAccess.PlayerId(record) == owner) return record.GetBool(ZDOVars.s_pvp, false);
				}
			return false;
		}

		private static bool ReceiveDamage(Character __instance, ref HitData __1)
		{
			if (Construct.Loaded == 0 || __1 == null) return true;
			if (!AllowsHit(__instance,__1.GetAttacker())) return false;
			var target=Identify(__instance);
			if (!target || target.Data?.IsOwner()!=true) return true;
			__1=__1.Clone();
			if (!target.Defend(__1) || !target.AbsorbBarrier(__1)) return false;
			if (Construct.DirectHit(__1) && target.Armor>0) __1.ApplyArmor(target.Armor);
			return true;
		}

		private static bool ProtectStructures(HitData __0) => Construct.Loaded == 0 || __0 == null || MountedObjects.Matches(__0.GetAttacker()) || !Identify(__0.GetAttacker());

		private static bool Damage(Character __instance, ref HitData __0)
		{
			if (__0 == null || Construct.Loaded == 0) return true;
			var attacker = __0.GetAttacker();
			if (!AllowsHit(__instance, attacker)) return false;
			var construct = Identify(attacker);
			if (!construct || !Construct.DirectHit(__0)) return true;
			__0 = __0.Clone();
			// The original hit still carries resource damage for trees and rocks.
			if (construct.Shape.Troll) __0.m_damage.m_chop = __0.m_damage.m_pickaxe = 0f;
			construct.ModifyAttack(__0);
			if (striking == construct && swings <= 16 && outgoing < 24)
			{
				outgoing++;
				Plugin.Log.LogInfo($"Mounted golem contact {construct.Data.m_uid} target={__instance.name} damage={__0.GetTotalDamage():0.##}.");
			}
			return true;
		}

		private static bool BeforeAppliedDamage(Character __instance, ref HitData __0, out (Construct Target, float Health) __state)
		{
			__state = default;
			if (Construct.Loaded == 0 || __0 == null) return true;
			if (!AllowsHit(__instance, __0.GetAttacker())) return false;
			var construct = Identify(__instance);
			__state = (construct, __instance.GetHealth());
			if (!construct || !ConstructFeature.Available) { ModuleAuras.ShareDamage(__instance,ref __0); return true; }
			float condition = construct.Condition(ConstructPart.Chassis);
			float armor = Mathf.Min(.95f, construct.DamageReduction + (Construct.DirectHit(__0) ? construct.CoreEffect(CoreStat.Direct) : 0f));
			float mode = construct.ModeIncoming;
			if (condition < 100f || armor > 0f || mode != 1f)
			{
				__0 = __0.Clone();
				__0.m_damage.Modify(mode * ConstructConditionRules.IncomingDamage(condition, armor));
			}
			ModuleAuras.ShareDamage(__instance,ref __0);
			return true;
		}
		private static void AfterAppliedDamage(Character __instance, HitData __0, (Construct Target, float Health) __state)
		{
			float health = __instance.GetHealth();
			if (applied < 24 && __state.Health > 0 && __0 != null && Identify(__0.GetAttacker()) is Construct mounted
				&& mounted.Data is ZDO riderData && riderData.GetLong(ZDOVars.s_user) != 0)
			{
				applied++;
				Plugin.Log.LogInfo($"Mounted golem result {riderData.m_uid} target={__instance.name} HP={__state.Health:0.##}->{health:0.##}.");
			}
			if (__state.Health>0 && health<__state.Health && Construct.DirectHit(__0) && Identify(__0.GetAttacker()) is Construct source
				&& source && source.Body!=__instance && !source.Body.IsDead() && (source.Bonus("vampiric") + source.CoreEffect(CoreStat.Steal))>0)
				source.Body.Heal((__state.Health-Mathf.Max(0,health))*Mathf.Min(.50f,(source.Bonus("vampiric") + source.CoreEffect(CoreStat.Steal))),false);
			if (__state.Health > health && Construct.DirectHit(__0) && Identify(__0.GetAttacker()) is Construct storm && storm) storm.CountStormHit(__instance);
			if (!__state.Target) return;
			if (__state.Health > 0f && health <= 0f && __state.Target.Data is ZDO data && data.IsOwner())
				Plugin.Log.LogInfo($"Lethal golem hit: {Construct.DisplayName(data)} ({data.m_uid}), HP before hit {__state.Health:0.##}, " +
					$"damage {__0.GetTotalDamage():0.##}, source {__0.GetAttacker()?.name ?? "environment/unknown"}.");
			if (health > 0f && health < __state.Health && __state.Target.RecentService)
				__state.Target.LogService($"hit from {__0.GetAttacker()?.name ?? "environment/unknown"}, lost {__state.Health - health:0.##} HP");
			__state.Target.ReflectMelee(__0, __state.Health - Mathf.Max(0,health));
			__state.Target.RecordDamage(__state.Health - health);
		}

		private static void BeforeStatus(SEMan __instance, Character ___m_character, StatusEffect __0, out Construct __state)
		{
			__state = null;
			if (Construct.Loaded == 0 || !__0) return;
			var construct = Identify(___m_character);
			if (!construct || !ConstructFeature.Available) return;
			int hash = __0.NameHash();
			if (__0 is SE_Poison || __0 is SE_Burning || hash == SEMan.s_statusEffectFrost)
				if (!__instance.HaveStatusEffect(hash)) __state = construct;
		}
		private static void AfterStatus(StatusEffect __result, Construct __state, Character ___m_character)
		{
			if (__result && Construct.Loaded > 0 && Construct.IsCleanseable(__result) && ___m_character.TryGetComponent<Construct>(out var golem)) golem.OnAfflicted();
			if (__result && __state) __state.Wear(ConstructPart.Core, 1.5f);
		}

		private static bool UpdateConstruct(MonsterAI __instance, float __0, out Construct __state)
		{
			__state = null;
			return Construct.Loaded == 0 || !__instance.TryGetComponent(out __state) || __state.AllowAI() && !__state.RunModuleTask(__0);
		}

		private static bool Regenerate(BaseAI __instance) => Construct.Loaded == 0 || !__instance.TryGetComponent<Construct>(out _);

		private static void FinishConstructUpdate(MonsterAI __instance, float __0, Construct __state, bool __runOriginal)
		{
			// Taming's first-priority rider controls can skip both the original AI and
			// our state-producing prefix. Recover the construct only on that path.
			if (!__runOriginal && Construct.Loaded > 0)
			{
				var ridden = __state;
				if (!ridden) __instance.TryGetComponent(out ridden);
				if (ridden && ridden.Data is ZDO data && data.IsOwner() && data.GetLong(ZDOVars.s_user) != 0L
					&& !CompanionFading.Blocking(data))
					ridden.UpdateRepair(__0, repairOnly: true);
			}
			if (!__state) return;
			__state.RefreshInstalledMaterials();
			__state.UpdateModuleVisuals();
			__state.TickPurification();
			__state.TryShamanHeal();
			if (!__runOriginal) return;
			__state.UpdateTraining();
			__state.TickInstalledModules(__0);
			__state.UpdateWear(__0);
			__state.UpdateRepair(__0);
		}

	}
}
