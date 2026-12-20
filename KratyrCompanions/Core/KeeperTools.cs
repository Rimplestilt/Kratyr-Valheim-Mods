using System;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Kratyr.Companions
{
    internal static class KeeperTools
    {
        const string Request="KC.Keeper.Request1", Reply="KC.Keeper.Result1", Apply="KC.Keeper.Edit1";
        static ConfigEntry<string> trusted;
        static ZRoutedRpc rpc;
        static Player protectedPlayer;
        static Character protectedMount;
        internal static bool Editor;
        internal static string Status="";
        internal static Action<Player,Vector3> Travel;
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ZNetPeer,Limit> limits=new();
        sealed class Limit { internal float Next; }
        internal static void Reset(){ rpc=null;Editor=false;Status="";protectedPlayer=null;protectedMount=null; }
        internal static void Register(ZRoutedRpc network)
        {
            Reset();rpc=network;
            rpc.Register<ZPackage>(Request,Receive);
            rpc.Register<string>(Reply,Result);
            rpc.Register<ZPackage>(Apply,ApplyEdit);
        }
        internal static void Install(ConfigFile config)
        {
            trusted=config.Bind("Host tools","TrustedAccounts","","Comma-separated exact network account IDs allowed to use all companion host tools. Never use player names.");
            foreach(var name in new[]{"companiongod","kc_stats","kc_set","kc_mountgod","kc_mounttp","kc_losses","kc_restore","kc_repay","kc_resplit","kc_help"})
                new Terminal.ConsoleCommand(name,"Kratyr host tools. Use kc_help for syntax.",(Terminal.ConsoleEvent)(args=>{
                    if(name=="kc_help"){
                        args.Context.AddString("kc_resplit <loss user:serial> <from ID> <to ID> <essence> [confirm] (local host only)");
                        args.Context.AddString("companiongod | kc_stats | kc_set <field> <integer> | kc_mountgod [player] | kc_mounttp <x> <y> <z> [player] | kc_losses [page] | kc_restore <id> [confirm] | kc_repay <player ID> <loss user:serial> <essence> (local host only)");
                        args.Context.AddString(string.Join(", ",Fields.Concat(KeeperRules.Axes))+" | trait.<id> 0-3");
                        return;
                    }
                    if(!Plugin.Active || !Player.m_localPlayer || rpc==null)return;
                    if(CompanionNetwork.IsHost && !args.Context.IsCheatsEnabled()){args.Context.AddString("Enable devcommands as host.");return;}
                    var p=Player.m_localPlayer;
                    var c=ConstructCommands.Target(p)?.Body ?? GameAccess.Target(p);
                    if(name=="kc_stats"){
                        if(!Editor){args.Context.AddString("Enable companiongod first.");return;}
                        if(!c || c is Player){args.Context.AddString("Aim at a creature.");return;}
                        var data=GameAccess.Data(c);
                        var record=data==null?null:CreatureTraining.Read(data);
                        if(record!=null)args.Context.AddString($"Training {record.Level}  TP {record.Points}  XP {record.XP:0.##}\\n"+string.Join(", ",record.Attributes.Select((row,i)=>$"{(CreatureAttribute)i} {row.Natural}+{row.Allocated}")));
                        args.Context.AddString($"{c.GetHoverName()}  HP {c.GetHealth():0.#}/{c.GetMaxHealth():0.#}  Stars {c.GetLevel()-1}");
                        return;
                    }
                    Send(c,name+(args.Args.Length>1?" "+string.Join(" ",args.Args.Skip(1)):""));
                }));
        }
        internal static bool Protected(Character c)=>protectedPlayer && c && protectedPlayer==Player.m_localPlayer && !protectedPlayer.IsDead() &&
            (c==protectedPlayer || (c==protectedMount && (protectedPlayer.GetDoodadController() as Sadle)?.GetCharacter()==c));
        internal static void Send(Character c,string command)
        {
            if(rpc==null)return;
            var p=new ZPackage();p.Write(GameAccess.Data(c)?.m_uid??ZDOID.None);p.Write(command);
            if(CompanionNetwork.IsHost){p.SetPos(0);Receive(ZNet.GetUID(),p);}
            else if(ZNet.instance.GetServerPeer() is ZNetPeer server)rpc.InvokeRoutedRPC(server.m_uid,Request,p);
        }
        static bool Server(long peer)=>CompanionNetwork.IsHost?peer==ZNet.GetUID():ZNet.instance?.GetServerPeer()?.m_uid==peer;
        static void Answer(long peer,string text)
        {
            if(peer==ZNet.GetUID())Result(peer,text);
            else if(peer!=0 && ZNet.instance.GetPeer(peer)!=null)rpc.InvokeRoutedRPC(peer,Reply,text);
        }
        static void Result(long sender,string text)
        {
            if(!Server(sender) || !Player.m_localPlayer)return;
            var p=Player.m_localPlayer;
            if(text=="@editor"){
                Editor=!Editor;
                text=Editor?"Companion editor enabled. Open a Creature Book.":"Companion editor disabled.";
            }else if(text=="@guard"){
                if(protectedPlayer){protectedPlayer=null;protectedMount=null;text="Protection off.";}
                else{
                    protectedPlayer=p;protectedMount=(p.GetDoodadController() as Sadle)?.GetCharacter();
                    text=protectedMount?"Rider and current mount protected.":"Player protected. Toggle again while mounted to include your mount.";
                }
            }else if(text.StartsWith("@move ")){
                if(!Destination(text.Split(' '),out var dest) || Travel==null || !(p.GetDoodadController() is Sadle) || p.IsDead() || p.IsTeleporting())
                    text="Ride a mount with compatible Kratyr Taming installed.";
                else{Travel(p,dest);return;}
            }
            Status=text;
            Console.instance?.AddString(text);
            p.Message(MessageHud.MessageType.TopLeft,text);
        }
        static bool Destination(string[] parts,out Vector3 point)
        {
            point=default;
            if(parts.Length!=4)return false;
            for(int i=0;i<3;i++){
                if(!float.TryParse(parts[i+1],NumberStyles.Float,CultureInfo.InvariantCulture,out float v) || float.IsNaN(v) || Mathf.Abs(v)>(i==1?3000:10500))return false;
                point[i]=v;
            }
            return point.y>=0;
        }
        static void Receive(long sender,ZPackage packet)
        {
            if(!Plugin.Active || !CompanionNetwork.IsHost || packet.Size()>240)return;
            try{
                bool local=sender==ZNet.GetUID();
                var peer=local?null:ZNet.instance.GetPeer(sender);
                if(!local){
                    if(peer==null || !peer.IsReady())return;
                    var limit=limits.GetValue(peer,_=>new Limit());
                    if(limit.Next>Time.unscaledTime)return;
                    limit.Next=Time.unscaledTime+.2f;
                    var account=peer.m_socket.GetHostName();
                    if(string.IsNullOrWhiteSpace(account) || !KeeperRules.Authorized(ZNet.instance.IsAdmin(account),account,trusted.Value)){
                        Answer(sender,"Host permission required.");return;
                    }
                }else if(!Console.instance || !Console.instance.IsCheatsEnabled()){Answer(sender,"Enable devcommands.");return;}
                var player=local?GameAccess.Data(Player.m_localPlayer):ZDOMan.instance.GetZDO(peer.m_characterID);
                if(player==null || GameAccess.PlayerId(player)==0 || player.GetOwner()!=sender)return;
                var id=packet.ReadZDOID();var cmd=packet.ReadString();var args=cmd.Split(' ');
                if(cmd=="companiongod"){Answer(sender,"@editor");return;}
                if(args[0]=="kc_mountgod" || args[0]=="kc_mounttp"){
                    bool guard=args[0]=="kc_mountgod";
                    if(!guard && !Destination(args.Take(4).ToArray(),out _)){Answer(sender,"kc_mounttp <x> <y> <z> [player name]");return;}
                    string name=string.Join(" ",args.Skip(guard?1:4));
                    long rider=sender;
                    if(name.Length>0){
                        var matches=ZNet.instance.GetPeers().Where(x=>x.IsReady() && x.m_playerName.Equals(name,StringComparison.OrdinalIgnoreCase)).Select(x=>x.m_uid).ToList();
                        if(Player.m_localPlayer && Player.m_localPlayer.GetPlayerName().Equals(name,StringComparison.OrdinalIgnoreCase))matches.Add(ZNet.GetUID());
                        if(matches.Count!=1){Answer(sender,"Use the exact name of one online player.");return;}
                        rider=matches[0];
                    }
                    Plugin.Log.LogInfo($"Host tools: {sender} requested {args[0]} for {rider}.");
                    Answer(rider,guard?"@guard":"@move "+string.Join(" ",args.Skip(1).Take(3)));
                    if(rider!=sender)Answer(sender,"Request sent to "+name+".");
                    return;
                }
                if(args[0]=="kc_resplit"){
                    Answer(sender,local?SoulEssence.ResplitLoss(args):"Local host only.");
                    return;
                }
                if(args[0]=="kc_repay"){
                    if(local) Answer(sender,SoulEssence.RepayLoss(args));
                    else Answer(sender,"Local host only.");
                    return;
                }
                if(args[0]=="kc_losses" || args[0]=="kc_restore"){Answer(sender,SoulEssence.RecoveryCommand(player,args,id));return;}
                var data=ZDOMan.instance.GetZDO(id);
                if(args.Length!=3 || args[0]!="kc_set" || data==null || !int.TryParse(args[2],out int amount) ||
                    (data.GetPosition()-player.GetPosition()).sqrMagnitude>10000 || RecallNetwork.TargetBusy(id) || SoulEssence.TargetPending(id)){
                    Answer(sender,"Aim at a nearby creature. Use kc_set <field> <integer>.");return;
                }
                Plugin.Log.LogInfo($"Host tools: {sender} target {id}, {args[1]} = {amount}");
                if(data.IsOwner()){Answer(sender,Edit(data,args[1],amount));return;}
                if(data.GetOwner()==0){Answer(sender,"Move closer until the creature loads.");return;}
                var edit=new ZPackage();edit.Write(id);edit.Write(args[1]);edit.Write(amount);
                rpc.InvokeRoutedRPC(data.GetOwner(),Apply,edit);
                Answer(sender,"Sent to the creature owner. Check the refreshed value.");
            }catch(Exception ex){Plugin.Log.LogWarning("Companion tool request failed: "+ex.GetType().Name);}
        }
        static void ApplyEdit(long sender,ZPackage p)
        {
            if(!Plugin.Active || !Server(sender))return;
            var data=ZDOMan.instance.GetZDO(p.ReadZDOID());
            if(data!=null && data.IsOwner())Edit(data,p.ReadString(),p.ReadInt());
        }
        internal static readonly string[] Fields=new[]{"hp","stars","trust","reliability","bond","level","tp","xp","kills","assists","bosses"}
            .Concat(Enum.GetNames(typeof(CreatureAttribute))).Concat(Enum.GetNames(typeof(CreatureAttribute)).Select(x=>"tp."+x)).ToArray();
        static string Edit(ZDO data,string key,int value)
        {
            var c=GameAccess.Instance(data.m_uid)?.GetComponent<Character>();
            if(!c || c is Player || c.IsDead() || !data.IsOwner() || CompanionFading.Blocking(data) || value<0 || value>CreatureTrainingRecord.SafetyLimit)return "Invalid target or value.";
            if(key=="hp"){
                if(value<1 || value>c.GetMaxHealth())return "Choose HP between 1 and maximum.";
                c.SetHealth(value);return "HP updated.";
            }
            if(key=="bond")return CompanionBond.SetOwnerBond(data,value)?"Owner Bond saved.":"Select an owned companion and a value from 0 to 100.";
            if(key=="stars"){
                if(!GameAccess.Tamed(data) || GameAccess.IsSummon(data) || value>100 || c.GetComponent<Growup>())return "Select an adult tame and 0 to 100 stars.";
                if(CreatureTraining.Read(data) is CreatureTrainingRecord existing && existing.TrainedLevel>value+1)return "Below purchased star level.";
                c.SetLevel(value+1);TamedProgression.Refresh(c);return "Star level updated.";
            }
            if(key=="trust" || key=="reliability"){
                if(!GameAccess.Tamed(data) || value>100)return "Choose a tame and a value from 0 to 100.";
                data.Set(key=="trust"?Loyalty.ValueKey:Loyalty.ReliabilityKey,(float)value);return "Relationship updated.";
            }
            int axis=Array.FindIndex(KeeperRules.Axes,x=>x.Equals(key,StringComparison.OrdinalIgnoreCase));
            if(axis>=0){
                if(value>100 || TemperamentRecord.Decode(TemperamentStorage.Read(data),out var frozen)!=TemperamentDataStatus.Valid)return "Requires an existing temperament and 0 to 100.";
                var existing=ShadowTemperament.Bytes(data);
                uint revision=0;
                var current=frozen.Emotions;
                if(existing!=null && !ShadowCheckpoint.Read(existing,out current,out revision,out _))return "Unreadable emotion checkpoint.";
                var bytes=frozen.Encode();
                if(axis<9)bytes[7+axis]=(byte)value;
                if(TemperamentRecord.Decode(bytes,out var changed)!=TemperamentDataStatus.Valid)return "Invalid temperament.";
                var checkpoint=ShadowCheckpoint.Pack(current,revision+1,Loyalty.Now);
                if(axis>=9)checkpoint[axis-8]=(byte)value;
                if(axis<9)data.Set(TemperamentStorage.Key,changed.Encode());
                data.Set(TemperamentStorage.EmotionKey,checkpoint);
                return "Temperament updated. Live feelings continue to change.";
            }
            var r=CreatureTraining.Read(data);
            if(r==null || !CreatureTraining.Allowed(data))return "No active training record.";
            var copy=CreatureTrainingRecord.Decode(r.Encode());
            if(copy==null)return "Training data unavailable.";
            switch(key){
                case "level":copy.Level=value;copy.XP=0;break;
                case "tp":copy.Points=value;break;
                case "xp":if(value>=CreatureTraining.Settings.LevelCurve.Required(copy.Level))return "XP must be below the next level.";copy.XP=value;break;
                case "kills":copy.Kills=value;break;
                case "assists":copy.Assists=value;break;
                case "bosses":copy.Bosses=value;break;
                default:
                    if(key.StartsWith("trait.")){
                        var t=Enum.GetValues(typeof(CreatureTrait)).Cast<CreatureTrait>().Select(CreatureTraits.Find).FirstOrDefault(t=>t?.Id.ToString()==key.Substring(6));
                        var settings=CreatureTraining.Settings;
                        bool summon=GameAccess.IsSummon(data);
                        var prefab=GameAccess.Prefab(data)?.name;
                        if(t==null || !CreatureTraining.TraitsEnabled(data) || value>0 && !CreatureTraits.Pool(summon?settings.SummonPool:settings.TamePool,prefab,CreatureTraining.MountedSpecies(prefab),!summon && settings.MobilityTraits,settings.Amphibious,CreatureTraining.BodyTraits(data),settings.ExpansionIds).Contains(t)
                            || !KeeperRules.ChangeTrait(copy,t,value))return "Check trait eligibility, conflicts, available slots and rank.";
                        break;
                    }
                    if(key.StartsWith("rank.") && copy.Traits!=null){
                        int i=Array.FindIndex(copy.Traits,t=>t.ToString()==key.Substring(5));
                        if(i<0 || CreatureTraits.Find(copy.Traits[i])?.Ranked!=true || value<1 || value>3)return "Choose a ranked trait and rank 1 to 3.";
                        copy.TraitRanks??=Enumerable.Repeat((byte)1,copy.Traits.Length).ToArray();
                        copy.TraitRanks[i]=(byte)value;
                        break;
                    }
                    bool allocated=key.StartsWith("tp.",StringComparison.OrdinalIgnoreCase);
                    string name=allocated?key.Substring(3):key;
                    if(!Enum.TryParse(name,true,out CreatureAttribute a) || !string.Equals(a.ToString(),name,StringComparison.OrdinalIgnoreCase) || !Enum.IsDefined(typeof(CreatureAttribute),a))return "Unknown field.";
                    ref var row=ref copy.Attributes[(int)a];
                    if(!allocated && value>CreatureTraining.Settings.NaturalCap)return "Above host natural cap.";
                    if(allocated)row.Allocated=value;else{row.Natural=value;row.XP=0;}
                    if(a==CreatureAttribute.Riding && row.Natural+row.Allocated>100)return "Riding caps at 100.";
                    break;
            }
            copy.AdvanceRevision();
            if(CreatureTrainingRecord.Decode(copy.Encode())==null)return "Invalid training values.";
            CreatureTraining.Save(data,copy);
            if(Construct.IsPrefab(data))c.GetComponent<Construct>()?.RefreshTrainingEffects();
            else TamedProgression.Refresh(c);
            return key+" saved.";
        }
    }

    public static partial class KratyrTamingIntegration
    {
        public static void RegisterKeeperTravel(Action<Player,Vector3> teleport)=>KeeperTools.Travel=teleport;
    }
}
