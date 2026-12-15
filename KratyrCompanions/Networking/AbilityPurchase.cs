using System;
using UnityEngine;

namespace Kratyr.Companions
{
	// Character ranks are owner-saved. A remote purchase needs a one-shot host approval
	// before the existing writer rechecks its ordinary points and eligibility conditions.
	internal static class AbilityPurchase
	{
		private const string Request="KC_AbilityPurchaseCheck_v1", Reply="KC_AbilityPurchaseReply_v1";
		private static int serial,pendingId,approved=-1;
		private static long pendingActor;
		private static Player pendingPlayer;
		private static float deadline;
		private static Action pending;
		internal static void Reset() { pending=null;pendingPlayer=null;approved=-1; }
		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<int,int>(Request,Receive);
			rpc.Register<int,bool>(Reply,Result);
		}
		internal static bool Allow(int id,Action retry)
		{
			if(!CompanionNetwork.CanUseAbilities || !AbilityMilestones.Meets(LeadershipAbilities.EligibleLevel,AbilityMilestones.Required(id))) return false;
			if(CompanionNetwork.IsHost || approved==id) return true;
			var player=Player.m_localPlayer;
			var host=ZNet.instance?.GetServerPeer();
			if(!player || host==null || pending!=null && Time.unscaledTime<deadline) return false;
			pending=retry;pendingPlayer=player;pendingId=id;pendingActor=player.GetPlayerID();deadline=Time.unscaledTime+5f;
			ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid,Request,++serial,id);
			return false;
		}
		private static void Receive(long sender,int token,int id)
		{
			if(!CompanionNetwork.IsHost || (uint)id>=(uint)AbilityMilestones.Count) return;
			var peer=ZNet.instance.GetPeer(sender);
			if(peer==null || !peer.IsReady()) return;
			var player=ZDOMan.instance.GetZDO(peer.m_characterID);
			bool ok=CompanionNetwork.CanUseAbilities && player!=null && player.GetOwner()==sender && GameAccess.PlayerId(player)!=0
				&& AbilityMilestones.Meets(Math.Max(Leadership.Level(player),player.GetInt(LeadershipAbilities.MilestoneKey)),AbilityMilestones.Required(id));
			ZRoutedRpc.instance.InvokeRoutedRPC(sender,Reply,token,ok);
		}
		private static void Result(long sender,int token,bool ok)
		{
			if(CompanionNetwork.IsHost || sender!=ZNet.instance?.GetServerPeer()?.m_uid || pending==null || token!=serial) return;
			var action=pending;pending=null;
			var player=Player.m_localPlayer;
			if(!ok || !player || player!=pendingPlayer || player.GetPlayerID()!=pendingActor || Time.unscaledTime>deadline) return;
			approved=pendingId;
			try { action(); } finally { approved=-1; }
		}
	}
}
