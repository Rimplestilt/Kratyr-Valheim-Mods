using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	// A new snapshot is built only on the existing inspection refresh tick.
	internal sealed class BookSection
	{
		internal readonly List<(string Label,string Value)> Rows = new();
		internal readonly List<string> Notes = new();
		internal readonly List<BookSection> Children = new();
		internal readonly string Title;
		internal bool Any => Rows.Count + Notes.Count + Children.Count > 0;
		internal BookSection(string title) => Title = title;
		internal void Include(BookSection section) { if (section.Any) Children.Add(section); }
		internal void Add(string key,string value) => Rows.Add((key,value));
		internal static string Tint(string value,float impact) =>
			"<color=#" + (impact > .000001f ? "97E3A0" : impact < -.000001f ? "FF9382" : "C0C4C7") + ">" + value + "</color>";
		internal static string Signed(float n) => n.ToString("+0.###;-0.###;0");
		internal static string Percent(float value) => Signed(value*100f)+"%";
		internal void Rate(string label,float n,bool inverse=false) => Add(label,Tint(Percent(n),inverse ? -n : n));
		internal void Factor(string label,float n,bool inverse=false,bool neutral=false)
			=> Add(label,Tint(n.ToString("0.00#")+"×",neutral ? 0 : inverse ? 1-n : n-1));
		internal void Bonus(string source,StatBonus b)
		{
			if (b.Health!=0) Rate(source+" HP",b.Health);
			if (b.Damage!=0) Rate(source+" attack",b.Damage);
			if (b.Movement!=0) Rate(source+" movement",b.Movement);
			if (b.AttackSpeed!=0) Rate(source+" attack speed",b.AttackSpeed);
		}
	}

	internal sealed class CreatureBookStats
	{
		internal readonly BookSection Summary = new("Health"), Health = new("Health Details"), Damage = new("Damage Details"),
			Final = new("Final Combined Stats"), Full = new("Full Stat Breakdown"), Bonuses = new("Companion Bonuses"),
			Handler = new("Handler Bonuses"), Training = new("Training and Bond Details"), Parts = new("Component Breakdown");
		internal readonly List<(string Name,string Base,string Added,string Final)> Attacks = new();
		internal readonly GUIContent[] Defense = new GUIContent[8], Outgoing = new GUIContent[8];
		internal static readonly string[] Types = { "Blunt","Slash","Pierce","Spirit","Fire","Ice","Poison","Electric" };
		private static bool modifierWarning;
		internal bool HasOutgoing;
		internal (float Bonus,float Blend)? Progression;
		internal float CombatFactor = 1f;
		internal readonly float Fraction;
		internal readonly string HealthText;

		internal static float OutgoingFactor(ZDO data, BookSection bonuses=null)
		{
			float commanded = 1f+.05f*Warden.Commanded(data);
			float hunt = 1f+.05f*Beastmaster.Benefits(data,Subclass.Huntmaster);
			float conjurer = GameAccess.IsPlayerSummon(data) ? SubclassProgress.Factor(Specializations.PlayerRecord(GameAccess.SummonerId(data)),Subclass.Conjurer,.05f) : 1f;
			float dealt = LeadershipAbilities.DamageFactor(data,null);
			if (commanded!=1) bonuses?.Factor("Commander attack",commanded);
			if (hunt!=1) bonuses?.Factor("Huntmaster attack",hunt);
			if (conjurer!=1) bonuses?.Factor("Conjurer attack",conjurer);
			if (dealt!=1) bonuses?.Factor("Order · outgoing",dealt);
			return dealt*commanded*hunt*conjurer;
		}

		internal CreatureBookStats(Character body,ZDO data,Construct golem,bool wild,long viewer)
		{
			float hp = body.GetHealth(), max = body.GetMaxHealth();
			Fraction = max > 0 ? Mathf.Clamp01(hp/max) : 0;
			HealthText = $"{hp:0.##} / {max:0.##} HP";
			float baseline = golem ? golem.Shape.Health : wild ? max : TamedProgression.NativeMaximum(body);
			Summary.Add(golem ? "Form base HP" : "Pre-Kratyr HP",baseline.ToString("0.##"));
			Summary.Add("Kratyr HP", BookSection.Tint(BookSection.Signed(max-baseline),max-baseline));
			if (golem) ConstructPage.ReadStats(golem,this);
			else if (!wild) TamedProgression.ReadStats(body,data,viewer,this);
			else
			{
				var prefab = data == null ? null : GameAccess.Prefab(data);
				var reference = prefab ? prefab.GetComponent<Character>() : null;
				Health.Add("Prefab HP",reference ? reference.m_health.ToString("0.##") : "N/A");
			}
			Health.Add("Final maximum HP",max.ToString("0.##"));
			if (!wild)
			{
				Specializations.ReadHandling(data,Handler);
				float protection = SummonAuras.Bond(data).y;
				CombatFactor = OutgoingFactor(data, Bonuses);
				if (CombatFactor!=1) Damage.Factor("Orders and subclass",CombatFactor);
				if (protection>0) Bonuses.Rate("Soulbond reduction",protection);
				float order = LeadershipAbilities.DamageFactor(null,data);
				if (order!=1) Bonuses.Factor("Order · incoming",order,true);
			}
			CreatureAttackPreview.Read(body,data,this,golem,wild);
			if (Attacks.Count>0) Damage.Notes.Add("Estimates per hit before target defenses, critical hits and target-specific effects.");
			ReadTypes(body,golem,wild ? 0 : SummonAuras.Bond(data).x);
		}

		internal static float[] Channels(HitData.DamageTypes d) => new[] { d.m_blunt,d.m_slash,d.m_pierce,d.m_spirit,d.m_fire,d.m_frost,d.m_poison,d.m_lightning };
		private void ReadTypes(Character body,Construct g,float soul)
		{
			// Probe a local unit hit through Valheim's resistance table. No Damage RPC, armor or random rolls.
			float[] native = null;
			try
			{
				if (body.GetSEMan() != null)
				{
					var hit = new HitData { m_damage = new HitData.DamageTypes {
						m_blunt=1,m_slash=1,m_pierce=1,m_spirit=1,m_fire=1,m_frost=1,m_poison=1,m_lightning=1 } };
					var mods=body.GetDamageModifiers(null);
					hit.ApplyResistance(mods,out _);
					native = Channels(hit.m_damage);
					var kinds=new[] { mods.m_blunt,mods.m_slash,mods.m_pierce,mods.m_spirit,mods.m_fire,mods.m_frost,mods.m_poison,mods.m_lightning };
					for (int i=0;i<kinds.Length;i++)
						if (kinds[i]==HitData.DamageModifier.Ignore || !Enum.IsDefined(typeof(HitData.DamageModifier),kinds[i])) native[i]=float.NaN;
				}
			}
			catch (Exception ex)
			{
				native=null;
				if (!modifierWarning) Plugin.Log.LogWarning("Creature Book could not read damage modifiers. " + ex.Message);
				modifierWarning=true;
			}
			var resist = g ? new[] {g.BluntResistance,g.SlashResistance,g.PierceResistance,g.SpiritResistance,
				g.FireResistance,g.FrostResistance,g.PoisonResistance,g.LightningResistance} : new float[8];
			float physical = g ? g.ExtraPhysical : 0;
			var bonus = g ? new[] {physical,physical,physical,g.ExtraSpirit,g.ExtraFire,g.ExtraFrost,g.ExtraPoison,g.ExtraLightning}
				: new[] {0f,0,0,soul,0,0,0,0};
			for (int i=0;i<Types.Length;i++)
			{
				float n = native == null ? float.NaN : 1-native[i]*(1-resist[i]);
				string hint = float.IsNaN(n) ? "Native resistance unavailable" : "Native and active effects  "+BookSection.Percent(1-native[i])
					+ (g ? "\nGolem resistance  "+BookSection.Percent(resist[i]) : "");
				Defense[i] = new GUIContent(float.IsNaN(n) ? BookSection.Tint("N/A",0) : BookSection.Tint(BookSection.Percent(n),n),hint);
				HasOutgoing |= bonus[i]!=0;
				Outgoing[i] = new GUIContent(BookSection.Tint(BookSection.Percent(bonus[i]),bonus[i]),
					!g ? "Soulbond against wild enemies" : i<3 ? "Added to this physical channel’s multiplier" : "Added as a share of the original hit");
			}
		}
	}
}
