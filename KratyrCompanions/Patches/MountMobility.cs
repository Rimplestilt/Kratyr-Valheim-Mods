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
			=> new HarmonyMethod(typeof(MountMobility), name) { priority = priority, before = name == nameof(ControlsPrefix)
				? new[] { ProviderCompatibility.Zephyrfit, "blacks7ar.MagicPlugin" }
				: new[] { ProviderCompatibility.Zephyrfit } };

		private static void ControlsPrefix(Player __instance, ref bool jump, ref bool run)
		{
			if (!Plugin.Active || legacyControls || __instance != Player.m_localPlayer || CompanionMenu.IsOpen) return;
			if (__instance.GetDoodadController() is not Sadle saddle || !saddle || !saddle.IsValid())
			{
				Reset();
				return;
			}
			if (KratyrTamingIntegration.MobilityOwner?.Invoke(saddle.GetCharacter()) == true)
			{
				if (sprintSaddle || leap.Mount) Reset();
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
			float cost = saddle.GetMaxStamina() * MountProfile.JumpFraction(CreatureTraining.JumpAgility(data));
			float remaining = saddle.GetStamina();
			float debit = SpecializationPatches.EffectiveMountCost(saddle, cost);
			if (!(remaining > 0f && debit > 0f && remaining >= debit)) return;
			float height = profile.Height(CreatureTraining.MountJump(data), CompanionBond.Value(data, rider), settings.JumpBond);
			float upward = MountProfile.UpwardSpeed(height, Physics.gravity.y, Time.fixedDeltaTime);
			if (upward <= 0) return;
			if (!mount.TryGetComponent<Rigidbody>(out var body)) return;
			var velocity = body.linearVelocity;
			var direction = Vector3.ProjectOnPlane(mount.transform.forward, Vector3.up).normalized;
			var carry = profile.JumpMomentum(velocity.x, velocity.z, direction.x, direction.z, Time.fixedDeltaTime);
			float original = mount.m_jumpForce;
			try
			{
				mount.m_jumpForce = upward;
				mount.Jump(false);
			}
			finally { mount.m_jumpForce = original; }
			if (mount.IsOnGround()) return;
			useStamina(saddle, cost);
			CreatureTraining.MountPractice(data,1,0);
			body.linearVelocity = new Vector3(carry.X, upward, carry.Z);
			leap = new Leap { Mount = mount, Body = body, Origin = body.position, Direction = direction,
				Profile = profile, Expires = Time.unscaledTime + 6f };
		}

		private static void MotionPostfix(Character __instance, float __0)
		{
			if (leap.Mount != __instance) return;
			if (!Plugin.Active || KratyrTamingIntegration.MobilityOwner?.Invoke(__instance) == true || !leap.Body || Time.unscaledTime >= leap.Expires || !__instance.HaveRider()
				|| __instance.IsOnGround() || __instance.IsSwimming() || __instance.IsTeleporting() || __instance.IsDead()
				|| GameAccess.Data(__instance)?.IsOwner() != true)
			{
				leap = default;
				return;
			}
			// Keep native gravity, collisions and lateral steering. Limit only travel along the launch direction.
			var delta = leap.Body.position - leap.Origin;
			var velocity = leap.Body.linearVelocity;
			float travelled = Vector3.Dot(delta, leap.Direction);
			float limit = leap.Profile.ForwardLimit(travelled, __0);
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
			if (!Plugin.Active || creature.IsPlayer() || !creature.IsTamed() || KratyrTamingIntegration.MobilityOwner?.Invoke(creature) == true) return null;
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
			// Constructs apply training once when their performance is recalculated.
			if (SwimmingData(__instance) is not ZDO data || Construct.IsPrefab(data)) return;
			bool ridden = __instance.HaveRider();
			var profile = CreatureTraining.Settings.MountSwim && ridden ? CreatureTraining.MountProfileFor(data) : default;
			var (speed, acceleration) = CreatureTraining.SwimmingBonuses(data, ridden, profile, __instance.m_swimSpeed);
			if (speed == __instance.m_swimSpeed && acceleration == 0f) return;
			__state = (true, __instance.m_swimSpeed, __instance.m_swimAcceleration);
			__instance.m_swimSpeed = speed;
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
