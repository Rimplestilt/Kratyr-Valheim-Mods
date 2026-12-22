using System;
using System.Runtime.CompilerServices;
using System.Collections;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using Shared = ItemDrop.ItemData.SharedData;

namespace Kratyr.Companions
{
	// Object policies apply only inside the native attack dispatch. A projectile keeps
	// the mount and weapon it launched with even after a dismount or weapon switch.
	internal static class MountedObjects
	{
		private static readonly ConditionalWeakTable<Shared, Shared> originals = new();
		private static readonly ConditionalWeakTable<Component, Shot> shots = new();
		private sealed class ManualSwing { internal long Rider; }
		private static readonly ConditionalWeakTable<Attack, ManualSwing> manual = new();
		private sealed class Shot { internal Strike Value; }
		private readonly struct Strike
		{
			internal readonly Character Owner;
			internal readonly Shared Weapon;
			internal readonly bool Manual;
			internal Strike(Character owner, Shared weapon, bool manual = false) => (Owner, Weapon, Manual) = (owner, weapon, manual);
		}
		[ThreadStatic] private static Strike current;

		internal static void Register(Shared weapon, Shared source)
		{
			originals.Remove(weapon);
			originals.Add(weapon, source);
		}

		internal static void RestoreTerrain(Attack swing, ItemDrop.ItemData item)
		{
			if (swing != null && item?.m_shared is Shared weapon && originals.TryGetValue(weapon, out var source))
				swing.m_hitTerrain = source.m_attack.m_hitTerrain;
		}

