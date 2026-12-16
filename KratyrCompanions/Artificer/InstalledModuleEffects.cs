using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		private float moduleTime, sinceCombat, stationaryTime, nextLightCheck;
		private Vector3 stationaryPoint;
		private Light moduleLight;
		private readonly Collider[] moduleHits = new Collider[96];
		private readonly System.Collections.Generic.HashSet<Character> pulseTargets = new();
		private float StationaryArmor => stationaryTime >= 3f ? ConstructModules.Stat(Data,ModuleKind.Fortification) : 0f;
		internal int ActiveSlot(ModuleKind kind)
		{
			var data = Data;
			if (data == null) return -1;
			for (int i=0;i<ConstructPockets.ModuleSlots;i++)
				if (ConstructModules.Kind(data,i)==kind && !data.GetBool(ConstructModules.OffKey+i) && ConstructModules.Condition(data,i)>0) return i;
			return -1;
		}
		internal float Value(ModuleKind kind,int slot) => ModuleDefinition.All[kind].Value(Data.GetInt(ConstructModules.ItemTier+slot,1),ConstructModules.IsGilded(Data,slot));
		internal void UpdateModuleVisuals()
		{
			if (!Body || Time.unscaledTime < nextLightCheck || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
			nextLightCheck = Time.unscaledTime + .5f;
			int slot = ActiveSlot(ModuleKind.Lantern);
			if (slot < 0) { if (moduleLight) moduleLight.enabled = false; return; }
			if (!moduleLight)
			{
				var lamp = new GameObject("Golem lantern"); lamp.transform.SetParent(transform,false);
				moduleLight = lamp.AddComponent<Light>(); moduleLight.color = new Color(1f,.75f,.46f); moduleLight.shadows = LightShadows.None;
			}
			moduleLight.transform.position = Body.GetCenterPoint()+Vector3.up*.3f;
			moduleLight.enabled = true; moduleLight.range = Value(ModuleKind.Lantern,slot);
			int tier = Data.GetInt(ConstructModules.ItemTier+slot,1);
			moduleLight.intensity = tier switch {2=>1.2f,3=>1.4f,4=>1.7f,5=>2f,_=>1f};
		}
		internal void TickInstalledModules(float dt)
		{
			if (!Valid(Data) || !Data.IsOwner() || Body.IsDead()) return;
			if ((transform.position-stationaryPoint).sqrMagnitude>.04f) { stationaryPoint=transform.position; stationaryTime=0f; } else stationaryTime+=dt;
			bool engaged = ai.GetTargetCreature();
			bool combat = engaged || Time.time-lastDamageAt<10f;
			sinceCombat = engaged ? 0f : Mathf.Min(sinceCombat+dt,Time.time-lastDamageAt);
			moduleTime+=dt;
			if (moduleTime<1f) return;
			float elapsed=Mathf.Min(2f,moduleTime); moduleTime=0f;
			var data=Data;
			long now=Loyalty.Now;
			if (sinceCombat>=10f && Body.GetHealth()<Body.GetMaxHealth())
			{
				float recovery=ConstructModules.Stat(data,ModuleKind.Recovery) + CoreEffect(CoreStat.Regen);
				if(recovery>0) Body.Heal(Body.GetMaxHealth()*recovery*elapsed/60f,false);
			}
			for(int i=0;i<ConstructPockets.ModuleSlots;i++)
			{
				var kind=ConstructModules.Kind(data,i);
				if (!ModuleDefinition.All.TryGetValue(kind,out var def) || !def.Toggle || data.GetBool(ConstructModules.OffKey+i)
					|| ConstructModules.Condition(data,i)<=0 || data.GetLong(ConstructModules.ReadyKey+i)>now) continue;
				float value=Value(kind,i);
				int tier=data.GetInt(ConstructModules.ItemTier+i,1);
				int cooldown;
				switch(kind)
				{
					case ModuleKind.Storm:
						if (!combat || data.GetInt(ConstructModules.UsedKey+i)<(tier==4 ? 6 : 5) || !Pulse(kind,value,5f)) continue;
						data.Set(ConstructModules.UsedKey+i,0); cooldown=15; break;
					case ModuleKind.Treasure:
						if (!TreasurePing(value,out cooldown)) continue;
						break;
					case ModuleKind.Repair:
						if (sinceCombat<10f || !ServiceFromPockets(this,value)) continue;
						cooldown=15; break;
					case ModuleKind.Maintenance:
						if (sinceCombat<10f || !MaintainNearby(value,tier-2)) continue;
						cooldown=20; break;
					case ModuleKind.Guardian:
						if (!combat) continue;
						data.Set(ConstructModules.ShieldKey+i,Mathf.Min(CompanionNetwork.ModuleBarrierCap,Body.GetMaxHealth()*value*.01f));
						cooldown=60; break;
					case ModuleKind.Restoration:
						float heal=Body.GetMaxHealth()*value*.01f;
						var condition=Integrity(data);
						if (Body.GetMaxHealth()-Body.GetHealth()<heal || condition.y-.25f<CompanionNetwork.ModuleCoreReserve) continue;
						condition.y-=.25f; CommitCondition(data,condition); Body.Heal(heal,false);
						cooldown=10; break;
					case ModuleKind.Lubrication:
						if (OilRemaining(data)>0 || !Spend("Resin",1)) continue;
						data.Set(OilKey,now+Mathf.RoundToInt(OilSeconds(State(data).Handler,false)*(1f+value*.01f)));
						cooldown=5; break;
					case ModuleKind.Ember: case ModuleKind.Frost: case ModuleKind.Spirit: case ModuleKind.Venom:
						if (!combat || !Pulse(kind,value,kind==ModuleKind.Spirit ? 5f : kind==ModuleKind.Ember ? 3f + .5f*(tier-1) : 4f)) continue;
						cooldown=kind==ModuleKind.Ember ? 32-2*tier : 30; break;
					default: continue;
				}
				data.Set(ConstructModules.ReadyKey+i,now+cooldown);
				if(kind is ModuleKind.Ember or ModuleKind.Storm or ModuleKind.Venom or ModuleKind.Spirit or ModuleKind.Frost)
					ConstructModules.ActivationWear(data,i,CompanionNetwork.ModulePulseWear);
			}
		}
		private bool Pulse(ModuleKind kind,float power,float radius)
		{
			int count=Physics.OverlapSphereNonAlloc(Body.GetCenterPoint(),radius,moduleHits,LayerMask.GetMask("character","character_net","character_noenv"),QueryTriggerInteraction.Collide);
			pulseTargets.Clear();
			for(int i=0;i<count;i++)
			{
				var foe=moduleHits[i].GetComponentInParent<Character>();
				if(!foe || foe==Body || foe.IsDead() || foe.IsPlayer() || foe.IsTamed() || GameAccess.IsCompanion(GameAccess.Data(foe)) || !BaseAI.IsEnemy(Body,foe) || !pulseTargets.Add(foe)) continue;
				var hit=new HitData { m_point=foe.GetCenterPoint() };
				switch(kind){case ModuleKind.Storm:hit.m_damage.m_lightning=power;break;case ModuleKind.Ember:hit.m_damage.m_fire=power;break;case ModuleKind.Venom:hit.m_damage.m_poison=power;break;case ModuleKind.Spirit:hit.m_damage.m_spirit=power;break;default:hit.m_damage.m_frost=power;break;}
				foe.Damage(hit);
			}
			return pulseTargets.Count>0;
		}
		private const string TaskTarget = "KC.Module.Task", TaskOwner = "KC.Module.TaskOwner";
		internal string SetModuleTask(Player player, bool cancel)
		{
			if(!CanService(player)) return "Take service control first.";
			var data=Data;
			if(cancel) { CancelModuleOrder(data); return "Task cancelled."; }
			foreach(var id in CommandStaff.WorkMarks())
			{
				if(!AbilityWork.TryTarget(data,id,player.GetPlayerID(),player.transform.position,1,out _)) continue;
				data.Set(TaskTarget,id); data.Set(TaskOwner,player.GetPlayerID()); return "Golem assigned to marked resource.";
			}
			return "Mark a compatible tree or deposit within work range.";
		}
		internal static bool HasModuleOrder(ZDO data,long actor) => data.GetZDOID(TaskTarget) != ZDOID.None && data.GetLong(TaskOwner) == actor;
		internal static void CancelModuleOrder(ZDO data) => data.Set(TaskTarget,ZDOID.None);
		internal bool BusyForFollowWork => Data.GetZDOID(TaskTarget) != ZDOID.None || ReadRepair(Data).Busy;
		private float nextToolStrike;
		internal bool RunModuleTask(float dt)
		{
			var data=Data;
			if(data?.IsOwner()!=true || !Valid(data)) return false;
			var id=data.GetZDOID(TaskTarget);
			if(id==ZDOID.None) return false;
			long owner=data.GetLong(TaskOwner);
			var player=GameAccess.FindPlayer(owner);
			bool strike=Time.time>=nextToolStrike;
			if(!player || !CanOrder(player) || ai.GetTargetCreature() || !AbilityWork.CanWork(data,ZDOMan.instance.GetZDO(id),1)
				|| !AbilityWork.Update(ai,Body,data,id,owner,player.transform.position,dt,1,strike,CompanionNetwork.WorkRange,out bool struck))
			{
				data.Set(TaskTarget,ZDOID.None); return false;
			}
			if(struck) nextToolStrike=Time.time+CreatureTrainingRecord.WorkInterval(2f, CreatureTraining.Ingenuity(data));
			return true;
		}
		private bool TreasurePing(float range,out int delay)
		{
			delay=3;
			var beacon=Beacon.FindClosestBeaconInRange(transform.position);
			if (!beacon) return false;
			float distance=Vector3.Distance(beacon.transform.position,transform.position);
			if (distance>range || !ObjectDB.instance) return false;
			var finder=ObjectDB.instance.GetItemPrefab("Wishbone")?.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_equipStatusEffect as SE_Finder;
			if (!finder) return false;
			float fraction=distance/range;
			(fraction<.2f ? finder.m_pingEffectNear : fraction<.6f ? finder.m_pingEffectMed : finder.m_pingEffectFar).Create(transform.position,transform.rotation,transform);
			delay=fraction<.3f ? 2 : 4;
			return true;
		}
		private bool ServiceFromPockets(Construct target,float bonus)
		{
			if (!target || !Valid(target.Data) || !target.Data.IsOwner() || target.Body.IsDead() || target.sinceCombat<10 || ConstructPockets.Capacity(Data)==0) return false;
			var parts=Integrity(target.Data);
			int index=-1;
			foreach(var part in ConstructAssembly.Parts)
				if (!target.PartMissing(part) && parts[(int)part]<90f && (index<0 || parts[(int)part]<parts[index])) index=(int)part;
			if(index<0) return false;
			var bag=WardenCargo.Read(Data);
			if(bag==null) return false;
			var costs=ConstructAssembly.RepairCosts(target.Materials,(ConstructPart)index,parts[index],State(Data).Handler);
			if(costs.Count==0) return false;
			foreach(var pair in costs)
			{
				int left=Mathf.Max(1,Mathf.CeilToInt(pair.Value/(1f+bonus*.01f)));
				foreach(var item in new System.Collections.Generic.List<ItemDrop.ItemData>(bag.GetAllItems()))
				{
					if(!Deployment.IsItem(item,pair.Key)) continue;
					int n=Mathf.Min(left,item.m_stack);
					if(!bag.RemoveItem(item,n)) return false;
					left-=n; if(left==0) break;
				}
				if(left>0) return false;
			}
			if(!WardenCargo.Write(Data,bag)) return false;
			parts[index]=100f; target.CommitCondition(target.Data,parts); return true;
		}
		private bool MaintainNearby(float power,int max)
		{
			var targets=new System.Collections.Generic.List<Construct>();
			int count=Physics.OverlapSphereNonAlloc(transform.position,10f,moduleHits,LayerMask.GetMask("character","character_net","character_noenv"),QueryTriggerInteraction.Collide);
			for(int n=0;n<count;n++)
			{
				var other=moduleHits[n].GetComponentInParent<Construct>();
				if(other && other!=this && Valid(other.Data) && !targets.Contains(other) && !BaseAI.IsEnemy(Body,other.Body)) targets.Add(other);
			}
			targets.Sort((a,b)=>LowestCondition(a.Data).CompareTo(LowestCondition(b.Data)));
			int done=0;
			foreach(var other in targets) if(ServiceFromPockets(other,power) && ++done>=max) break;
			return done>0;
		}
		internal void CountStormHit(Character target)
		{
			if (!Data.IsOwner() || !target || !BaseAI.IsEnemy(Body,target)) return;
			int i=ActiveSlot(ModuleKind.Storm);
			if(i<0) return;
			string key=ConstructModules.UsedKey+i;
			Data.Set(key,Mathf.Min(6,Data.GetInt(key)+1));
		}
		internal bool AbsorbBarrier(HitData hit)
		{
			if (!DirectHit(hit)) return true;
			int i=ActiveSlot(ModuleKind.Guardian);
			if(i<0 || Data.GetLong(ConstructModules.ReadyKey+i)-40<=Loyalty.Now) return true;
			float capacity=Data.GetFloat(ConstructModules.ShieldKey+i), damage=hit.GetTotalDamage();
			if(capacity<=0 || damage<=0) return true;
			Data.Set(ConstructModules.ShieldKey+i,Mathf.Max(0,capacity-damage));
			hit.m_damage.Modify(Mathf.Max(0,1f-capacity/damage));
			return damage>capacity;
		}
		internal void ReflectMelee(HitData hit,float lost)
		{
			if (lost<=0 || !DirectHit(hit) || hit.m_ranged || !Data.IsOwner()) return;
			var attacker=hit.GetAttacker();
			int i=ActiveSlot(ModuleKind.Thorns);
			if(i<0 || !attacker || attacker==Body || !BaseAI.IsEnemy(Body,attacker)) return;
			var reflection=new HitData {m_point=attacker.GetCenterPoint()}; reflection.m_damage.m_pierce=lost*Value(ModuleKind.Thorns,i)*.01f;
			attacker.Damage(reflection);
		}
		private bool UseSafeguard(ZDO data)
		{
			int i=ActiveSlot(ModuleKind.Safeguard);
			if(i<0) return false;
			int uses=data.GetInt(ConstructModules.ItemTier+i)-2, spent=data.GetInt(ConstructModules.UsedKey+i);
			if(spent>=uses) return false;
			var condition=Integrity(data); condition.y=Value(ModuleKind.Safeguard,i); data.Set(IntegrityKey,condition);
			var handler=GameAccess.FindPlayer(State(data).Handler);
			if(handler) handler.Message(MessageHud.MessageType.Center,"Core Safeguard prevented catastrophic failure.");
			if(spent+1>=uses) ConstructModules.ClearSlot(data,i); else data.Set(ConstructModules.UsedKey+i,spent+1);
			return true;
		}
	}
}
