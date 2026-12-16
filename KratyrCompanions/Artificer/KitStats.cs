using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Item = ItemDrop.ItemData;

namespace Kratyr.Companions
{
	// Intrinsic kit effects at current condition, before owner, training and operating mode.
	internal sealed class KitStats
	{
		private readonly Dictionary<string,(float Value,bool Factor,bool Lower)> values = new();
		private readonly List<string> effects = new();

		internal static string Compare(Item original, Item preview)
		{
			var before = new KitStats(original);
			var after = new KitStats(preview);
			var lines = new List<string>();
			foreach (var name in after.values.Keys.Union(before.values.Keys))
			{
				var old = before.values[name];
				var next = after.values[name];
				if (!next.Factor && Mathf.Abs(next.Value) < .000001f && Mathf.Abs(old.Value) < .000001f) continue;
				if (DamageSections.Typed(name) && Mathf.Abs(next.Value) > .000001f) continue;
				lines.Add(GolemStatText.Comparison(name,next.Value,old.Value,next.Factor,next.Lower || old.Lower));
			}
			string sections = DamageSections.Format(after.values.ToDictionary(p=>p.Key,p=>p.Value.Value),
				(key,value) => GolemStatText.Comparison(key,value,before.values[key].Value,false));
			if (sections.Length>0) lines.Add(sections.TrimStart());
			ConstructAssembly.TryKit(original,out var source);
			ConstructAssembly.TryKit(preview,out var fitted);
			string Base(string name, float value, float originalValue)
			{
				float change = value-originalValue;
				return $"{value:0.#} {name}" + (Mathf.Abs(change)<.05f ? "" : $" <color=#FFD45A>({change:+0.#;-0.#;0})</color>");
			}
			string result = fitted.Chassis.Name + " · " + Base("base HP",fitted.Chassis.Health,source.Chassis.Health) + " · "
				+ Base("base damage",fitted.Chassis.Damage,source.Chassis.Damage) + "\n" + string.Join(" · ",lines);
			foreach (string text in after.effects)
			{
				bool added = !before.effects.Remove(text);
				result += "\n" + text + (added ? " <color=#FFD45A>(added)</color>" : "");
			}
			foreach (string text in before.effects) result += "\n<color=#FFD45A>(Removed " + text + ")</color>";
			return result;
		}

