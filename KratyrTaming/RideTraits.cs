using System;
using HarmonyLib;

namespace Kratyr.Taming
{
	internal static partial class RideBridge
	{
		// Versioned capabilities shared with KC TraitBody. Origin and wear belong to KC.
		private const int Ground=1,Cargo=2,Fall=4,Swim=8,Steps=16,Fed=32,Jump=64,Drown=128,Momentum=2048;
		internal static int TraitRevision;
		private static Action<ZDO,float[]> readExtra,readFlight;
		private static Func<ZDO,bool> grantsSwim;
		internal static bool SwimPermission(ZDO d,bool legacy)=>grantsSwim?.Invoke(d)??legacy;
		private static void BindTraits(Type bridge)
		{
			bridge.GetMethod("RegisterKeeperTravel")?.Invoke(null,new object[]{new Action<Player,UnityEngine.Vector3>(MountedPortal.KeeperTravel)});
            var register=bridge.GetMethod("RegisterTraitsV2");
			if (register==null) return;
			readFlight=bridge.GetMethod("GetFlightTraitsV3")?.CreateDelegate(typeof(Action<ZDO,float[]>)) as Action<ZDO,float[]>;
			readExtra=(Action<ZDO,float[]>)bridge.GetMethod("GetTraitEffectsV2").CreateDelegate(typeof(Action<ZDO,float[]>));
			grantsSwim=(Func<ZDO,bool>)bridge.GetMethod("GrantsSwimV2").CreateDelegate(typeof(Func<ZDO,bool>));
			register.Invoke(null,new object[]{new Func<ZDO,int>(Capabilities),new Func<int>(()=>TraitRevision)});
		}
		internal static int FlightFlags(string id) => readFlight!=null && RideFlight.Supported(id) && !RideMobility.External && RideMobility.Linked
			? 8192|(id=="Hatchling"?16384:0) : 0;
		private static int Capabilities(ZDO d)
		{
			var policy=MountRuntime.Policy;
			if (d==null || !Plugin.Ready || policy?.Enabled!=true || !Rules.Effects || !ZNetScene.instance) return 0;
			var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
			if (!prefab || !prefab.TryGetComponent<Character>(out var c) || prefab.GetComponent<Growup>()) return 0;
			string id=MountIdentity.Species(prefab.name,d);
			if (string.IsNullOrEmpty(id)) return 0;
			var brain=prefab.GetComponent<BaseAI>();
			bool flying=c.m_flying || brain && brain.m_randomFly;
			int flags=0;
			if (Rules.FallDamage && d.Persistent && MountAccess.ManagedSource?.Invoke(d)==null &&
				MountIdentity.Safe(c,d) && (!flying || Rules.ImpactRanges.ContainsKey(id)) && ImpactRules.Range(id,Rules)[1]>0)
				flags|=Fall;
			var tame=prefab.GetComponent<Tameable>();
			bool native=tame && tame.m_saddle && !(id=="Lox" && MountSettings.CustomLox);
			if (!policy.Species.TryGetValue(id,out var fit) && !native || flying && !RideFlight.Supported(id) || !prefab.GetComponent<MonsterAI>()) return flags;
			flags|=Ground;
			if (!native && fit?.CargoRows>0 && Rules.CarryStrength) flags|=Cargo;
			if (RideStats.Resolve(policy,id,fit?.Posture??"Horizontal").Steps>0) flags|=Steps;
			if (tame) flags|=Fed;
			if (RideMobility.External || !RideMobility.Linked) return flags;
			if (RideFlight.Supported(id) && !MountIdentity.Managed(d)) flags|=FlightFlags(id);
			if (Rules.PreserveMomentum) flags|=Momentum;
			var movement=RideMobility.Species(id);
			var v=Rules.Reviewed(id);
			if ((v?.HopHigh??movement.JumpHeight)>0) flags|=Jump;
			if ((v?.Swim??movement.SwimSpeed)>0 || c.m_canSwim && c.m_swimSpeed>0)
			{
				flags|=Swim;
				if (RideMobility.DrowningReady) flags|=Drown;
			}
			return flags;
		}
		private static float[] ExtraEffects(ZDO d)
		{
			if (d==null || readExtra==null || !Rules.Effects) return null;
			var cache=Entry(d);
			var v=cache.TraitFactors;
			int rev=Revision?.Invoke(d)??0;
			if (cache.TraitPolicy!=MountRuntime.Policy || cache.TraitRevision!=rev)
			{
				Array.Clear(v,0,v.Length);
				readExtra(d,v);
				if (cache.Wings!=null)
				{
					Array.Clear(cache.Wings,0,9);
					readFlight?.Invoke(d,cache.Wings);
				}
				cache.TraitPolicy=MountRuntime.Policy; cache.TraitRevision=rev;
			}
			return v[0]==1?v:null;
		}
	}
	[HarmonyPatch(typeof(Sadle),"UseStamina",typeof(float))]
	internal static class FedDelay
	{
		private static void Postfix(Sadle __instance,float __0,ref float ___m_staminaRegenTimer)
		{
			var result=RideTraining.Result;
			if (__0<=0 || result==null || result.Delay==1 || RideHandling.Current?.Controller!=__instance ||
				!RideHandling.OwnsRide()) return;
			var tame=__instance.GetTameable();
			if (tame && !tame.IsHungry()) ___m_staminaRegenTimer*=result.Delay;
		}
	}
}
