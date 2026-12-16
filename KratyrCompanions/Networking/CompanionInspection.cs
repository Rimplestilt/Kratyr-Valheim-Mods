using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionInspection
	{
		private const string Rpc = "KC_InspectNearby_v2";
		private const float Range = 8f;
		private static readonly Dictionary<long, (ZDOID Target, float Until)> viewers = new();
		private static readonly List<long> expired = new();
		private static Character selected;
		private static ZDOID sentTarget;
		private static long sentOwner;
		private static float renew, cleanup;
		internal static bool Active => viewers.Count != 0;

		internal static void Register(ZRoutedRpc router)
		{
			router.Register<ZDOID,ZDOID,int>(Rpc,Receive);
			router.Register<ZDOID,int,ZPackage>(SampleRpc,ReceiveSample);
		}

		internal static void Reset()
		{
			viewers.Clear();
			ResetSamples();
			selected = null;
			sentTarget = ZDOID.None;
			sentOwner = 0;
			renew = cleanup = 0f;
		}

		internal static void Inspect(Character target)
		{
			if (!target && sentOwner == 0) { selected = null; return; }
			bool wants = target && CompanionMenu.WantsTemperamentDetail;
			if (target && target == selected && wants == requested && Time.unscaledTime < renew) return;
			selected = target;
			renew = Time.unscaledTime + 1.25f;
			var player = Player.m_localPlayer;
			var actor = GameAccess.Data(player);
			var data = GameAccess.Data(target);
			long owner = player && !player.IsDead() && !player.IsTeleporting() && (NearbyLiving(actor,data) && CanPause(actor,data) || wants && NearbyLiving(actor,data,MoodRange(actor)) && BiologicalTame(data)) ? data.GetOwner() : 0;
			var id = owner != 0 ? data.m_uid : ZDOID.None;
			if (id!=sentTarget || owner!=sentOwner || requested!=wants) { requestToken=requestToken==int.MaxValue ? 1 : requestToken+1; sample=null; }
			requested=wants;
			if (CompanionNetwork.IsReady && actor != null)
			{
				if (sentOwner != 0 && (sentOwner != owner || sentTarget != id))
					ZRoutedRpc.instance.InvokeRoutedRPC(sentOwner, Rpc, actor.m_uid, ZDOID.None,0);
				if (owner != 0) ZRoutedRpc.instance.InvokeRoutedRPC(owner, Rpc, actor.m_uid, id,wants ? requestToken : 0);
			}
			sentTarget = id;
			sentOwner = owner;
		}

		internal static int MoodRange(ZDO player) => 10+Mathf.Clamp(Leadership.Level(player),0,40);
		private static bool NearbyLiving(ZDO player, ZDO target,float range=Range)
		{
			long actor = GameAccess.PlayerId(player);
			return actor != 0 && target != null && !player.GetBool(ZDOVars.s_dead, false) && !target.GetBool(ZDOVars.s_dead, false)
				&& (player.GetPosition() - target.GetPosition()).sqrMagnitude <= range * range;
		}

		private static bool BiologicalTame(ZDO target) => GameAccess.Tamed(target) && !Construct.IsPrefab(target);

		private static bool CanPause(ZDO player, ZDO target)
		{
			long actor = GameAccess.PlayerId(player);
			bool construct = Construct.Valid(target);
			if (!construct && !GameAccess.Tamed(target)) return false;
			var state = construct ? Construct.State(target) : CompanionState.Read(target);
			return !state.Lost && (state.Handler == 0 || state.Handler == actor || WardenCargo.CanManage(target, actor));
		}

		private static void Receive(long peer, ZDOID player, ZDOID target,int token)
		{
			if (target == ZDOID.None) { viewers.Remove(peer); sent.Remove(peer); return; }
			var actor = ZDOMan.instance?.GetZDO(player);
			var data = ZDOMan.instance?.GetZDO(target);
			if (actor == null || actor.GetOwner() != peer || data?.IsOwner() != true || !NearbyLiving(actor, data,token>0 ? MoodRange(actor) : Range)) return;
			bool accessible=CanPause(actor,data);
			bool mayPause = accessible && NearbyLiving(actor,data);
			if (mayPause) viewers[peer] = (target, Time.unscaledTime + 3f);
			else viewers.Remove(peer);
			if (token>0 && BiologicalTame(data) && TamedProgression.ShadowEnabled) ReplySample(peer,target,token,data,accessible);
			else sent.Remove(peer);
		}

		internal static void Tick()
		{
			if ((!Active && sent.Count == 0) || Time.unscaledTime < cleanup) return;
			float now = Time.unscaledTime;
			cleanup = now + 0.5f;
			expired.Clear();
			foreach (var pair in viewers)
				if (pair.Value.Until <= now) expired.Add(pair.Key);
			foreach (long peer in expired) viewers.Remove(peer);
			expired.Clear();
			foreach (var pair in sent) if (now - pair.Value.Time > 80f) expired.Add(pair.Key);
			foreach (long peer in expired) sent.Remove(peer);
		}

		internal static bool StopIfIdle(BaseAI ai, ZDO data)
		{
			if (!Active || data == null) return false;
			foreach (var view in viewers.Values)
			{
				if (view.Target != data.m_uid || view.Until <= Time.unscaledTime) continue;
				if (!data.IsOwner() || ai.IsAlerted() || ai.IsAggravated() || ai is MonsterAI monster && BehaviorPatches.HasCombatTarget(monster)
					|| GameAccess.Tame(ai)?.HaveRider() == true || CompanionFading.Blocking(data)
					|| FollowerRetreat.Current(data, Loyalty.Now) != RetreatReason.None
					|| GameAccess.Tamed(data) && CompanionMood.Current(data) != CreatureMood.Normal) return false;
				ai.StopMoving();
				return true;
			}
			return false;
		}
	}
}
