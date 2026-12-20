using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class StaffCastingPatches
	{
		private const string NeckTotem = "$bmp_necktotem", NeckCooldown = "necktotem_cooldown";
		private static readonly int NeckStaff = NeckTotem.GetStableHashCode();
		internal static bool SustainAvailable { get; private set; }
		[ThreadStatic] private static StaffCast activeCast;

		private sealed class StaffCast
		{
			internal Player Caster;
			internal int Limit, Quality;
			internal SummonStaffCatalog.Family Family;
			internal bool Spawned;
			internal long CastId;
		}

		internal sealed class Refill
		{
			internal Player Caster;
			internal SummonStaffCatalog.Family Family;
			internal int Limit, Quality;
			internal StaffRefreshGate Gate;
		}
		private static readonly ConditionalWeakTable<Attack, Refill> refills = new();
		private static float nextRefusal;
		internal static bool SecondaryReady { get; private set; }

		internal static Refill PrepareRefill(Player player, ItemDrop.ItemData weapon, SummonStaffCatalog.Family family)
		{
			if (player.InAttack() || player.IsDead() || player.IsTeleporting() || player.InDodge()) return null;
			int limit = CastLimit(family.Ability, weapon, player);
			if (!family.AcceptsLimit(weapon.m_quality, limit) || !SummonLifetime.HasNearbyMatch(player, family, requireRoom: true))
			{
				if (Time.unscaledTime >= nextRefusal)
				{
					nextRefusal = Time.unscaledTime + 1f;
					Plugin.Notify("No nearby matching summons need more time.");
				}
				return null;
			}
			return new Refill { Caster = player, Family = family, Quality = weapon.m_quality, Limit = limit };
		}

		internal static void TrackRefill(Attack attack, Refill refill)
		{
			// Humanoid.StartAttack clones the attack. Never edit shared item data.
			// There is no projectile burst on a refill, so charge once on animation entry.
			attack.m_perBurstResourceUsage = false;
			refills.Add(attack, refill);
		}

		private static void PaidUpdate(Attack __instance, bool ___m_wasInAttack)
		{
			if (___m_wasInAttack && refills.TryGetValue(__instance, out var refill))
				FinishRefill(refill, true, false);
		}

		private static bool RefillTrigger(Attack __instance, bool ___m_wasInAttack)
		{
			if (!refills.TryGetValue(__instance, out var refill)) return true;
			FinishRefill(refill, ___m_wasInAttack, true);
			return false;
		}

		private static void FinishRefill(Refill refill, bool paid, bool triggered)
		{
			if (!refill.Gate.Ready(paid, triggered)) return;
			var player = refill.Caster;
			if (player && player == Player.m_localPlayer && !player.IsDead() && !player.IsTeleporting() && !player.IsStaggering())
				SummonLifetime.Request(player, refill.Family, refill.Quality, refill.Limit, SummonLifetime.NextCastId(), refillOnly: true);
		}

		internal static void Install(Harmony harmony)
		{
			harmony.Patch(AccessTools.Method(typeof(Attack), "GetAttackEitr", new[] { typeof(Character), typeof(ItemDrop.ItemData) }),
				postfix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(EitrCost)));
			harmony.Patch(AccessTools.Method(typeof(Attack), "GetAttackHealth", Type.EmptyTypes),
				postfix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(HealthCost)));
			harmony.Patch(AccessTools.Method(typeof(SEMan), "ModifyEitrRegen"),
				postfix: new HarmonyMethod(typeof(SummonAuras), nameof(SummonAuras.EitrRegen)));
			var spawn = AccessTools.DeclaredMethod(typeof(SpawnAbility), "Spawn", Type.EmptyTypes);
			var command = AccessTools.DeclaredMethod(typeof(Tameable), nameof(Tameable.Command), new[] { typeof(Humanoid), typeof(bool) });
			var addEffect = AccessTools.DeclaredMethod(typeof(SEMan), nameof(SEMan.AddStatusEffect),
				new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) });
			if (spawn?.ReturnType != typeof(IEnumerator) || command == null || addEffect?.ReturnType != typeof(StatusEffect))
				throw new MissingMethodException("Staff summon API probe failed.");
			harmony.Patch(spawn, prefix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(SpawnPrefix))
				{ priority = Priority.First, before = new[] { "blacks7ar.MagicPlugin" } },
				postfix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(SpawnPostfix)));
			harmony.Patch(command, prefix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(StampSummon)) { priority = Priority.First });
			harmony.Patch(addEffect, postfix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(NeckCooldownPostfix)));
			try
			{
				var stateMachine = spawn.GetCustomAttribute<IteratorStateMachineAttribute>()?.StateMachineType;
				var iterator = stateMachine == null ? AccessTools.EnumeratorMoveNext(spawn)
					: AccessTools.DeclaredMethod(stateMachine, "MoveNext", Type.EmptyTypes);
				if (iterator != null) harmony.Patch(iterator, transpiler: new HarmonyMethod(typeof(StaffCastingPatches), nameof(SustainTranspiler))
				{ priority = Priority.First });
				if (!SustainAvailable) Plugin.Log.LogWarning("Summon sustain is unavailable for this game's spawn coroutine.");
			}
			catch (Exception ex) { SustainAvailable = false; Plugin.Log.LogWarning("Summon sustain hook: " + ex.Message); }
			if (SustainAvailable)
			{
				try
				{
					harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), "Update", new[] { typeof(float) }),
						postfix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(PaidUpdate)));
					harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), "OnAttackTrigger", Type.EmptyTypes),
						prefix: new HarmonyMethod(typeof(StaffCastingPatches), nameof(RefillTrigger)) { priority = Priority.First });
					SecondaryReady = true;
				}
				catch (Exception ex) { Plugin.Log.LogWarning("Secondary staff refill unavailable: " + ex.Message); }
			}
			var magic = AccessTools.TypeByName("MagicPlugin.Plugin");
			var update = magic == null ? null : AccessTools.DeclaredMethod(magic, "Update", Type.EmptyTypes);
			if (update != null)
			{
				try { harmony.Patch(update, transpiler: new HarmonyMethod(typeof(StaffCastingPatches), nameof(MagicDismissTranspiler))); }
				catch (Exception ex) { Plugin.Log.LogWarning("MagicPlugin dismissal shortcut: " + ex.Message); }
			}
		}

		private static void EitrCost(Character __0, ItemDrop.ItemData __1, ref float __result) => AdjustCost(__0, __1, ref __result);
		private static void HealthCost(Humanoid ___m_character, ItemDrop.ItemData ___m_weapon, ref float __result) => AdjustCost(___m_character, ___m_weapon, ref __result);
		private static void AdjustCost(Character caster, ItemDrop.ItemData weapon, ref float cost)
		{
			if (cost > 0f && caster is Player && weapon?.m_shared != null
				&& SummonStaffCatalog.Find(weapon.m_shared.m_name.GetStableHashCode()) != null) cost *= SubclassProgress.Factor(GameAccess.Data(caster), Subclass.Conjurer, -.05f);
		}

		private static bool SpawnPrefix(SpawnAbility __instance, Character ___m_owner, ItemDrop.ItemData ___m_weapon,
			ref IEnumerator __result, out StaffCast __state)
		{
			__state = null;
			if (!Plugin.Active || !Plugin.Settings.Summons.Value || !CompanionNetwork.TracksSummons || !__instance.m_commandOnSpawn
				|| !(___m_owner is Player caster) || ___m_weapon == null || caster.GetPlayerID() == 0
				|| __instance.m_spawnPrefab == null || __instance.m_spawnPrefab.Length == 0) return true;
			int limit = CastLimit(__instance, ___m_weapon, caster);
			if (limit <= 0) return true;
			bool enabled = SustainAvailable && SummonLifetime.Enabled;
			var family = (enabled || SummonActions.Available) && !string.IsNullOrEmpty(___m_weapon.m_shared?.m_name)
				? SummonStaffCatalog.FromCast(__instance, ___m_weapon) : null;
			bool capacity = false;
			foreach (var prefab in __instance.m_spawnPrefab)
			{
				var tame = prefab ? prefab.GetComponent<Tameable>() : null;
				if (!GameAccess.Eligible(tame) || !GameAccess.IsSummon(tame) && !tame.m_startsTamed) return true;
				if (!CompanionNetwork.StaffCapacityFull(prefab.name.GetStableHashCode(), prefab.GetComponent<Character>()?.m_name ?? "",
					caster.GetPlayerID(), caster.GetPlayerName(), limit, verifiedFamily: family?.Id ?? 0)) capacity = true;
			}
			if (enabled && family == null)
				SummonStaffCatalog.LogUnsupported(__instance.gameObject.name.GetStableHashCode(), __instance.gameObject.name);
			bool cooldownRefill = capacity && enabled && family != null && MagicTotemCoolingDown(caster, family, ___m_weapon)
				&& SummonLifetime.HasNearbyMatch(caster, family);
			if (enabled && family != null && (!capacity || cooldownRefill))
			{
				// The weapon attack already paid its resource costs. A refill needs no spawn or provider cooldown.
				__result = RefillCast(__instance, caster, family, ___m_weapon.m_quality, limit, cooldownRefill);
				return false;
			}
			if (capacity && CompanionNetwork.ClaimsFull(caster))
			{
				caster.Message(MessageHud.MessageType.Center,CompanionNetwork.ClaimsMessage);
				if (!__instance.m_spawnOnAwake) UnityEngine.Object.Destroy(__instance.gameObject);
				__result=Array.Empty<object>().GetEnumerator();
				return false;
			}
			if (capacity)
			{
				__state = new StaffCast
				{
					Caster = caster, Limit = limit, Quality = ___m_weapon.m_quality, Family = family
				};
				return true;
			}
			caster.Message(MessageHud.MessageType.Center, "Your staff's summon limit is full.");
			if (!__instance.m_spawnOnAwake) UnityEngine.Object.Destroy(__instance.gameObject);
			__result = Array.Empty<object>().GetEnumerator();
			return false;
		}

		internal static bool CanRefillAtCapacity(Player player,ItemDrop.ItemData weapon,SummonStaffCatalog.Family family)
		{
			if (!SustainAvailable || !SummonLifetime.Enabled || !family.Ability) return false;
			int limit=CastLimit(family.Ability,weapon,player);
			return CompanionNetwork.StaffCapacityFull(family.PrefabHash,"",player.GetPlayerID(),player.GetPlayerName(),limit,verifiedFamily:family.Id)
				|| MagicTotemCoolingDown(player,family,weapon) && SummonLifetime.HasNearbyMatch(player,family);
		}

		private static bool MagicTotemCoolingDown(Player caster, SummonStaffCatalog.Family family, ItemDrop.ItemData weapon)
		{
			string name = weapon.m_shared?.m_name;
			return family.Provider == "MagicPlugin" && name != null && name.StartsWith("$bmp_", StringComparison.Ordinal)
				&& name.EndsWith("totem", StringComparison.Ordinal)
				&& caster.GetSEMan().HaveStatusEffect((name.Substring(5) + "_cooldown").GetStableHashCode());
		}

		private static IEnumerator RefillCast(SpawnAbility ability, Player caster, SummonStaffCatalog.Family family, int quality, int limit, bool cooldownRefill)
		{
			if (ability.m_initialSpawnDelay > 0f) yield return new WaitForSeconds(ability.m_initialSpawnDelay);
			if (caster && !caster.IsDead() && !caster.IsTeleporting())
				SummonLifetime.Request(caster, family, quality, limit, SummonLifetime.NextCastId(), refillOnly: cooldownRefill);
			if (!ability.m_spawnOnAwake) UnityEngine.Object.Destroy(ability.gameObject);
		}

		internal static int TransferLimit(SummonStaffCatalog.Family family, Player recipient, out int quality)
		{
			quality = 1;
			foreach (var item in recipient.GetInventory().GetAllItems())
				if (item.m_shared?.m_name != null && item.m_shared.m_name.GetStableHashCode() == family.Id)
					quality = Mathf.Max(quality, item.m_quality);
			return UsesQuality(family.Ability, family.Id) ? quality : SkillLimit(family.Ability, recipient);
		}

		private static int CastLimit(SpawnAbility ability, ItemDrop.ItemData weapon, Player caster)
		{
			if (UsesQuality(ability, weapon.m_shared?.m_name?.GetStableHashCode() ?? 0))
				return Mathf.Max(1, weapon.m_quality);
			return SkillLimit(ability, caster);
		}

		private static int SkillLimit(SpawnAbility ability, Player caster)
		{
			if (ability.m_levelUpSettings != null)
				for (int i = ability.m_levelUpSettings.Count - 1; i >= 0; i--)
				{
					var level = ability.m_levelUpSettings[i];
					if (caster.GetSkills().GetSkillLevel(level.m_skill) >= level.m_skillLevel)
						return level.m_maxSpawns > 0 ? level.m_maxSpawns : ability.m_maxSpawned;
				}
			return ability.m_maxSpawned;
		}
		internal static bool UsesQuality(SpawnAbility ability, int family) => ability.m_setMaxInstancesFromWeaponLevel || family == NeckStaff;

		internal static IEnumerable<CodeInstruction> SustainTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
		{
			var code = instructions.ToList();
			var instantiate = code.Select((instruction, index) => (instruction, index))
				.Where(entry => entry.instruction.operand is MethodInfo method && method.DeclaringType == typeof(UnityEngine.Object)
					&& method.Name == nameof(UnityEngine.Object.Instantiate) && method.ReturnType == typeof(GameObject)).Select(entry => entry.index).ToArray();
			int finish = code.FindLastIndex(instruction => instruction.operand is FieldInfo field
				&& field.DeclaringType == typeof(SpawnAbility) && field.Name == nameof(SpawnAbility.m_spawnOnAwake));
			int insert = code.FindIndex(instruction => instruction.opcode == OpCodes.Ldstr
				&& Equals(instruction.operand, "SpawnAbility spawning a "));
			SustainAvailable = instantiate.Length == 1 && insert >= 0 && insert < instantiate[0]
				&& finish > instantiate[0] && code[finish - 1].opcode == OpCodes.Ldloc_1;
			if (!SustainAvailable) return code;
			var done = generator.DefineLabel();
			code[finish - 1].labels.Add(done);
			var check = new CodeInstruction(OpCodes.Call, typeof(StaffCastingPatches).GetMethod(nameof(TrySustainCast), BindingFlags.Static | BindingFlags.NonPublic));
			check.labels.AddRange(code[insert].labels);
			code[insert].labels.Clear();
			code.InsertRange(insert, new[] { check, new CodeInstruction(OpCodes.Brtrue, done) });
			return code;
		}

		private static bool TrySustainCast()
		{
			var cast = activeCast;
			if (cast?.Family == null || !SummonLifetime.Enabled) return false;
			var caster = cast.Caster;
			if (!caster || caster.IsDead() || caster.IsTeleporting()) return true;
			if (!CompanionNetwork.StaffCapacityFull(cast.Family.PrefabHash, "", caster.GetPlayerID(), caster.GetPlayerName(), cast.Limit,
				verifiedFamily: cast.Family.Id))
			{
				if (!cast.Spawned) cast.CastId = SummonLifetime.NextCastId();
				cast.Spawned = true;
				return false;
			}
			if (!cast.Spawned) SummonLifetime.Request(caster, cast.Family, cast.Quality, cast.Limit, SummonLifetime.NextCastId());
			return true;
		}

		internal static IEnumerable<CodeInstruction> MagicDismissTranspiler(IEnumerable<CodeInstruction> instructions)
		{
			var code = instructions.ToList();
			var calls = code.Where(i => i.operand is MethodInfo method && method.DeclaringType == typeof(Tameable)
				&& method.Name == "UnSummon" && method.GetParameters().Length == 0).ToArray();
			if (calls.Length != 1) return code;
			calls[0].opcode = OpCodes.Call;
			calls[0].operand = typeof(StaffCastingPatches).GetMethod(nameof(MagicDismiss), BindingFlags.Static | BindingFlags.NonPublic);
			return code;
		}
		private static void MagicDismiss(Tameable tame)
		{
			var data = GameAccess.Data(tame);
			if (Plugin.Active && SummonActions.Available && GameAccess.Tamed(data) && SummonStaffCatalog.ForCreature(data) != null)
			{
				var player = Player.m_localPlayer;
				if (player && SummonActions.CanDismiss(data, player.GetPlayerID()))
					CompanionMenu.OpenDismiss(tame.GetComponent<Character>(), data.m_uid);
				else if (player) Plugin.Notify("Only the original caster can dismiss this living summon.");
				return;
			}
			BehaviorPatches.Unsummon.Invoke(tame, null);
		}

		private static void SpawnPostfix(SpawnAbility __instance, ref IEnumerator __result, StaffCast __state)
		{
			if (__state != null && __result != null) __result = SpawnForCaster(__instance, __result, __state);
		}

		private static IEnumerator SpawnForCaster(SpawnAbility ability, IEnumerator original, StaffCast cast)
		{
			try
			{
				while (true)
				{
					bool moved;
					var previous = activeCast;
					int nativeLimit = ability.m_maxSpawned;
					activeCast = cast;
					// The stock threshold counts every nearby instance of the prefab, regardless of caster.
					ability.m_maxSpawned = 0;
					try { moved = original.MoveNext(); }
					finally
					{
						ability.m_maxSpawned = nativeLimit;
						activeCast = previous;
					}
					if (!moved) yield break;
					yield return original.Current;
				}
			}
			finally { (original as IDisposable)?.Dispose(); }
		}

		private static void StampSummon(Tameable __instance, Humanoid __0)
		{
			if (activeCast == null || __0 != activeCast.Caster) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			if (!GameAccess.Eligible(__instance) || GameAccess.SummonerId(data) != 0 || GameAccess.SavedFollow(data).Length != 0) return;
			data.Set(GameAccess.OriginalSummonerKey, activeCast.Caster.GetPlayerID());
			SubclassProgress.PersonalPractice(activeCast.Caster, CompanionKind.Summon, Subclass.Conjurer);
			data.Set(GameAccess.StaffCastLimitKey, activeCast.Limit);
			if (activeCast.Family?.PrefabHash != data.GetPrefab()) return;
			data.Set(SummonStaffCatalog.FamilyKey, activeCast.Family.Id);
			// A remote caster can lack unloaded ZDOs that already fill the staff's cap.
			if (activeCast.CastId != 0L && activeCast.Family.Ability.m_maxToSpawn == 1)
				SummonLifetime.StampCast(data, activeCast.CastId, activeCast.Quality);
		}

		private static void NeckCooldownPostfix(StatusEffect __0, Character ___m_character, StatusEffect __result)
		{
			if (!Plugin.Active || !__0 || !__result || __0.name != NeckCooldown || !(___m_character is Player player)) return;
			float skill = player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic);
			__result.m_ttl *= Rules.NeckCooldownFactor(skill) * SubclassProgress.Factor(GameAccess.Data(player), Subclass.Conjurer, -.05f);
		}
	}
}
