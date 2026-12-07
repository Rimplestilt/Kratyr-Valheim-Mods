using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructPatches
	{
		internal static void Install(Harmony harmony)
		{
			ConstructAppearance.ExcludeExternalColors(harmony);
			ConstructStorage.Install(harmony);
			Before(typeof(Humanoid), nameof(Humanoid.UseItem), new[] { typeof(Inventory), typeof(ItemDrop.ItemData), typeof(bool) }, nameof(UseKit));
			harmony.Patch(Method(typeof(Inventory), "TopFirst", new[] { typeof(ItemDrop.ItemData) }), postfix: Hook(nameof(PreferKitHotbar)));
			Before(typeof(ItemDrop), nameof(ItemDrop.CanPickup), new[] { typeof(bool) }, nameof(CanPickupKit));
			Before(typeof(ItemDrop), nameof(ItemDrop.Interact), new[] { typeof(Humanoid), typeof(bool), typeof(bool) }, nameof(CanPickupKit));
			Before(typeof(CraftingStation), nameof(CraftingStation.Interact), new[] { typeof(Humanoid), typeof(bool), typeof(bool) }, nameof(Interact));
			harmony.Patch(Method(typeof(Player), nameof(Player.InMinorActionSlowdown), Type.EmptyTypes), postfix: Hook(nameof(AssemblySlowdown)));
			Before(typeof(Player), nameof(Player.PlacePiece), new[] { typeof(Piece), typeof(UnityEngine.Vector3), typeof(UnityEngine.Quaternion), typeof(bool), typeof(bool) }, nameof(PlacePiece));
			Before(typeof(Character), nameof(Character.SetTamed), new[] { typeof(bool) }, nameof(SetTamed));
			Before(typeof(Character), nameof(Character.SetLevel), new[] { typeof(int) }, nameof(SetLevel));
			harmony.Patch(Method(typeof(Character), nameof(Character.GetLevel), Type.EmptyTypes), postfix: Hook(nameof(GetLevel), Priority.Last));
			Before(typeof(Character), nameof(Character.OnDeath), Type.EmptyTypes, nameof(Death));
			harmony.Patch(Method(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }), prefix: Hook(nameof(Damage), Priority.First));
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

		private sealed class CachedKitIcon { internal string Materials; internal Sprite Icon; }
		private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ItemDrop.ItemData, CachedKitIcon> kitIcons =
			new System.Runtime.CompilerServices.ConditionalWeakTable<ItemDrop.ItemData, CachedKitIcon>();

		private static void KitIcon(ItemDrop.ItemData __instance, ref Sprite __result)
		{
			if (!Deployment.IsItem(__instance, WoodGreydwarf.Kit) || !ObjectDB.instance) return;
			__instance.m_customData.TryGetValue(ConstructMaterials.SavedKey, out string code);
			var cached = kitIcons.GetValue(__instance, _ => new CachedKitIcon());
			if (cached.Icon && cached.Materials == code) { __result = cached.Icon; return; }
			if (!ConstructAssembly.TryKit(__instance, out var materials)) return;
			var trophy = ObjectDB.instance.GetItemPrefab(materials.Chassis.Trophy);
			if (trophy && trophy.TryGetComponent<ItemDrop>(out var drop) && drop.m_itemData.GetIcon() is Sprite icon && icon)
			{
				cached.Materials = code;
				__result = cached.Icon = icon;
			}
		}

		private static void ItemTooltip(ItemDrop.ItemData __0, ref string __result)
		{
			if (ConstructFeature.LegacyInstalled) return;
			int module = ConstructPockets.ItemTier(__0);
			if (module > 0)
			{
				__result += $"\n\nTier {module} · {ConstructPockets.Slots(module)} Pockets slots";
				return;
			}
			if (Deployment.IsItem(__0, WoodGreydwarf.Kit) && ConstructAssembly.TryKit(__0, out var materials))
			{
				var condition = ConstructAssembly.KitCondition(__0);
				__result += $"\n\n{materials.ChassisName} Kit\n{materials.MixText}\n"
					+ $"{materials.Chassis.Health * materials.HealthFactor:0.#} HP · {materials.Chassis.Damage * materials.DamageFactor:0.#} melee · {materials.SpeedFactor:0.##}× base movement"
					+ $"\n{materials.WeightFactor:0.##}× mass · {materials.AttackSpeedFactor:0.##}× attack speed · {materials.Armor:0.#%} damage reduction";
				if (condition != UnityEngine.Vector3.one * 100f)
					__result += $"\nPart condition · Chassis {condition.x:0.##}% · Core {condition.y:0.##}% · Joints {condition.z:0.##}%";
				int tier = ConstructPockets.KitTier(__0);
				if (tier > 0) __result += $"\nPockets · Tier {tier} · {ConstructPockets.Slots(tier)} slots";
				return;
			}
			foreach (var part in ConstructAssembly.Parts)
			{
				if (!ConstructAssembly.TryPart(__0, part, out string fitted)) continue;
				float condition = ConstructAssembly.PartCondition(__0);
				bool complete = ConstructAssembly.FinishedPart(__0, part);
				__result += $"\n\n{ConstructWorkbench.DescribePart(__0, part)}\n"
					+ (complete ? "Fully fitted" : $"{fitted.Length}/{ConstructMaterials.Units(part, ConstructAssembly.FrameUnits(__0))} fitted")
					+ (condition <= 0f ? " · BROKEN" : $" · {condition:0.#}% condition")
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

		private static bool SetTamed(Character __instance, bool __0) => !__0 || !Identify(__instance);
		private static void SetLevel(Character __instance, ref int __0)
		{
			if (__0 != 1 && Identify(__instance)) __0 = 1;
		}
		private static void GetLevel(Character __instance, ref int __result)
		{
			if (Identify(__instance) is Construct construct && construct) __result = Construct.TrainedLevel(construct.Data);
		}
		private static void Death(Character __instance) => Identify(__instance)?.RecordDeath();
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

		private static bool ReceiveDamage(Character __instance, HitData __1) => Construct.Loaded == 0 || __1 == null
			|| AllowsHit(__instance, __1.GetAttacker());

		private static bool Damage(Character __instance, ref HitData __0)
		{
			if (__0 == null || Construct.Loaded == 0) return true;
			var attacker = __0.GetAttacker();
			if (!AllowsHit(__instance, attacker)) return false;
			var construct = Identify(attacker);
			if (!construct) return true;
			if (construct.DamageFactor != 1f)
			{
				__0 = __0.Clone();
				__0.m_damage.Modify(construct.DamageFactor);
			}
			return true;
		}

		private static bool BeforeAppliedDamage(Character __instance, ref HitData __0, out (Construct Target, float Health) __state)
		{
			__state = default;
			if (Construct.Loaded == 0 || __0 == null) return true;
			if (!AllowsHit(__instance, __0.GetAttacker())) return false;
			var construct = Identify(__instance);
			if (!construct || !ConstructFeature.Available) return true;
			__state = (construct, __instance.GetHealth());
			float condition = construct.Condition(ConstructPart.Chassis);
			float armor = construct.DamageReduction;
			float mode = construct.ModeIncoming;
			if (condition < 100f || armor > 0f || mode != 1f)
			{
				__0 = __0.Clone();
				__0.m_damage.Modify(mode * ConstructConditionRules.IncomingDamage(condition, armor));
			}
			return true;
		}
		private static void AfterAppliedDamage(Character __instance, (Construct Target, float Health) __state)
		{
			if (__state.Target) __state.Target.RecordDamage(__state.Health - __instance.GetHealth());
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
		private static void AfterStatus(StatusEffect __result, Construct __state)
		{
			if (__result && __state) __state.Wear(ConstructPart.Core, 1.5f);
		}

		private static bool UpdateConstruct(MonsterAI __instance, out Construct __state)
		{
			__state = null;
			return Construct.Loaded == 0 || !__instance.TryGetComponent(out __state) || __state.AllowAI();
		}

		private static bool Regenerate(BaseAI __instance) => Construct.Loaded == 0 || !__instance.TryGetComponent<Construct>(out _);

		private static void FinishConstructUpdate(MonsterAI __instance, float __0, Construct __state, bool __runOriginal)
		{
			if (!__state) return;
			__state.RefreshInstalledMaterials();
			if (!__runOriginal) return;
			__state.UpdateTraining();
			__state.UpdateWear(__0);
			__state.UpdateRepair(__0);
		}

	}
}
