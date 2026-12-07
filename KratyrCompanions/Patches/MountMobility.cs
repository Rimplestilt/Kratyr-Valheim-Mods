using System;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class MountMobility
	{
		internal const string BalrondGuid = "balrond.astafaraios.BalrondMountJumping";
		private static bool legacyControls;
		private static Action<Sadle, float> useStamina;
		private static Sadle sprintSaddle;
		private static bool autoSprint;
		private static Leap leap;

		private struct Leap
		{
			internal Character Mount;
			internal Rigidbody Body;
			internal Vector3 Origin, Direction;
			internal MountProfile Profile;
			internal float Expires;
		}

		internal static void Install(Harmony harmony)
		{
			var controls = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetControls));
			var water = AccessTools.DeclaredMethod(typeof(Character), "UpdateWater", new[] { typeof(float) });
			var swimming = AccessTools.DeclaredMethod(typeof(Character), "UpdateSwimming", new[] { typeof(float) });
			var motion = AccessTools.DeclaredMethod(typeof(Character), "UpdateMotion", new[] { typeof(float) });
			var stamina = AccessTools.DeclaredMethod(typeof(Sadle), "UseStamina", new[] { typeof(float) });
			if (controls == null || water == null || swimming == null || motion == null || stamina == null)
				throw new MissingMethodException("Mounted controls, swimming or saddle stamina signature unavailable.");
			useStamina = AccessTools.MethodDelegate<Action<Sadle, float>>(stamina);
			legacyControls = Chainloader.PluginInfos.ContainsKey(BalrondGuid);
			if (legacyControls) Plugin.Log.LogInfo("Using Balrond mounted controls while balrond_mountjump is enabled.");
			harmony.Patch(controls, prefix: Patch(nameof(ControlsPrefix), Priority.First));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Sadle), nameof(Sadle.OnUseStop)), postfix: Patch(nameof(StopSprint)));
			harmony.Patch(water, prefix: Patch(nameof(WaterPrefix)), finalizer: Patch(nameof(WaterFinalizer)));
			harmony.Patch(swimming, prefix: Patch(nameof(SwimmingPrefix)), finalizer: Patch(nameof(SwimmingFinalizer)));
			harmony.Patch(motion, postfix: Patch(nameof(MotionPostfix)));
		}

		private static HarmonyMethod Patch(string name, int priority = Priority.Normal)
			=> new HarmonyMethod(typeof(MountMobility), name) { priority = priority, before = new[] { ProviderCompatibility.Zephyrfit } };

		private static void ControlsPrefix(Player __instance, ref bool jump, ref bool run)
		{
			if (!Plugin.Active || legacyControls || __instance != Player.m_localPlayer || CompanionMenu.IsOpen) return;
			if (__instance.GetDoodadController() is not Sadle saddle || !saddle || !saddle.IsValid())
			{
				Reset();
				return;
			}
			if (sprintSaddle != saddle) { Reset(); sprintSaddle = saddle; }
			if (CreatureTraining.Config.MountSprint.Value.IsDown()) autoSprint = !autoSprint;
			run |= autoSprint;

			var settings = CreatureTraining.Settings;
			if (!jump || !settings.MountJump || __instance.IsDead() || __instance.IsTeleporting()) return;
			var mount = saddle.GetCharacter();
			if (!mount || !mount.IsTamed() || mount.IsFlying() || mount.GetBaseAI()?.m_randomFly == true || mount.IsSwimming()) return;
			jump = false;
			var data = GameAccess.Data(mount);
			long rider = __instance.GetPlayerID();
			// Native saddle control transfers the character ZDO to its rider.
			if (data == null || !data.IsOwner() || rider == 0 || data.GetLong(ZDOVars.s_user, 0L) != __instance.GetZDOID().UserID
				|| __instance.IsEncumbered() || !mount.IsOnGround() || mount.IsTeleporting()) return;
			var profile = CreatureTraining.MountProfileFor(data);
			if (profile.JumpHeight <= 0f) return;
			float cost = Mathf.Clamp(saddle.GetMaxStamina() * 0.05f, 2f, 10f);
			if (saddle.GetStamina() < SpecializationPatches.EffectiveMountCost(saddle, cost)) return;
			float height = profile.Height(CreatureTraining.MountJump(data), CompanionBond.Value(data, rider), settings.JumpBond);
			float original = mount.m_jumpForce;
			try
			{
				mount.m_jumpForce = Mathf.Sqrt(2f * Mathf.Abs(Physics.gravity.y) * height);
				mount.Jump(false);
			}
			finally { mount.m_jumpForce = original; }
			if (mount.IsOnGround()) return;
			useStamina(saddle, cost);
			var body = mount.GetComponent<Rigidbody>();
			if (!body) return;
			var direction = Vector3.ProjectOnPlane(mount.transform.forward, Vector3.up).normalized;
			var velocity = direction * profile.ForwardLimit(0f, Time.fixedDeltaTime);
			velocity.y = body.linearVelocity.y;
			body.linearVelocity = velocity;
			leap = new Leap { Mount = mount, Body = body, Origin = body.position, Direction = direction,
				Profile = profile, Expires = Time.unscaledTime + 6f };
		}

		private static void MotionPostfix(Character __instance, float __0)
		{
			if (leap.Mount != __instance) return;
			if (!Plugin.Active || !leap.Body || Time.unscaledTime >= leap.Expires || !__instance.HaveRider()
				|| __instance.IsOnGround() || __instance.IsSwimming() || __instance.IsTeleporting() || __instance.IsDead()
				|| GameAccess.Data(__instance)?.IsOwner() != true)
			{
				leap = default;
				return;
			}
			// Keep native gravity, collisions and lateral steering. Limit only travel along the launch direction.
			float travelled = Vector3.Dot(leap.Body.position - leap.Origin, leap.Direction);
			float limit = leap.Profile.ForwardLimit(travelled, __0);
			var velocity = leap.Body.linearVelocity;
			float over = Vector3.Dot(velocity, leap.Direction) - limit;
			if (over > 0f) leap.Body.linearVelocity = velocity - leap.Direction * over;
		}

		private static void StopSprint(Sadle __instance)
		{
			if (sprintSaddle == __instance) Reset();
		}

		internal static void Reset()
		{
			sprintSaddle = null;
			autoSprint = false;
			leap = default;
		}

		private static ZDO SwimmingData(Character creature)
		{
			if (!Plugin.Active || creature.IsPlayer() || !creature.IsTamed()) return null;
			var data = GameAccess.Data(creature);
			return data?.IsOwner() == true ? data : null;
		}

		private static void WaterPrefix(Character __instance, out bool __state)
		{
			__state = false;
			if (__instance.m_canSwim || !__instance.InLiquid() || SwimmingData(__instance) is not ZDO data) return;
			bool mount = CreatureTraining.Settings.MountSwim && __instance.HaveRider() && CreatureTraining.MountProfileFor(data).SwimSpeed > 0f;
			if (!mount && CreatureTraining.TraitBonus(data, TraitEffect.SwimAcceleration) <= 0f) return;
			__state = true;
			__instance.m_canSwim = true;
		}

		private static void WaterFinalizer(Character __instance, bool __state)
		{
			if (__state) __instance.m_canSwim = false;
		}

		private static void SwimmingPrefix(Character __instance, out (bool Changed, float Speed, float Acceleration) __state)
		{
			__state = default;
			if (SwimmingData(__instance) is not ZDO data) return;
			var profile = CreatureTraining.Settings.MountSwim && __instance.HaveRider() ? CreatureTraining.MountProfileFor(data) : default;
			float acceleration = CreatureTraining.TraitBonus(data, TraitEffect.SwimAcceleration);
			if (profile.SwimSpeed <= 0f && acceleration <= 0f) return;
			__state = (true, __instance.m_swimSpeed, __instance.m_swimAcceleration);
			__instance.m_swimSpeed = profile.SwimSpeed > 0f ? profile.Swimming(CreatureTraining.MountSwim(data))
				: Math.Max(1f, __instance.m_swimSpeed) * (1f + CreatureTraining.TraitBonus(data, TraitEffect.SwimSpeed));
			__instance.m_swimAcceleration *= 1f + acceleration;
		}

		private static void SwimmingFinalizer(Character __instance, (bool Changed, float Speed, float Acceleration) __state)
		{
			if (!__state.Changed) return;
			__instance.m_swimSpeed = __state.Speed;
			__instance.m_swimAcceleration = __state.Acceleration;
		}
	}
}
