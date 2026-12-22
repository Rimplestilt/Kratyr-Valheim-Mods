using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Kratyr.Taming
{
    internal static class RideView
    {
        private static float seatHeight,anchorY,initialSeatHeight,referenceSize,lastSize;
        private static int useFrame=-1;
        private static Sprite icon;
        private static RenderTexture portrait;
        private static Material material;
        private static RideHud panel;
        private static readonly Color cream=new Color32(255,240,211,255), gold=new Color32(226,192,121,255),
            baseColor=new Color32(32,29,25,246), line=new Color32(118,106,84,255),
            dark=new Color32(20,18,17,255), hp=new Color32(166,56,46,255), energy=new Color32(167,126,46,255);

        internal static void Install(Harmony h)
        {
            foreach(var patch in new[]{typeof(RemoteSeat),typeof(Use),typeof(Hover),typeof(HoverRay),typeof(Pickup),typeof(SprintInput),typeof(Buttons),typeof(Bow),typeof(Cost),typeof(Aim),typeof(Water),typeof(ResizeZoom),typeof(Anchor),typeof(Horizon),typeof(Panel),typeof(Overhead)})
                h.PatchAll(patch);
        }

        // Send the actual root-relative pose instead of relying on a named joint
        // that may not yet exist on a peer when its bear streams in.
        [HarmonyPatch(typeof(Player),"GetRelativePosition",
            new[] { typeof(ZDOID), typeof(string), typeof(Vector3), typeof(Quaternion), typeof(Vector3) },
            new[] { ArgumentType.Out, ArgumentType.Out, ArgumentType.Out, ArgumentType.Out, ArgumentType.Out })]
        private static class RemoteSeat
        {
            private static void Postfix(Player __instance, bool __result, ref ZDOID __0,
                ref string __1, ref Vector3 __2, ref Quaternion __3, ref Vector3 __4)
            {
                if (!__result || __instance != Player.m_localPlayer || __1 != "KT Rider") return;
                var mount = RideHandling.Current;
                if (mount == null || mount.Native || !mount.Body || mount.Fit == null ||
                    !mount.Fit.Seat || mount.Body.GetZDOID() != __0) return;
                var root = mount.Body.transform;
                var seat = mount.Fit.Seat;
                __1 = string.Empty;
                __2 = root.InverseTransformPoint(seat.position);
                __3 = Quaternion.Inverse(root.rotation) * seat.rotation;
                __4 = Vector3.zero;
            }
        }

        internal static bool StabilizeRider;
        internal static bool Correctable(float squared) => squared>0.000001f && squared<=0.64f;

        // Only after RemoteMatch verifies both replicated sides of the attachment.
        // A network sample can be many metres behind a fast, animated saddle.
        internal static bool RemoteCorrection(float squared) => squared>0.000001f && squared<float.PositiveInfinity;

        internal static bool RemoteMatch(long peer,long occupant,long owner,bool attached) =>
            peer!=0 && peer==occupant && peer==owner && attached;

        private static RiderVisual localVisual;
        private static readonly Dictionary<Player,RiderVisual> observers=new();
        // Player.UpdateAttach samples the seat in FixedUpdate. The animated rig can move
        // again before rendering. Correct each rider visual for the main camera only.
        internal sealed class RiderVisual
        {
            private static readonly AccessTools.FieldRef<Character,GameObject> Visual =
                AccessTools.FieldRefAccess<Character,GameObject>("m_visual");
            private readonly GroundMount mount;
            private readonly Player rider;
            private readonly ZNetView remoteView;
            private readonly long user;
            private readonly Transform model;
            private Camera camera;
            private Vector3 prior,filtered;
            private bool initialized;
            private bool shifted;

            private RiderVisual(Player rider, GroundMount mount, Transform model, long user)
            {
                this.rider=rider;
                this.mount=mount;
                this.model=model;
                this.user=user;
                if (user!=0)
                {
                    remoteView=rider.GetComponent<ZNetView>();
                    observers[rider]=this;
                }
                camera=Camera.main;
                Camera.onPreCull+=Align;
                Camera.onPostRender+=Finish;
            }

            internal bool Tracks(long peer) => user==peer && rider && model && remoteView;
            internal static RiderVisual Start(Player rider, GroundMount mount, long user=0)
            {
                if (!rider) return null;
                var visual=Visual(rider);
                if (!visual || visual==rider.gameObject || !visual.transform.IsChildOf(rider.transform)) return null;
                return new RiderVisual(rider,mount,visual.transform,user);
            }
            private void Align(Camera current)
            {
                if (!camera) camera=Camera.main;
                if (current!=camera) return;
                Restore();
                if (!TryOffset(out var delta)) return;
                prior=model.localPosition;
                shifted=true;
                model.position+=delta;
            }
            // EnemyHud runs before camera pre-cull. Apply the same offset to
            // the head point only if the model has not already been shifted.
            internal Vector3 HudHead(Vector3 head) =>
                !shifted && TryOffset(out var delta) ? head+delta : head;

            private bool TryOffset(out Vector3 delta)
            {
                delta=default;
                if (!model || !rider || !mount.Body || !mount.Controller || rider.IsDead() || rider.IsTeleporting()) return false;
                if (user==0)
                {
                    if (!RideHandling.Mounted || mount!=RideHandling.Current || !rider.IsAttached()) return false;
                }
                else
                {
                    // The saddle user and the player's replicated attachment arrive independently.
                    // Never pull a nearby player onto a stale seat during handoff or dismount.
                    var data=mount.Data;
                    var playerData=remoteView ? remoteView.GetZDO() : null;
                    if (data==null || playerData==null || rider==Player.m_localPlayer ||
                        !RemoteMatch(user,data.GetLong(ZDOVars.s_user),playerData.GetOwner(),
                            playerData.GetConnectionZDOID(ZDOExtraData.ConnectionType.SyncTransform)==data.m_uid))
                    { initialized=false; return false; }
                }
                mount.Fit?.SyncSeatScale();
                var seat=mount.Controller.m_attachPoint;
                if (!seat) return false;
                float size=mount.Fit?.VisualSize??1;
                delta=seat.position-rider.transform.position;
                float limit=Mathf.Clamp(size,1,3);
                if (user!=0 ? !RemoteCorrection(delta.sqrMagnitude) : !Correctable(delta.sqrMagnitude/(limit*limit))) { initialized=false; return false; }
                if(user==0 && size>1.02f)
                {
                    // Filter only bone motion in the moving mount frame. No lag
                    // when travelling, steering, jumping or crossing a slope.
                    var root=mount.Body.transform;
                    var offset=Quaternion.Inverse(root.rotation)*(seat.position-root.position);
                    if(!initialized || (offset-filtered).sqrMagnitude>.64f) filtered=offset;
                    initialized=true;
                    filtered=Vector3.Lerp(filtered,offset,RideHandling.Blend(Time.deltaTime,14));
                    var correction=Vector3.ClampMagnitude(filtered-offset,.12f)*Mathf.Clamp01(1-1/size);
                    delta+=root.rotation*correction;
                }
                else initialized=false;
                return true;
            }
            private void Finish(Camera current)
            {
                if (current==camera) Restore();
            }
            private void Restore()
            {
                if (shifted && model) model.localPosition=prior;
                shifted=false;
            }
            internal void Stop()
            {
                if (user!=0 && observers.TryGetValue(rider,out var active) && ReferenceEquals(active,this))
                    observers.Remove(rider);
                Camera.onPreCull-=Align;
                Camera.onPostRender-=Finish;
                Restore();
                initialized=false;
                camera=null;
            }
        }

        internal static void Begin(GroundMount m)
        {
            localVisual?.Stop();
            localVisual=StabilizeRider ? RiderVisual.Start(Player.m_localPlayer,m) : null;
            anchorY=m.Body.transform.position.y;
            var seat=m.Controller.m_attachPoint;
            m.Fit?.SyncSeatScale();
            initialSeatHeight=seatHeight=(seat ? seat.position.y : Player.m_localPlayer.transform.position.y)-anchorY;
            referenceSize=lastSize=m.Fit?.VisualSize??1f;
            var drops=m.Body.GetComponent<CharacterDrop>();
            if (drops && drops.m_drops!=null)
                foreach(var drop in drops.m_drops)
                {
                    var item=drop.m_prefab ? drop.m_prefab.GetComponent<ItemDrop>() : null;
                    if (item && item.m_itemData?.m_shared?.m_itemType==ItemDrop.ItemData.ItemType.Trophy)
                    {
                        icon=item.m_itemData.GetIcon();
                        if (icon) break;
                    }
                }
            if (!icon && ObjectDB.instance)
            {
                var trophy=ObjectDB.instance.GetItemPrefab("Trophy"+m.Species);
                if (trophy) icon=trophy.GetComponent<ItemDrop>()?.m_itemData?.GetIcon();
            }
        }
        internal static void Reset()
        {
            localVisual?.Stop();
            localVisual=null;
            panel?.Dispose();
            panel=null;
            icon=null;
            readyUntil=0; combatPose=false;
            if (portrait) Object.Destroy(portrait);
            if (material) Object.Destroy(material);
            portrait=null; material=null;
        }

        internal static int Shortcut(bool control,bool shift,bool alt=false) => control ? 2 : alt ? 3 : shift ? 1 : 0;
        // Vanilla clears hover whenever a doodad controller is present. Reuse its
        // own target selection, including blockers, distance and hover offsets.
        [HarmonyPatch(typeof(Player),"UpdateHover")]
        private static class Hover
        {
            private delegate void Find(Player p, out GameObject target, out Character creature);
            private static readonly Find find = AccessTools.MethodDelegate<Find>(AccessTools.DeclaredMethod(typeof(Player),"FindHoverObject"));
            private static void Postfix(Player __instance,ref GameObject ___m_hovering,ref Character ___m_hoveringCreature)
            {
                if (!RideHandling.Mounted || __instance!=Player.m_localPlayer || __instance.IsDead() ||
                    MountAccess.InputBlocked || !MountedControls.TakeInput()) return;
                find(__instance,out var target,out var creature);
                // EnemyHud reads this independently of whether E can interact.
                if (creature && creature!=__instance && creature!=RideHandling.Current.Body)
                    ___m_hoveringCreature=creature;
                if (__instance.InPlaceMode()) return;
                // Don't replace the active controller with a saddle, chair or ship.
                if (!target || target.GetComponentInParent<Interactable>() is not Component use ||
                    use is IDoodadController || use is Chair || use is Bed ||
                    use.transform.IsChildOf(RideHandling.Current.Body.transform)) return;
                ___m_hovering=target;
            }
        }

        [HarmonyPatch(typeof(Player),"FindHoverObject",new[]{typeof(GameObject),typeof(Character)},
            new[]{ArgumentType.Out,ArgumentType.Out})]
        private static class HoverRay
        {
            // Resolve both hover outputs, preserving the original ray's blockers and range.
            private static void Postfix(Player __instance,ref GameObject __0,ref Character __1)
            {
                if (!__0 || !Plugin.Ready || __instance!=Player.m_localPlayer || MountRuntime.Policy?.Enabled!=true) return;
                Character body=null;
                if (__0.TryGetComponent<Sadle>(out var saddle)) body=saddle.GetCharacter();
                else if (__0.TryGetComponent<CargoCarrier>(out var bag)) body=bag.AttachedBody;
                if (!body || body==RideHandling.Current?.Body) return;
                __0=body.gameObject;
                __1=body;
            }
            private static int Filter(int count,Player p)
            {
                if (!RideHandling.Mounted || p!=Player.m_localPlayer) return count;
                var hits=buffer(p);
                var root=RideHandling.Current.Body.transform;
                int kept=0;
                for(int i=0;i<count;i++)
                {
                    var c=hits[i].collider;
                    if (!c || c.transform.IsChildOf(root) || c.isTrigger && c.TryGetComponent<CargoCarrier>(out _)) continue;
                    hits[kept++]=hits[i];
                }
                return kept;
            }
            private static readonly AccessTools.FieldRef<Player,RaycastHit[]> buffer =
                AccessTools.FieldRefAccess<Player,RaycastHit[]>("m_raycastHoverHits");
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
            {
                foreach(var op in code)
                {
                    yield return op;
                    if (op.operand is MethodInfo f && f.DeclaringType==typeof(Physics) && f.Name=="RaycastNonAlloc")
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(HoverRay),nameof(Filter)));
                    }
                }
            }
        }

        // Change only the origin shared by overlap, distance and attraction.
        // Vanilla still checks auto-loot preference, ownership, capacity and weight.
        [HarmonyPatch(typeof(Player),"AutoPickup",typeof(float))]
        private static class Pickup
        {
            private static Vector3 Origin(Vector3 original,Player p) =>
                RideHandling.Mounted && p==Player.m_localPlayer ? RideHandling.Current.Body.transform.position + Vector3.up : original;
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code=new List<CodeInstruction>(instructions);
                var up=AccessTools.PropertyGetter(typeof(Vector3),nameof(Vector3.up));
                int i=code.FindIndex(op=>op.Calls(up));
                if (i>=0 && i+2<code.Count && code[i+1].Calls(AccessTools.Method(typeof(Vector3),"op_Addition")) &&
                    code[i+2].opcode==OpCodes.Stloc_0)
                    code.InsertRange(i+2,new[]{new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Pickup),nameof(Origin)))});
                else Plugin.Log.LogWarning("Unknown pickup origin. Keeping vanilla auto-pickup.");
                return code;
            }
        }

        // Redirect only Player.Update's keyboard Use checks. UI navigation and gamepad
        // buttons still receive their normal input. Never block forced cleanup.
        [HarmonyPatch(typeof(Player),"Update")]
        private static class Use
        {
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code=new List<CodeInstruction>(instructions);
                for(int i=1;i<code.Count;i++)
                {
                    if (code[i-1].opcode!=OpCodes.Ldstr || !Equals(code[i-1].operand,"Use") ||
                        !(code[i].operand is MethodInfo f) || f.DeclaringType!=typeof(ZInput) ||
                        f.GetParameters().Length!=1 || f.ReturnType!=typeof(bool)) continue;
                    if (f.Name=="GetButtonDown" || f.Name=="GetButton")
                        code[i].operand=AccessTools.Method(typeof(Use),f.Name=="GetButtonDown" ? nameof(Down) : nameof(Held));
                }
                return code;
            }
            private static bool Held(string key) => !RideHandling.Mounted && useFrame!=Time.frameCount && ZInput.GetButton(key);
            private static bool Down(string key)
            {
                if (!ZInput.GetButtonDown(key)) return false;
                if (!RideHandling.Mounted)
                {
                    var p=Player.m_localPlayer;
                    if ((MountedControls.Control || MountedControls.Alt) && p && Plugin.Ready && !MountAccess.InputBlocked &&
                        !p.GetHoverObject() && !p.IsAttached() && !p.InAttack() && !p.InDodge() && Camera.main)
                    {
                        var m=MountRuntime.Target(Vector3.Distance(p.transform.position,Camera.main.transform.position)+11);
                        if (m?.CargoAllowed(p)==true)
                        {
                            useFrame=Time.frameCount;
                            MountCargo.Open(m);
                            return false;
                        }
                    }
                    return true;
                }
                if (useFrame==Time.frameCount || MountAccess.InputBlocked) return false;
                useFrame=Time.frameCount;
                switch(Shortcut(MountedControls.Control,
                    ZInput.GetKey(KeyCode.LeftShift)||ZInput.GetKey(KeyCode.RightShift),MountedControls.Alt))
                {
                    case 3: MountedControls.OpenMounted(); break;
                    case 2: SaddleLanding.Dismount(Player.m_localPlayer); break;
                    case 1: RideHandling.Toggle(); break;
                    default:
                        // Only return true with a real hover target. Vanilla E on
                        // empty space would otherwise stop the saddle controller.
                        if (Player.m_localPlayer.GetHoverObject()) return true;
                        MountAccess.Staff?.Invoke(RideHandling.Current.Body,true);
                        break;
                }
                return false;
            }
        }

        private static float readyUntil;
        private static bool combatPose, inputPatched;
        private const float StaminaFactor=1.25f;
        private const BindingFlags Methods=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;

        internal static bool Permitted(ItemDrop.ItemData.ItemType type, Attack.AttackType action, bool draw, Skills.SkillType skill)
            => type==ItemDrop.ItemData.ItemType.Bow && skill==Skills.SkillType.Bows && draw && action==Attack.AttackType.Projectile ||
               type is ItemDrop.ItemData.ItemType.OneHandedWeapon or ItemDrop.ItemData.ItemType.TwoHandedWeapon or ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft &&
               !draw && action is Attack.AttackType.Horizontal or Attack.AttackType.Vertical or Attack.AttackType.Area ||
               skill==Skills.SkillType.Crossbows && action==Attack.AttackType.Projectile ||
                skill is Skills.SkillType.ElementalMagic or Skills.SkillType.BloodMagic &&
                type is ItemDrop.ItemData.ItemType.TwoHandedWeapon or ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft or ItemDrop.ItemData.ItemType.OneHandedWeapon &&
                action is Attack.AttackType.Projectile or Attack.AttackType.TriggerProjectile or Attack.AttackType.None or Attack.AttackType.Area;

        internal static bool CanStrike(Player p)
        {
            if (!inputPatched || !RideHandling.OwnsRide() || MountAccess.InputBlocked || !MountedControls.TakeInput() || p.IsDead() || p.InPlaceMode()) return false;
            var gear=p.GetCurrentWeapon()?.m_shared;
            var a=gear?.m_attack;
            return a!=null && Permitted(gear.m_itemType,a.m_attackType,a.m_bowDraw,gear.m_skillType);
        }

        // Release only the saddle pose while the weapon is active. Keep position,
        // collision exclusions and steering under the saddle throughout.
        [HarmonyPatch(typeof(Player),"UpdateAttach")]
        private static class Aim
        {
            // Refresh before the game samples the seat, including live modifier resizes.
            private static void Prefix(Player __instance)
            {
                if (__instance==Player.m_localPlayer && RideHandling.Mounted)
                    RideHandling.Current.Fit?.SyncSeatScale();
            }
            private static void Postfix(Player __instance,ZSyncAnimation ___m_zanim,string ___m_attachAnimation)
            {
                if (__instance!=Player.m_localPlayer || !RideHandling.Mounted || !__instance.IsAttached()) return;
                bool aiming=Time.time<readyUntil || __instance.InAttack() || __instance.IsBlocking();
                if (aiming!=combatPose)
                {
                    combatPose=aiming;
                    if (!string.IsNullOrEmpty(___m_attachAnimation)) ___m_zanim.SetBool(___m_attachAnimation,!aiming);
                }
                if (aiming) __instance.transform.rotation=__instance.GetLookYaw();
            }
        }

        [HarmonyPatch(typeof(Attack),"GetAttackStamina")]
        private static class Cost
        {
            private static void Postfix(Humanoid ___m_character,ref float __result)
            {
                if (___m_character is Player p && p==Player.m_localPlayer && RideHandling.Mounted) __result*=StaminaFactor;
            }
        }

        [HarmonyPatch(typeof(Player),"UpdateAttackBowDraw",typeof(ItemDrop.ItemData),typeof(float))]
        internal static class Bow
        {
            private static bool Attached(Character c) => c.IsAttached() &&
                !(c is Player p && p==Player.m_localPlayer && RideHandling.Mounted && CanStrike(p));
            private static float DrawCost(float stamina,Player p) =>
                p==Player.m_localPlayer && RideHandling.Mounted ? stamina*StaminaFactor : stamina;
            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> code)
            {
                var drain=typeof(ItemDrop.ItemData).GetMethod("GetDrawStaminaDrain",Methods);
                var attached=typeof(Character).GetMethod(nameof(Character.IsAttached),Methods);
                foreach (var op in code)
                {
                    if (op.Calls(attached)) { op.opcode=OpCodes.Call; op.operand=typeof(Bow).GetMethod(nameof(Attached),Methods); }
                    yield return op;
                    if (op.Calls(drain))
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0);
                        yield return new CodeInstruction(OpCodes.Call,typeof(Bow).GetMethod(nameof(DrawCost),Methods));
                    }
                }
            }
        }

        // Both toggle and held run check stamina before the saddle sees the input.
        [HarmonyPatch(typeof(PlayerController),"FixedUpdate")]
        internal static class SprintInput
        {
            private static float Available(Player player) =>
                player==Player.m_localPlayer && RideHandling.OwnsRide()
                    ? RideHandling.Current.Controller.GetStamina() : player.GetStamina();

            // Match the held and toggle state machine before other input patches rewrite it.
            [HarmonyPriority(Priority.First)]
            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code=new List<CodeInstruction>(instructions);
                bool ReadsField(CodeInstruction op,string name) =>
                    op.opcode==OpCodes.Ldfld && op.operand is FieldInfo field &&
                    field.DeclaringType==typeof(PlayerController) && field.Name==name;
                int start=code.FindIndex(i=>ReadsField(i,"m_lastRunPressed"));
                int end=code.FindIndex(start+1,i=>ReadsField(i,"m_runPressedWhileStamina"));
                var reads=new List<CodeInstruction>();
                for(int i=start+1;start>=0 && i<end;i++)
                    if((code[i].opcode==OpCodes.Callvirt || code[i].opcode==OpCodes.Call) &&
                        code[i].operand is MethodInfo call && call.DeclaringType==typeof(Player) &&
                        call.Name==nameof(Player.GetStamina) && call.ReturnType==typeof(float) &&
                        !call.IsStatic && call.GetParameters().Length==0) reads.Add(code[i]);
                if(reads.Count!=3)
                {
                    Plugin.Log.LogWarning($"Mounted sprint input unavailable. Run state {start}..{end}, stamina reads {reads.Count}/3.");
                    return code;
                }
                foreach(var read in reads)
                {
                    read.opcode=OpCodes.Call;
                    read.operand=typeof(SprintInput).GetMethod(nameof(Available),Methods);
                }
                return code;
            }
        }

        // Jump ownership is resolved earlier. Suppress native dismount on jump,
        // attack and dodge without changing how other mods handle those inputs.
        [HarmonyPatch(typeof(Player),nameof(Player.SetControls),typeof(Vector3),typeof(bool),typeof(bool),typeof(bool),
            typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool),typeof(bool))]
        internal static class Buttons
        {
            [HarmonyPriority(Priority.Last)]
            private static void Prefix(Player __instance,ref bool attack,ref bool attackHold,ref bool secondaryAttack,
                ref bool secondaryAttackHold,ref bool jump,ref bool dodge,ref bool run,ref bool autoRun)
            {
                if (__instance!=Player.m_localPlayer || !RideHandling.Mounted) return;
                if (autoRun && MountedControls.UsesAutoRunKey()) autoRun=false;
                RideMobility.Sprint(__instance,ref run);
                secondaryAttack=secondaryAttackHold=jump=dodge=false;
                if (!attack && !attackHold) return;
                if (!CanStrike(__instance)) attack=attackHold=false;
                else readyUntil=Time.time+.65f;
            }

            // Filter just the exit condition after SetDoodadControlls. The rest
            // of SetControls must still see the original press and held state.
            private static bool Exit(bool pressed,Player p) => pressed && (p!=Player.m_localPlayer || !RideHandling.Mounted);
            internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code=new List<CodeInstruction>(instructions);
                var drive=typeof(Player).GetMethod("SetDoodadControlls",Methods);
                int index=code.FindIndex(op=>op.Calls(drive));
                inputPatched=index>=0 && index+8<code.Count && code[index+2].opcode==OpCodes.Ldarg_2 &&
                    code[index+7].opcode==OpCodes.Or && (code[index+8].opcode==OpCodes.Brfalse_S || code[index+8].opcode==OpCodes.Brfalse);
                if (inputPatched) code.InsertRange(index+8,new[]{new CodeInstruction(OpCodes.Ldarg_0),new CodeInstruction(OpCodes.Call,typeof(Buttons).GetMethod(nameof(Exit),Methods))});
                else Plugin.Log.LogWarning("Unrecognized saddle input sequence. Rider attacks disabled.");
                return code;
            }
        }

        // While swimming the seat can move between physics and player updates.
        // Use the live attachment plus the saddle's own range for this check.
        [HarmonyPatch(typeof(Player),"UpdateDoodadControls",typeof(float))]
        private static class Water
        {
            private static bool Prefix(Player __instance)
            {
                if (__instance!=Player.m_localPlayer || !RideHandling.Mounted ||
                    !__instance.IsAttached() || __instance.IsDead() || __instance.IsTeleporting()) return true;
                var m=RideHandling.Current;
                if (!m.Body.IsSwimming() || m.Body.IsDead() || !m.Controller.isActiveAndEnabled ||
                    !m.Controller.m_attachPoint || !RideHandling.OwnsRide()) return true;
                return Vector3.Distance(m.Controller.m_attachPoint.position,__instance.transform.position)>m.Controller.m_maxUseRange;
            }
        }

        // Sample only a change of scale. Following the animated seat every frame would restore bone bob.
        private static void UpdateSeat()
        {
            var mount=RideHandling.Current;
            var fit=mount?.Fit;
            if (fit==null || !fit.Seat) return;
            fit.SyncSeatScale();
            float size=fit.VisualSize;
            if (!(size>0f && referenceSize>0f) || Mathf.Abs(size-lastSize)<.01f*lastSize) return;
            lastSize=size;
            seatHeight=fit.Seat.position.y-mount.Body.transform.position.y;
        }

        internal static float ResizeDistance(float distance,float minimum,float maximum,float initial,float current)
        {
            if (!(initial>0 && current>0) || Mathf.Abs(current-initial)<.01f*initial) return distance;
            return Mathf.Clamp(distance+1.4f*(current-initial),Mathf.Min(minimum,distance),Mathf.Max(maximum,distance));
        }

        // Only change the distance used by the native collision trace. Preserve wheel zoom on dismount.
        [HarmonyPatch(typeof(GameCamera),"GetCameraPosition",new[]{typeof(float),typeof(Vector3),typeof(Quaternion)},
            new[]{ArgumentType.Normal,ArgumentType.Out,ArgumentType.Out})]
        private static class ResizeZoom
        {
            private static void Prefix(ref float ___m_distance,float ___m_minDistance,float ___m_maxDistance,out float? __state)
            {
                __state=null;
                if (!RideHandling.Mounted || RideHandling.Current.Fit==null) return;
                UpdateSeat();
                __state=___m_distance;
                ___m_distance=ResizeDistance(___m_distance,___m_minDistance,___m_maxDistance,initialSeatHeight,seatHeight);
            }
            private static void Finalizer(ref float ___m_distance,float? __state)
            {
                if (__state.HasValue) ___m_distance=__state.Value;
            }
        }

        // Remove bone bob before the native camera traces walls and water. Retain
        // eye offset, mouse look and zoom, smoothing only the root's elevation.
        [HarmonyPatch(typeof(GameCamera),"GetOffsetedEyePos")]
        private static class Anchor
        {
            private static readonly Action<Player> eye=AccessTools.MethodDelegate<Action<Player>>(
                AccessTools.DeclaredMethod(typeof(Player),"UpdateEyeRotation"));
            private static void Prefix()
            {
                if (RideHandling.Mounted) eye(Player.m_localPlayer);
            }
            private static void Postfix(ref Vector3 __result,Vector3 ___m_currentBaseOffset)
            {
                if (!RideHandling.Mounted) return;
                var root=RideHandling.Current.Body.transform.position;
                if (Mathf.Abs(root.y-anchorY)>3f) anchorY=root.y;
                else if (Mathf.Abs(root.y-anchorY)>.018f)
                    anchorY=Mathf.Lerp(anchorY,root.y,RideHandling.Blend(Time.deltaTime,10));
                root.y=anchorY+seatHeight;
                // Native attached offsets include the animated head bone.
                __result+=root-Player.m_localPlayer.transform.position+Vector3.up*1.42f-___m_currentBaseOffset;
            }
        }

        [HarmonyPatch(typeof(GameCamera),"UpdateCameraShake",typeof(float))]
        private static class Horizon
        {
            private static void Prefix(GameCamera __instance,out Quaternion __state)
            {
                __state=RideHandling.Mounted ? __instance.transform.rotation : default;
            }
            private static void Postfix(GameCamera __instance,Quaternion __state,bool ___m_freeFly)
            {
                if (___m_freeFly || !RideHandling.Mounted) return;
                var forward=__state*Vector3.forward;
                if (Mathf.Abs(forward.y)<.99999f)
                    __instance.transform.rotation=Quaternion.LookRotation(forward,Vector3.up);
            }
        }

        [HarmonyPatch(typeof(Hud),"UpdateMount",typeof(Player),typeof(float))]
        private static class Panel
        {
            private static bool Prefix(GameObject ___m_mountPanel)
            {
                if (!MountedControls.CustomHud) return true;
                if (___m_mountPanel && ___m_mountPanel.activeSelf) ___m_mountPanel.SetActive(false);
                return false;
            }
        }
        [HarmonyPatch(typeof(EnemyHud),"UpdateHuds",typeof(Player),typeof(Sadle),typeof(float))]
        private static class Overhead
        {
            // Keep native head animation, label padding, visibility and projection.
            // Only the HUD uses this point. Combat and interaction rays stay native.
            private static Vector3 RiderHead(Character character)
            {
                var head=character.GetHeadPoint();
                return character is Player player && observers.TryGetValue(player,out var view)
                    ? view.HudHead(head) : head;
            }
            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var original=typeof(Character).GetMethod(nameof(Character.GetHeadPoint),Methods);
                var replacement=typeof(Overhead).GetMethod(nameof(RiderHead),Methods);
                bool patched=false;
                foreach (var op in instructions)
                {
                    if (op.Calls(original))
                    {
                        op.opcode=OpCodes.Call;
                        op.operand=replacement;
                        patched=true;
                    }
                    yield return op;
                }
                if (!patched) Plugin.Log.LogWarning("Remote rider nameplate alignment unavailable. EnemyHud head lookup changed.");
            }
            private static readonly FieldInfo gui=AccessTools.Field(AccessTools.Inner(typeof(EnemyHud),"HudData"),"m_gui");
            private static void Postfix(IDictionary ___m_huds)
            {
                if (!MountedControls.CustomHud || ___m_huds==null) return;
                var row=___m_huds[RideHandling.Current.Body];
                if (row!=null && gui?.GetValue(row) is GameObject g && g && g.activeSelf) g.SetActive(false);
            }
        }

        internal static void HideHud() => panel?.Hide();
        internal static void PaintDirect() => panel?.PaintDirect();

        internal static void Draw(GroundMount m,string actions,float scale,int hit,float quote,float power,bool direct)
        {
            if (!m.Body || !m.Controller || Screen.width<40 || Screen.height<40) { HideHud(); return; }
            if (panel==null || panel.Direct!=direct || (!direct && !panel.Canvas))
            {
                panel?.Dispose();
                panel=new RideHud(direct);
            }
            float s=Mathf.Min(scale,(Screen.width-20f)/500f,Screen.height/360f);
            string flight=RideFlight.Hint(m);
            float pricing=power>=0 ? 19 : 0;
            bool heavy=RideHandling.Overweight;
            float extra=(heavy ? 21 : 0)+pricing+(string.IsNullOrEmpty(actions) ? 0 : 21)+(flight==null ? 0 : 21);
            float h=118+extra;
            panel.Begin(s,h);
            panel.Image(new Rect(0,0,500,h),line);
            panel.Image(new Rect(1,1,498,h-2),baseColor);
            panel.Image(new Rect(1,1,498,30+extra),dark);
            bool staff=MountAccess.Staff?.Invoke(m.Body,false)==true;
            string keys=(Player.m_localPlayer.GetHoverObject() || !staff ? "E  Interact     " : "E  Mark / unmark     ")+"Shift+E  Switch mode     Ctrl+E  Dismount";
            bool second=!string.IsNullOrEmpty(actions);
            panel.Label(new Rect(6,4,second ? 488 : 408,22),keys,second ? 14 : 12,cream,TextAnchor.MiddleCenter);
            if (second)
            {
                bool sword=staff && hit>=0;
                if (sword) panel.Hit(hit,gold);
                panel.Label(sword ? new Rect(81,25,333,20) : new Rect(6,25,408,20),actions,12,gold,TextAnchor.MiddleCenter,true);
            }
            if(pricing>0) panel.Price(quote,power,gold);
            if(flight!=null) panel.Label(new Rect(6,4+extra-(heavy?21:0),488,20),flight,13,cream,TextAnchor.MiddleCenter);
            if(heavy) panel.Label(new Rect(6,4+extra,488,20),"OVERWEIGHT    Half speed    Sprint and boost cost 2x stamina",13,gold,TextAnchor.MiddleCenter);
            float y=38+extra;
            panel.Image(new Rect(11,y,71,71),line);
            panel.Image(new Rect(12,y+1,69,69),dark);
            if (icon)
            {
                if (!portrait || !portrait.IsCreated())
                {
                    if (portrait) Object.Destroy(portrait);
                    if (material) Object.Destroy(material);
                    material=new Material(Canvas.GetDefaultCanvasMaterial()){mainTexture=icon.texture};
                    portrait=new RenderTexture(96,96,0);
                    RidePortrait.Render(icon,portrait,material);
                }
                panel.Image(new Rect(13,y+2,67,67),Color.white,portrait);
            }
            else panel.Label(new Rect(12,y,69,71),m.Species.Substring(0,1).ToUpperInvariant(),32,gold,TextAnchor.MiddleCenter);
            string name=Localization.instance.Localize(m.Body.GetHoverName());
            int stars=Mathf.Max(0,m.Body.GetLevel()-1);
            panel.Label(new Rect(92,y-2,250,24),name,17,cream);
            panel.Label(new Rect(342,y-2,55,24),stars+" \u2605",15,gold,TextAnchor.MiddleCenter);
            panel.Image(new Rect(399,y,85,21),RideHandling.Defending ? new Color32(171,89,23,255) : RideHandling.Automatic ? new Color32(52,92,64,255) : new Color32(58,79,105,255));
            panel.Label(new Rect(399,y,85,21),RideHandling.Unruly ? "UNRULY" : RideHandling.Defending ? "DEFENDING" : RideHandling.Automatic ? "AUTO" : "MANUAL",13,cream,TextAnchor.MiddleCenter);
            panel.Bar(y+26,"HP",m.Body.GetHealth(),m.Body.GetMaxHealth(),hp,gold,dark,cream);
            panel.Bar(y+51,"STAMINA",m.Controller.GetStamina(),m.Controller.GetMaxStamina(),energy,gold,dark,cream);
            panel.Protection(second ? 25 : 5,RiderDamage.Current(Player.m_localPlayer),gold);
            panel.End();
        }
    }
}