		internal static void Install(Harmony harmony)
		{
			HarmonyMethod Hook(string method) => new HarmonyMethod(typeof(MountedObjects), method);
			harmony.Patch(receiveDamage, prefix: new HarmonyMethod(typeof(MountedObjects), nameof(WaitForMount)) { priority = Priority.First + 100 },
				postfix: Hook(nameof(ReceiveTrace)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), nameof(Character.Damage), new[] { typeof(HitData) }),
				postfix: Hook(nameof(DispatchTrace)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Humanoid), "OnAttackTrigger", Type.EmptyTypes),
				prefix: Hook(nameof(CheckOwnership)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Aoe), "ShouldHit", new[] { typeof(Collider) }),
				prefix: Hook(nameof(BeginImpact)), finalizer: Hook(nameof(End)));
			foreach (string name in new[] { "DoMeleeAttack", "DoAreaAttack", "FireProjectileBurst" })
				harmony.Patch(AccessTools.DeclaredMethod(typeof(Attack), name, Type.EmptyTypes),
					prefix: Hook(nameof(BeginAttack)), finalizer: Hook(nameof(End)));
			foreach (var type in new[] { typeof(Projectile), typeof(Aoe) })
			{
				harmony.Patch(AccessTools.DeclaredMethod(type, "Setup", new[] { typeof(Character), typeof(Vector3), typeof(float),
					typeof(HitData), typeof(ItemDrop.ItemData), typeof(ItemDrop.ItemData) }), prefix: Hook(nameof(Launch)));
				harmony.Patch(AccessTools.DeclaredMethod(type, "OnHit"), prefix: Hook(nameof(BeginImpact)), finalizer: Hook(nameof(End)));
			}
			foreach (var type in new[] { typeof(WearNTear), typeof(TreeBase), typeof(TreeLog), typeof(MineRock), typeof(MineRock5), typeof(Destructible) })
				harmony.Patch(AccessTools.DeclaredMethod(type, "Damage", new[] { typeof(HitData) }), prefix: Hook(nameof(ObjectHit)));
		}

		private static readonly MethodInfo receiveDamage = AccessTools.DeclaredMethod(typeof(Character), "RPC_Damage",
			new[] { typeof(long), typeof(HitData) });
		private static float nextWarning, nextDispatch, nextReceive, nextSwing;
		private static void DispatchTrace(Character __instance, HitData __0, bool __runOriginal)
		{
			if (!current.Owner || __0 == null || !Matches(__0.GetAttacker()) || Time.unscaledTime < nextDispatch) return;
			nextDispatch = Time.unscaledTime + 5f;
			Plugin.Log.LogInfo($"Mounted contact {__0.m_attacker} -> {__instance.GetZDOID()} {__instance.name}, manual={current.Manual}, dispatched={__runOriginal}, damage={__0.GetTotalDamage():0.##}, localTarget={GameAccess.Data(__instance)?.IsOwner()}");
		}

		private static void ReceiveTrace(Character __instance, HitData __1, bool __runOriginal)
		{
			if (!__runOriginal || __1 == null || Time.unscaledTime < nextReceive || !__1.HaveAttacker() ||
				GameAccess.Data(__1.GetAttacker()) is not ZDO mount || mount.GetLong(ZDOVars.s_user) == 0) return;
			nextReceive = Time.unscaledTime + 5f;
			Plugin.Log.LogInfo($"Mounted receipt {__1.m_attacker} -> {__instance.GetZDOID()} {__instance.name}, localTarget={GameAccess.Data(__instance)?.IsOwner()}, remainingHP={__instance.GetHealth():0.##}");
		}

		private static void Trace(string reason, ZDOID id)
		{
			if (Time.unscaledTime < nextWarning) return;
			nextWarning = Time.unscaledTime + 3f;
			Plugin.Log.LogInfo($"Mounted hit {id}: {reason}");
		}

		private static void CheckOwnership(Humanoid __instance)
		{
			if (!Plugin.Active || __instance.IsPlayer() || !Player.m_localPlayer ||
				GameAccess.Data(__instance) is not ZDO data || data.IsOwner()) return;
			if (data.GetLong(ZDOVars.s_user) == Player.m_localPlayer.GetZDOID().UserID &&
				Player.m_localPlayer.GetDoodadController() is Sadle seat && seat.GetCharacter() == __instance)
				Trace("rider lost simulation ownership before the attack trigger", data.m_uid);
		}

		// Vanilla rejects a hit with an unresolved attacker. Hold only that original RPC,
		// before any damage modifiers run. Never resend, or replay a processed hit.
		private sealed class Pending { internal int Count; }
		private static readonly ConditionalWeakTable<Character, Pending> waiting = new();
		private static bool WaitForMount(Character __instance, long __0, HitData __1, bool __runOriginal)
		{
			if (!__runOriginal || !Plugin.Active || __1 == null || !__1.HaveAttacker() || __1.GetAttacker() ||
				!__instance || !__instance.isActiveAndEnabled || __instance.IsPlayer() || __instance.IsTamed() ||
				!ZNetScene.instance || ZDOMan.instance == null || GameAccess.Data(__instance) is not ZDO victim ||
				!victim.IsOwner() || !BehaviorPatches.IsWildCombatTarget(__instance, victim)) return true;
			var mount = ZDOMan.instance.GetZDO(__1.m_attacker);
			if (mount != null && !GameAccess.IsCompanion(mount)) return true;
			if (__0 == 0 || __0 == ZNet.GetUID()) return true;
			var queue = waiting.GetOrCreateValue(__instance);
			if (queue.Count >= 8) return true;
			__instance.StartCoroutine(ResolveHit(__instance, victim, victim.m_uid, victim.OwnerRevision, __0, __1.Clone(), queue));
			return false;
		}

		private static IEnumerator ResolveHit(Character target, ZDO victim, ZDOID id, ushort revision, long sender, HitData hit, Pending queue)
		{
			float deadline = Time.unscaledTime + .75f;
			queue.Count++;
			try
			{
				do
				{
					yield return null;
					if (!Plugin.Active || !target || !ZNetScene.instance || Time.unscaledTime >= deadline ||
						GameAccess.Data(target) != victim || victim.m_uid != id || victim.OwnerRevision != revision || !victim.IsOwner() ||
						target.IsDead() || target.IsTamed()) break;
					var attacker = hit.GetAttacker();
					if (!attacker || GameAccess.Data(attacker) is not ZDO data) continue;
					if (!PlayerAttackMarks.PendingMountHit(sender, data.GetLong(ZDOVars.s_user), data.GetOwner(),
						victim.IsOwner(), BehaviorPatches.IsWildCombatTarget(target, victim), GameAccess.IsCompanion(data))) continue;
					Trace("attacker loaded, resuming original hit", hit.m_attacker);
					receiveDamage.Invoke(target, new object[] { sender, hit });
					yield break;
				} while (Time.unscaledTime < deadline);
				Trace("unresolved attacker, changed authority or expired hit", hit.m_attacker);
			}
			finally { queue.Count--; }
		}

		private static Strike Capture(Character owner, ItemDrop.ItemData weapon)
		{
			if (!owner || owner.IsPlayer() || GameAccess.Data(owner) is not ZDO data || data.GetLong(ZDOVars.s_user) == 0L)
				return default;
			return new Strike(owner, weapon?.m_shared);
		}

		// Taming dispatches Q with a null target. AI and defensive assists supply a target.
		// Only authorize the attack clone that passed the local rider and staff checks.
		internal static void RecordManual(Humanoid mount, Character target, Attack swing)
		{
			if (swing == null || mount.IsPlayer()) return;
			manual.Remove(swing);
			if (GameAccess.Data(mount) is not ZDO data || !data.IsOwner() ||
				data.GetLong(ZDOVars.s_user) == 0 || !GameAccess.IsCompanion(data)) return;
			// Prioritize the attacker's state during wind-up, including Auto and object strikes.
			if (ZNet.instance && !ZNet.instance.IsServer()) ZDOMan.instance.ForceSendZDO(data.m_uid);
			else if (target && GameAccess.Data(target) is ZDO remote && !remote.IsOwner() && remote.GetOwner() != 0)
				ZDOMan.instance.ForceSendZDO(remote.GetOwner(), data.m_uid);
			if (!ReferenceEquals(target, null) ||
				mount.GetBaseAI() is not MonsterAI ai || (KratyrTamingIntegration.RiderControl?.Invoke(ai) ?? 0) == 0 ||
				!CommandStaff.MountedSelection(mount, false)) return;
			manual.Add(swing, new ManualSwing { Rider = data.GetLong(ZDOVars.s_user) });
		}

		internal static bool ManualHit(Character attacker) => current.Manual && Matches(attacker);

		private static void BeginAttack(Attack __instance, Humanoid ___m_character, ItemDrop.ItemData ___m_weapon, out Strike __state)
		{
			__state = current;
			current = Capture(___m_character, ___m_weapon);
			if (current.Owner && Time.unscaledTime >= nextSwing)
			{
				nextSwing = Time.unscaledTime + 5f;
				Plugin.Log.LogInfo($"Mounted attack trigger {current.Owner.GetZDOID()} {current.Owner.name}, type={__instance.m_attackType}, localMount={GameAccess.Data(current.Owner)?.IsOwner()}");
			}
			if (current.Owner && manual.TryGetValue(__instance, out var swing) &&
				GameAccess.Data(current.Owner) is ZDO data && data.IsOwner() &&
				PlayerAttackMarks.SameRider(swing.Rider, data.GetLong(ZDOVars.s_user), CompanionNetwork.LocalOrdersBlocked))
			{
				current = new Strike(current.Owner, current.Weapon, true);
				__instance.m_hitFriendly = false;
			}
		}

		private static void Launch(Component __instance, Character __0, HitData __3, ItemDrop.ItemData __4)
		{
			shots.Remove(__instance);
			var strike = Matches(__0) ? new Strike(__0, __4?.m_shared, current.Manual) : Capture(__0, __4);
			// Fixed-damage effects have no weapon damage to convert.
			if (strike.Owner) shots.Add(__instance, new Shot { Value = __3 == null ? new Strike(strike.Owner, null, strike.Manual) : strike });
		}

		private static void BeginImpact(Component __instance, out Strike __state)
		{
			__state = current;
			current = shots.TryGetValue(__instance, out var shot) ? shot.Value : default;
		}

		private static void End(Strike __state) => current = __state;
		internal static bool Matches(Character attacker) => !ReferenceEquals(attacker, null) && ReferenceEquals(current.Owner, attacker);

		// Preserve the actual swing's power, level and multi-hit scaling. Only replace
		// the normalized golem weapon profile on a private copy of the object hit.
		internal static HitData.DamageTypes NativeDamage(HitData.DamageTypes hit, HitData.DamageTypes weapon, HitData.DamageTypes native)
		{
			float baseline = weapon.GetTotalDamage();
			if (!(baseline > 0f)) return hit;
			native.Modify(hit.GetTotalDamage() / baseline);
			return native;
		}

		private static void ObjectHit(ref HitData __0)
		{
			if (current.Weapon == null || __0 == null || !originals.TryGetValue(current.Weapon, out var source)
				|| !Matches(__0.GetAttacker())) return;
			__0 = __0.Clone();
			__0.m_damage = NativeDamage(__0.m_damage, current.Weapon.m_damages, source.m_damages);
			__0.m_toolTier = (short)source.m_toolTier;
		}
	}
}
