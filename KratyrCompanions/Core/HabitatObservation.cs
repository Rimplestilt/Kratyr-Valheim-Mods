using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class HabitatObservation
	{
		private struct Cell { internal int X,Z; internal Heightmap.Biome Biome; internal double Until; }
		private static readonly Cell[] terrain=new Cell[256];
		private static readonly Collider[] nearby=new Collider[24];
		private static readonly Character[] companions=new Character[3];
		private static class Layers { internal static readonly int Characters=LayerMask.GetMask("character","character_net","character_noenv","character_trigger"); }
		internal static long Probes, BiomeHits, BiomeMisses, Skipped;
		private static int probeFrame, frameCount;
		private static class Solids { internal static readonly int Mask=LayerMask.GetMask("Default","static_solid","piece","terrain"); }
		internal static void Reset() { Array.Clear(terrain,0,terrain.Length); Probes=BiomeHits=BiomeMisses=Skipped=0; frameCount=0; }
		private static Heightmap.Biome Biome(Vector3 pos,double now)
		{
			int x=Mathf.FloorToInt(pos.x/8),z=Mathf.FloorToInt(pos.z/8);
			ref Cell cell=ref terrain[unchecked(x*397^z)&255];
			if(cell.X==x && cell.Z==z && cell.Until>now) { if(PerformanceTrace.Sampling) BiomeHits++; return cell.Biome; }
			cell=new Cell {X=x,Z=z,Until=now+30,Biome=Heightmap.FindBiome(pos)};
			if(PerformanceTrace.Sampling) BiomeMisses++;
			return cell.Biome;
		}
		internal static Habitat Read(Character creature,ZDO data,TemperamentProfile profile,double now,bool covered)
		{
			var pos=creature.transform.position;
			Habitat result=0;
			if(ImmersionRules.Preference(profile)!=null && !Character.InInterior(pos))
			{
				var biome=Biome(pos,now);
				var native=profile switch
				{
					TemperamentProfile.Wolf=>Heightmap.Biome.Mountain, TemperamentProfile.Boar or TemperamentProfile.Deer=>Heightmap.Biome.Meadows,
					TemperamentProfile.Greydwarf or TemperamentProfile.Troll=>Heightmap.Biome.BlackForest,
					TemperamentProfile.Lox or TemperamentProfile.Fuling=>Heightmap.Biome.Plains, TemperamentProfile.Asksvin=>Heightmap.Biome.AshLands,
					TemperamentProfile.Seeker=>Heightmap.Biome.Mistlands,_=>Heightmap.Biome.None
				};
				if(biome==native) result|=Habitat.Native;
				if(biome==Heightmap.Biome.Mountain && !covered) result|=Habitat.Cold;
				if(EnvMan.instance)
				{
					result|=EnvMan.IsNight() ? Habitat.Night : Habitat.Day;
					var player=Player.m_localPlayer;
					if(!covered && player && (player.transform.position-pos).sqrMagnitude<=24*24 &&
						!Character.InInterior(player.transform.position) && EnvMan.instance.GetCurrentBiome()==biome)
					{
						if(EnvMan.IsWet()) result|=Habitat.Rain;
						if(EnvMan.IsCold()) result|=Habitat.Cold;
					}
				}
			}
			int company=Company(creature,data,null);
			if(company>0) result|=Habitat.Familiar;
			if(company>1) result|=Habitat.Group;
			return result;
		}
		// A saturated query is positive evidence only. Absence never causes isolation.
		private static int Company(Character creature,ZDO data,System.Collections.Generic.List<ZDO> witnesses)
		{
			long caretaker=data.GetLong(CompanionState.OwnerKey);
			if(caretaker==0) return 0;
			if(probeFrame!=Time.frameCount) { probeFrame=Time.frameCount;frameCount=0; }
			if(witnesses==null && frameCount>=8) { if(PerformanceTrace.Sampling) Skipped++;return 0; }
			frameCount++;
			var pos=creature.transform.position;
			int n=Physics.OverlapSphereNonAlloc(pos,10,nearby,Layers.Characters,QueryTriggerInteraction.Ignore);
			if(PerformanceTrace.Sampling) Probes++;
			int count=0;
			for(int i=0;i<n;i++)
			{
				var collider=nearby[i]; nearby[i]=null;
				if(count==companions.Length && witnesses==null || !collider) continue;
				var other=collider.GetComponentInParent<Character>();
				if(!other || other==creature || other.IsDead() || (other.transform.position-pos).sqrMagnitude>100) continue;
				var mate=GameAccess.Data(other);
				if(mate==null || !GameAccess.Tamed(mate) || mate.GetLong(CompanionState.OwnerKey)!=caretaker ||
					CompanionFading.Blocking(mate) || BaseAI.IsEnemy(creature,other) || TemperamentStorage.Read(mate)==null) continue;
				if(Array.IndexOf(companions,other,0,count)<0 && count<companions.Length) companions[count++]=other;
				if(witnesses!=null && mate.IsOwner() && !witnesses.Contains(mate) &&
					!Physics.Linecast(creature.GetEyePoint(),other.GetEyePoint(),Solids.Mask,QueryTriggerInteraction.Ignore)) witnesses.Add(mate);
			}
			Array.Clear(companions,0,count);
			return count;
		}
		internal static void InstallDeathWitness(HarmonyLib.Harmony harmony,System.Reflection.MethodInfo death) =>
			harmony.Patch(death,prefix:new HarmonyLib.HarmonyMethod(typeof(HabitatObservation),nameof(BeforeDeath)),
				postfix:new HarmonyLib.HarmonyMethod(typeof(HabitatObservation),nameof(AfterDeath)));
		private static void BeforeDeath(Character __instance,out System.Collections.Generic.List<ZDO> __state)
		{
			__state=null;
			if(!ExperienceArchive.Enabled || !__instance || __instance.GetHealth()>0) return;
			var data=GameAccess.Data(__instance);
			if(data?.IsOwner()!=true || !GameAccess.Tamed(data) || GameAccess.IsSummon(data)) return;
			__state=new System.Collections.Generic.List<ZDO>();
			Company(__instance,data,__state);
		}
		private static void AfterDeath(bool __runOriginal,System.Collections.Generic.List<ZDO> __state)
		{
			if(!__runOriginal || __state==null) return;
			foreach(var mate in __state) ExperienceArchive.Record(mate,Experience.FamiliarDeath,2,Loyalty.Now);
		}
	}
}
