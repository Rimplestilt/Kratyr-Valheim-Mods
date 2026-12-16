using System;
using UnityEngine;

namespace Kratyr.Companions
{
    internal static partial class CompanionMenu
    {
        static ZDOID editing;
        static string chosenField="", keeperValue="";
        static Vector2 keeperScroll;
        static bool listTraits;
        static bool DrawKeeperEditor(Character body)
        {
            var d=GameAccess.Data(body);
            if(d==null)return false;
            var uid=d.m_uid;
            bool editingNow=editing==uid;
            if(GUILayout.Button(editingNow?"Return to Creature Book":"Host tools   /   Inspect and edit",buttonStyle))
                queuedAction=()=>{editing=editingNow?ZDOID.None:uid;chosenField="";keeperScroll=Vector2.zero;KeeperTools.Status="";};
            if(!editingNow)return false;
            GUILayout.Label(body.GetHoverName()+"   /   "+uid,sectionStyle);
            GUILayout.Label($"Owner {CompanionLoss.Recipient(d)}    Stars {body.GetLevel()-1}    HP {body.GetHealth():0.#} / {body.GetMaxHealth():0.#}",labelStyle);
            var r=CreatureTraining.Read(d);
            GUILayout.BeginHorizontal();
            GUILayout.Label(chosenField.Length==0?"Choose a stat":chosenField,sectionStyle,GUILayout.Width(142));
            keeperValue=GUILayout.TextField(keeperValue,8,GUILayout.Width(110));
            if(GUILayout.Button("Apply",buttonStyle) && chosenField.Length>0 && int.TryParse(keeperValue,out int value)){
                string cmd="kc_set "+chosenField+" "+value;
                queuedAction=()=>{if(body && selected==body && GameAccess.Data(body)?.m_uid==uid)KeeperTools.Send(body,cmd);};
            }
            GUILayout.EndHorizontal();
            GUILayout.Label(KeeperTools.Status.Length==0?"Setting a level or natural rank resets its progress. Allocated ranks and free TP are independent.":KeeperTools.Status,labelStyle);
            keeperScroll=GUILayout.BeginScrollView(keeperScroll,Grow);
            void Field(string label,string key,int number){
                if(GUILayout.Button(label+"   "+number,chosenField==key?activeRowStyle:rowStyle))
                    queuedAction=()=>{chosenField=key;keeperValue=number.ToString();};
            }
            GUILayout.BeginHorizontal();
            Field("HP","hp",Mathf.FloorToInt(body.GetHealth()));
            if(GameAccess.Tamed(d)){
                Field("Trust","trust",Mathf.RoundToInt(Loyalty.StoredTrust(d)));
                Field("Reliability","reliability",Mathf.RoundToInt(d.GetFloat(Loyalty.ReliabilityKey)));
            }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if(GameAccess.Tamed(d) && !GameAccess.IsSummon(d))Field("Stars","stars",body.GetLevel()-1);
            long owner=d.GetLong(CompanionState.OwnerKey);
            if(owner!=0)Field("Owner Bond","bond",Mathf.RoundToInt(CompanionBond.Value(d,owner)));
            GUILayout.EndHorizontal();
            if(r!=null){
                GUILayout.BeginHorizontal();
                Field("Level","level",r.Level);Field("XP","xp",(int)r.XP);Field("Free TP","tp",r.Points);
                GUILayout.EndHorizontal();GUILayout.BeginHorizontal();
                Field("Kills","kills",r.Kills);Field("Assists","assists",r.Assists);Field("Bosses","bosses",r.Bosses);
                GUILayout.EndHorizontal();
                foreach(var item in catalog){
                    string name=item.Id.ToString();var row=r.Attributes[(int)item.Id];
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(AttributeIcon((int)item.Id),GUILayout.Width(23),GUILayout.Height(23));
                    GUILayout.Label(name,labelStyle,GUILayout.Width(135));
                    Field("Natural",name,row.Natural);Field("Allocated","tp."+name,row.Allocated);
                    GUILayout.EndHorizontal();
                }
                if(r.Traits!=null && GUILayout.Button(listTraits?"Hide trait choices":"Add or remove traits / Aspects",buttonStyle))queuedAction=()=>listTraits=!listTraits;
                if(listTraits && r.Traits!=null){
                    GUILayout.Label("Apply 0 to remove or 1 to add. Ranked traits accept 1 to 3. Host eligibility rules apply.",labelStyle);
                    foreach(CreatureTrait t in Enum.GetValues(typeof(CreatureTrait))){
                        var def=CreatureTraits.Find(t);
                        int index=Array.IndexOf(r.Traits,t);
                        if(def!=null)Field(def.Name,"trait."+t,index<0?0:r.TraitRank(index));
                    }
                }
                if(r.Traits!=null)for(int i=0;i<r.Traits.Length;i++){
                    var trait=CreatureTraits.Find(r.Traits[i]);
                    if(trait==null)continue;
                    if(trait.Ranked)Field(trait.Name+" rank","rank."+trait.Id,r.TraitRank(i));
                    else GUILayout.Label(trait.Name,sectionStyle);
                    GUILayout.Label(trait.Describe(r.TraitRank(i)),labelStyle);
                }
            }else GUILayout.Label("No saved training record.",labelStyle);
            if(TemperamentRecord.Decode(TemperamentStorage.Read(d),out var frozen)==TemperamentDataStatus.Valid){
                var bytes=frozen.Encode();
                if(ShadowCheckpoint.Read(ShadowTemperament.Bytes(d),out var axes,out _,out _))Array.Copy(ShadowCheckpoint.Pack(axes,1,1),1,bytes,16,9);
                for(int i=0;i<18;i+=3){
                    if(i%9==0)GUILayout.Label(i==0?"Personality   /   100":"Last saved emotions   /   100",sectionStyle);
                    GUILayout.BeginHorizontal();
                    for(int j=i;j<i+3;j++)Field(KeeperRules.Axes[j],KeeperRules.Axes[j],bytes[j+7]);
                    GUILayout.EndHorizontal();
                }
            }
            GUILayout.EndScrollView();
            return true;
        }
    }
}
