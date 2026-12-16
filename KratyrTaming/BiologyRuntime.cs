using System;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	public sealed class OffspringEvent
	{
		public long World { get; }
		public string LineageId { get; }
		public string Stage { get; }
		public ZDOID Mother { get; }
		public ZDOID Father { get; }
		public ZDOID Source { get; }
		public ZDOID Result { get; }
		public string Prefab { get; }
		public BiologicalSex Sex { get; }
		public int Level { get; }
		public string ParentTraitCandidates { get; }
		internal OffspringEvent(Lineage r, LifeStage stage, ZDO source, ZDO result)
		{
			World = r.World; LineageId = r.Token; Stage = stage.ToString();
			Mother = r.Mother; Father = r.Father; Source = source.m_uid; Result = result.m_uid;
			Prefab = r.Output(stage); Sex = r.Sex; Level = result.GetInt(ZDOVars.s_level, r.Level); ParentTraitCandidates = r.Traits;
		}
	}

	public static class BiologyApi
	{
		public static BiologicalSex GetSex(Character creature) => BiologyRuntime.Read(creature, false);
		public static event Action<OffspringEvent> StageCommitted;
		internal static void Publish(Lineage r, LifeStage stage, ZDO source, ZDO result)
		{
			var listeners = StageCommitted;
			if (listeners == null) return;
			var notice = new OffspringEvent(r,stage,source,result);
			foreach (Action<OffspringEvent> f in listeners.GetInvocationList())
				try { f(notice); }
				catch (Exception e) { Plugin.Log.LogWarning("Lifecycle observer: " + e.Message); }
		}
		// Called once when the local owner resolves a newly materialized creature.
		public static event Action<Character, string, string, ZDOID, ZDOID> OffspringCommitted;
		internal static void Notify(Character child, Lineage record, string stage)
		{
			var listeners = OffspringCommitted;
			if (listeners == null) return;
			foreach (Action<Character, string, string, ZDOID, ZDOID> f in listeners.GetInvocationList())
				try { f(child, record.Token, stage, record.Mother, record.Father); }
				catch (Exception e) { Plugin.Log.LogWarning("Offspring observer: " + e.Message); }
		}
	}

	internal static class BiologyRuntime
	{
		internal static readonly int SexKey = "KratyrTaming.Sex.v1".GetStableHashCode();
		private static bool book;
		internal static void Install(Harmony h)
		{
			h.PatchAll(typeof(Spawn));
			h.PatchAll(typeof(Inspect));
			h.PatchAll(typeof(NativeGrowth));
			if (Chainloader.PluginInfos.TryGetValue("com.kratyr.companions", out var kc))
			{
				var bridge = kc.Instance?.GetType().Assembly.GetType("Kratyr.Companions.KratyrTamingIntegration");
				var method = bridge?.GetMethod("SetSexReader", new[] { typeof(Func<Character, string>) });
				if (method != null) { method.Invoke(null, new object[] { new Func<Character, string>(Label) }); book = true; }
			}
		}

		internal static bool Safe(Character c, ZDO d, bool allowStartsTamed=false)
		{
			if (!c || c is Player || c.m_boss || !string.IsNullOrEmpty(c.m_bossEvent) || d == null ||
				d.GetInt(ZDOVars.s_maxInstances) > 0 || d.GetBool(ZDOVars.s_eventCreature) || d.GetBool(ZDOVars.s_autoDespawn) ||
				d.GetInt(CreatureState.StaffLimit) > 0 || d.GetLong(CreatureState.Summon) == 1 ||
				!string.IsNullOrEmpty(d.GetString(CreatureState.SlsSummoned))) return false;
			var tame = c.GetComponent<Tameable>();
			return !tame || !((tame.m_startsTamed && !allowStartsTamed) || tame.m_unsummonDistance > 0 || tame.m_unsummonOnOwnerLogoutSeconds > 0);
		}

		internal static bool SavedSex(int kt, int legacy, bool readLegacy, out BiologicalSex sex)
		{
			sex=BiologicalSex.Unknown;
			if (kt!=0)
			{
				if (kt>=1 && kt<=3) sex=(BiologicalSex)kt;
				return true;
			}
			if (!readLegacy || legacy==0) return false;
			if (legacy==1) sex=BiologicalSex.Male;
			if (legacy==2) sex=BiologicalSex.Female;
			return true;
		}

		internal static bool SavedSex(ZDO d, out BiologicalSex sex)
		{
			bool useLegacy=SpeciesRegistry.Biology.TryGetValue(d.GetPrefab(),out var profile) && profile.ReadZephyrfitSex && profile.Sex==SexMode.MaleFemale;
			return SavedSex(d.GetInt(SexKey),useLegacy ? d.GetInt(LegacyGuard.Sex) : 0,useLegacy,out sex);
		}

		internal static BiologicalSex Read(Character c, bool initialize)
		{
			if (!Plugin.Ready || !c || !c.TryGetComponent<ZNetView>(out var view)) return BiologicalSex.Unknown;
			var d = view.GetZDO();
			if (d == null) return BiologicalSex.Unknown;
			if (SavedSex(d,out var saved)) return saved;
			// Without an approved mapping, never randomize over an existing legacy assignment.
			if (!initialize || !d.IsOwner() || !SpeciesRegistry.Biology.TryGetValue(d.GetPrefab(), out var p) ||
				p.Sex == SexMode.Unassigned || d.GetInt(LegacyGuard.Sex)!=0 || !Safe(c, d)) return BiologicalSex.Unknown;
			var sex = BiologyProfile.Choose(p.Sex, p.MaleChance, ZNet.instance.GetWorldUID(), d.m_uid.UserID, d.m_uid.ID);
			d.Set(SexKey, (int)sex);
			return sex;
		}

		internal static string Label(Character c) => Read(c, true) switch {
			BiologicalSex.Male => "Male", BiologicalSex.Female => "Female", BiologicalSex.None => "Sexless", _ => null };

		internal static void Bind(Character c)
		{
			Read(c, true);
			Reproduction.Track(c);
		}

		[HarmonyPatch(typeof(Character), "Start")]
		private static class Spawn { private static void Postfix(Character __instance) { if (Plugin.Ready) Bind(__instance); } }

		[HarmonyPatch(typeof(Character), nameof(Character.GetHoverText))]
		private static class Inspect
		{
			private static void Postfix(Character __instance, ref string __result)
			{
				if (!Plugin.Ready || book && __instance.IsTamed()) return;
				var label = Label(__instance);
				if (label != null) __result = string.IsNullOrEmpty(__result) ? label : __result + "\n" + label;
			}
		}

		// The native Growup path replaces the network object. Carry only sex to its actual spawned adult.
		[HarmonyPatch(typeof(Growup), "GrowUpdate")]
		private static class NativeGrowth
		{
			private static System.Collections.Generic.IEnumerable<CodeInstruction> Transpiler(System.Collections.Generic.IEnumerable<CodeInstruction> instructions)
			{
				var code = new System.Collections.Generic.List<CodeInstruction>(instructions);
				var calls = code.FindAll(i => i.operand is System.Reflection.MethodInfo m && m.DeclaringType == typeof(UnityEngine.Object) &&
					m.Name == "Instantiate" && m.ReturnType == typeof(GameObject));
				if (calls.Count != 1) { Plugin.Log.LogWarning("Native growth sex transfer unavailable on this patch stack."); return code; }
				int index = code.IndexOf(calls[0]) + 1;
				code.Insert(index, new CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0));
				code.Insert(index + 1, new CodeInstruction(System.Reflection.Emit.OpCodes.Call, AccessTools.Method(typeof(NativeGrowth), nameof(Transfer))));
				return code;
			}

			private static GameObject Transfer(GameObject adult, Growup source)
			{
				if (!Plugin.Ready || !adult || !source.TryGetComponent<Character>(out var young)) return adult;
				var sex = Read(young, true);
				var view = adult.GetComponent<ZNetView>();
				if (view && view.IsValid() && view.IsOwner() && young.IsTamed())
					RideBridge.MarkGrowth(young.GetComponent<ZNetView>()?.GetZDO(),view.GetZDO());
				if (sex != BiologicalSex.Unknown && view && view.IsValid() && view.IsOwner() && !SavedSex(view.GetZDO(),out _))
					view.GetZDO().Set(SexKey, (int)sex);
				return adult;
			}
		}
	}
}
