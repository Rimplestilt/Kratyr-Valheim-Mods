using System;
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

		internal static float Mounted(Humanoid creature,ZDO data,ItemDrop.ItemData weapon,Attack attack)
		{
			var golem = Construct.Valid(data) ? Construct.Find(data.m_uid) : null;
			var (level,bonus,ranged) = Factors(creature,data,null,golem,false);
			return Estimate(weapon,attack,level,bonus,ranged,golem,out _,out _,out float baseline,out float extra)
				? (baseline+extra)*CreatureBookStats.OutgoingFactor(data) : 0f;
		}

		private static (float,float,float) Factors(Humanoid creature,ZDO data,CreatureBookStats book,Construct golem,bool wild)
		{
			var (bonus, blend) = wild || golem ? (0f,0f) : book?.Progression ?? TamedProgression.PreviewDamageBonus(creature, data);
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
			float rangedFactor = wild || golem || !ProgressionPatches.LevelDamageActive ? bonusFactor :
				TamedStatRules.ExtraDamage(1f,levelFactor,blend,bonus - CreatureTraining.StatBonuses(data).Attributes.Damage + CreatureTraining.Precision(data));
			return (levelFactor,bonusFactor,rangedFactor);
		}

		internal static void Read(Character character, ZDO data, CreatureBookStats book, Construct golem, bool wild)
		{
			if (!(character is Humanoid creature)) return;
			var (levelFactor,bonusFactor,rangedFactor) = Factors(creature,data,book,golem,wild);
			book.Damage.Factor("Level scaling" ,levelFactor);
			if (!useNativePreview) book.Damage.Notes.Add("Level scaling uses a vanilla estimate.");
			var inventory = creature.GetInventory();
			if (inventory != null)
				foreach (var weapon in inventory.GetAllItems())
					if (weapon?.m_shared != null && weapon.IsWeapon()) Append(book, weapon, levelFactor, bonusFactor, rangedFactor, golem);
			if (book.Attacks.Count == 0) Append(book, creature.GetCurrentWeapon(), levelFactor, bonusFactor, rangedFactor, golem);
		}

		private static bool Estimate(ItemDrop.ItemData weapon, Attack attack, float levelFactor, float bonusFactor,
			float rangedFactor, Construct golem, out HitData.DamageTypes damage, out float raw, out float baseline, out float extra)
		{
			damage=default;
			raw=baseline=extra=0;
			if (attack == null || string.IsNullOrEmpty(attack.m_attackAnimation)) return false;
			bool ranged = CreatureTraining.Projectile(attack);
			if (ranged) bonusFactor = rangedFactor;
			damage = weapon.GetDamage();
			if (golem && golem.Shape.Troll) damage.m_chop = damage.m_pickaxe = 0f;
			float supported = damage.m_damage + damage.m_blunt + damage.m_slash + damage.m_pierce
				+ damage.m_fire + damage.m_frost + damage.m_lightning + damage.m_poison + damage.m_spirit;
			raw = (supported + damage.m_nonPlayer) * attack.m_damageMultiplier;
			baseline = raw * levelFactor;
			extra = supported * attack.m_damageMultiplier * bonusFactor;
			if (baseline <= 0f && extra <= 0f) return false;
			if (golem)
			{
				var probe = new HitData { m_ranged = ranged, m_damage = damage };
				probe.m_damage.Modify(attack.m_damageMultiplier * levelFactor);
				float before = probe.GetTotalDamage();
				if (before <= 0 || !golem.ApplyBaseAttack(probe)) return false;
				extra = probe.GetTotalDamage() - before;
				damage = probe.m_damage;
			}
			else
			{
				float level = Math.Max(0f,levelFactor+bonusFactor);
				float nonPlayer = damage.m_nonPlayer * attack.m_damageMultiplier * levelFactor;
				damage.Modify(attack.m_damageMultiplier * level);
				damage.m_nonPlayer = nonPlayer;
				extra = supported*attack.m_damageMultiplier*(level-levelFactor);
			}
			return true;
		}

		private static void Append(CreatureBookStats book, ItemDrop.ItemData weapon, float levelFactor, float bonusFactor, float rangedFactor, Construct golem)
		{
			var attack = weapon?.m_shared?.m_attack;
			if (!Estimate(weapon,attack,levelFactor,bonusFactor,rangedFactor,golem,out var damage,out float raw,out float baseline,out float extra)) return;
			string name = Localization.instance?.Localize(weapon.m_shared.m_name) ?? weapon.m_shared.m_name;
			if (string.IsNullOrEmpty(name) || name[0] == '$') name = weapon.m_dropPrefab ? weapon.m_dropPrefab.name : "Attack";
			var group = new BookSection(name);
			group.Add("Before level scaling",StatPreviewText.Amount(raw));
			group.Add("Pre-Kratyr",StatPreviewText.Amount(baseline));
			damage.Modify(book.CombatFactor);
			extra = (baseline+extra)*book.CombatFactor-baseline;
			var channels = CreatureBookStats.Channels(damage);
			for (int i=0;i<channels.Length;i++)
				if (channels[i]!=0) group.Add(CreatureBookStats.Types[i], StatPreviewText.Amount(channels[i]));
			if (damage.m_damage!=0) group.Add("Untyped",StatPreviewText.Amount(damage.m_damage));
			if (damage.m_nonPlayer!=0) group.Add("Non-player",StatPreviewText.Amount(damage.m_nonPlayer));
			string added = BookSection.Tint(BookSection.Signed(extra),extra);
			string total = StatPreviewText.Amount(baseline+extra);
			group.Add("Kratyr",added);
			group.Add("Per hit",total);
			book.Attacks.Add((name,StatPreviewText.Amount(baseline),added,total));
			book.Damage.Include(group);
		}
	}
}
