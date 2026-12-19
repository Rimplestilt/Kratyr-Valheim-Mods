using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
    internal static partial class SoulEssence
    {
        // Persist only durable identity and progression. Never copy equipment, loot, RPCs,
        // inventory, active orders, death flags or in-progress economic transactions.
        const int Slots=12;
        const string IndexKey="KC.Restore.v1.Index", SlotKey="KC.Restore.v1.";
        static readonly Dictionary<long,(string Token,float Expires)> quotes=new();
        static string CaptureRecovery(ZDO d)
        {
            try{
                bool golem=Construct.IsPrefab(d);
                if(!d.Persistent || (!golem && GameAccess.Prefab(d)?.GetComponent<Growup>()!=null) || (!golem && GameAccess.IsSummon(d)) || (!golem && !GameAccess.Tamed(d)) ||
                   d.GetLong(SummonActions.SubsumeApplied)!=0 || d.GetLong(CompanionState.OwnerKey)==0 || d.GetLong(CompanionState.CommunityKey)!=0)return null;
                var p=new ZPackage();
                p.Write(d.GetPrefab());p.Write((golem?Construct.DisplayName(d):CompanionNetwork.RosterName(d))??"");
                p.Write(d.GetString(CompanionState.OwnerNameKey,""));
                p.Write(Chronicle.Identity(d));p.Write(d.GetLong("KC.Chronicle.World",ZNet.instance.GetWorldUID()));
                p.Write(d.GetInt(ZDOVars.s_level,1));p.Write(d.GetString(ZDOVars.s_tamedName,""));
                p.Write(d.GetInt("KratyrCompanions.DomesticOrigin",1));
                p.Write(d.GetFloat(Loyalty.ValueKey,-1));p.Write(d.GetFloat(Loyalty.ReliabilityKey,-1));
                p.Write(CreatureTraining.SnapshotForGrowth(d).Record??"");
                p.Write(d.GetLong(CreatureTraining.RecoveredXpKey));
                p.Write(d.GetString(Construct.KitTrainingKey,""));p.Write(d.GetString("KC_Construct.Name",""));
                p.Write(d.GetInt("KC_Construct.TrainedLevel",1));
                p.Write(d.GetInt("KratyrTaming.Sex.v1"));p.Write((d.GetBool("KT.RideAptitude.v2")?"v2:":"")+d.GetString("KT.RideAptitude.v1",""));p.Write(d.GetInt("KC.SpeciesPerk.v1"));
                p.Write(d.GetLong(TemperamentStorage.HistoryKey));
                p.Write(TemperamentStorage.Read(d)??Array.Empty<byte>());p.Write(d.GetByteArray(TemperamentStorage.EmotionKey,Array.Empty<byte>()));
                for(int i=0;i<CompanionBond.Capacity;i++){
                    p.Write(d.GetLong("KratyrCompanions.Bond.Player."+i));p.Write(d.GetFloat("KratyrCompanions.Bond.Value."+i));p.Write(d.GetLong("KratyrCompanions.Bond.Updated."+i));
                }
                return p.Size()>8192?null:(golem?"G":"T")+p.GetBase64();
            }catch(Exception e){Plugin.Log.LogWarning("Recovery snapshot unavailable: "+e.GetType().Name);return null;}
        }

        static void ArchiveDeath(ZDOID id,string snapshot,long owner,int first,long borrower,int second,bool dust)
        {
            if(owner==0 || snapshot==null || !Host)return;
            try{
                var wallet=Wallet(owner,true);
                if(wallet==null)return;
                var entry=new ZPackage();
                entry.Write(id);entry.Write(DateTime.UtcNow.Ticks);entry.Write(first);entry.Write(borrower);entry.Write(second);entry.Write(dust);entry.Write(snapshot);
                int n=Mathf.Clamp(wallet.GetInt(IndexKey),0,Slots-1);
                wallet.Set(SlotKey+n,entry.GetBase64());wallet.Set(IndexKey,(n+1)%Slots);
            }catch(Exception e){Plugin.Log.LogWarning("Could not archive death: "+e.GetType().Name);}
        }
        sealed class Loss
        {
            internal ZDO Wallet;
            internal string Key,Token,Name,Body;
            internal long Owner,Borrower,Time;
            internal int First,Second,Prefab;
            internal bool Dust;
            internal ZDOID Original;
            internal string Label=>$"{Token}  {new DateTime(Time,DateTimeKind.Utc):yyyy-MM-dd HH:mm} UTC  {Name}  {First}+{Second} {(Dust?"Dust":"Essence")}";
        }
        static IEnumerable<Loss> Losses()
        {
            foreach(var pair in wallets)for(int i=0;i<Slots;i++){
                string key=SlotKey+i;
                string value=pair.Value.GetString(key,"");
                if(value.Length==0)continue;
                Loss item;
                try{
                    var p=new ZPackage(value);
                    item=new Loss{Wallet=pair.Value,Owner=pair.Key,Key=key,Original=p.ReadZDOID(),Time=p.ReadLong(),First=p.ReadInt(),Borrower=p.ReadLong(),Second=p.ReadInt(),Dust=p.ReadBool(),Body=p.ReadString()};
                    var s=new ZPackage(item.Body.Substring(1));
                    item.Prefab=s.ReadInt();item.Name=s.ReadString();
                    item.Token=item.Time.ToString("x");
                }catch{continue;}
                yield return item;
            }
        }
        internal static string RecoveryCommand(ZDO actor,string[] args,ZDOID target)
        {
            if(!Host)return "Host only.";
            Index();
            var list=Losses().OrderByDescending(x=>x.Time).ToList();
            if(args[0]=="kc_losses"){
                int page=args.Length==2 && int.TryParse(args[1],out int n)?Mathf.Clamp(n,1,Math.Max(1,(list.Count+4)/5)):1;
                return list.Count==0?"No archived deaths. Only new permanent losses can be recovered.":
                    $"Deaths {page}/{(list.Count+4)/5}   owner + borrower\n"+string.Join("\n",list.Skip((page-1)*5).Take(5).Select(x=>x.Label));
            }
            if(args.Length<2)return "kc_restore <id> to preview";
            var loss=list.SingleOrDefault(x=>x.Token==args[1]);
            if(loss==null)return "Unknown or already restored loss.";
            var position=actor.GetPosition();
            long requester=GameAccess.PlayerId(actor);
            if(args.Length!=3 || args[2]!="confirm"){
                quotes[requester]=(loss.Token,Time.unscaledTime+90);
                return loss.Label+$"\nOwner {loss.Owner} pays {loss.First}. Borrower {loss.Borrower} pays {loss.Second}. "+
                (loss.Dust?"Aim at the owner's fresh matching golem. Its training will be replaced. ":"Stand on open ground. ")+$"kc_restore {loss.Token} confirm";
            }
            if(!quotes.TryGetValue(requester,out var quote) || quote.Token!=loss.Token || Time.unscaledTime>quote.Expires)
                return "Preview this loss first with kc_restore "+loss.Token;
            if(ZDOMan.instance.GetZDO(loss.Original)!=null)return "Original body still exists. Wait for removal.";
            string currency=loss.Dust?DustKey:BalanceKey;
            var other=loss.Second>0?Wallet(loss.Borrower,false):null;
            if(loss.First<0 || loss.Second<0 || loss.Second>0 && (other==null || other==loss.Wallet) ||
                spends.ContainsKey(loss.Owner) || loss.Second>0 && spends.ContainsKey(loss.Borrower) ||
                !KeeperRules.CanReverse(loss.Wallet.GetInt(currency),loss.First,other?.GetInt(currency)??0,loss.Second,other==loss.Wallet))
                return "Both recipients must have their credited amounts available. No changes made.";
            var s=new ZPackage(loss.Body.Substring(1));s.ReadInt();s.ReadString();
            string ownerName=s.ReadString();var identity=s.ReadZDOID();long world=s.ReadLong();
            int level=s.ReadInt();string name=s.ReadString();int origin=s.ReadInt();
            float trust=s.ReadSingle(),reliability=s.ReadSingle();
            string training=s.ReadString();var record=CreatureTrainingRecord.Decode(training);
            if(training.Length>0 && record==null)return "Incompatible training record.";
            long recovered=s.ReadLong();string baseline=s.ReadString(),nickname=s.ReadString();int trained=s.ReadInt();
            int sex=s.ReadInt();string innate=s.ReadString();int perk=s.ReadInt();long history=s.ReadLong();
            var personality=s.ReadByteArray();var emotions=s.ReadByteArray();
            var bonds=new (long Player,float Value,long Stamp)[CompanionBond.Capacity];
            for(int i=0;i<bonds.Length;i++)bonds[i]=(s.ReadLong(),s.ReadSingle(),s.ReadLong());
            if(loss.Dust!=(loss.Body[0]=='G') || level<1 || level>101 || ownerName.Length>256 || name.Length>256)return "Unsupported recovery data.";
            if(GameAccess.Objects.Values.Any(x=>x.GetPrefab()==loss.Prefab && Chronicle.Identity(x)==identity && x.GetLong("KC.Chronicle.World",ZNet.instance.GetWorldUID())==world))
                return "This identity already exists.";
            var prefab=ZNetScene.instance.GetPrefab(loss.Prefab);
            if(!prefab || !prefab.GetComponent<Character>() || prefab.GetComponent<Player>() || Construct.IsPrefab(loss.Prefab)!=loss.Dust)return "Original prefab unavailable.";
            GameObject spawned=null;
            ZDO d;
            if(loss.Dust){
                d=ZDOMan.instance.GetZDO(target);
                if(d==null || !Construct.Valid(d) || d.GetPrefab()!=loss.Prefab || d.GetLong(Construct.CreatorKey)!=loss.Owner || !d.IsOwner() ||
                   (d.GetPosition()-position).sqrMagnitude>100 || CompanionFading.Blocking(d) || TargetPending(target) ||
                   CreatureTraining.Read(d) is CreatureTrainingRecord r && (r.Level!=0 || r.XP!=0 || r.Points!=0 || r.Attributes.Any(x=>x.Allocated>0)))
                    return "Aim at an untrained matching golem belonging to the original owner and simulated by the server.";
            }else{
                if(!ZNetScene.instance.IsAreaReady(position) || prefab.GetComponent<Growup>() || !prefab.GetComponent<BaseAI>())return "Load an open area on the host with the original tameable prefab.";
                d=null;
            }
            // One synchronous server transaction. Remove the claim before spawning so re-entry cannot duplicate it.
            quotes.Remove(requester);
            string saved=loss.Wallet.GetString(loss.Key);
            loss.Wallet.Set(loss.Key,"");
            try{
                if(!loss.Dust){
                    spawned=UnityEngine.Object.Instantiate(prefab,position+Vector3.up*.4f,Quaternion.identity);
                    var c=spawned.GetComponent<Character>();
                    d=GameAccess.Data(c);
                    if(d==null || !d.IsOwner() || !spawned.GetComponent<Tameable>())throw new InvalidOperationException();
                    c.SetLevel(Mathf.Max(1,level));c.SetTamed(true);
                    if(!c.IsTamed())throw new InvalidOperationException();
                    d.Persistent=true;d.Set(ZDOVars.s_tamedName,name);d.Set("KratyrCompanions.DomesticOrigin",origin);
                    new CompanionState{Owner=loss.Owner,OwnerName=ownerName,Revision=1}.Write(d);
                    if(trust>=0)d.Set(Loyalty.ValueKey,trust);
                    if(reliability>=0)d.Set(Loyalty.ReliabilityKey,reliability);
                    if(sex!=0)d.Set("KratyrTaming.Sex.v1",sex);
                    if(perk!=0)d.Set("KC.SpeciesPerk.v1",perk);
                }else{
                    Construct.SetNickname(d,nickname);d.Set(Construct.KitTrainingKey,baseline);d.Set("KC_Construct.TrainedLevel",trained);
                }
                d.Set("KC.Chronicle.Origin",identity);d.Set("KC.Chronicle.World",world);
                if(record!=null)CreatureTraining.Save(d,record);
                d.Set(CreatureTraining.RecoveredXpKey,recovered);
                if(innate.StartsWith("v2:",StringComparison.Ordinal)){d.Set("KT.RideAptitude.v2",true);innate=innate.Substring(3);}
                if(innate.Length>0)d.Set("KT.RideAptitude.v1",innate);
                if(history!=0)d.Set(TemperamentStorage.HistoryKey,history);
                if(personality.Length>0)d.Set(TemperamentStorage.Key,personality);
                if(emotions.Length>0)d.Set(TemperamentStorage.EmotionKey,emotions);
                for(int i=0;i<CompanionBond.Capacity;i++){
                    d.Set("KratyrCompanions.Bond.Player."+i,bonds[i].Player);d.Set("KratyrCompanions.Bond.Value."+i,bonds[i].Value);d.Set("KratyrCompanions.Bond.Updated."+i,bonds[i].Stamp);
                }
            }catch{
                if(spawned)ZNetScene.instance.Destroy(spawned);
                loss.Wallet.Set(loss.Key,saved);
                return "Restore failed. No payment taken.";
            }
            void Pay(ZDO wallet,int amount,long recipient){
                if(amount==0)return;
                wallet.Set(currency,wallet.GetInt(currency)-amount);
                wallet.Set(RevisionKey,wallet.GetLong(RevisionKey)+1);
                Notify(recipient,$"Returned {amount} {(loss.Dust?"Anima Dust":"Soul Essence")} for the revival of {loss.Name}.");
            }
            Pay(loss.Wallet,loss.First,loss.Owner);Pay(other,loss.Second,loss.Borrower);
            Plugin.Log.LogInfo($"Companion recovery {loss.Token} by {GameAccess.PlayerId(actor)}: {loss.Original} -> {d.m_uid}, credited amounts reversed {loss.First}+{loss.Second}.");
            ZDOMan.instance.ForceSendZDO(d.m_uid);
            return "Restored "+loss.Name+". Dropped items remain in the world.";
        }
    }
}
