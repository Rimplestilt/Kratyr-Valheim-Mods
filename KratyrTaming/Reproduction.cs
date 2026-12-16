using System;
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class Reproduction
	{
		internal const string Pregnancy = "KT.Pregnancy.v1", Record = "KT.Lineage.v1", Index = "KT.LitterIndex.v1",
			Due = "KT.Due.v1", Stage = "KT.CreatedStage.v1", Pending = "KT.Pending.v1", Cooldown = "KT.NextMating.v1";
		private static readonly Queue<Character> schedule = new();
		private static readonly Dictionary<Character, float> nextCheck = new();
		private static readonly Collider[] nearby = new Collider[256], crowded = new Collider[1024];
		internal static int CrowdedScans, SaturatedScans;
		private static readonly HashSet<ZDOID> seen = new();
		private static int layers;
		private static float nextTick;
		private static readonly Func<EggGrow,bool> warm = AccessTools.MethodDelegate<Func<EggGrow,bool>>(AccessTools.DeclaredMethod(typeof(EggGrow), "CanGrow"));
		private static readonly Action<EggGrow,float> effects = AccessTools.MethodDelegate<Action<EggGrow,float>>(AccessTools.DeclaredMethod(typeof(EggGrow), "UpdateEffects"));
		internal static long Now => ZNet.instance.GetTime().Ticks;
		internal static long After(float seconds) => Now + TimeSpan.FromSeconds(seconds).Ticks;

		internal static void Install(Harmony h)
		{
			PrefabManager.OnVanillaPrefabsAvailable += ReproductionContent.Register;
			layers = LayerMask.GetMask("character", "character_net", "character_ghost", "item");
			BirthTransactions.Install();
			OffspringProviders.Install();
			foreach (var patch in new[] { typeof(NativeMating), typeof(NativeReady), typeof(NativeStart), typeof(Hatch), typeof(Grow), typeof(Pickup), typeof(YoungAttack) })
				h.PatchAll(patch);
		}

		internal static void Clear()
		{
			schedule.Clear(); nextCheck.Clear(); results.Clear(); inspected=null; seen.Clear(); Array.Clear(nearby, 0, nearby.Length);
			Array.Clear(crowded, 0, crowded.Length);
			CrowdedScans = SaturatedScans = 0;
			nextTick = 0; BirthTransactions.Clear();
		}

		internal static void Track(Character c)
		{
			var data = c.GetComponent<ZNetView>()?.GetZDO();
			if (data == null || nextCheck.ContainsKey(c)) return;
			if (!(SpeciesRegistry.Biology.TryGetValue(data.GetPrefab(), out var p) && p.Custom) &&
				data.GetInt(Stage) == 0 && data.GetString(Pregnancy).Length == 0) return;
			nextCheck.Add(c, 0); schedule.Enqueue(c);
		}

		internal static void Tick()
		{
			float clock = Time.unscaledTime;
			if (clock < nextTick || schedule.Count == 0) return;
			nextTick = clock + .5f;
			int budget = Math.Min(8, schedule.Count);
			while (budget-- > 0)
			{
				var c = schedule.Dequeue();
				if (!c) { nextCheck.Remove(c); results.Remove(c); continue; }
				if (clock < nextCheck[c]) { schedule.Enqueue(c); continue; }
				nextCheck[c] = clock + 5f;
				try
				{
					if (Check(c)) schedule.Enqueue(c);
					else { nextCheck.Remove(c); results.Remove(c); }
				}
				catch (Exception ex)
				{
					nextCheck[c] = clock + 60f;
					schedule.Enqueue(c);
					Plugin.Log.LogWarning("Deferred breeding check for " + c.name + ": " + ex.GetBaseException().Message);
				}
			}
		}

		private static bool Check(Character c)
		{
			var d = c.GetComponent<ZNetView>()?.GetZDO();
			if (d == null || c.IsDead()) return false;
			if (!d.IsOwner()) return true;
			if (d.GetInt(Stage) != 0) OffspringProviders.Observe(c, d);
			if (!SpeciesRegistry.Biology.TryGetValue(d.GetPrefab(), out var p) || !p.Custom)
				{
				if(d.GetString(Pregnancy).Length!=0) BirthTransactions.Hold(d);
				return d.GetInt(Stage) != 0 && !d.GetBool("KT.Observed.v1");
			}
			if (LegacyGuard.Pregnancy(d)) return true;
			if (d.GetString(Pregnancy).Length != 0)
			{
				if (d.GetLong(Due) <= Now && c.IsTamed() && !OffspringProviders.BreedingPaused(d)) BirthTransactions.Request(d, LifeStage.Birth);
				return true;
			}
			if (SpeciesRegistry.Mating.Denial(d.GetPrefab())!=null || BiologyRuntime.Read(c,true) == BiologicalSex.Male) return false;
			if (OffspringProviders.Available && Eligible(c, d, p, BiologicalSex.Female)) TryMate(c, d, p);
			return true;
		}

		private static bool Eligible(Character c, ZDO d, BiologyProfile p, BiologicalSex sex)
		{
			var ai = c.GetBaseAI();
			return d.IsOwner() && BreedingPolicy.Veto(c,d)==null &&
				BiologyRuntime.Read(c,true) == sex && d.GetLong(Cooldown) <= Now && d.GetString(Pregnancy).Length == 0 &&
				d.GetLong(ZDOVars.s_pregnant) == 0 && !LegacyGuard.Pregnancy(d) && ai && !ai.IsAlerted() && !ai.IsSleeping() &&
				d.GetLong("KC.Activity.SleepSince") == 0 && d.GetLong("KC.Activity.SleepOrder") == 0 &&
				ai.GetTimeSinceSpawned().TotalSeconds >= p.Maturity && c.GetHealthPercentage() >= p.Health &&
				c.TryGetComponent<Tameable>(out var tame) && !tame.IsHungry();
		}

		private static void TryMate(Character mother, ZDO source, BiologyProfile p)
		{
			results[mother]="Partner missing";
			var hits = nearby;
			int n = Physics.OverlapSphereNonAlloc(mother.transform.position, p.Radius, hits, layers, QueryTriggerInteraction.Collide);
			if (n == 0) return;
			// A truncated overlap cannot establish either the cap or authority.
			if (n == hits.Length)
			{
				CrowdedScans++;
				hits = crowded;
				n = Physics.OverlapSphereNonAlloc(mother.transform.position, p.Radius, hits, layers, QueryTriggerInteraction.Collide);
				if (n == hits.Length) { SaturatedScans++; results[mother]="Crowded"; return; }
			}
			int population = 0;
			seen.Clear();
			Character mate = null;
			ZDO father = null;
			for (int i = 0; i < n; i++)
			{
				if (population + p.Count > p.Cap) {results[mother]="Crowded";return;}
				var view = hits[i].GetComponentInParent<ZNetView>();
				var d = view ? view.GetZDO() : null;
				if (d == null || !seen.Add(d.m_uid)) continue;
				if (!SpeciesRegistry.Biology.TryGetValue(d.GetPrefab(), out var other) || !other.Custom || other.Group != p.Group)
				{
					if (d.GetPrefab() == p.Offspring.GetStableHashCode() ||
						(p.Mode == BirthMode.EggLaying && d.GetPrefab() == ReproductionContent.Egg.GetStableHashCode())) population++;
					continue;
				}
				population++;
				string prior = d.GetString(Pregnancy);
				if (prior.Length > 0)
				{
					if (!Lineage.TryRead(prior, ZNet.instance.GetWorldUID(), out var reserved)) return;
					population += Math.Max(0, reserved.Count - d.GetInt(Index));
				}
				var c = view.GetComponent<Character>();
				// All potential parents in this group must have one authority for the local cap and reservations.
				if (c && c.IsTamed() && !d.IsOwner()) {results[mother]="Waiting for shared ownership";return;}
				if (d.GetPrefab()==source.GetPrefab() && !mate && c && Eligible(c,d,other,BiologicalSex.Male)) { mate = c; father = d; }
			}
			if(population+p.Count>p.Cap) {results[mother]="Crowded";return;}
			if (!mate || !seen.Contains(source.m_uid)) return;
			var lineage = new Lineage { Token = Guid.NewGuid().ToString("N"), World = ZNet.instance.GetWorldUID(),
				Species = ZNetScene.instance.GetPrefab(source.GetPrefab()).name, Child = p.Offspring, Adult = p.Adult,
				Mother = source.m_uid, Father = father.m_uid, Count = p.Count, MaleChance = p.MaleChance,
				Sex = BiologicalSex.Female, Incubation = p.Incubation, Growth = p.Growth, Egg = p.Mode == BirthMode.EggLaying,
				Level = OffspringProviders.Level(mother, mate), Traits = OffspringProviders.Capture(source, father) };
			string encoded = lineage.Encode();
			long due = p.Mode == BirthMode.DirectOffspring ? Now : After(p.Gestation);
			long next = Math.Max(due, After(p.Interval));
			if (!Eligible(mother,source,p,BiologicalSex.Female) || !Eligible(mate,father,p,BiologicalSex.Male)) return;
			results.Remove(mother);
			source.Set(Index, 0); source.Set(Due, due); source.Set(Cooldown, next);
			father.Set(Cooldown, Math.Max(due, After(SpeciesRegistry.Biology[father.GetPrefab()].Interval)));
			source.Set(Pregnancy, encoded);
		}

		private static readonly Dictionary<Character,string> results=new();
		private static Character inspected;
		private static float refresh;
		private static string summary;
		internal static string Status(Character c)
		{
			if(!Plugin.Ready || !c) return null;
			if(inspected!=c || Time.unscaledTime>=refresh)
			{
				inspected=c; refresh=Time.unscaledTime+1;
				summary=Describe(c,c.GetComponent<ZNetView>()?.GetZDO(),true);
			}
			return summary;
		}
		internal static string Describe(Character c,ZDO d,bool counts=false)
		{
			if(d==null) return "Unavailable";
			if(LegacyGuard.Pregnancy(d)) return "Legacy hold";
			if(BirthTransactions.Held(d)) return "Lifecycle on hold (unresolved route)";
			if(d.GetString(Pregnancy).Length!=0 || d.GetLong(ZDOVars.s_pregnant)!=0)
				return OffspringProviders.BreedingPaused(d)?"Pregnant (paused)":"Pregnant";
			string reason=BreedingPolicy.Veto(c,d);
			if(reason!=null) return reason;
			if(!c.TryGetComponent<Tameable>(out var tame)) return BreedingPolicy.Missing;
			if(tame.IsHungry()) return "Hungry";
			var ai=c.GetBaseAI();
			if(!ai || ai.IsSleeping() || ai.IsAlerted() || d.GetLong("KC.Activity.SleepOrder")!=0) return "Resting or alerted";
			if(SpeciesRegistry.Biology.TryGetValue(d.GetPrefab(),out var p) && p.Custom)
			{
				if(!OffspringProviders.Available) return "Provider unavailable";
				if(d.GetLong(Cooldown)>Now) return "Recovering";
				if(ai.GetTimeSinceSpawned().TotalSeconds<p.Maturity) return "Immature";
				if(c.GetHealthPercentage()<p.Health) return "Low health";
				return results.TryGetValue(c,out var result)?result:"Eligible (pair check pending)";
			}
			if(!c.TryGetComponent<Procreation>(out var native)) return BreedingPolicy.Missing;
			if(counts)
			{
				var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
				var pos=c.transform.position;
				int Count(GameObject obj,float radius,bool ready) => SpawnSystem.GetNrOfInstances(obj,pos,radius,false,ready);
				if(Count(prefab,native.m_totalCheckRange,false)+Count(native.m_offspring,native.m_totalCheckRange,false)>=native.m_maxCreatures) return "Crowded";
				if(Count(prefab,native.m_partnerCheckRange,true)<2) return "Partner missing";
			}
			return "Eligible (native checks)";
		}

		private static bool Native(Procreation component,bool delivery=false,bool commit=false)
		{
			var d=component.GetComponent<ZNetView>()?.GetZDO();
			if(!Plugin.Ready || d==null || LegacyGuard.Pregnancy(d) || d.GetString(Pregnancy).Length!=0) return false;
			if(d.GetLong(ZDOVars.s_pregnant)!=0)
				{
				if(delivery && !component.m_offspring && d.IsOwner()) BirthTransactions.Hold(d);
				return delivery && component.m_offspring && !OffspringProviders.BreedingPaused(d);
			}
			if(commit && (!d.IsOwner() || !component.TryGetComponent<Tameable>(out var tame) || tame.IsHungry())) return false;
			if(SpeciesRegistry.Biology.TryGetValue(d.GetPrefab(),out var p) && p.Mode!=BirthMode.Native) return false;
			if(BreedingPolicy.Veto(component.GetComponent<Character>(),d)!=null) return false;
			var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
			if(!prefab || !prefab.TryGetComponent<Procreation>(out var original)) return false;
			if(commit && !original.m_noPartnerOffspring &&
				SpawnSystem.GetNrOfInstances(prefab,component.transform.position,original.m_partnerCheckRange,false,true)<2) return false;
			return
				component.m_offspring && component.m_offspring==original.m_offspring &&
				component.m_seperatePartner==original.m_seperatePartner && component.m_noPartnerOffspring==original.m_noPartnerOffspring;
		}

		[HarmonyPatch(typeof(Procreation),"MakePregnant")]
		private static class NativeStart { [HarmonyPriority(Priority.First)] private static bool Prefix(Procreation __instance) => Native(__instance,commit:true); }

		[HarmonyPatch(typeof(Procreation), "Procreate")]
		private static class NativeMating { [HarmonyPriority(Priority.First)] private static bool Prefix(Procreation __instance) => Native(__instance,delivery:true); }
		[HarmonyPatch(typeof(Procreation), "ReadyForProcreation")]
		private static class NativeReady { private static bool Prefix(Procreation __instance, ref bool __result) { if (Native(__instance)) return true; __result = false; return false; } }

		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack), typeof(Character), typeof(bool))]
		private static class YoungAttack
		{
			private static bool Prefix(Humanoid __instance) => !ReproductionContent.IsYoung(__instance.GetComponent<ZNetView>()?.GetZDO()?.GetPrefab() ?? 0);
		}

		[HarmonyPatch(typeof(ItemDrop), "CanPickup", typeof(bool))]
		private static class Pickup
		{
			private static bool Prefix(ItemDrop __instance) => __instance.GetComponent<ZNetView>()?.GetZDO()?.GetInt(Pending) != (int)LifeStage.Hatch;
		}

		[HarmonyPatch(typeof(EggGrow), "GrowUpdate")]
		private static class Hatch
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(EggGrow __instance)
			{
				var d = __instance.GetComponent<ZNetView>()?.GetZDO();
				if (d == null) return false;
				if (!ReproductionContent.IsEgg(d.GetPrefab())) return true;
				effects(__instance, d.GetFloat(ZDOVars.s_growStart));
				if (!Plugin.Ready || !d.IsOwner()) return false;
				if (d.GetInt(Pending) != 0) { BirthTransactions.Request(d, LifeStage.Hatch); return false; }
				var drop = __instance.GetComponent<ItemDrop>();
				drop.Load();
				if (drop.m_itemData.m_stack != 1 || !drop.m_itemData.m_customData.TryGetValue(Lineage.ItemKey, out var encoded) ||
					!Lineage.TryRead(encoded, ZNet.instance.GetWorldUID(), out var record) || !record.Egg) return false;
				long due = d.GetLong(Due);
				if (!warm(__instance))
				{
					if (due != 0) { d.Set(Due, 0L); d.Set(ZDOVars.s_growStart, 0f); }
				}
				else if (due == 0) { d.Set(Due, After(record.Incubation)); d.Set(ZDOVars.s_growStart, (float)ZNet.instance.GetTimeSeconds()); }
				else if (due <= Now)
				{
					d.Set(Record, encoded); d.Set(Pending, (int)LifeStage.Hatch);
					BirthTransactions.Request(d, LifeStage.Hatch);
				}
				return false;
			}
		}

		[HarmonyPatch(typeof(Growup), "GrowUpdate")]
		private static class Grow
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(Growup __instance)
			{
				var d = __instance.GetComponent<ZNetView>()?.GetZDO();
				if (d == null) return false;
				if (d.GetInt(Stage) == 0 && !ReproductionContent.IsYoung(d.GetPrefab())) return true;
				if (Plugin.Ready && d.IsOwner() && d.GetLong(Due) > 0 && d.GetLong(Due) <= Now)
				{
					if (!OffspringProviders.SnapshotModifiers(__instance.GetComponent<Character>(), d)) return false;
					d.Set(Pending, (int)LifeStage.Growth);
					BirthTransactions.Request(d, LifeStage.Growth);
				}
				return false;
			}
		}
	}
}
