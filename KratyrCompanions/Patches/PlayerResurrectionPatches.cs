using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class PlayerResurrectionPatches
	{
		private static MethodInfo death;
		private static AccessTools.FieldRef<Character, bool> deathFlag;
		private static AccessTools.FieldRef<Character, HitData> lastHit;
		private static AccessTools.FieldRef<Humanoid, Attack> currentAttack;
		private static AccessTools.FieldRef<Player, float> queuedDodge;
		private static AccessTools.FieldRef<Player, bool> autoRun;
		private static AccessTools.FieldRef<Character, bool> running;
		private static Action<Character> stopHorizontal;
		private static Action<Player> stopEmote;
		private static bool installed, checkedProviders, external;
		private static readonly string[] ProviderNames = { "secondchance", "resurrect", "downedplayer", "playerreviv", "reviveplayer", "playerdowned", "playerrevival" };

		internal static bool Available
		{
			get
			{
				if (!installed) return false;
				if (!checkedProviders) CheckProviders();
				return !external;
			}
		}

		internal static void Reset() { checkedProviders = external = false; }

		internal static void Install(Harmony harmony)
		{
			try
			{
				death = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.OnDeath), Type.EmptyTypes);
				deathFlag = AccessTools.FieldRefAccess<Character, bool>("m_isDead");
				lastHit = AccessTools.FieldRefAccess<Character, HitData>("m_lastHit");
				currentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
				queuedDodge = AccessTools.FieldRefAccess<Player, float>("m_queuedDodgeTimer");
				autoRun = AccessTools.FieldRefAccess<Player, bool>("m_autoRun");
				running = AccessTools.FieldRefAccess<Character, bool>("m_run");
				stopHorizontal = AccessTools.MethodDelegate<Action<Character>>(AccessTools.DeclaredMethod(typeof(Character), "StopMovementXZ", Type.EmptyTypes));
				stopEmote = AccessTools.MethodDelegate<Action<Player>>(AccessTools.DeclaredMethod(typeof(Player), "StopEmote", Type.EmptyTypes));
				Patch(typeof(Player), nameof(Player.OnDeath), Type.EmptyTypes, nameof(BeforeDeath), priority: Priority.Last);
				Patch(typeof(Character), "CheckDeath", Type.EmptyTypes, nameof(BeforeCheckDeath));
				Patch(typeof(Character), nameof(Character.SetHealth), new[] { typeof(float) }, nameof(BeforeHealth));
				Patch(typeof(Character), "RPC_Damage", new[] { typeof(long), typeof(HitData) }, nameof(BeforeDamage));
				Patch(typeof(Character), nameof(Character.ApplyDamage), new[] { typeof(HitData), typeof(bool), typeof(bool), typeof(HitData.DamageModifier) }, nameof(BeforeDamage));
				Patch(typeof(Character), nameof(Character.ApplyPushback), new[] { typeof(Vector3), typeof(float) }, nameof(BeforeDamage));
				Patch(typeof(Humanoid), nameof(Humanoid.DropItem), new[] { typeof(Inventory), typeof(ItemDrop.ItemData), typeof(int) }, nameof(BeforeDropItem));
				Patch(typeof(InventoryGui), nameof(InventoryGui.Show), new[] { typeof(Container), typeof(int) }, nameof(BeforeOpenInventory));
				Patch(typeof(Player), "TakeInput", Type.EmptyTypes, nameof(BeforeInput));
				Patch(typeof(PlayerController), "TakeInput", new[] { typeof(bool) }, nameof(BeforeInput));
				Patch(typeof(Player), nameof(Player.SetControls), new[] { typeof(Vector3), typeof(bool), typeof(bool), typeof(bool), typeof(bool),
					typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }, nameof(BeforeControls));
				Patch(typeof(Player), "Dodge", new[] { typeof(Vector3) }, nameof(BeforeControls));
				Patch(typeof(Character), nameof(Character.Jump), new[] { typeof(bool) }, nameof(BeforeCharacterMovement));
				Patch(typeof(Character), nameof(Character.ForceJump), new[] { typeof(Vector3), typeof(bool) }, nameof(BeforeCharacterMovement));
				Patch(typeof(Character), "OnAutoJump", new[] { typeof(Vector3), typeof(float), typeof(float) }, nameof(BeforeCharacterMovement));
				Patch(typeof(Character), "UpdateMotion", new[] { typeof(float) }, nameof(AfterMotion), priority: Priority.Last, postfix: true);
				Patch(typeof(SEMan), "Internal_AddStatusEffect", new[] { typeof(int), typeof(bool), typeof(int), typeof(float), typeof(short) }, nameof(BeforeStatus));
				Patch(typeof(SEMan), nameof(SEMan.AddStatusEffect), new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) }, nameof(BeforeStatus));
				Patch(typeof(Player), nameof(Player.UseHotbarItem), new[] { typeof(int) }, nameof(BeforeInput));
				Patch(typeof(Player), "Interact", new[] { typeof(GameObject), typeof(bool), typeof(bool) }, nameof(BeforeInteract));
				Patch(typeof(Player), nameof(Player.GetHoverText), Type.EmptyTypes, nameof(HoverText), postfix: true);
				Patch(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) }, nameof(Targeting), priority: Priority.Last, postfix: true);
				installed = true;
				try
				{
					harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyHud), "UpdateHuds", new[] { typeof(Player), typeof(Sadle), typeof(float) }),
						transpiler: new HarmonyMethod(typeof(PlayerResurrectionPatches), nameof(RewriteHudHostility)));
				}
				catch (Exception ex) { Plugin.Log.LogWarning("Downed health bar colors unavailable. " + ex.Message); }
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Player resurrection unavailable: " + ex.Message); }

			void Patch(Type type, string name, Type[] args, string hook, int priority = Priority.First, bool postfix = false)
			{
				var method = AccessTools.DeclaredMethod(type, name, args);
				if (method == null) throw new MissingMethodException(type.Name, name);
				var patch = new HarmonyMethod(typeof(PlayerResurrectionPatches), hook) { priority = priority };
				if (postfix) harmony.Patch(method, postfix: patch);
				else harmony.Patch(method, prefix: patch);
			}
		}

		private static void CheckProviders()
		{
			checkedProviders = true;
			var configured = PlayerResurrectionRules.PotionOrder(PlayerResurrection.Config.ExternalPlugins.Value);
			string conflict = Chainloader.PluginInfos.Values.FirstOrDefault(info => configured.Any(guid =>
				string.Equals(info.Metadata.GUID, guid, StringComparison.OrdinalIgnoreCase)))?.Metadata.GUID;
			if (conflict == null && Harmony.GetPatchInfo(death) is Patches patches)
				foreach (var patch in patches.Prefixes.Concat(patches.Transpilers))
				{
					if (patch.owner == Plugin.Guid) continue;
					string signature = (patch.owner + patch.PatchMethod.DeclaringType?.FullName + patch.PatchMethod.Name)
						.Replace("_", "").Replace("-", "").Replace(".", "").ToLowerInvariant();
					if (ProviderNames.Any(signature.Contains)) { conflict = patch.owner; break; }
				}
			external = conflict != null;
			if (external) Plugin.Log.LogInfo($"Player resurrection delegated to {conflict}.");
		}

		internal static void ClearNativeDeath(Player player) => deathFlag(player) = false;
		internal static void EndPose(Player player) { if (player.InEmote()) stopEmote(player); }
		internal static void StopActions(Player player)
		{
			currentAttack(player)?.Abort();
			player.StopDoodadControl();
			player.AttachStop();
			queuedDodge(player) = 0f;
			autoRun(player) = false;
			running(player) = false;
			player.SetMoveDir(Vector3.zero);
			stopHorizontal(player);
		}

		internal static void Release(Player player)
		{
			lastHit(player) ??= new HitData();
			player.SetHealth(0f);
			deathFlag(player) = true;
			player.OnDeath();
		}

		private static bool BeforeDeath(Player __instance, bool __runOriginal) => !__runOriginal || !PlayerResurrection.TryDown(__instance);
		private static bool BeforeCheckDeath(Character __instance)
			=> __instance is not Player player || player != Player.m_localPlayer || player.GetHealth() > 0f || !PlayerResurrection.TryDown(player);
		private static bool BeforeHealth(Character __instance) => __instance is not Player player || !PlayerResurrection.BlockHealthChange(player);
		private static bool BeforeDamage(Character __instance) => __instance is not Player player || !PlayerResurrection.Protected(player);
		private static bool InventoryLocked(Player player) => player && (player.IsDead() || player.GetHealth() <= 0f || PlayerResurrection.Downed(player));
		private static bool BeforeDropItem(Humanoid __instance) => __instance is not Player player || !InventoryLocked(player);
		private static bool BeforeOpenInventory() => !InventoryLocked(Player.m_localPlayer);
		private static bool BeforeInput() => !PlayerResurrection.Downed(Player.m_localPlayer);
		private static bool BeforeControls(Player __instance) => !PlayerResurrection.Downed(__instance);
		private static bool BeforeCharacterMovement(Character __instance) => __instance is not Player player || !PlayerResurrection.Downed(player);
		private static void AfterMotion(Character __instance)
		{
			if (__instance is Player player && player == Player.m_localPlayer && PlayerResurrection.Downed(player))
				stopHorizontal(player);
		}
		private static bool BeforeStatus(Character ___m_character) =>
			___m_character is not Player player || !PlayerResurrection.Downed(player);
		private static bool BeforeInteract(Player __instance, GameObject __0, bool __1)
		{
			if (PlayerResurrection.Downed(__instance)) return false;
			if (__instance != Player.m_localPlayer || !PlayerResurrection.CanOfferAlly) return true;
			var target = __0 ? __0.GetComponentInParent<Player>() : null;
			if (!target || !PlayerResurrection.Downed(target)) return !PlayerResurrection.IsRescuing(__instance);
			if (!__1) PlayerResurrection.TryAlly(__instance, target);
			return false;
		}

		private static void HoverText(Player __instance, ref string __result)
		{
			if (PlayerResurrection.Downed(__instance)) __result = PlayerResurrection.Hover(__instance);
		}

		// EnemyHud uses the targeting predicate to choose friendly or hostile bars.
		// Preserve faction and mod checks. Skip only our downed veto for this HUD call.
		[ThreadStatic] private static bool readingHudHostility;
		private static IEnumerable<CodeInstruction> RewriteHudHostility(IEnumerable<CodeInstruction> instructions)
		{
			var code = instructions.ToList();
			var enemy = typeof(BaseAI).GetMethod(nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) });
			bool IsEnemyCall(CodeInstruction instruction) => instruction.opcode == System.Reflection.Emit.OpCodes.Call
				&& instruction.operand is MethodInfo method && method == enemy;
			if (code.Count(IsEnemyCall) == 1)
				code.Single(IsEnemyCall).operand = typeof(PlayerResurrectionPatches).GetMethod(nameof(HudHostility), BindingFlags.Static | BindingFlags.NonPublic);
			return code;
		}

		private static bool HudHostility(Character first, Character second)
		{
			bool previous = readingHudHostility;
			try
			{
				readingHudHostility = true;
				return BaseAI.IsEnemy(first, second);
			}
			finally { readingHudHostility = previous; }
		}

		private static void Targeting(Character __0, Character __1, ref bool __result)
		{
			if (__result && !readingHudHostility && (__0 is Player first && PlayerResurrection.Downed(first)
				|| __1 is Player second && PlayerResurrection.Downed(second))) __result = false;
		}
	}
}
