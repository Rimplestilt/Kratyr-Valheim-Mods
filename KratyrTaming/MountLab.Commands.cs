using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed partial class MountLab
	{
		private void Command(string v,string[] a)
		{
			string arg=a.Length>1?a[1].ToLowerInvariant():"";
			if (v=="cancel") { confirmation=report=null; return; }
			if (v=="confirm") { Confirm(); return; }
			Require(confirmation==null || v=="status" || v=="edit","Confirm or cancel the pending review first.");
			if (v=="physics")
			{
				Require(arg is "on" or "off" or "export");
				notice=PhysicsRecord.Command(arg,DirectoryRoot);
				return;
			}
			if (v is "impact" or "load")
			{
				Require(Rig!=null && session.Drafts.ContainsKey(Id),"Choose a lab preview first.");
				float number=arg=="reset" && v=="load"?0:LabDraft.Number(arg);
				Require(number>=0 && number<=100000);
				var place=MountDocument.Decode(Draft.Draft);
				var stats=RideBridge.Impact(Id,null,Gear(Draft,place),Draft.Addon,1);
				if (v=="impact")
					notice=stats.Construct?"Component wear only":$"{Id} at species center, {number} m: {ImpactRules.Loss(number,stats.Effective,RideBridge.Rules.FallReferenceHP):P2} max HP. Prediction only.";
				else
				{
					Require(stats.Rating>0 || number==0,"Preview bags first.");
					notice=$"{Id} simulated {number}/{stats.Rating}, carry {stats.Strength}, land speed x{ImpactRules.Drag(number,stats.Rating,stats.Strength):0.###}. No items added.";
				}
				return;
			}
			if (v=="status")
			{
				notice="Local host "+ZNet.instance.GetWorldUID()+" / "+(session==null?"idle":Id+" "+(Index+1)+"/"+session.Queue.Count+
					" / staged "+session.Drafts.Values.Count(d=>d.Staged!=null)+" / dirty "+session.Drafts.Values.Count(d=>d.Dirty)+"\n"+folder)+"\nLast error: "+error;
				return;
			}
			if (v=="list")
			{
				notice=string.Join("\n",roster.Where(p=>arg switch {
					"" or "all"=>true,"rideable"=>Rideable(p.Key),"missing"=>p.Value.StartsWith("missing"),
					"blocked"=>!Eligible(p.Key),"horizontal" or "vertical" or "angled"=>p.Value.ToLowerInvariant()==arg,
					_=>p.Key.IndexOf(arg,StringComparison.OrdinalIgnoreCase)>=0})
					.Select(p=>p.Key+" / "+Source(p.Key)+" / "+p.Value+(Rideable(p.Key)?p.Value=="Vertical"?" / carrier":" / makeshift":"")));
				return;
			}
			if (v is "spawn" or "all" or "rideable" or "group" or "compare") { StartQueue(v,a); return; }
			if (v=="edit") { MountEditor.Close(); fold=false; visible=true; drive=false; Rig?.Move(0,0); return; }
			if (v=="hide") { visible=false; CancelEdit(); return; }
			if (v=="recover") { notice="Local previews have no network records. Use ktf clear or resume."; return; }
			if (v=="resume") { Resume(); return; }
			if (v=="end") { try { if (session!=null) Export(); } finally { End(); } return; }
			if (v=="overlay") { overlay=!overlay; return; }
			if (v=="color" && arg=="list") { notice=string.Join("\n",TackArt.Names.Select((s,i)=>i+" "+s)); return; }
			Require(session!=null,"Start with ktf spawn Wolf, ktf rideable or ktf all.");
			if (v=="clear") { Clear(); Save(); return; }
			if (v=="retry") { Page(); return; }
			if (v=="view") { View(arg); return; }
			if (v=="review") { chooser=equipment=false; Rig?.Move(0,0); drive=false; visible=true; report=Review(session.Drafts.Keys); return; }
			if (v=="export") { Export(); return; }
			if (v=="rollback")
			{
				Require(last.Count>0,"No commit to roll back.");
				Require(last.Keys.All(id=>!session.Drafts[id].Dirty && session.Drafts[id].Staged==null),"Resolve pending edits on these species first.");
				Ask("rollback","Restore in "+MountSettings.LabPath+"?\n"+string.Join("\n",last.Select(pair=>pair.Key+"\n"+MountDocument.Encode(pair.Value))));
				return;
			}
			if (v=="apply")
			{
				Require(invalidField==null,invalidField);
				Require(a.Length==2);
				approved=arg=="staged"?session.Drafts.Where(p=>p.Value.Staged!=null && Rideable(p.Key)).Select(p=>p.Key).ToArray():new[]{Resolve(a[1])};
				Require(approved.Length>0 && approved.All(Rideable),"Only configured mounts can be applied. Export new fits for review.");
				Require(approved.All(id=>session.Drafts.TryGetValue(id,out var d) && d.Staged!=null && d.Trim==null && !d.Dirty),"No current stage, or stale selection.");
				Ask("apply","Apply to "+MountSettings.LabPath+"?\n"+Review(approved)); return;
			}
			if (v is "prev" or "next" or "select" or "target" or "page")
			{
				int n=Index;
				if (v=="target")
				{
					var ray=new Ray(Camera.main.transform.position,Camera.main.transform.forward);
					float nearest=float.MaxValue; n=-1;
					foreach(var pair in live)
					{
						var r=pair.Value;
						var box=new Bounds(r.Root.transform.position+Vector3.up*r.Bounds.center.y,r.Bounds.size);
						if (box.IntersectRay(ray,out float hit) && hit<nearest) { n=pair.Key; nearest=hit; }
					}
					Require(n>=0,"Aim at a lab preview.");
				}
				else if (v=="select") n=PageStart+Integer(arg,1,Math.Min(session.Page,session.Queue.Count-PageStart))-1;
				else if (v=="page") { Require(arg=="prev" || arg=="next"); n=PageStart+(arg=="prev"?-session.Page:session.Page); }
				else if (v=="next" && session.ReturnToList) n=session.Queue.Count;
				else n+=v=="prev"?-1:1;
				Navigate(n,false); return;
			}
			if (v=="off" || v=="park") { drive=false; if (v=="park") Rig?.Park(); else Rig?.Off(); visible=true; return; }
			Require(Rig!=null && session.Drafts.ContainsKey(Id),"No fitting rig. See status or retry.");
			var d=Draft;
			var p=MountDocument.Decode(d.Draft);
			if (v=="ride")
			{
				Require(!errors.ContainsKey(Index) && Rig.Fit?.Gear,"Choose a saddle and clear any preview errors first.");
				if (!Rig.Rider) Rig.Sit(p.Pose);
				drive=true; visible=false; playerView=false;
				if (view==null) View("side"); return;
			}
			if (v=="stage") { Stage(); return; }
			if (v=="skip") { d.Note="Skipped "+string.Join(" ",a.Skip(1)); d.Staged=null; Save(); Navigate(Index+1,true); return; }
			if (v=="link") { Require(arg=="on" || arg=="off"); linked=linkRotation=arg=="on"; return; }
			if (v=="undo" || v=="redo") d.Undo(v=="redo");
			else if (v=="ab") d.Baseline=!d.Baseline;
			else if (v=="reset") { d.Trim=null; d.Baseline=false; d.Gear="auto"; d.Edit(d.Original); }
			else if (v=="color")
			{
				Require(TackArt.Dyeable(Gear(d,p)),"Seat has no cloth variants.");
				d.Variant=Integer(arg,0,TackArt.Names.Length-1);
			}
			else if (v=="gear")
			{
				Require(arg is "auto" or "none" or "makeshift" or "wayfarer" or "mistbound" or "riding" or "carrier","Native gear is managed by its provider.");
				Require(arg is not ("carrier" or "riding") || (arg=="carrier")== (p.Posture=="Vertical"),"Incompatible posture.");
				if (arg=="none") { Rig.Off(); drive=false; d.Addon=""; d.Trim=null; }
				d.Gear=arg;
			}
			else if (v=="addon")
			{
				Require(arg=="none" || arg=="bags" || arg=="guard" && a.Length==3);
				string id=arg=="none"?"":arg=="bags"?(a.Length==2?RidingItems.BasicBag:a[2].ToLowerInvariant() switch
				{
					"makeshift"=>RidingItems.BasicBag,"wayfarer"=>RidingItems.WayBag,"mistbound"=>RidingItems.MistBag,_=>null
				}):RidingGear.All.FirstOrDefault(g=>g.Guard>0 &&
					g.Id.Equals("Kratyr_RiderGuard_"+a[2],StringComparison.OrdinalIgnoreCase))?.Id;
				Require(id!=null && (id=="" || d.Gear!="none"),"Incompatible addon or guard tier.");
				if (d.Addon!=id) d.Trim=null;
				d.Addon=id;
			}
			else if (v=="style")
			{
				p.Posture=arg switch { "horizontal"=>"Horizontal","vertical"=>"Vertical","auto"=>MountDocument.Decode(d.Original).Posture,
					_=>throw new FormatException("No angled model registered.") };
				if (p.Posture!=MountDocument.Decode(d.Draft).Posture && p.Posture!="Custom") AlignRider(p);
				d.Gear="auto"; Rig.Off(); drive=false; d.Edit(MountDocument.Encode(p));
			}
			else
			{
				Require(a.Length==4 && (v=="move" || v=="rotate" || v=="scale"));
				string axis=a[2].ToLowerInvariant();
				float amount=LabDraft.Number(a[3]);
				bool trim=arg=="guard" || arg=="bags";
				if (trim)
				{
					Require(arg=="guard"?RidingGear.IsGuard(d.Addon):RidingItems.Bags(d.Addon),"Equip this addon first.");
					p=d.Trim==null?new MountPlacement{Bone="@preview",Saddle=new float[3]}:MountDocument.Decode(d.Trim);
					arg="saddle";
				}
				if (v=="move")
				{
					int g=arg switch { "saddle"=>0,"rider"=>3,"exit"=>7,"interaction"=>5,_=>-1 };
					int k=Array.IndexOf(new[]{"right","up","forward","left","down","back"},axis);
					Require(g>=0 && k>=0,"Use saddle, rider, interaction or exit. Accessory trims have no saved fields.");
					LabDraft.Set(p,g,k%3,p.Vectors[g][k%3]+(k<3?amount:-amount),linked && !trim);
				}
				var offset=linked && !trim && arg=="saddle" && v is "rotate" or "scale"?LabRider.Offset(p):null;
				if (v=="scale")
				{
					int k=Array.IndexOf(new[]{"width","height","length","uniform"},axis);
					Require(arg=="saddle" && k>=0);
					for(int j=0;j<3;j++) if (k==3 || k==j) p.Scale[j]=amount;
				}
				if (v=="rotate")
				{
					Require((arg=="rider" || arg=="saddle") && Mathf.Abs(amount)<=180);
					Vector3 dir=axis switch {"pitch"=>Vector3.left,"yaw"=>Vector3.up,"roll"=>Vector3.back,_=>throw new FormatException("Use pitch, yaw or roll.")};
					var r=arg=="rider"?p.SeatRotation:p.Rotation;
					var old=(float[])r.Clone();
					var e=(Quaternion.AngleAxis(amount,dir)*Quaternion.Euler(MountPlacement.Vec(r))).eulerAngles;
					for(int j=0;j<3;j++) r[j]=Mathf.DeltaAngle(0,e[j]);
					if (arg=="saddle" && linkRotation && !trim) p.SeatRotation=LabRider.Facing(old,p.SeatRotation,r);
				}
				if (offset!=null) LabRider.Position(p,offset);
				p.Validate();
				if (trim) d.Trim=MountDocument.Encode(p);
				else d.Edit(MountDocument.Encode(p));
			}
			RefreshPage(); Fields();
			notice=errors.TryGetValue(Index,out var reason)?reason:d.Trim!=null?"Preview trim only. Change addon or reset before staging.":d.State+" / "+Id;
		}
		private void Stage()
		{
			Require(invalidField==null,invalidField);
			Require(Rig!=null && session.Drafts.ContainsKey(Id),"Choose a creature with a saddle preview first.");
			Require(!Draft.Baseline,"Press A/B to return to your draft before saving.");
			Require(LabSession.CanSave(roster[Id]),"This body has no editable placement.");
			Require(Draft.Trim==null,"Accessory trim is preview only. Remove it before staging.");
			var style=MountDocument.Decode(Draft.Draft).Posture;
			var originalStyle=MountDocument.Decode(Draft.Original).Posture;
			Require(style==originalStyle || style!="Custom" && originalStyle!="Custom","Custom rigs need a matching style.");
			Require(!pending.Any(i=>session.Queue[i].Split(':')[0]==Id),"Wait for matching previews.");
			RefreshRig(Index);
			Require(!errors.Keys.Any(i=>session.Queue[i].Split(':')[0]==Id),"Resolve the other previews for this species first.");
			SaveFit();
			Draft.Staged=Draft.Draft; Draft.Note=""; Save();
			notice=Rideable(Id)?"Saved "+Id+" and staged it for Review. Host settings unchanged.":"Saved "+Id+" for export only. Host settings unchanged.";
		}
		private void Navigate(int n,bool force)
		{
			Require(n>=0,"First entry.");
			if (n==Index) return;
			Rig?.Off(); drive=false;
			if (!force && session.Drafts.ContainsKey(Id) && Draft.Dirty)
			{ nav=n.ToString(); Ask("navigate","Unsaved changes to "+Id); return; }
			if (n>=session.Queue.Count) { Browse(false); notice="Choose the next species."; return; }
			int old=PageStart; session.Index=n;
			if (old!=PageStart || !live.ContainsKey(n)) Page();
			Fields(); Save();
		}
		private void Ask(string kind,string message)
		{
			scroll=Vector2.zero; confirmation=kind; report=message; visible=true; drive=false; Rig?.Off();
		}
		private void Confirm()
		{
			string action=confirmation;
			Require(action!=null && action!="navigate","Choose a pending action in the panel.");
			confirmation=report=null;
			if (action=="replace") { Export(); End(); Run(replace); return; }
			Require(!Player.m_localPlayer.IsAttached() && Player.m_localPlayer.GetDoodadController()==null,"Dismount first.");
			bool rollback=action=="rollback";
			var batch=rollback?last:approved.ToDictionary(id=>id,id=>MountDocument.Decode(session.Drafts[id].Staged));
			Export();
			MountSettings.CommitLab(session.Stamp,batch,rollback);
			var changed=batch.Keys.ToArray();
			last.Clear();
			foreach(var id in changed)
			{
				if (!MountSettings.Current.Species.TryGetValue(id,out var current)) continue;
				var d=session.Drafts[id];
				string next=MountDocument.Encode(current);
				if (rollback && d.Original==next) continue;
				if (!rollback) last.Add(id,MountDocument.Decode(d.Original));
				session.Drafts[id]=new LabDraft{Original=next,Draft=next,Gear="auto",Addon=d.Addon,Variant=d.Variant,Note=rollback?"Rolled back":"Applied"};
			}
			foreach(var id in changed)
			{
				if (MountSettings.Current.Species.TryGetValue(id,out var fit)) roster[id]=fit.Posture;
				RefreshFamily(id,true);
			}
			session.Stamp=MountSettings.LabStamp(); Save(); Page(); notice=rollback?"Restored prior file.":"Applied.";
		}
	}
}
