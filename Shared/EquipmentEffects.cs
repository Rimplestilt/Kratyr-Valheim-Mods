using System;
using System.Collections.Generic;
using HarmonyLib;

namespace Kratyr
{
	internal static class EquipmentEffects
	{
		private static readonly AccessTools.FieldRef<Humanoid, HashSet<StatusEffect>> tracked =
			AccessTools.FieldRefAccess<Humanoid, HashSet<StatusEffect>>("m_equipmentStatusEffects");
		private static readonly Action<Humanoid> update =
			AccessTools.MethodDelegate<Action<Humanoid>>(AccessTools.DeclaredMethod(typeof(Humanoid), "UpdateEquipmentStatusEffects"));
		private static readonly Action<Player> resetLoot = FindLootReset();

		private static Action<Player> FindLootReset()
		{
			if (!BepInEx.Bootstrap.Chainloader.PluginInfos.TryGetValue("randyknapp.mods.epicloot", out var loot) || !loot.Instance) return null;
			var type = loot.Instance.GetType().Assembly.GetType("EpicLoot.EquipmentEffectCache");
			var method = type == null ? null : AccessTools.DeclaredMethod(type, "Reset", new[] { typeof(Player) });
			return method?.IsStatic == true && method.ReturnType == typeof(void) ? (Action<Player>)Delegate.CreateDelegate(typeof(Action<Player>), method) : null;
		}

		internal static void Refresh(Player player)
		{
			if (!player || player != Player.m_localPlayer || player.IsDead() || player.GetSEMan() is not SEMan effects) return;
			resetLoot?.Invoke(player);
			// Downing clears SEMan. Vanilla otherwise skips reapplying effects still in its equipped set.
			tracked(player)?.RemoveWhere(effect => !effect || !effects.HaveStatusEffect(effect.NameHash()));
			update(player);
		}
	}
}
