using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SoulEssence
	{
		private const string MedalEssenceReceipt="KC.MedalBank.v1.Essence", MedalDustReceipt="KC.MedalBank.v1.Dust";
		private const string MedalRpc="KC_PortableMedalGrant_v1";
		private static bool remoteMedalTrust;
		private static long remoteMedalEssence,remoteMedalDust;
		private static float nextMedalCheck;

		private static void SendMedalGrant(ChronicleRecord record,Player player,long world)
		{
			if(ZNet.instance?.GetServerPeer() is not ZNetPeer host) return;
			var packet=new ZPackage();
			packet.Write(player.GetPlayerID()); packet.Write(world);
			packet.Write(record.Granted(world,false)); packet.Write(record.Granted(world,true));
			rpc.InvokeRoutedRPC(host.m_uid,MedalRpc,packet);
			nextMedalCheck=Time.unscaledTime+5;
		}

		private static void ReceiveMedalGrant(long sender,ZPackage packet)
		{
			if(!Host || !Enabled || !Plugin.Settings.TrustPortableMedals.Value || packet?.Size()!=32) return;
			var player=PlayerAt(sender);
			long actor=GameAccess.PlayerId(player);
			var peer=ZNet.instance.GetPeer(sender);
			if(actor==0 || peer==null || !peer.IsReady() || peer.m_playerID!=0 && peer.m_playerID!=actor || packet.ReadLong()!=actor || packet.ReadLong()!=ZNet.instance.GetWorldUID()) return;
			long essence=packet.ReadLong(),dust=packet.ReadLong();
			if(essence<0 || dust<0) return;
			var wallet=Wallet(actor,true);
			if(wallet==null) return;
			// Ignore stale snapshots. The current wallet acknowledgement allows the client to reconcile.
			if(essence>=wallet.GetLong(MedalEssenceReceipt) && dust>=wallet.GetLong(MedalDustReceipt))
			{
				ApplyMedalGrant(wallet,essence,false);
				ApplyMedalGrant(wallet,dust,true);
			}
			Send(sender,actor);
		}
		internal static long PendingRemoteMedals(ChronicleRecord record)
		{
			if(Host || !remoteMedalTrust || record==null || !ZNet.instance) return 0;
			long world=ZNet.instance.GetWorldUID();
			return Math.Max(0,record.Granted(world,false)-remoteMedalEssence)+Math.Max(0,record.Granted(world,true)-remoteMedalDust);
		}
		internal static string MedalBlock(Player player,ChronicleRecord record)
		{
			if(record==null || !record.Milestones.BankKnown) return "Medal history could not be verified.";
			if(!Host && !remoteMedalTrust) return "This server must enable Trust portable medal saves to accept character rewards.";
			if((Host ? !Enabled : !receivedWallet || remoteBalance<0) || !ZNet.instance || !player || player!=Player.m_localPlayer ||
				Game.instance?.GetPlayerProfile()?.GetPlayerID()!=player.GetPlayerID()) return "The local character wallet is unavailable.";
			return null;
		}
		private static string ApplyMedalGrant(ZDO wallet,long target,bool dust)
		{
			string receipt=dust ? MedalDustReceipt : MedalEssenceReceipt;
			string balanceKey=dust ? DustKey : BalanceKey;
			long applied=wallet.GetLong(receipt);
			if(applied<0 || applied>target) return "Wallet receipts exceed this character save. Restore matching saves.";
			long due=target-applied;
			if(due==0) return null;
			int balance=wallet.GetInt(balanceKey);
			if(balance<0 || due>MaximumBalance-(long)balance) return "Make room in this wallet to receive the reserved reward.";
			// Both fields are on the same host-owned wallet and enter the same world snapshot.
			wallet.Set(balanceKey,balance+(int)due);
			wallet.Set(receipt,target);
			RecordGain(wallet,"Medal points",(int)due,dust);
			return null;
		}
		private static void RecoverMedalWallet()
		{
			if(Time.unscaledTime<nextMedalCheck) return;
			nextMedalCheck=Time.unscaledTime+5;
			var player=Player.m_localPlayer;
			var record=Chronicle.Record(player);
			if(record==null || record.Withdrawn==0 || MedalBlock(player,record)!=null) return;
			long world=ZNet.instance.GetWorldUID();
			if(record.Granted(world,true)==0 && record.Granted(world,false)==0) return;
			if(!Host)
			{
				if(record.Granted(world,true)>remoteMedalDust || record.Granted(world,false)>remoteMedalEssence)
					SendMedalGrant(record,player,world);
				return;
			}
			var wallet=Wallet(player.GetPlayerID(),true);
			if(wallet==null) return;
			ApplyMedalGrant(wallet,record.Granted(world,false),false);
			ApplyMedalGrant(wallet,record.Granted(world,true),true);
		}
		internal static string WithdrawMedals(Player player,int amount,bool dust,long expectedSpent)
		{
			var record=Chronicle.Record(player);
			string blocked=MedalBlock(player,record);
			if(blocked!=null) return blocked;
			if(amount<=0 || amount>record.Available || record.Withdrawn!=expectedSpent) return "Balance changed. Review the available points.";
			long world=ZNet.instance.GetWorldUID();
			if(!Host)
			{
				if(remoteMedalDust!=record.Granted(world,true) || remoteMedalEssence!=record.Granted(world,false))
					return "Wallet receipts are synchronizing. Review the balance before claiming again.";
				if(amount>MaximumBalance-(long)(dust?remoteDust:remoteBalance)) return "This amount exceeds wallet capacity.";
				if(!Chronicle.SaveWithdrawal(player,record,world,dust,amount,expectedSpent)) return "Withdrawal could not be saved.";
				SendMedalGrant(record,player,world);
				return null;
			}
			var wallet=Wallet(player.GetPlayerID(),true);
			if(wallet==null) return "The wallet is still loading.";
			blocked=ApplyMedalGrant(wallet,record.Granted(world,false),false) ?? ApplyMedalGrant(wallet,record.Granted(world,true),true);
			if(blocked!=null) return blocked;
			if(amount>MaximumBalance-(long)wallet.GetInt(dust?DustKey:BalanceKey)) return "This amount exceeds wallet capacity.";
			if(!Chronicle.SaveWithdrawal(player,record,world,dust,amount,expectedSpent)) return "Withdrawal could not be saved. Check the character save before retrying.";
			return ApplyMedalGrant(wallet,record.Granted(world,dust),dust);
		}
	}
}
