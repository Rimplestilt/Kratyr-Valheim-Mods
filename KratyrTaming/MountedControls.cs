using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class MountedControls : MonoBehaviour
	{
		private const string ReadyAt = "KT.AttackReady.v1";
		private static readonly Func<Player, bool> takeInput = AccessTools.MethodDelegate<Func<Player, bool>>(AccessTools.DeclaredMethod(typeof(Player), "TakeInput"));
		private static readonly Func<BaseAI, ItemDrop.ItemData, bool> usable = AccessTools.MethodDelegate<Func<BaseAI, ItemDrop.ItemData, bool>>(AccessTools.DeclaredMethod(typeof(BaseAI), "CanUseAttack"));
		private static readonly Func<Sadle, float, bool> stamina = AccessTools.MethodDelegate<Func<Sadle, float, bool>>(AccessTools.DeclaredMethod(typeof(Sadle), "HaveStamina"));
		internal static readonly Action<Sadle, float> spend = AccessTools.MethodDelegate<Action<Sadle, float>>(AccessTools.DeclaredMethod(typeof(Sadle), "UseStamina"));
		private static readonly AccessTools.FieldRef<MonsterAI, float> attackTimer = AccessTools.FieldRefAccess<MonsterAI, float>("m_timeSinceAttacking");
		private static ConfigEntry<KeyboardShortcut> primary, secondary, cargo;
		private static ConfigEntry<bool> hud;
		private static ConfigEntry<float> scale;
		private static MountedControls instance;
		private static GroundMount dispatch;
		private GroundMount mount;
		private Humanoid beast;
		private Animator animator;
		private ItemDrop.ItemData weapon;
		private RuntimeAnimatorController rig;
		private bool first, second, visible;
		private float next;
		private string caption;
		internal static void Install(Plugin plugin, Harmony harmony)
		{
			var cfg = plugin.Config;
			primary = cfg.Bind("Riding", "Primary attack", new KeyboardShortcut(KeyCode.Y, KeyCode.LeftAlt), "Use the mount's current native primary attack.");
			secondary = cfg.Bind("Riding", "Secondary attack", new KeyboardShortcut(KeyCode.U, KeyCode.LeftAlt), "Use its native secondary attack when available.");
			cargo = cfg.Bind("Riding", "Open saddlebags", new KeyboardShortcut(KeyCode.E, KeyCode.LeftAlt), "Open fitted bags while riding. On foot use Ctrl + E or Alt + E.");
			if (cargo.Value.Equals(new KeyboardShortcut(KeyCode.I,KeyCode.LeftAlt)))
				cargo.Value=new KeyboardShortcut(KeyCode.E,KeyCode.LeftAlt);
			hud = cfg.Bind("Riding", "Show controls", true, "Show a compact control panel while riding.");
			scale = cfg.Bind("Riding", "Controls scale", 1f, new ConfigDescription("Mounted control panel scale.", new AcceptableValueRange<float>(.65f, 2f)));
			instance = plugin.gameObject.AddComponent<MountedControls>();
			instance.enabled = false;
			harmony.PatchAll(typeof(AttackInput));
		}
		internal static void TravelCost(GroundMount m,float dt)
		{
			if (m.Body.GetVelocity().sqrMagnitude<.04f) return;
			float rate=m.Body.IsSwimming() ? m.Controller.m_swimStaminaDrain :
				m.Body.IsRunning() ? m.Controller.m_runStaminaDrain : 0f;
			if (rate>0) spend(m.Controller,rate*RiderProfile.TravelFactor(m.Controller.GetRiderSkill())*dt);
		}

		internal static bool TakeInput() => Player.m_localPlayer && takeInput(Player.m_localPlayer);
		// Use the same movement gate as on foot. Player.TakeInput also blocks inventory interactions.
		private static readonly Func<PlayerController,bool,bool> walkInput =
			AccessTools.MethodDelegate<Func<PlayerController,bool,bool>>(AccessTools.DeclaredMethod(typeof(PlayerController),"TakeInput",new[]{typeof(bool)}));
		private static PlayerController controller;
		internal static bool Movement()
		{
			var p=Player.m_localPlayer;
			if (!p || p.IsDead() || p.IsTeleporting() || p.InCutscene()) return false;
			if (!controller || controller.gameObject!=p.gameObject) controller=p.GetComponent<PlayerController>();
			return controller ? walkInput(controller,false) : TakeInput() && !MountAccess.InputBlocked;
		}
		internal static bool CustomHud => hud?.Value==true && RideHandling.Mounted;
		internal static void ResetRide()
		{
			if (instance && instance.mount!=null) EndRide(instance.mount);
		}
		internal static void SyncNative()
		{
			var p=Player.m_localPlayer;
			var saddle=p ? p.GetDoodadController() as Sadle : null;
			if (instance.mount!=null)
			{
				if (!instance.mount.Native || saddle && instance.mount.Controller==saddle && instance.mount.Body) return;
				ResetRide();
			}
			if (!saddle || MountRuntime.Controllers.ContainsKey(saddle)) return;
			var c=saddle.GetCharacter();
			if (!c || !c.IsTamed() || !c.TryGetComponent<MonsterAI>(out var ai) ||
				!c.TryGetComponent<ZNetView>(out var v) || !v.IsValid() ||
				v.GetZDO().GetLong(ZDOVars.s_user)!=p.GetZDOID().UserID) return;
			StartRide(new GroundMount(saddle,c,ai,v));
		}
		internal static void StartRide(GroundMount m)
		{
			instance.mount = m;
			RideHandling.Start(m);
			instance.beast = m.Body as Humanoid;
			instance.animator = m.Body.GetComponentInChildren<Animator>();
			instance.rig = null;
			instance.weapon = null;
			instance.first = instance.second = instance.visible = false;
			instance.caption = "";
			instance.next = 0;
			instance.enabled = true;
		}
		internal static void EndRide(GroundMount m)
		{
			if (!instance || instance.mount != m) return;
			RideHandling.Stop();
			instance.enabled = false;
			instance.mount = null;
			instance.beast = null;
			instance.weapon = null;
		}
		internal static bool HasAnimation(string name, int chains, int random, HashSet<string> triggers)
		{
			if (string.IsNullOrEmpty(name)) return false;
			int variants = chains > 1 ? chains : random;
			if (variants <= 1) return triggers.Contains(name);
			if (variants > 64) return false;
			for (int i = 0; i < variants; ++i)
				if (!triggers.Contains(name + i)) return false;
			return true;
		}
		private void Resolve()
		{
			var current = beast && !(mount.Brain is PassiveBrain) ? beast.GetCurrentWeapon() : null;
			var controller = animator ? animator.runtimeAnimatorController : null;
			if (current == weapon && rig == controller) return;
			weapon = current;
			rig = controller;
			first = second = false;
			if (weapon?.m_shared == null || !rig) return;
			var triggers = new HashSet<string>(StringComparer.Ordinal);
			foreach (var parameter in animator.parameters)
				if (parameter.type == AnimatorControllerParameterType.Trigger) triggers.Add(parameter.name);
			bool Supported(Attack a) => a != null && HasAnimation(a.m_attackAnimation, a.m_attackChainLevels, a.m_attackRandomAnimations, triggers);
			first = weapon.HavePrimaryAttack() && Supported(weapon.m_shared.m_attack);
			second = weapon.HaveSecondaryAttack() && Supported(weapon.m_shared.m_secondaryAttack);
		}
		private bool Session(Player p)
		{
			var d = mount.Data;
			if (mount.Native) return d!=null && mount.Controller && p.GetDoodadController() as Sadle==mount.Controller && d.GetLong(ZDOVars.s_user)==p.GetZDOID().UserID;
			return d?.IsOwner() == true && MountRuntime.Riding(p) == mount && mount.LocalRide != null &&
				GroundMount.MayRelease(p.GetZDOID().UserID, d.GetLong(ZDOVars.s_user), mount.LocalRide, d.GetString(GroundMount.Session));
		}
		internal static bool Alt => UnityInput.Current.GetKey(KeyCode.LeftAlt) || UnityInput.Current.GetKey(KeyCode.RightAlt);
		internal static bool Control => UnityInput.Current.GetKey(KeyCode.LeftControl) || UnityInput.Current.GetKey(KeyCode.RightControl);
		private static int bagFrame=-1;
		internal static void OpenMounted()
		{
			if (bagFrame==Time.frameCount || !RideHandling.OwnsRide() || MountAccess.InputBlocked || !TakeInput()) return;
			bagFrame=Time.frameCount;
			MountCargo.Open(RideHandling.Current);
		}
		private static bool Pressed(KeyboardShortcut shortcut)
		{
			if (shortcut.MainKey==KeyCode.None || !UnityInput.Current.GetKeyDown(shortcut.MainKey)) return false;
			foreach (var key in shortcut.Modifiers) if (!UnityInput.Current.GetKey(key)) return false;
			return true;
		}
		private void Update()
		{
			var p = Player.m_localPlayer;
			if (!p || !mount.Body || !Session(p))
			{
				var old=mount;
				if (p && old.Body && old.RecoverControl(p)) return;
				if (!old.Native) MountRuntime.ForceEnd(old,old.Data?.IsOwner()==false ? "ownership transfer timed out" : "rider or session changed");
				EndRide(old);
				return;
			}
			mount.Recovered();
			bool input = takeInput(p) && !MountAccess.InputBlocked;
			visible = hud.Value && input;
			if (Time.unscaledTime >= next)
			{
				next = Time.unscaledTime + .35f;
				if (!mount.Native && (!mount.Profile(out _) || !mount.Allowed(p))) { MountRuntime.ForceEnd(mount,"profile, access or proximity changed"); return; }
				Resolve();
				if (visible)
				{
					bool bags=!mount.Native && RidingItems.Bags(mount.Data.GetString(GroundMount.Bags));
					caption=(first ? primary.Value+"  Primary     " : "")+(second ? secondary.Value+"  Secondary     " : "")+
						(bags ? cargo.Value+"  Bags" : "");
				}
			}
			if (!input) return;
			bool a = Pressed(primary.Value), b = Pressed(secondary.Value), c = Pressed(cargo.Value);
			// Alt+Use is dispatched before interaction in RideView. The direct chord
			// also works if a mod consumes the vanilla Use action.
			if (!Control && Alt && UnityInput.Current.GetKeyDown(KeyCode.E)) { OpenMounted(); return; }
			if (!a && !b && !c) return;
			var key = (a ? primary : b ? secondary : cargo).Value.MainKey;
			if (ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("Inventory") || ZInput.GetButtonDown("Jump") ||
				key >= KeyCode.Alpha1 && key <= KeyCode.Alpha8)
			{ MountRuntime.Message("That riding shortcut overlaps a game control."); return; }
			if ((a ? 1 : 0) + (b ? 1 : 0) + (c ? 1 : 0) > 1) { MountRuntime.Message("These riding shortcuts overlap."); return; }
			if (!mount.Data.IsOwner() || !mount.Native && (!mount.Allowed(p) || !mount.Profile(out _))) return;
			if (c && mount.Native) return;
			if (c) { OpenMounted(); return; }
			if (!beast || mount.Brain is PassiveBrain) return;
			Resolve();
			var target = AimedEnemy(p);
			if (!target && RideHandling.Automatic) target = mount.Brain.GetTargetCreature();
			if (target && beast && mount.Brain.IsEnemy(target) && !beast.InAttack() && !(a ? first : second))
			{
				beast.EquipBestWeapon(target,null,null,null);
				Resolve();
			}
			if (!(a ? first : second) || !target || target.IsDead() || !mount.Brain.IsEnemy(target) || beast.InAttack() ||
				weapon.m_shared.m_aiTargetType != ItemDrop.ItemData.AiTarget.Enemy || !usable(mount.Brain, weapon)) return;
			var direction = target.GetCenterPoint() - beast.GetCenterPoint();
			if (!mount.Brain.CanSeeTarget(target) || direction.magnitude < weapon.m_shared.m_aiAttackRangeMin || direction.magnitude > weapon.m_shared.m_aiAttackRange + target.GetRadius() + beast.GetRadius() ||
				Vector3.Angle(beast.transform.forward, direction) > weapon.m_shared.m_aiAttackMaxAngle) return;
			float interval = Mathf.Max(.1f, Mathf.Max(weapon.m_shared.m_aiAttackInterval, mount.Brain.m_minAttackInterval));
			var now = ZNet.instance.GetTime();
			if (now.Ticks < mount.Data.GetLong(ReadyAt) || Time.time - weapon.m_lastAttackTime < weapon.m_shared.m_aiAttackInterval ||
				beast.GetTimeSinceLastAttack() < mount.Brain.m_minAttackInterval || !stamina(mount.Controller, 5f)) return;
			try
			{
				dispatch = mount;
				if (beast.StartAttack(target, b))
				{
					attackTimer(mount.Brain) = 0;
					mount.Data.Set(ReadyAt, now.AddSeconds(interval).Ticks);
					spend(mount.Controller, 5f);
				}
			}
			finally { dispatch = null; }
		}
		private static readonly int aimMask=LayerMask.GetMask("character","character_net","Default","piece","terrain");
		private Character AimedEnemy(Player rider)
		{
			var camera=GameCamera.instance;
			if (!camera) return null;
			var ray=camera.transform;
			var hits=Physics.RaycastAll(ray.position,ray.forward,50f,aimMask,QueryTriggerInteraction.Ignore);
			Array.Sort(hits,(left,right)=>left.distance.CompareTo(right.distance));
			foreach (var hit in hits)
			{
				var c=hit.collider.GetComponentInParent<Character>();
				if (c==rider || c==mount.Body) continue;
				return c && mount.Brain.IsEnemy(c) ? c : null;
			}
			return null;
		}
		private void OnGUI()
		{
			if (visible && CustomHud && !MountAccess.InputBlocked) RideView.Draw(mount,caption,scale.Value);
		}
		[HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack), typeof(Character), typeof(bool))]
		private static class AttackInput
		{
			private static bool Prefix(Humanoid __instance,bool __1)
            {
                if (__instance is Player p) return p!=Player.m_localPlayer || !RideHandling.Mounted || !__1 && RideView.CanStrike(p);
				if (RideHandling.Current?.Body==__instance)
					return RideHandling.Automatic || dispatch==RideHandling.Current;
				var m = MountRuntime.Known(__instance);
				return m == null || !m.Occupied || !m.Controller || !m.Controller.HaveValidUser() || dispatch == m;
			}
		}
	}
}
