using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class FadingPatches
	{
		private static readonly ConditionalWeakTable<Character, Immobilized> frozen = new ConditionalWeakTable<Character, Immobilized>();
		// Main-thread upper bound. If a weak key disappears without OnDestroy, only the fast path is lost.
		private static int frozenCount;
		private static readonly ConditionalWeakTable<Character, Revived> resumed = new ConditionalWeakTable<Character, Revived>();
		[ThreadStatic] private static Character committing;
		private static Action<Character> checkDeath;
		private static AccessTools.FieldRef<Humanoid, Attack> currentAttack;
		private static AccessTools.FieldRef<ZSyncTransform, bool> syncGravity;
		internal static bool Available { get; private set; }

		private sealed class Immobilized
		{
			internal Rigidbody Body;
			internal bool Kinematic, Gravity, SyncGravity, Drake, SurfaceReady;
			internal WaterVolume Water;
			internal float NextProbe, Floor = float.NegativeInfinity, Surface = float.NegativeInfinity;
			internal bool? Owner;
			internal RigidbodyConstraints Constraints;
			internal PhysicsMaterial Material;
			internal float StaticFriction, DynamicFriction;
			internal PhysicsMaterialCombine FrictionCombine;
			internal ZSyncTransform Sync;
			internal readonly List<(Animator Animator, bool KeepState, bool WriteDefaults)> Animators =
				new List<(Animator, bool, bool)>();
		}
		private sealed class Revived { internal double Until; }

		internal static void Install(Harmony harmony)
		{
			try
			{
				var death = AccessTools.DeclaredMethod(typeof(Character), "CheckDeath", Type.EmptyTypes);
				checkDeath = AccessTools.MethodDelegate<Action<Character>>(death);
				currentAttack = AccessTools.FieldRefAccess<Humanoid, Attack>("m_currentAttack");
				syncGravity = AccessTools.FieldRefAccess<ZSyncTransform, bool>("m_useGravity");
				Hook(typeof(Character), nameof(Character.SetHealth), new[] { typeof(float) }, nameof(Health));
				Hook(typeof(Character), "CheckDeath", Type.EmptyTypes, nameof(CheckDeath));
				Hook(typeof(Character), nameof(Character.OnDeath), Type.EmptyTypes, nameof(NativeDeath));
				var destroy = AccessTools.DeclaredMethod(typeof(Character), "OnDestroy", Type.EmptyTypes);
				if (destroy != null) harmony.Patch(destroy, postfix: new HarmonyMethod(typeof(FadingPatches), nameof(ForgetFrozen)));
				harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), nameof(Character.OnDeath), Type.EmptyTypes),
					postfix: new HarmonyMethod(typeof(FadingPatches), nameof(AfterNativeDeath)));
				Hook(typeof(Character), "CustomFixedUpdate", new[] { typeof(float) }, nameof(CharacterFixedUpdate));
				Hook(typeof(Humanoid), "CustomFixedUpdate", new[] { typeof(float) }, nameof(FixedUpdate));
				Hook(typeof(Character), "RPC_Damage", new[] { typeof(long), typeof(HitData) }, nameof(NetworkDamage));
				Hook(typeof(Character), nameof(Character.ApplyDamage), new[] { typeof(HitData), typeof(bool), typeof(bool), typeof(HitData.DamageModifier) }, nameof(Damage));
				// A lethal hit can start Fading mid-RPC, before native elemental follow-ups dereference their status effects.
				foreach (string elemental in new[] { "AddFireDamage", "AddSpiritDamage", "AddPoisonDamage", "AddFrostDamage", "AddLightningDamage" })
					Hook(typeof(Character), elemental, new[] { typeof(float), typeof(short) }, nameof(CharacterAction));
				Hook(typeof(Character), "RPC_Heal", new[] { typeof(long), typeof(float), typeof(bool) }, nameof(CharacterAction));
				Hook(typeof(Character), nameof(Character.ApplyPushback), new[] { typeof(Vector3), typeof(float) }, nameof(CharacterAction));
				Hook(typeof(Attack), nameof(Attack.OnAttackTrigger), Type.EmptyTypes, nameof(AttackAction));
				Hook(typeof(Attack), nameof(Attack.Update), new[] { typeof(float) }, nameof(AttackAction));
				Hook(typeof(Humanoid), nameof(Humanoid.StartAttack), new[] { typeof(Character), typeof(bool) }, nameof(CharacterAction));
				foreach (var ai in new[] { typeof(MonsterAI), typeof(AnimalAI), typeof(BaseAI) })
					Hook(ai, nameof(BaseAI.UpdateAI), new[] { typeof(float) }, nameof(AiAction));
				Hook(typeof(BaseAI), nameof(BaseAI.IsEnemy), new[] { typeof(Character), typeof(Character) }, nameof(Targets));
				Hook(typeof(BaseAI), nameof(BaseAI.CanSenseTarget), new[] { typeof(Character), typeof(bool) }, nameof(Sense));
				Hook(typeof(Tameable), nameof(Tameable.Update), Type.EmptyTypes, nameof(TameAction));
				Hook(typeof(Tameable), nameof(Tameable.UseItem), new[] { typeof(Humanoid), typeof(ItemDrop.ItemData) }, nameof(TameAction));
				Hook(typeof(Tameable), nameof(Tameable.Interact), new[] { typeof(Humanoid), typeof(bool), typeof(bool) }, nameof(Interact));
				Hook(typeof(Tameable), "OnConsumedItem", new[] { typeof(ItemDrop) }, nameof(TameAction));
				Hook(typeof(Tameable), "RPC_UnSummon", new[] { typeof(long) }, nameof(Unsummon));
				Hook(typeof(Procreation), "Procreate", Type.EmptyTypes, nameof(ProcreationAction));
				Hook(typeof(Sadle), "RPC_RequestControl", new[] { typeof(long), typeof(long) }, nameof(SaddleAction));
				Hook(typeof(Sadle), "UpdateStamina", new[] { typeof(float) }, nameof(SaddleAction));
				Hook(typeof(Sadle), "UseStamina", new[] { typeof(float) }, nameof(SaddleAction));
				Hook(typeof(Sadle), nameof(Sadle.Interact), new[] { typeof(Humanoid), typeof(bool), typeof(bool) }, nameof(SaddleInteract));
				Hook(typeof(Sadle), nameof(Sadle.UseItem), new[] { typeof(Humanoid), typeof(ItemDrop.ItemData) }, nameof(SaddleAction));
				Hook(typeof(SEMan), nameof(SEMan.AddStatusEffect), new[] { typeof(StatusEffect), typeof(bool), typeof(int), typeof(float), typeof(short) }, nameof(AddEffect));
				Hook(typeof(SEMan), nameof(SEMan.AddStatusEffect), new[] { typeof(int), typeof(bool), typeof(int), typeof(float), typeof(short) }, nameof(AddEffectByHash));
				Hook(typeof(SEMan), "Internal_AddStatusEffect", new[] { typeof(int), typeof(bool), typeof(int), typeof(float), typeof(short) }, nameof(AddEffectByHash));
				Hook(typeof(SEMan), nameof(SEMan.Update), new[] { typeof(ZDO), typeof(float) }, nameof(StatusUpdate));
				Available = true;
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Fading disabled because its native hooks could not be verified. " + ex.Message); }
			try
			{
				var names = new HarmonyMethod(typeof(FadingPatches), nameof(RedHudName)) { priority = Priority.Last };
				harmony.Patch(AccessTools.DeclaredMethod(typeof(EnemyHud), "UpdateHuds", new[] { typeof(Player), typeof(Sadle), typeof(float) }), transpiler: names);
				var sex = AccessTools.TypeByName("Zephyrfit.Taming.OverheadSex");
				var provider = sex == null ? null : AccessTools.DeclaredMethod(sex, "Postfix", new[] { typeof(EnemyHud) });
				if (provider?.IsStatic == true && provider.ReturnType == typeof(void)) harmony.Patch(provider, transpiler: names);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Fading overhead names unavailable. " + ex.Message); }

			void Hook(Type type, string method, Type[] arguments, string patch)
			{
				var target = AccessTools.DeclaredMethod(type, method, arguments);
				if (target == null) throw new MissingMethodException(type.Name, method);
				harmony.Patch(target, prefix: new HarmonyMethod(typeof(FadingPatches), patch)
				{ priority = Priority.First, before = new[] { ProviderCompatibility.Zephyrfit, ProgressionPatches.EpicLootGuid } });
			}
		}

		internal static readonly Color FadingNameColor = new Color32(255, 123, 116, 255);
		internal static readonly Color RestingNameColor = new Color32(137, 220, 146, 255);
		internal static readonly Color GuardianNameColor = new Color32(133, 221, 255, 255);
		internal static string RedName(string name) => "<color=#ff7b74>" + name + "</color>";
		private sealed class TimedName
		{
			internal int Seconds;
			internal string Name, Color, Text;
		}
		private static readonly ConditionalWeakTable<Character,TimedName> timedNames=new();
		private static string WorldName(Character creature)
		{
			string name = creature.GetHoverName();
			var data = GameAccess.Data(creature);
			var timer=data==null ? default : SummonLifetime.View(data.m_uid);
			string color=CompanionFading.Blocking(data) || LeadershipAbilities.EnrageRank(data)>0 ? "#ff7b74"
				: timer.Sustained ? SummonLifetime.SustainingHex : LeadershipAbilities.GuardianRank(data)>0 ? "#85ddff"
				: CompanionNetwork.Resting(data) ? "#89dc92" : null;
			if (!timer.Managed) return color==null ? name : $"<color={color}>{name}</color>";
			var cached=timedNames.GetOrCreateValue(creature);
			int seconds=timer.Seconds;
			if (cached.Text!=null && cached.Name==name && cached.Color==color && cached.Seconds==seconds) return cached.Text;
			cached.Name=name;
			cached.Seconds=seconds;
			cached.Color=color;
			string title=color==null ? name : $"<color={color}>{name}</color>";
			string ink=SummonLifetimeRules.RedTimer(seconds) ? "#ff5757" : "#ffe2a6";
			return cached.Text=$"{title}  <color={ink}>{timer.Countdown}</color>";
		}
		private static IEnumerable<CodeInstruction> RedHudName(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var original = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.GetHoverName), Type.EmptyTypes);
			if (code.Count(i => i.Calls(original)) != 1) return code;
			var call = code.Single(i => i.Calls(original));
			call.opcode = OpCodes.Call;
			call.operand = AccessTools.DeclaredMethod(typeof(FadingPatches), nameof(WorldName));
			return code;
		}

		private static bool Health(Character __instance, ref float __0)
		{
			if (!Plugin.Active || committing == __instance) return true;
			if (KeeperTools.Protected(__instance) && __0 < __instance.GetHealth()) return false;
			var data = GameAccess.Data(__instance);
			if (__instance is Player player)
			{
				CompanionFading.PlayerHealthChanging(player, data, __0);
				return true;
			}
			if (CompanionFading.Blocking(data)) return false;
			if (__0 <= 0f && data?.IsOwner() == true && !__instance.IsDead() && __instance.GetHealth() > 0f)
			{
				MemorialLoss.Capture(__instance,data);
				WardenRations.Interrupt(data);
				if (CompanionFading.RecordCooldownDeath(data)) return true;
				if (CompanionFading.Fatal(data)) __0 = CompanionFading.FadingHealth;
			}
			return true;
		}
		private static bool CheckDeath(Character __instance)
		{
			if (!Plugin.Active || committing == __instance) return true;
			var data = GameAccess.Data(__instance);
			if (CompanionFading.Blocking(data)) return false;
			if (!__instance.IsPlayer() && !__instance.IsDead() && __instance.GetHealth() <= 0f && data?.IsOwner() == true)
			{
				WardenRations.Interrupt(data);
				if (CompanionFading.RecordCooldownDeath(data)) return false;
				if (!CompanionFading.Fatal(data)) return true;
				committing = __instance;
				try { __instance.SetHealth(CompanionFading.FadingHealth); }
				finally { committing = null; }
				return false;
			}
			return true; // Blocking was checked above, before the fatal branch.
		}
		private static bool NativeDeath(Character __instance, out (ZDO Creature, long Token) __state)
		{
			__state = default;
			var data = GameAccess.Data(__instance);
			var view = data == null ? default : CompanionFading.Inspect(data.m_uid);
			if (view.Stage != FadingStage.Lost) return committing == __instance || !CompanionFading.Blocking(data);
			if (view.Unsummon || !data.IsOwner() || data.GetLong(CompanionFading.DeathReceiptKey, 0L) == view.Token) return false;
			__state = (data, view.Token);
			return true;
		}
		private static void AfterNativeDeath(bool __runOriginal, (ZDO Creature, long Token) __state)
		{
			var data = __state.Creature;
			if (!__runOriginal || data?.IsOwner() != true || ZDOMan.instance?.GetZDO(data.m_uid) != data) return;
			data.Set(CompanionFading.DeathReceiptKey, __state.Token);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}
		private static bool Interact(Tameable __instance, Humanoid __0, bool __1, ref bool __result)
		{
			if (!CompanionFading.Blocking(__instance)) return true;
			__result = __0 is Player player && CompanionFading.Interact(__instance, player, __1);
			return false;
		}
		private static bool CharacterAction(Character __instance) => !CompanionFading.Blocking(__instance);
		private static bool TameAction(Tameable __instance) => !CompanionFading.Blocking(__instance);
		private static bool AiAction(BaseAI __instance) => !CompanionFading.Blocking(__instance);
		private static bool SaddleAction(Sadle __instance) => !CompanionFading.Blocking(__instance.GetCharacter());
		private static bool SaddleInteract(Sadle __instance, Humanoid __0, bool __1, ref bool __result)
		{
			var mount = __instance.GetCharacter();
			if (!CompanionFading.Blocking(mount)) return true;
			var tame = mount.GetComponent<Tameable>();
			__result = tame && __0 is Player player && CompanionFading.Interact(tame, player, __1);
			return false;
		}
		private static bool ProcreationAction(Procreation __instance) => !CompanionFading.Blocking(__instance);
		private static bool AttackAction(Humanoid ___m_character) => !CompanionFading.Blocking(___m_character);
		private static bool StatusUpdate(Character ___m_character) => !CompanionFading.Blocking(___m_character);
		private static bool Targets(Character __0, Character __1) => CharacterAction(__0) && CharacterAction(__1);
		private static bool Sense(BaseAI __instance, Character __0) => AiAction(__instance) && CharacterAction(__0);
		private static bool Unsummon(Tameable __instance)
		{
			var data = GameAccess.Data(__instance);
			return !CompanionFading.Blocking(data) || CompanionFading.Inspect(data.m_uid).Unsummon;
		}
		private static bool Damage(Character __instance, HitData __0) => !KeeperTools.Protected(__instance) && CharacterAction(__instance)
			&& (__0 == null || CharacterAction(__0.GetAttacker())) && !Residual(__instance, __0);
		private static bool NetworkDamage(Character __instance, HitData __1) => Damage(__instance, __1);
		private static bool Residual(Character creature, HitData hit) => hit != null && resumed.TryGetValue(creature, out var revived)
			&& Time.realtimeSinceStartupAsDouble < revived.Until && (hit.m_hitType == HitData.HitType.Burning || hit.m_hitType == HitData.HitType.Poisoned
				|| hit.m_hitType == HitData.HitType.Freezing || hit.m_hitType == HitData.HitType.Smoke);
		private static bool AddEffect(StatusEffect __0, Character ___m_character) => !Temporary(__0) || !CompanionFading.Blocking(___m_character);
		private static bool AddEffectByHash(int __0, SEMan __instance, Character ___m_character)
		{
			if (!CompanionFading.Blocking(___m_character)) return true;
			var effect = __instance.GetStatusEffect(__0);
			if (!effect && ObjectDB.instance) effect = ObjectDB.instance.GetStatusEffect(__0);
			return !Temporary(effect);
		}
		private static bool Temporary(StatusEffect effect) => effect && (effect.m_ttl > 0f || effect is SE_Poison || effect is SE_Burning);

		// Humanoid runs the gate before equipment and then calls the Character base method.
		// Do not process the same healing, payment and thaw twice in one physics step.
		private static bool CharacterFixedUpdate(Character __instance) => __instance is Humanoid || FixedUpdate(__instance);

		private static bool FixedUpdate(Character __instance)
		{
			if (!Plugin.Active || __instance.IsPlayer()) return true;
			var data = GameAccess.Data(__instance);
			if (data == null) { Thaw(__instance); return true; }
			bool trace = PerformanceTrace.Sampling;
			using (trace ? PerformanceTrace.Measure("WardenRations.Update") : default)
				WardenRations.Update(__instance, data);
			using (trace ? PerformanceTrace.Measure("SummonActions.UpdateHealing") : default)
				SummonActions.UpdateHealing(__instance, data);
			using (trace ? PerformanceTrace.Measure("WardenRevivalDuty.ReportPayment") : default)
				WardenRevivalDuty.ReportPayment(data);
			var view = CompanionFading.PhysicsState(data, out bool blocking);
			if (view.Stage == FadingStage.Lost && !view.Unsummon)
			{
				Thaw(__instance);
				if (data.GetLong(CompanionFading.DeathReceiptKey, 0L) == view.Token) return false;
				if (data.IsOwner() && !__instance.IsDead()) FinishDeath(__instance);
				return true;
			}
			if (!blocking)
			{
				Thaw(__instance);
				if (data.IsOwner())
				{
					if (UnityEngine.Time.fixedTime%1f<UnityEngine.Time.fixedDeltaTime && data.GetLong(ZDOVars.s_user)!=0)
						CreatureHistory.Travel(__instance,data);
					if (data.GetLong(CompanionFading.MarkerHash, 0L) != 0L) data.Set(CompanionFading.MarkerKey, 0L);
					if (CompanionFading.FailedFatalOnOwner(data))
					{
						FinishDeath(__instance);
						return false;
					}
				}
				return true;
			}
			Freeze(__instance);
			if (data?.IsOwner() != true) return false;
			if (view.Blocked)
			{
				if (view.Stage == FadingStage.Fading || view.Stage == FadingStage.Restoring)
					LeadershipAbilities.ReleaseFadingHold(__instance, data);
				if(data.GetLong("KC.Bio.Down")!=view.Token)
				{
					data.Set("KC.Bio.Down",view.Token);
					CreatureHistory.ObserveLow(__instance,data,0,true);
				}
				if (data.GetLong(CompanionFading.MarkerKey, 0L) != view.Token)
				{
					data.Set(CompanionFading.MarkerKey, view.Token);
				}
				if (data.GetLong(CompanionFading.PendingKey, 0L) != 0L) data.Set(CompanionFading.PendingKey, 0L);
				if (view.Stage == FadingStage.Fading && __instance.GetHealth() != CompanionFading.FadingHealth)
					data.Set(ZDOVars.s_health, CompanionFading.FadingHealth);
			}
			if (view.Stage == FadingStage.Restoring && data.GetLong(CompanionFading.AppliedKey, 0L) != view.Token)
			{
				ClearEffects(__instance);
				committing = __instance;
				try
				{
					TamedProgression.Refresh(__instance, view.RestoredHealth);
					__instance.SetHealth(__instance.GetMaxHealth() * view.RestoredHealth);
					MemorialLoss.Clear(data);
					data.Set(CompanionFading.AppliedKey, view.Token);
					CreatureHistory.ObserveLow(__instance,data,0,true);
					CreatureHistory.RecordRevival(data);
					CreatureTraining.RecordRevival(__instance, data);
					data.Set(CompanionFading.PendingKey, 0L);
					ZDOMan.instance.ForceSendZDO(data.m_uid);
					resumed.GetOrCreateValue(__instance).Until = Time.realtimeSinceStartupAsDouble + 1d;
				}
				finally { committing = null; }
			}
			return false;
		}
		private static void FinishDeath(Character creature)
		{
			committing = creature;
			try { creature.SetHealth(0f); checkDeath(creature); }
			finally { committing = null; }
		}
		private static void ClearEffects(Character creature)
		{
			var manager = creature.GetSEMan();
			if (manager == null) return;
			var effects = manager.GetStatusEffects().ToArray();
			foreach (var effect in effects)
				if (Temporary(effect)) manager.RemoveStatusEffect(effect, true);
		}
		private static int drakeFloorMask;
		private static readonly RaycastHit[] driftHits = new RaycastHit[32];
		private static void DriftDown(Immobilized memory)
		{
			var body = memory.Body;
			// The owner advances the body itself. Flight controllers, sleeping bodies and
			// collisions with a rider cannot cancel a velocity-only descent.
			if (!body.isKinematic) body.isKinematic = true;
			body.useGravity = false;
			var point = body.position;
			if (Time.time >= memory.NextProbe)
			{
				memory.NextProbe = Time.time + .1f;
				if (drakeFloorMask == 0)
					drakeFloorMask = LayerMask.GetMask("terrain", "piece", "Default", "static_solid", "Default_small", "vehicle");
				memory.SurfaceReady = false;
				memory.Floor = memory.Surface = float.NegativeInfinity;
				// Wait for the terrain on reload instead of stepping through an unloaded zone.
				if (!ZoneSystem.instance || !ZoneSystem.instance.IsZoneLoaded(point)) return;
				int count = Physics.RaycastNonAlloc(point + Vector3.up * .18f, Vector3.down, driftHits,
					3f, drakeFloorMask, QueryTriggerInteraction.Ignore);
				if (count == driftHits.Length) return;
				for (int i = 0; i < count; ++i)
				{
					var hit = driftHits[i];
					if (hit.rigidbody == body || hit.collider.transform.IsChildOf(body.transform)
						|| hit.collider.GetComponentInParent<Character>()) continue;
					memory.Floor = Mathf.Max(memory.Floor, hit.point.y);
				}
				if (point.y <= ZoneSystem.instance.m_waterLevel + 4f)
					memory.Surface = Floating.GetWaterLevel(point, ref memory.Water);
				memory.SurfaceReady = true;
			}
			if (!memory.SurfaceReady) return;
			bool water = memory.Surface > memory.Floor && memory.Surface > -9999f;
			float height = water ? memory.Surface : memory.Floor;
			float step = FadingRules.DrakeStep(point.y - height, water, Time.fixedDeltaTime);
			if (step != 0f) body.MovePosition(point + Vector3.up * step);
		}

		private static void Freeze(Character creature)
		{
			if (!frozen.TryGetValue(creature, out var memory))
			{
				memory = new Immobilized { Body = creature.GetComponent<Rigidbody>(), Sync = creature.GetComponent<ZSyncTransform>(),
					Drake = FollowerNavigation.Drake(GameAccess.Data(creature))
						|| creature.name.StartsWith("BMP_HatchlingFriendly(", StringComparison.OrdinalIgnoreCase)
						|| creature.name.StartsWith("Hatchling(", StringComparison.OrdinalIgnoreCase) };
				frozen.Add(creature, memory);
				frozenCount++;
				if (memory.Body)
				{
					memory.Kinematic = memory.Body.isKinematic;
					memory.Gravity = memory.Body.useGravity;
					memory.Constraints = memory.Body.constraints;
				}
				// Native movement no longer updates friction while Fading. Use the grip of an idle creature.
				if (creature.GetComponent<CapsuleCollider>() is CapsuleCollider collider && collider.material is PhysicsMaterial material)
				{
					memory.Material = material;
					memory.StaticFriction = material.staticFriction;
					memory.DynamicFriction = material.dynamicFriction;
					memory.FrictionCombine = material.frictionCombine;
					material.staticFriction = material.dynamicFriction = 0.8f;
					material.frictionCombine = PhysicsMaterialCombine.Maximum;
				}
				if (memory.Sync) memory.SyncGravity = syncGravity(memory.Sync);
				foreach (var animator in creature.GetComponentsInChildren<Animator>())
				{
					if (!animator.enabled) continue;
					memory.Animators.Add((animator, animator.keepAnimatorStateOnDisable, animator.writeDefaultValuesOnDisable));
					animator.keepAnimatorStateOnDisable = true;
					animator.writeDefaultValuesOnDisable = false;
					animator.enabled = false;
				}
				if (Player.m_localPlayer && Player.m_localPlayer.GetDoodadController() is Sadle saddle && saddle.GetCharacter() == creature)
					Player.m_localPlayer.StopDoodadControl();
			}
			bool owner = GameAccess.Data(creature)?.IsOwner() == true;
			if (memory.Owner == owner)
			{
				if (owner && memory.Drake && memory.Body)
				{
					DriftDown(memory);
					return;
				}
				// Keep collision response and falling, but bleed off horizontal pushes that walking would normally absorb.
				if (owner && memory.Body && !memory.Body.IsSleeping())
				{
					var velocity = memory.Body.linearVelocity;
					float retention = 1f / (1f + 8f * Time.fixedDeltaTime);
					memory.Body.linearVelocity = new Vector3(velocity.x * retention, velocity.y, velocity.z * retention);
				}
				return;
			}
			memory.Owner = owner;
			if (owner)
			{
				creature.StopMovement();
				if (creature is Humanoid humanoid && currentAttack != null)
				{
					currentAttack(humanoid)?.Stop();
					currentAttack(humanoid) = null;
				}
				var ai = creature.GetBaseAI();
				if (ai) ai.StopMoving();
				if (ai is MonsterAI monster) BehaviorPatches.ClearTargets(monster);
				ClearEffects(creature);
			}
			if (memory.Sync) syncGravity(memory.Sync) = owner && !memory.Drake;
			if (memory.Body)
			{
				memory.Body.constraints = (memory.Constraints & ~RigidbodyConstraints.FreezePosition) | RigidbodyConstraints.FreezeRotation;
				memory.Body.isKinematic = !owner || memory.Drake;
				memory.Body.useGravity = owner && !memory.Drake;
				if (owner)
				{
					if (!memory.Drake)
					{
						memory.Body.linearVelocity = Vector3.zero;
						memory.Body.angularVelocity = Vector3.zero;
					}
					else
					{
						memory.NextProbe = 0f;
						DriftDown(memory);
					}
				}
			}
		}
		private static void ForgetFrozen(Character __instance)
		{
			if (frozenCount != 0 && frozen.Remove(__instance)) frozenCount--;
		}
		private static void Thaw(Character creature)
		{
			if (frozenCount == 0 || !frozen.TryGetValue(creature, out var memory)) return;
			ForgetFrozen(creature);
			if (memory.Sync) syncGravity(memory.Sync) = memory.SyncGravity;
			if (memory.Body)
			{
				memory.Body.isKinematic = memory.Kinematic;
				if (memory.Drake && memory.Owner == true && !memory.Body.isKinematic)
					memory.Body.linearVelocity = Vector3.zero;
				memory.Body.useGravity = memory.Gravity;
				memory.Body.constraints = memory.Constraints;
			}
			if (memory.Material)
			{
				memory.Material.staticFriction = memory.StaticFriction;
				memory.Material.dynamicFriction = memory.DynamicFriction;
				memory.Material.frictionCombine = memory.FrictionCombine;
			}
			foreach (var (animator, keepState, writeDefaults) in memory.Animators)
			{
				if (!animator) continue;
				animator.enabled = true;
				animator.keepAnimatorStateOnDisable = keepState;
				animator.writeDefaultValuesOnDisable = writeDefaults;
			}
		}
	}
}
