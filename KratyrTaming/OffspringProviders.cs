using System;
using System.Linq;
using System.Collections.Generic;
using BepInEx.Bootstrap;

namespace Kratyr.Taming
{
	internal static class OffspringProviders
	{
		private static Func<ZDO,ZDO,string> capture;
		private static Func<ZDO,bool> breedingPaused,allowed;
		internal static Func<ZDO,float> Trainer,PregnancyRate;
		internal static Func<ZDO,string> BiologyClass;
		internal static bool CanBreed(ZDO d) => allowed?.Invoke(d)!=false;
		internal static bool BreedingPaused(ZDO beast) => breedingPaused?.Invoke(beast) == true;
		private static Func<Character,Character,int> level;
		private static Action<ZDO,ZDO,string,bool> prepare;
		private static Func<Character,int,bool> setLevel;
		private static Func<Character, Dictionary<string,int>> getModifiers;
		private static Func<Character,string,int,bool,bool> addModifier;
		private const string Modifiers = "KT.GrowthModifiers.v1";
		private const string Desired = "KT.OffspringLevel.v1", Observed = "KT.Observed.v1";

		internal static void Install()
		{
			if (Chainloader.PluginInfos.TryGetValue("com.kratyr.companions", out var kc))
			{
				var bridge = kc.Instance.GetType().Assembly.GetType("Kratyr.Companions.KratyrTamingIntegration");
				Bind<Action<Type>>(bridge, "SetPassiveAnimalType")?.Invoke(typeof(PassiveBrain));
				capture = Bind<Func<ZDO,ZDO,string>>(bridge, "CaptureParentTraits");
				breedingPaused = Bind<Func<ZDO,bool>>(bridge, "BreedingPaused");
				allowed=Bind<Func<ZDO,bool>>(bridge,"CanStartBreeding");
				Trainer=Bind<Func<ZDO,float>>(bridge,"TamingTrainer");
				PregnancyRate=Bind<Func<ZDO,float>>(bridge,"PregnancyRate");
				BiologyClass=Bind<Func<ZDO,string>>(bridge,"BiologyClass");
				Bind<Action<Func<Character,string>>>(bridge,"SetBreedingStatus")?.Invoke(Reproduction.Status);
				level = Bind<Func<Character,Character,int>>(bridge, "OffspringLevel");
				prepare = Bind<Action<ZDO,ZDO,string,bool>>(bridge, "PrepareOffspring");
				if (prepare == null) Plugin.Log.LogWarning("KC offspring adapter unavailable. Custom mating will wait for a compatible KC build.");
			}
			Chainloader.PluginInfos.TryGetValue("MidnightsFX.StarLevelSystem", out var provider);
			var sls = provider?.Instance?.GetType().Assembly.GetType("StarLevelSystem.API");
			setLevel = Bind<Func<Character,int,bool>>(sls, "SetCreatureLevel");
			getModifiers = Bind<Func<Character,Dictionary<string,int>>>(sls, "GetCreaturesModifiers");
			addModifier = Bind<Func<Character,string,int,bool,bool>>(sls, "AddModifierToTargetCreature");
		}

		private static T Bind<T>(Type api, string name) where T : Delegate =>
			api?.GetMethod(name) is System.Reflection.MethodInfo m ? (T)m.CreateDelegate(typeof(T)) : null;
		internal static bool Available => !Plugin.HasCompanions || prepare != null && capture != null && level != null;
		internal static string Capture(ZDO a, ZDO b) => capture?.Invoke(a,b) ?? "";
		internal static int Level(Character a, Character b) => Math.Max(1, level?.Invoke(a,b) ?? Math.Min(a.GetLevel(),b.GetLevel()));
		internal static bool SnapshotModifiers(Character c, ZDO d)
		{
			if (getModifiers == null || d.GetString(Modifiers).Length != 0) return true;
			var current = getModifiers(c);
			if (current != null && (current.Count > 32 || current.Keys.Any(k => string.IsNullOrEmpty(k) || k.Length > 100))) return false;
			var p = new ZPackage();
			p.Write(current?.Count ?? 0);
			if (current != null) foreach (var entry in current.OrderBy(m => m.Key, StringComparer.Ordinal)) { p.Write(entry.Key); p.Write(entry.Value); }
			d.Set(Modifiers, p.GetBase64());
			return true;
		}

		internal static bool GrowthReady(ZDO source) => getModifiers == null || TryReadModifiers(source.GetString(Modifiers), out _);

		internal static bool TryReadModifiers(string data, out Dictionary<string,int> modifiers)
		{
			modifiers = null;
			if (string.IsNullOrEmpty(data) || data.Length > 20000) return false;
			try
			{
				var p = new ZPackage(data);
				int count = p.ReadInt();
				if (count < 0 || count > 32) return false;
				var entries = new Dictionary<string,int>(count, StringComparer.Ordinal);
				for (int i = 0; i < count; i++)
				{
					var name = p.ReadString();
					if (string.IsNullOrEmpty(name) || name.Length > 100 || entries.ContainsKey(name)) return false;
					entries.Add(name,p.ReadInt());
				}
				if (p.GetPos() != p.Size()) return false;
				modifiers = entries;
				return true;
			}
			catch (Exception ex) when (ex is FormatException || ex is System.IO.IOException || ex is ArgumentException || ex is OverflowException)
			{ return false; }
		}

		private static void RestoreModifiers(Character c, ZDO d)
		{
			string data = d.GetString(Modifiers);
			if (getModifiers == null || addModifier == null || !TryReadModifiers(data,out var expected)) return;
			var current = getModifiers(c) ?? new Dictionary<string,int>();
			foreach (var entry in expected)
				if (!current.ContainsKey(entry.Key) && !addModifier(c,entry.Key,entry.Value,true))
					Plugin.Log.LogWarning("SLS declined juvenile modifier " + entry.Key + " for " + d.m_uid);
		}

		internal static void Prepare(LifeStage stage, ZDO source, ZDO output, Lineage record)
		{
			output.Set(Desired, output.GetInt(ZDOVars.s_level, 1));
			if (stage == LifeStage.Growth)
			{
				string modifiers = source.GetString(Modifiers);
				if (modifiers.Length > 20000) throw new FormatException("Oversized SLS modifier snapshot.");
				if (modifiers.Length != 0) output.Set(Modifiers,modifiers);
			}
			prepare?.Invoke(source,output,record.Traits,stage == LifeStage.Growth);
		}

		internal static void Observe(Character c, ZDO d)
		{
			if (d.GetBool(Observed) || !Lineage.TryRead(d.GetString(Reproduction.Record), ZNet.instance.GetWorldUID(), out var r)) return;
			int wanted = d.GetInt(Desired, r.Level);
			if (c.GetLevel() != wanted)
			{
				if (setLevel != null) { if (!setLevel(c, wanted)) return; }
				else c.SetLevel(wanted);
			}
			if (d.GetInt(Reproduction.Stage) == (int)LifeStage.Growth) RestoreModifiers(c,d);
			d.Set(Observed,true);
			BiologyApi.Notify(c,r,((LifeStage)d.GetInt(Reproduction.Stage)).ToString());
		}
	}
}
