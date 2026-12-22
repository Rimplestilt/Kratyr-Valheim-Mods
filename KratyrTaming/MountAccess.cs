using System;
using System.Reflection;
using System.Linq.Expressions;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace Kratyr.Taming
{
	internal static class MountAccess
	{
		private static Func<ZDO,long,bool> canControl;
		internal static Func<Character,bool,bool> Staff;
		internal static Func<ZDO,string> ManagedSource;
		internal static Func<System.Collections.Generic.Dictionary<string,string>> Chassis;
		internal static Func<string,float> ChassisScale;
		private static Func<ZDO,long,bool> managedHandler;
		private static Func<ZDO,long,bool> admission;
		internal static bool Admitted(ZDO data, long actor) => admission?.Invoke(data,actor) ?? true;

		internal static Func<ZDO,long> SharingOwner;
		private static Func<bool> bookInput, nativeUi;
		private static BepInEx.Configuration.ConfigEntry<bool> directHud;
		internal static bool DirectHud => directHud?.Value==true;
		internal static bool MenuCoversHud => bookInput?.Invoke()==true || nativeUi?.Invoke()==true;
		private static Func<ZDO,int> mood;
		private static Type moodType;
		internal static string Mood(ZDO d)
		{
			int value=mood?.Invoke(d) ?? 0;
			return value==0 ? null : Enum.GetName(moodType,value);
		}
		internal static bool InputBlocked => Plugin.HasCompanions && (bookInput == null || bookInput());
		private static Func<ZDO, bool> fading;
		private static Action<ZDO> wake;
		internal static void Bind(Harmony h)
		{
			if (!Chainloader.PluginInfos.TryGetValue("com.kratyr.companions", out var kc))
				return;
			kc.Instance.Config.TryGetEntry<bool>("Interface.HUD","CompatibilityMode",out directHud);
			var assembly = kc.Instance.GetType().Assembly;
			var state = assembly.GetType("Kratyr.Companions.CompanionState");
			if (state == null)
				return;
			var ai = assembly.GetType("Kratyr.Companions.BehaviorPatches");
			var voluntary = ai == null ? null : AccessTools.DeclaredMethod(ai, "UpdatePostfix", new[] { typeof(MonsterAI), typeof(float), typeof(bool) });
			var bridge=assembly.GetType("Kratyr.Companions.KratyrTamingIntegration");
			RideMobility.Bind(bridge);
			RideHandling.MayDefend=bridge?.GetMethod("RegisterRideResponseV1")?.Invoke(null,new object[]{
				new Func<Character,int,int>(GroundMount.Response),new Func<MonsterAI,Character,bool>(RideHandling.OnHostileHit)
			}) as Func<MonsterAI,Character,bool>;
			if (bridge?.GetMethod("MountSharingOwnerV1",new[]{typeof(ZDO)}) is MethodInfo owner &&
				bridge.GetMethod("RegisterGuestRidingV1",new[]{typeof(Func<Character,bool?,bool?>)}) is MethodInfo register)
			{
				SharingOwner=(Func<ZDO,long>)owner.CreateDelegate(typeof(Func<ZDO,long>));
				register.Invoke(null,new object[]{new Func<Character,bool?,bool?>(GroundMount.GuestRiding)});
			}
			if (bridge?.GetMethod("MountChassisScaleV1",new[]{typeof(string)}) is MethodInfo scale)
				ChassisScale=(Func<string,float>)scale.CreateDelegate(typeof(Func<string,float>));
			var source=bridge?.GetMethod("MountSourceV1",new[]{typeof(ZDO)});
			var check=bridge?.GetMethod("MountAdmissionV1",new[]{typeof(ZDO),typeof(long)});
			if (check!=null) admission=(Func<ZDO,long,bool>)check.CreateDelegate(typeof(Func<ZDO,long,bool>));
			var handler=bridge?.GetMethod("MountHandlerV1",new[]{typeof(ZDO),typeof(long)});
			if (source!=null && handler!=null)
			{
				ManagedSource=(Func<ZDO,string>)source.CreateDelegate(typeof(Func<ZDO,string>));
				if (bridge.GetMethod("MountChassisV1",Type.EmptyTypes) is MethodInfo forms)
					Chassis=(Func<System.Collections.Generic.Dictionary<string,string>>)forms.CreateDelegate(typeof(Func<System.Collections.Generic.Dictionary<string,string>>));
				managedHandler=(Func<ZDO,long,bool>)handler.CreateDelegate(typeof(Func<ZDO,long,bool>));
				var construct=assembly.GetType("Kratyr.Companions.Construct");
				var use=construct?.GetMethod("UseItem",new[]{typeof(Humanoid),typeof(ItemDrop.ItemData)});
				if (use!=null) h.Patch(use,prefix:new HarmonyMethod(typeof(MountRuntime),nameof(MountRuntime.ConstructGear)));
			}
			bridge?.GetMethod("SetRiderRebellion",new[]{typeof(Func<MonsterAI,bool,bool,bool>),typeof(Func<MonsterAI,Player>)})?.Invoke(null,
				new object[]{new Func<MonsterAI,bool,bool,bool>(RideHandling.Rebel),new Func<MonsterAI,Player>(RideHandling.OutburstTarget)});
			bridge?.GetMethod("SetRiderAutomatic",new[]{typeof(Func<MonsterAI,bool,bool>)})?.Invoke(null,
				new object[]{new Func<MonsterAI,bool,bool>(RideHandling.RequestAuto)});
			var install=bridge?.GetMethod("SetRiderControl",new[]{typeof(Func<MonsterAI,int>)});
			var staff=bridge?.GetMethod("MountStaff",new[]{typeof(Character),typeof(bool)});
			if (staff!=null) Staff=(Func<Character,bool,bool>)staff.CreateDelegate(typeof(Func<Character,bool,bool>));
			if (install!=null) install.Invoke(null,new object[]{new Func<MonsterAI,int>(RideHandling.Control)});
			else if (voluntary != null)
				h.Patch(voluntary, prefix: new HarmonyMethod(typeof(MountRuntime), nameof(MountRuntime.KcMovement)));
			var abilities = assembly.GetType("Kratyr.Companions.LeadershipAbilities");
			var refit = abilities == null ? null : AccessTools.DeclaredMethod(abilities, "RefitMount", new[] { typeof(Character) });
			if (refit != null)
				h.Patch(refit, postfix: new HarmonyMethod(typeof(MountRuntime), nameof(MountRuntime.SizeChanged)));
			if (!RideBridge.Bind(bridge)) MountBook.Bind(h, assembly);
			var moods=assembly.GetType("Kratyr.Companions.CompanionMood");
			var current=moods==null ? null : AccessTools.DeclaredMethod(moods,"Current",new[]{typeof(ZDO)});
			if (current?.IsStatic==true && current.ReturnType.IsEnum && Enum.GetUnderlyingType(current.ReturnType)==typeof(int))
			{
				moodType=current.ReturnType;
				var arg=Expression.Parameter(typeof(ZDO),"data");
				mood=Expression.Lambda<Func<ZDO,int>>(Expression.Convert(Expression.Call(current,arg),typeof(int)),arg).Compile();
			}
			var menu=assembly.GetType("Kratyr.Companions.CompanionMenu");
			var native=menu==null ? null : AccessTools.DeclaredMethod(menu,"NativeUiOpen",Type.EmptyTypes);
			if(native?.IsStatic==true && native.ReturnType==typeof(bool)) nativeUi=(Func<bool>)native.CreateDelegate(typeof(Func<bool>));
			var blocked=menu==null ? null : AccessTools.DeclaredPropertyGetter(menu,"BlockInput");
			if (blocked?.IsStatic==true && blocked.ReturnType==typeof(bool)) bookInput=(Func<bool>)blocked.CreateDelegate(typeof(Func<bool>));
			canControl = BindControl(state);
			var block = AccessTools.DeclaredMethod(assembly.GetType("Kratyr.Companions.CompanionFading"), "Blocking", new[] { typeof(ZDO) });
			var interrupt = AccessTools.DeclaredMethod(assembly.GetType("Kratyr.Companions.CompanionActivity"), "Interrupt", new[] { typeof(ZDO) });
			if (block != null)
				fading = (Func<ZDO, bool>)block.CreateDelegate(typeof(Func<ZDO, bool>));
			if (interrupt != null)
				wake = (Action<ZDO>)interrupt.CreateDelegate(typeof(Action<ZDO>));
			if (canControl == null || fading == null || wake == null)
				Plugin.Log.LogWarning("KC mount access contract unavailable.");
		}
		internal static Func<ZDO,long,bool> BindControl(Type state)
		{
			const BindingFlags flags = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
			var read = state.GetMethod("Read",flags,null,new[] { typeof(ZDO), typeof(bool) },null);
			var control = state.GetMethod("CanControl",flags,null,new[] { typeof(long) },null);
			var awaiting = state.GetField("AwaitingSlot",flags);
			return CompileControl(state,read,control,awaiting);
		}
		internal static Func<ZDO,long,bool> CompileControl(Type state, MethodInfo read, MethodInfo control, FieldInfo awaiting)
		{
			if (read?.IsStatic != true || read.ReturnType != state || control?.IsStatic != false ||
				control.ReturnType != typeof(bool) || awaiting?.FieldType != typeof(bool) || awaiting.IsStatic) return null;

			var data = Expression.Parameter(typeof(ZDO), "data");
			var actor = Expression.Parameter(typeof(long), "actor");
			var current = Expression.Variable(state, "current");
			var body = Expression.Block(new[] { current },
				Expression.Assign(current, Expression.Call(read, data, Expression.Constant(false))),
				Expression.AndAlso(Expression.Not(Expression.Field(current, awaiting)), Expression.Call(current, control, actor)));
			return Expression.Lambda<Func<ZDO,long,bool>>(body, data, actor).Compile();
		}
		internal static bool Allows(ZDO data, Player player)
		{
			if (!player || player.IsDead() || player.IsTeleporting())
				return false;
			return Allows(data, player.GetPlayerID());
		}
		internal static bool Allows(ZDO data, long actor)
		{
			if (data == null || actor == 0) return false;
			if (!Plugin.HasCompanions)
				return true;
			if (managedHandler!=null) return managedHandler(data,actor);
			return canControl != null && fading != null && wake != null && !fading(data) && canControl(data,actor);
		}
		internal static bool Fading(ZDO data) => fading?.Invoke(data)==true;
		internal static void Wake(ZDO data) => wake?.Invoke(data);
		internal static Player Sender(long uid)
		{
			foreach (var p in Player.GetAllPlayers())
				if (p && p.GetZDOID().UserID == uid && p.GetComponent<ZNetView>()?.GetZDO()?.GetOwner() == uid)
					return p;
			return null;
		}
	}
}
