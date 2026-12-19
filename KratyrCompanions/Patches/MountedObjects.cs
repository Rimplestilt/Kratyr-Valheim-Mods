using System;
using System.Runtime.CompilerServices;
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
		private sealed class Shot { internal Strike Value; }
		private readonly struct Strike
		{
			internal readonly Character Owner;
			internal readonly Shared Weapon;
			internal Strike(Character owner, Shared weapon) => (Owner, Weapon) = (owner, weapon);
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
			foreach (string name in new[] { "DoMeleeAttack", "DoAreaAttack" })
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

		private static Strike Capture(Character owner, ItemDrop.ItemData weapon)
		{
			if (!owner || owner.IsPlayer() || GameAccess.Data(owner) is not ZDO data || data.GetLong(ZDOVars.s_user) == 0L)
				return default;
			return new Strike(owner, weapon?.m_shared);
		}

		private static void BeginAttack(Humanoid ___m_character, ItemDrop.ItemData ___m_weapon, out Strike __state)
		{
			__state = current;
			current = Capture(___m_character, ___m_weapon);
		}

		private static void Launch(Component __instance, Character __0, HitData __3, ItemDrop.ItemData __4)
		{
			shots.Remove(__instance);
			var strike = Matches(__0) ? new Strike(__0, __4?.m_shared) : Capture(__0, __4);
			// Fixed-damage effects have no weapon damage to convert.
			if (strike.Owner) shots.Add(__instance, new Shot { Value = __3 == null ? new Strike(strike.Owner, null) : strike });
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
