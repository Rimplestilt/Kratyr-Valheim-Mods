using System;
using System.Text;
using HarmonyLib;

namespace Kratyr.Companions
{
	internal static class CreatureAttackPreview
	{
		private static readonly AccessTools.FieldRef<Attack, Humanoid> AttackActor =
			AccessTools.FieldRefAccess<Attack, Humanoid>("m_character");
		private static readonly Func<Attack, float> ReadLevelFactor = AccessTools.MethodDelegate<Func<Attack, float>>(
			AccessTools.DeclaredMethod(typeof(Attack), "GetLevelDamageFactor", Type.EmptyTypes));
		private static readonly Attack Probe = new Attack();
		private static bool useNativePreview = true;

		internal static string Describe(Character character, ZDO data)
		{
			if (!(character is Humanoid creature)) return "Attack estimate unavailable";
			var (bonus, blend) = TamedProgression.PreviewDamageBonus(character, data);
			float levelFactor = 1f + Math.Max(0, creature.GetLevel() - 1) * 0.5f;
			if (useNativePreview)
			{
				AttackActor(Probe) = creature;
				try { levelFactor = ReadLevelFactor(Probe); }
				catch (Exception ex)
				{
					useNativePreview = false;
					Plugin.Log.LogWarning("Attack preview uses the vanilla level factor: " + ex.Message);
				}
				finally { AttackActor(Probe) = null; }
			}
			float bonusFactor = TamedStatRules.ExtraDamage(1f, levelFactor, blend, bonus);
			var text = new StringBuilder("Attack estimates per hit");
			int count = 0;
			var inventory = creature.GetInventory();
			if (inventory != null)
				foreach (var weapon in inventory.GetAllItems())
				{
					if (!weapon.IsWeapon()) continue;
					if (Append(text, weapon, levelFactor, bonusFactor) && ++count == 8) break;
				}
			if (count == 0 && !Append(text, creature.GetCurrentWeapon(), levelFactor, bonusFactor))
				return "No damaging attack data available";
			return text.ToString();
		}

		private static bool Append(StringBuilder text, ItemDrop.ItemData weapon, float levelFactor, float bonusFactor)
		{
			var attack = weapon?.m_shared?.m_attack;
			if (attack == null || string.IsNullOrEmpty(attack.m_attackAnimation)) return false;
			var damage = weapon.GetDamage();
			float supported = damage.m_damage + damage.m_blunt + damage.m_slash + damage.m_pierce
				+ damage.m_fire + damage.m_frost + damage.m_lightning + damage.m_poison + damage.m_spirit;
			float baseline = (supported + damage.m_nonPlayer) * attack.m_damageMultiplier * levelFactor;
			float extra = supported * attack.m_damageMultiplier * bonusFactor;
			if (baseline <= 0f && extra <= 0f) return false;
			string name = Localization.instance?.Localize(weapon.m_shared.m_name) ?? weapon.m_shared.m_name;
			if (string.IsNullOrEmpty(name) || name[0] == '$') name = weapon.m_dropPrefab ? weapon.m_dropPrefab.name : "Attack";
			text.Append('\n').Append(name).Append("  ").Append(StatPreviewText.Amount(baseline + extra));
			if (extra != 0f) text.Append(" (").Append(StatPreviewText.Amount(baseline)).Append(extra > 0f ? " base + " : " base − ")
				.Append(StatPreviewText.Amount(Math.Abs(extra))).Append(" Kratyr)");
			return true;
		}
	}
}
