using System.Collections.Generic;

namespace Kratyr.Companions
{
    internal static partial class SoulEssence
    {
        private const string EditRpc = "KC.SubclassEdit.1", ConfirmedKey = "KC.SubclassEdit.Confirmed";
        private static readonly Dictionary<long,(long Peer,ZDOID Character,int Before,long Session)> editSessions = new();
        private static long editSession;
        private static float nextEditCleanup;
        private static readonly List<long> endedEdits = new();
        private static void ExpireDisconnectedEdits()
        {
            if (editSessions.Count == 0 || UnityEngine.Time.unscaledTime < nextEditCleanup) return;
            nextEditCleanup = UnityEngine.Time.unscaledTime + 1f;
            foreach (var entry in editSessions)
            {
                var player = PlayerAt(entry.Value.Peer);
                if (player == null || player.m_uid != entry.Value.Character || GameAccess.PlayerId(player) != entry.Key)
                    endedEdits.Add(entry.Key);
            }
            foreach (long actor in endedEdits) editSessions.Remove(actor);
            endedEdits.Clear();
        }
        internal static int ConfirmedSlots(ZDO player)
        {
            if (Host && Wallet(GameAccess.PlayerId(player),false) is ZDO wallet)
                return wallet.GetInt(ConfirmedKey,player.GetInt(PlayerClasses.SlotsKey));
            return player.GetInt(PlayerClasses.SlotsKey);
        }
        internal static void EditRequest(int action,int before,int after,int quote)
        {
            if (rpc==null || !Player.m_localPlayer) return;
            if (action==0) editSession=System.DateTime.UtcNow.Ticks;
            if (action==2 && editSession==0) return;
            var packet=new ZPackage();
            packet.Write(action); packet.Write(before); packet.Write(after); packet.Write(quote); packet.Write(Revision); packet.Write(editSession);
            packet.SetPos(0);
            if (Host) ReceiveEdit(ZNet.GetUID(),packet);
            else if (ZNet.instance.GetServerPeer() is ZNetPeer server) rpc.InvokeRoutedRPC(server.m_uid,EditRpc,packet);
            if (action!=0) editSession=0;
        }
        private static void ReceiveEdit(long peer,ZPackage packet)
        {
            if (!Host || packet==null || packet.Size()!=32 || PlayerAt(peer) is not ZDO player) return;
            long actor=GameAccess.PlayerId(player);
            if(actor==0 || !Ready) return;
            int action=packet.ReadInt(), before=packet.ReadInt(), after=packet.ReadInt(), quote=packet.ReadInt();
            long revision=packet.ReadLong(), session=packet.ReadLong();
            if(action==2)
            {
                if(editSessions.TryGetValue(actor,out var active) && active.Peer==peer && active.Session==session) editSessions.Remove(actor);
                return;
            }
            if (action<0 || action>1 || !CompanionNetwork.SpecializationEnabled || player.GetBool(ZDOVars.s_dead) || PlayerResurrection.IsDownedRecord(player)) return;
            var wallet=Wallet(actor,true);
            if(wallet==null) return;
            int confirmed=wallet.GetInt(ConfirmedKey,-1);
            if(confirmed<0)
            {
                confirmed=peer==ZNet.GetUID()?PlayerClasses.Packed(Player.m_localPlayer):player.GetInt(PlayerClasses.SlotsKey);
                if((peer!=ZNet.GetUID() && !player.GetBool("KC.SubclassEdit.Ready")) || before!=confirmed) { Notify(actor,"Subclass selections are synchronizing. Reopen Classes."); return; }
                wallet.Set(ConfirmedKey,confirmed);
            }
            int level=peer==ZNet.GetUID()?Leadership.Level(Player.m_localPlayer):Leadership.Level(player);
            int balance=wallet.GetInt(BalanceKey);
            if (before!=confirmed || revision!=wallet.GetLong(RevisionKey) || spends.ContainsKey(actor))
            { Notify(actor,"Your wallet or subclass selections changed. Reopen Classes."); return; }
            if(action==0)
            {
                if (session>0 && balance>=AugmentBalance.EditCost(level) && PlayerClasses.Slots(level)>0)
                    editSessions[actor]=(peer,player.m_uid,before,session);
                return;
            }
            if(!PlayerClasses.ValidEdit(before,after,level)) return;
            bool replacement=false;
            for(int shift=0;shift<12;shift+=4)
                if(((before>>shift)&15)!=0 && (((before^after)>>shift)&15)!=0) replacement=true;
            if(replacement && (!editSessions.TryGetValue(actor,out var edit) || edit!=(peer,player.m_uid,before,session)))
            { Notify(actor,"Choose Change Subclasses before replacing a selection."); return; }
            int cost=PlayerClasses.Fee(before,after,level);
            if(cost!=quote || balance<cost) { Notify(actor,"Subclass editing cost or balance changed."); return; }
            editSessions.Remove(actor);
            wallet.Set(ConfirmedKey,after);
            wallet.Set(BalanceKey,balance-cost);
            Chronicle.Account(wallet, actor, "essence.spent", cost);
            wallet.Set(RevisionKey,revision+1);
            if(peer==ZNet.GetUID()) PlayerClasses.Accept(Player.m_localPlayer,after);
            Notify(actor,$"Subclass selections confirmed. Spent {cost} Soul Essence.");
        }
    }
}
