using System;
using System.Collections.Generic;
using System.Linq.Expressions;
using System.Reflection;
using BepInEx.Bootstrap;

namespace Kratyr.Companions
{
	internal static class OriginRuntime
	{
		internal static readonly int MoodKey="KratyrCompanions.MagicalMoodV1".GetStableHashCode();
		internal static OriginSources Installed { get; private set; }
		internal static bool Enabled => TamedProgression.ShadowEnabled && CompanionNetwork.LoyaltyRules is { Enabled:true, OriginProfiles:true };
		internal static OriginSources Sources(bool modifiers) => OriginSources.Magic|OriginSources.Wizardry|
			(modifiers ? OriginSources.Stars|OriginSources.Elites : 0);
		internal static OriginSources EffectiveSources => Installed & (CompanionNetwork.LoyaltyRules?.Sources ?? 0);
		private static Func<Character,Dictionary<string,int>> stars;
		private static Func<Character,int> elites;
		private const BindingFlags Static=BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
		internal static bool Supported(string guid,string version) => (guid,version) switch
		{
			("MidnightsFX.StarLevelSystem","1.37.1") or (CreaturePageModifiers.EliteGuid,"3.36.2") or
			("blacks7ar.MagicPlugin","2.2.2") or ("Therzie.Wizardry","1.2.3") => true, _=>false
		};
		internal static void Probe()
		{
			foreach (var pair in Chainloader.PluginInfos)
			{
				var plugin=pair.Value;
				if (!Supported(pair.Key,plugin.Metadata.Version.ToString()) || !plugin.Instance) continue;
				try
				{
					var assembly=plugin.Instance.GetType().Assembly;
					switch (pair.Key)
					{
						case "MidnightsFX.StarLevelSystem":
							stars=BindStars(assembly);
							if (stars!=null) Installed|=OriginSources.Stars;
							break;
						case CreaturePageModifiers.EliteGuid:
							elites=BindElites(assembly);
							if (elites!=null) Installed|=OriginSources.Elites;
							break;
						case "blacks7ar.MagicPlugin": Installed|=OriginSources.Magic; break;
						case "Therzie.Wizardry": Installed|=OriginSources.Wizardry; break;
					}
				}
				catch(Exception ex) { Plugin.Log.LogWarning("Temperament origin adapter unavailable for "+pair.Key+": "+ex.Message); }
			}
		}

		// Bind the same receiver the provider's public API invokes. Its public wrapper uses reflection on every call.
		internal static Func<Character,Dictionary<string,int>> BindStars(Assembly assembly)
		{
			var get=assembly?.GetType("StarLevelSystem.modules.APIReciever")?.GetMethod("GetAllModifiersForCreature",Static,null,new[]{typeof(Character)},null);
			return get?.ReturnType==typeof(Dictionary<string,int>) ? (Func<Character,Dictionary<string,int>>)get.CreateDelegate(typeof(Func<Character,Dictionary<string,int>>)) : null;
		}

		// Has() excludes decoys and phantom copies, and the live controller respects the provider's tame policy.
		internal static Func<Character,int> BindElites(Assembly assembly)
		{
			var lookup=assembly?.GetType("EliteCreaturesReborn.Runtime.ReadyElites")?.GetMethod("Of",Static,null,new[]{typeof(Character)},null);
			var traits=lookup?.ReturnType.GetProperty("Traits");
			var mutation=assembly?.GetType("EliteCreaturesReborn.Traits.Mutation");
			if(traits==null || mutation?.IsEnum!=true) return null;
			var has=traits.PropertyType.GetMethod("Has",new[]{mutation});
			if(has?.ReturnType!=typeof(bool)) return null;
			var creature=Expression.Parameter(typeof(Character),"creature");
			var controller=Expression.Variable(lookup.ReturnType,"controller");
			var set=Expression.Variable(traits.PropertyType,"traits");
			Expression Flag(string name, ModifierAffinity flag) => Expression.Condition(
				Expression.Call(set,has,Expression.Constant(Enum.Parse(mutation,name),mutation)),Expression.Constant((int)flag),Expression.Constant(0));
			var flags=Expression.Or(Flag("Frostbound",ModifierAffinity.Frost),Expression.Or(Flag("Flamebound",ModifierAffinity.Fire),Flag("Warding",ModifierAffinity.Ward)));
			var body=Expression.Block(new[]{controller,set},Expression.Assign(controller,Expression.Call(lookup,creature)),
				Expression.Condition(Expression.ReferenceEqual(controller,Expression.Constant(null,controller.Type)),Expression.Constant(0),
				Expression.Block(Expression.Assign(set,Expression.Property(controller,traits)),
				Expression.Condition(Expression.ReferenceEqual(set,Expression.Constant(null,set.Type)),Expression.Constant(0),flags))));
			return Expression.Lambda<Func<Character,int>>(body,creature).Compile();
		}

