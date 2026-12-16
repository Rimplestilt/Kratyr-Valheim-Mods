using System;
using System.Collections.Generic;
using System.Linq;

namespace Kratyr.Companions
{
    internal static class Discoveries
    {
        private const string Key="KC.FieldGuide.v1", Rpc="KC_FieldGuide_v1";
        private static readonly HashSet<int> known=new();
        private static Player reader;
        internal static HashSet<int> For(Player player)
        {
            if(!ReferenceEquals(reader,player))
            {
                reader=player;
                known.Clear();
                if(player && player.m_customData.TryGetValue(Key,out var saved))
                    foreach(var word in saved.Split(',')) if(int.TryParse(word,out int hash)) known.Add(hash);
            }
            return known;
        }
        private static void Learn(Player p,int hash)
        {
            if(p && hash!=0 && For(p).Add(hash)) p.m_customData[Key]=string.Join(",",known);
        }
        internal static void Register(ZRoutedRpc rpc)=>rpc.Register<ZDOID,long>(Rpc,Receive);
        private static void Receive(long sender,ZDOID id,long actor)
        {
            var p=Player.m_localPlayer;
            if(!p || p.GetPlayerID()!=actor) return;
            var source=ZDOMan.instance?.GetZDO(id);
            if(source!=null && source.GetOwner()==sender) Learn(p,source.GetPrefab());
        }
        internal static void Notify(ZDO source,ZDO player)
        {
            try
            {
                long actor=GameAccess.PlayerId(player);
                if(actor==0 || source?.IsOwner()!=true) return;
                var p=Player.m_localPlayer;
                if(p && p.GetPlayerID()==actor) Learn(p,source.GetPrefab());
                else if(player.GetOwner()!=0) ZRoutedRpc.instance?.InvokeRoutedRPC(player.GetOwner(),Rpc,source.m_uid,actor);
            }
            catch(Exception e){Plugin.ReportFault("Creature discovery",e);}
        }
    }
}
