using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	// Convert only an opted-in network instance, before AnimalAI can register
	// callbacks or RPCs. Never edit a prefab or reinitialize a running BaseAI.
	internal static class PassiveAnimals
	{
		private static readonly AccessTools.FieldRef<Character,BaseAI> brain =
			AccessTools.FieldRefAccess<Character,BaseAI>("m_baseAI");

		private static bool visualGuard, installed;
		internal static bool Ready => installed && visualGuard;

		internal static void Install(Harmony harmony)
		{
			// Probe direct calls before any animal can be disabled.
			try
			{
				System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(PassiveBrain).TypeHandle);
				harmony.PatchAll(typeof(ConsumeVisual));
				if (!visualGuard) return;
				harmony.PatchAll(typeof(AttackSelection));
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning("Passive animals remain native: " + ex.GetBaseException().Message);
				return;
			}
			foreach (var patch in new[]{typeof(Spawn),typeof(Cache),typeof(WaitForPolicy),typeof(Attack),typeof(Target)})
				harmony.PatchAll(patch);
			installed = true;
		}

		[HarmonyPatch(typeof(ZNetScene),"CreateObjects",typeof(List<ZDO>),typeof(List<ZDO>))]
		private static class WaitForPolicy
		{
			private static void Prefix(ZNetScene __instance,ref List<ZDO> __0,ref List<ZDO> __1)
			{
				if (Plugin.Ready || !ZNet.instance || ZNet.instance.IsServer()) return;
				// Leave passive ZDOs for the next normal streaming pass. Never mark
				// them created or mutate the scene's shared current-area lists.
				__0 = Filter(__instance,__0);
				__1 = Filter(__instance,__1);
			}

			private static List<ZDO> Filter(ZNetScene scene,List<ZDO> objects)
			{
				if (objects == null) return null;
				List<ZDO> copy = null;
				for (int i=0;i<objects.Count;i++)
				{
					var data = objects[i];
					var obj = scene.GetPrefab(data.GetPrefab());
					if (obj && obj.GetComponent<AnimalAI>())
					{
						if (copy == null) copy = objects.GetRange(0,i);
					}
					else copy?.Add(data);
				}
				return copy ?? objects;
			}
		}

		[HarmonyPatch(typeof(AnimalAI),"Awake")]
		private static class Spawn
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(AnimalAI __instance)
			{
				if (!Ready || !Plugin.Ready || __instance.GetType()!=typeof(AnimalAI) || !__instance.enabled) return true;
				var view = __instance.GetComponent<ZNetView>();
				var d = view ? view.GetZDO() : null;
				if (d == null || !SpeciesRegistry.TryGet(d.GetPrefab(),out var p) || !p.Rules.PassiveAnimal ||
					p.Rules.Policy!="enable" || SpeciesRegistry.ValidateCreature(__instance.gameObject,true)!=null) return true;
				var body = __instance.GetComponent<Character>();
				if (!BiologyRuntime.Safe(body,d)) return true;
				__instance.enabled = false;
				PassiveBrain replacement;
				try { replacement = __instance.gameObject.AddComponent<PassiveBrain>(); }
				catch (Exception ex)
				{
					Plugin.Log.LogWarning("Unable to attach passive AI: " + ex.GetBaseException().Message);
					__instance.enabled=true;
					return true;
				}
				if (!replacement) { __instance.enabled=true; return true; }
				brain(body) = replacement;
				UnityEngine.Object.Destroy(__instance);
				return false;
			}
		}

		[HarmonyPatch(typeof(Character),"Awake")]
		private static class Cache
		{
			private static void Postfix(Character __instance)
			{
				// Character.Awake can run either side of AnimalAI.Awake. The old
				// component is disabled immediately and removed at frame end.
				if (__instance.GetBaseAI() is AnimalAI && __instance.TryGetComponent<PassiveBrain>(out var active))
					brain(__instance) = active;
			}
		}

		[HarmonyPatch(typeof(MonsterAI),"SelectBestAttack",typeof(Humanoid),typeof(float))]
		private static class AttackSelection
		{
			// Native follow still polls for an attack even after UpdateTarget is suppressed.
			private static bool Prefix(MonsterAI __instance,ref ItemDrop.ItemData __result)
			{
				if (!(__instance is PassiveBrain)) return true;
				__result = null;
				return false;
			}
		}

		[HarmonyPatch(typeof(MonsterAI),"UpdateConsumeItem",typeof(Humanoid),typeof(float))]
		private static class ConsumeVisual
		{
			[HarmonyPriority(Priority.First)]
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
			{
				// Harmony replays this patch when other feeding hooks are installed.
				// A failed match must never break those hooks or stop plugin startup.
				var body = instructions.ToList();
				try
				{
					var guarded = GuardConsumeEffects(body,generator);
					visualGuard = true;
					return guarded;
				}
				catch (InvalidOperationException ex)
				{
					visualGuard = false;
					Plugin.Log.LogWarning("Passive adapter unavailable: " + ex.Message);
					return body;
				}
			}
		}

		// Keep the native search, approach, RemoveOne, feeding callback and target reset.
		// Only the optional humanoid effect and animation require a different body.
		internal static IEnumerable<CodeInstruction> GuardConsumeEffects(IEnumerable<CodeInstruction> instructions,ILGenerator generator)
		{
			var code = instructions.ToList();
			int effect = code.FindIndex(i=>i.opcode==OpCodes.Ldfld && i.operand is FieldInfo f &&
				f.DeclaringType==typeof(Humanoid) && f.Name=="m_consumeItemEffects");
			// HarmonyX and earlier patches can expand argument opcodes or
			// replace the call to RemoveOne. Only match the cosmetic block.
			int start = effect-1;
			int reset = code.FindLastIndex(i=>i.opcode==OpCodes.Stfld && i.operand is FieldInfo f &&
				f.DeclaringType==typeof(MonsterAI) && f.Name=="m_consumeTarget")-2;
			if (start<1 || reset<=effect || !code[start].IsLdarg(1) ||
				!code[reset].IsLdarg(0) || code[reset+1].opcode!=OpCodes.Ldnull ||
				!code.Take(start).Any(i=>i.operand is FieldInfo callback && callback.Name=="m_onConsumedItem") ||
				!code.Skip(effect).Take(reset-effect).Any(i=>i.operand is MethodInfo m && m.Name=="SetTrigger"))
				throw new InvalidOperationException($"Unrecognized meal effects (effect={effect}, reset={reset}).");
			var skip = generator.DefineLabel();
			code[reset].labels.Add(skip);
			var test = new CodeInstruction(OpCodes.Ldarg_1);
			test.labels.AddRange(code[start].labels);
			code[start].labels.Clear();
			var normal = generator.DefineLabel();
			code[start].labels.Add(normal);
			code.InsertRange(start,new[] { test, new CodeInstruction(OpCodes.Brtrue_S,normal),
				new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Isinst,typeof(PassiveBrain)),
				new CodeInstruction(OpCodes.Brtrue,skip) });
			return code;
		}

		[HarmonyPatch(typeof(MonsterAI),"DoAttack",typeof(Character),typeof(bool))]
		private static class Attack
		{
			private static bool Prefix(MonsterAI __instance) => !(__instance is PassiveBrain);
		}

		[HarmonyPatch(typeof(MonsterAI),"UpdateTarget",new[]{typeof(Humanoid),typeof(float),typeof(bool),typeof(bool)},
			new[]{ArgumentType.Normal,ArgumentType.Normal,ArgumentType.Out,ArgumentType.Out})]
		private static class Target
		{
			[HarmonyPriority(Priority.First)]
			private static bool Prefix(MonsterAI __instance,ref bool __2,ref bool __3)
			{
				if (!(__instance is PassiveBrain)) return true;
				__2 = __3 = false;
				return false;
			}
		}
	}

	// Use the normal MonsterAI follow/command path after taming. Wild animals
	// use BaseAI perception and flight, with eating confined to calm idle time.
	internal sealed class PassiveBrain : MonsterAI
	{
		private static readonly FieldInfo[] settings = typeof(BaseAI).GetFields(BindingFlags.Instance|BindingFlags.Public)
			.Where(f=>!f.IsInitOnly && !typeof(Delegate).IsAssignableFrom(f.FieldType) && !f.IsNotSerialized).ToArray();
		// A normal virtual call would re-enter this adapter. Emit a direct call
		// to the exact ancestor method once, with no reflection in the AI loop.
		private static T Native<T>(string name) where T : Delegate
		{
			var signature = typeof(T).GetMethod("Invoke");
			var args = signature.GetParameters().Select(p=>p.ParameterType).ToArray();
			var method = args[0].GetMethod(name,BindingFlags.DeclaredOnly|BindingFlags.Instance|
				BindingFlags.Public|BindingFlags.NonPublic,null,args.Skip(1).ToArray(),null);
			if (method == null || method.ReturnType != signature.ReturnType) throw new MissingMethodException(args[0].Name,name);
			var call = new DynamicMethod("KT_" + name,signature.ReturnType,args,typeof(PassiveBrain),true);
			var il = call.GetILGenerator();
			for (short index=0;index<args.Length;index++) il.Emit(OpCodes.Ldarg,index);
			il.Emit(OpCodes.Call,method);
			il.Emit(OpCodes.Ret);
			return (T)call.CreateDelegate(typeof(T));
		}

		internal static readonly Func<BaseAI,float,bool> tick = Native<Func<BaseAI,float,bool>>("UpdateAI");
		private static readonly Func<MonsterAI,Humanoid,float,bool> eat = Native<Func<MonsterAI,Humanoid,float,bool>>("UpdateConsumeItem");
		private static readonly Action<BaseAI,float,Character> hurt = Native<Action<BaseAI,float,Character>>("OnDamaged");
		private Character threat;
		private float search, danger, safeAfter;
		private bool domestic;

		protected override void Awake()
		{
			var original = GetComponent<AnimalAI>();
			foreach (var field in settings) field.SetValue(this,field.GetValue(original));
			safeAfter = original.m_timeToSafe;
			search = UnityEngine.Random.Range(0f,2f);
			m_attackPlayerObjects = false;
			base.Awake();
		}

		protected override void OnDamaged(float damage, Character attacker)
		{
			hurt(this,damage,attacker);
			if (!m_character.IsTamed()) SetAlerted(true);
		}

		protected override void SetAlerted(bool alert)
		{
			if (alert) danger=0;
			base.SetAlerted(alert);
		}

		public override bool UpdateAI(float dt)
		{
			if (!m_nview || !m_nview.IsValid() || !m_character) return false;
			if (m_character.IsTamed())
			{
				if (!domestic && m_nview.IsOwner())
				{
					domestic=true;
					threat=null;
					SetTargetInfo(ZDOID.None);
					SetAlerted(false);
				}
				return base.UpdateAI(dt);
			}
			if (!tick(this,dt)) return false;
			domestic=false;
			if (m_afraidOfFire && AvoidFire(dt,null,true)) return true;
			search-=dt;
			if (search<=0)
			{
				search=Character.IsCharacterInRange(transform.position,32f) ? 2f : 10f;
				var next=FindEnemy();
				if (next) threat=next;
			}
			if (threat && threat.IsDead()) threat=null;
			if (threat && CanSenseTarget(threat)) SetAlerted(true);
			if (IsAlerted() && (danger+=dt)>safeAfter)
			{
				threat=null;
				SetAlerted(false);
			}
			SetTargetInfo(threat ? threat.GetZDOID() : ZDOID.None);
			if (threat)
			{
				Flee(dt,threat.transform.position);
				threat.OnTargeted(false,false);
			}
			else if (IsAlerted() || !eat(this,m_character as Humanoid,dt)) IdleMovement(dt);
			return true;
		}
	}
}
