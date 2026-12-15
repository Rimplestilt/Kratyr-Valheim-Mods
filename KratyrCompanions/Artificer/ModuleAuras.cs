using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ModuleAuras
	{
		private sealed class Sample
		{
			internal float Next, NextHeal;
			internal readonly float[] Values = new float[7];
			internal Construct Protector;
		}
		private static readonly ConditionalWeakTable<Character,Sample> samples = new();
		private static readonly ModuleKind[] kinds = { ModuleKind.HasteRune, ModuleKind.VitalityRune, ModuleKind.Tempering,
			ModuleKind.Binding, ModuleKind.Weakening, ModuleKind.Eitr, ModuleKind.Sacrificial };
		private static readonly int HasteIndex=Array.IndexOf(kinds,ModuleKind.HasteRune), BindingIndex=Array.IndexOf(kinds,ModuleKind.Binding);
		private static readonly System.Collections.Generic.HashSet<Construct> sources = new();
		private static readonly Collider[] near = new Collider[96];
		private static readonly int mask=LayerMask.GetMask("character","character_net","character_noenv");
		private static Sample For(Character target)
		{
			var sample=samples.GetOrCreateValue(target);
			if(Time.time<sample.Next) return sample;
			sample.Next=Time.time+1f; sample.Protector=null; Array.Clear(sample.Values,0,sample.Values.Length);
			bool companion=GameAccess.IsCompanion(GameAccess.Data(target));
			int count=Physics.OverlapSphereNonAlloc(target.transform.position,8f,near,mask,QueryTriggerInteraction.Collide);
			sources.Clear();
			for(int n=0;n<count;n++)
			{
				var source=near[n].GetComponentInParent<Construct>();
				if(!source || !sources.Add(source) || !source.Body || source.Body==target || source.Body.IsDead() || !Construct.Valid(source.Data)) continue;
				bool enemy=BaseAI.IsEnemy(source.Body,target);
				float distance=(source.transform.position-target.transform.position).sqrMagnitude;
				if (enemy && (distance > 36f || target.IsPlayer() || companion || target.IsBoss())) continue;
                if (!enemy && (distance > 64f || (!companion && !target.IsPlayer()))) continue;
                var data = source.Data;
                int matched = 0;
                for (int slot = 0; slot < ConstructPockets.ModuleSlots; slot++)
                {
                    var kind = ConstructModules.Kind(data, slot);
                    int j = Array.IndexOf(kinds, kind);
                    if (j < 0 || (matched & (1 << j)) != 0) continue;
					bool hostile=kind is ModuleKind.Binding or ModuleKind.Weakening;
					if(hostile!=enemy) continue;
					if(!hostile && (kind==ModuleKind.Eitr ? !target.IsPlayer() || target.GetMaxEitr()<=0 : !companion)) continue;
					if(kind==ModuleKind.Sacrificial && (source.Body.GetHealthPercentage()<=.2f || !source.Data.IsOwner())) continue;
					if (data.GetBool(ConstructModules.OffKey + slot) || ConstructModules.Condition(data, slot) <= 0) continue;
					matched |= 1 << j;
					float value=source.Value(kind,slot)*.01f;
					if(value<=sample.Values[j]) continue;
					sample.Values[j]=value;
					if(kind==ModuleKind.Sacrificial) sample.Protector=source;
				}
			}
			sources.Clear();
			return sample;
		}
		internal static float Value(Character target,ModuleKind kind) => target && Construct.Loaded>0 ? For(target).Values[Array.IndexOf(kinds,kind)] : 0;
		internal static void Speed(Character ___m_character,ref float __0)
		{
			if (Construct.Loaded==0 || !___m_character) return;
			var sample=For(___m_character);
			__0*=1f+sample.Values[HasteIndex]-sample.Values[BindingIndex];
			if (___m_character.TryGetComponent<Construct>(out var golem))
				__0 *= 1f + golem.RegroupSpeed;
		}
		internal static void ShareDamage(Character target,ref HitData hit)
		{
			if(!target || !Construct.DirectHit(hit) || Construct.Loaded==0 || GameAccess.Data(target)?.IsOwner()!=true) return;
			var attacker=hit.GetAttacker();
			float weaken=Value(attacker,ModuleKind.Weakening);
			var aura=For(target);
			float redirect=aura.Values[6];
			var source=aura.Protector;
			if (!source || source.Body.IsDead() || !source.Data.IsOwner() || source.Body.GetHealthPercentage()<=.2f || source.ActiveSlot(ModuleKind.Sacrificial)<0) redirect=0;
			if(weaken<=0 && redirect<=0) return;
			hit=hit.Clone();
			hit.m_damage.Modify(1f-weaken);
			if(redirect>0)
			{
				float amount=hit.GetTotalDamage()*redirect;
				if (amount<=0) return;
				source.Body.SetHealth(Mathf.Max(0,source.Body.GetHealth()-amount));
				source.RecordDamage(amount);
				hit.m_damage.Modify(1f-redirect);
			}
		}
		internal static void Regenerate(Character __instance,float __0)
		{
			if(Construct.Loaded==0 || !__instance || __instance.IsDead() || __0<=0 || __instance.GetHealth()>=__instance.GetMaxHealth() || GameAccess.Data(__instance)?.IsOwner()!=true) return;
			var sample=For(__instance);
			if(Time.time<sample.NextHeal) return;
			sample.NextHeal=Time.time+1f;
			float rate=sample.Values[1];
			if(rate>0) __instance.Heal(__instance.GetMaxHealth()*rate/60f,false);
		}
	}
}