		private KitStats(Item kit)
		{
			ConstructAssembly.TryKit(kit,out var m);
			var condition = ConstructAssembly.KitCondition(kit);
			var missing = ConstructAssembly.KitMissing(kit);
			FormBuild build = default;
			var augments = new Dictionary<string,float>();
			var modules = new Dictionary<ModuleKind,float>();
			foreach (var part in ConstructAssembly.Parts)
			{
				if ((missing & (1 << (int)part)) != 0) condition[(int)part] = 0;
				if (condition[(int)part] <= 0 || !GolemAugments.Decode(GolemAugments.Read(kit,GolemAugments.KeyFor(part)),out var rolls)) continue;
				foreach (var roll in rolls)
				{
					if (roll.Def.ChangesSize)
					{
						if (part == ConstructPart.Chassis)
						{
							build = roll.Build;
							effects.Add(roll.Text);
						}
						continue;
					}
					augments.TryGetValue(roll.Def.Id,out float value);
					augments[roll.Def.Id] = value + (float)roll.Def.Values[roll.Tier-1] / 100f;
					effects.Add(roll.Text);
				}
			}
			foreach (int slot in ConstructModules.Occupied(kit))
			{
				if (!ConstructModules.Unpack(kit,out var item,slot) || ConstructAssembly.PartCondition(item) <= 0) continue;
				var kind = ConstructModules.ItemKind(item);
				if (kind is ModuleKind.Armor or ModuleKind.Speed or ModuleKind.Attack)
				{
					modules.TryGetValue(kind,out float bonus);
					modules[kind] = bonus + .1f;
					effects.Add(ConstructModules.Name(kind) + " · " + ConstructModules.Effect(kind));
					continue;
				}
				if (!ModuleDefinition.All.TryGetValue(kind,out var def)) continue;
				int tier = ConstructModules.Tier(item);
				bool gilded = ConstructModules.IsGilded(item);
				modules.TryGetValue(kind,out float value);
				modules[kind] = value + def.Value(tier,gilded)/100f;
				effects.Add(ConstructModules.Name(kind) + " · " + def.Effect(tier,gilded));
			}
			float A(string id) => augments.TryGetValue(id,out float v) ? v : 0;
			float Mod(ModuleKind kind) => modules.TryGetValue(kind,out float v) ? v : 0;
			bool form = condition.x > 0, joints = condition.z > 0;
			float Core(CoreStat stat) => condition.y > 0 ? m.Core(stat) : 0;
			float Joint(JointStat stat) => joints ? m.Joint(stat) : 0;
			void Factor(string name,float value,bool lower=false) => values[name] = (value,true,lower);
			void Percent(string name,float value,bool lower=false) => values[name] = (value,false,lower);

			Factor("HP",m.ActiveHealthFactor(form,joints) - .5f*Mod(ModuleKind.Attack) + build.Health + A("reinforced") + Mod(ModuleKind.Vitality));
			Factor("damage",Mathf.Max(0,m.ActiveDamageFactor(form) + Mod(ModuleKind.Attack) - .5f*Mod(ModuleKind.Speed)
				+ Mathf.Lerp(-.25f,0,condition.y/100f) + A("empowered")));
			Factor("movement",Mathf.Clamp(m.ActiveSpeedFactor(form,joints) + ConstructConditionRules.Movement(condition.x,condition.z)-1f
				+ Mod(ModuleKind.Speed) - .5f*Mod(ModuleKind.Armor) + build.Speed + A("swift") + Mod(ModuleKind.Mobility),.05f,8f));
			Factor("attack speed",Mathf.Clamp(m.ActiveAttackSpeedFactor(joints) + Mathf.Lerp(-.15f,0,condition.z/100f)
				+ A("rapid") + Mod(ModuleKind.Haste),.1f,4f));
			Factor("mass",m.ActiveWeightFactor(form),true);
			Percent("armor",Core(CoreStat.Armor)+Mod(ModuleKind.Armor)+A("hardened"));
			Percent("damage reduction",Mathf.Clamp(m.PlatingArmor*condition.x/100f+(joints?m.JointArmor:0)+Core(CoreStat.Reduction),0,.95f));
			Percent("critical chance",Mathf.Min(.95f,.05f+A("precise")+Core(CoreStat.CritChance)+Mod(ModuleKind.Precision)));
			Factor("critical damage",Mathf.Min(10,(float)AugmentBalance.CritMultiplier+A("lethal")+Core(CoreStat.CritDamage)+Joint(JointStat.Crit)));
			Percent("dodge",Mathf.Min((float)AugmentBalance.DodgeCap,A("evasive")+Core(CoreStat.Dodge)+Joint(JointStat.Dodge)));
			Percent("physical damage",A("powerful")+Joint(JointStat.Physical));
			Percent("outgoing stagger",Joint(JointStat.Stagger)+Mod(ModuleKind.Impact));
			Percent("stagger resistance",Mathf.Min(.95f,Core(CoreStat.StaggerRes)+Joint(JointStat.StaggerResist)));
			Percent("knockback resistance",Mathf.Min(.95f,A("anchored")+Core(CoreStat.KnockRes)+Joint(JointStat.Knockback)));
			Percent("swim speed",Joint(JointStat.Swim)+A("tidewalker"));
			Percent("bonus fire damage",Core(CoreStat.Fire)+A("burning"));
			Percent("bonus frost damage",Core(CoreStat.Frost)+A("frozen"));
			Percent("bonus poison damage",Core(CoreStat.Poison)+A("venomous"));
			Percent("bonus lightning damage",Core(CoreStat.Lightning)+A("galvanic"));
			Percent("bonus spirit damage",Core(CoreStat.Spirit)+Joint(JointStat.Spirit)+A("spiritual"));
			var frame = form ? m.Frame : default;
			Factor("Form durability",m.FormDurability);
			Resist("slash",frame.Slash);
			void Resist(string name,float value) => Percent(name+" resistance",Mathf.Min((float)AugmentBalance.ResistCap,value));
			Resist("fire",frame.Fire+Core(CoreStat.FireRes)+Joint(JointStat.Fire)+A("fireward"));
			Resist("pierce",frame.Pierce+Core(CoreStat.PierceRes)+Joint(JointStat.Pierce));
			Resist("blunt",frame.Blunt+Core(CoreStat.BluntRes));
			Resist("lightning",frame.Lightning+A("stormward"));
			Resist("frost",frame.Frost+Core(CoreStat.FrostRes)+A("frostward"));
			Resist("poison",Core(CoreStat.PoisonRes)+A("venomward"));
			Resist("spirit",frame.Spirit+Core(CoreStat.SpiritRes)+A("spiritward"));
			Percent("life steal",Mathf.Min(.5f,A("vampiric")+Core(CoreStat.Steal)));
			Percent("out-of-combat HP/min",Mod(ModuleKind.Recovery)+Core(CoreStat.Regen));
			Percent("maximum Joint durability",Joint(JointStat.Durability));
			Percent("maximum Core durability",condition.y > 0 ? m.CoreDurability-1 : 0);
			foreach (var stat in new[]{CoreStat.Power,CoreStat.Duration,CoreStat.Range,CoreStat.Direct,CoreStat.Cooldown,CoreStat.AbilityWear})
				Percent(CoreFabrication.Labels[(int)stat],Core(stat),stat is CoreStat.Cooldown or CoreStat.AbilityWear);
			foreach (var part in ConstructAssembly.Parts)
				Factor(ConstructAssembly.Label(part)+" material wear",m.ComponentWear(part),true);
		}
	}
}