		internal static ModifierAffinity Affinities(Character creature, OriginSources sources)
		{
			ModifierAffinity result=0;
			if ((sources & OriginSources.Stars)!=0 && stars!=null)
			{
				try
				{
					var keys=stars(creature);
					if(keys!=null)
					{
						if(keys.ContainsKey("Frost")) result|=ModifierAffinity.Frost;
						if(keys.ContainsKey("Fire")) result|=ModifierAffinity.Fire;
						if(keys.ContainsKey("Shielded")) result|=ModifierAffinity.Ward;
					}
				}
				catch(Exception ex) { stars=null; Installed&=~OriginSources.Stars; Plugin.Log.LogWarning("Star emotional affinities disabled: "+ex.Message); }
			}
			if ((sources & OriginSources.Elites)!=0 && elites!=null)
			{
				try { result|=(ModifierAffinity)elites(creature); }
				catch(Exception ex) { elites=null; Installed&=~OriginSources.Elites; Plugin.Log.LogWarning("Elite emotional affinities disabled: "+ex.Message); }
			}
			return result;
		}

		internal static bool Admitted(ZDO data) => data!=null && data.GetLong(CompanionState.SummonKey)==1 && GameAccess.SummonerId(data)!=0 &&
			GameAccess.Tamed(data) && !data.GetBool(ZDOVars.s_dead) &&
			CompanionNetwork.TracksSummons && !Loyalty.BondBroken(data) && !SummonActions.IsRetiring(data.m_uid) &&
			data.GetLong(CompanionState.AwaitingSlotKey)==0 && data.GetLong(CompanionState.LostKey)==0 && !CompanionFading.Blocking(data);
		internal static CompanionNature Nature(ZDO data,TemperamentRecord record,string prefab)
			=> OriginRules.Nature(Construct.IsPrefab(data),(record.Capabilities & TemperamentCapabilities.Summoned)!=0,record.Profile,prefab,EffectiveSources);
		// Remote lifetime snapshots are scoped to viewers. They must never influence an owner's simulation.
		internal static MoodView WithTiming(ZDO data,MoodView mood)
		{
			if (!Enabled || data==null || mood.General is Wellbeing.Unknown or Wellbeing.Distressed or Wellbeing.Unhappy
				|| mood.Primary is SpecificMood.Unbound or SpecificMood.Disrupted or SpecificMood.Unstable || !Admitted(data)) return mood;
			var timing=SummonLifetime.View(data.m_uid);
			if (!timing.Managed) return mood;
			var label=timing.IsLow ? SpecificMood.Unstable :
				timing.Anchored && mood.Primary is not (SpecificMood.Overcharged or SpecificMood.Resonant) ? SpecificMood.Harmonized : mood.Primary;
			return label==mood.Primary ? mood : new MoodView(mood.General,label,mood.ChangedAt,mood.Secondary==label ? SpecificMood.Unknown : mood.Secondary);
		}
		internal static SpecificMood Published(ZDO data)
		{
			if(!Enabled || data==null || Construct.IsPrefab(data) || data.GetBool(ZDOVars.s_dead) || CompanionFading.Blocking(data)
				|| data.GetLong(CompanionState.LostKey)!=0 || data.GetLong(CompanionState.AwaitingSlotKey)!=0) return SpecificMood.Unknown;
			if(Loyalty.RogueSummon(data)) return SpecificMood.Unbound;
			if(data.GetLong(CompanionState.SummonKey)==1 && !Admitted(data)) return SpecificMood.Unknown;
			if(!GameAccess.Tamed(data)) return SpecificMood.Unknown;
			int raw=data.GetInt(MoodKey);
			return raw>=(int)SpecificMood.Attuned && raw<=(int)SpecificMood.Overcharged && raw!=(int)SpecificMood.Unbound ? (SpecificMood)raw : SpecificMood.Unknown;
		}
	}
}
