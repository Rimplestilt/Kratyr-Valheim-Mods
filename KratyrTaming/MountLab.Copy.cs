using System;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed partial class MountLab
	{
		private bool copyMode,vanillaOnly;
		private void RememberList()
		{
			if (session==null || copyMode) return;
			session.ListFilter=filter;
			session.ListVanilla=vanillaOnly;
			session.ListStart=(int)choices.y;
		}
		private void RestoreList()
		{
			if (session==null) return;
			filter=session.ListFilter??"";
			vanillaOnly=session.ListVanilla;
			choices.y=Mathf.Clamp(session.ListStart,0,roster.Count);
			searchCache=null;
		}
		private void Browse(bool copy)
		{
			if (copy) RememberList();
			copyMode=copy;
			chooser=true; equipment=false;
			CancelEdit(); searchCache=null;
			if (copy) { filter=""; choices=Vector2.zero; vanillaOnly=false; ReadFits(); }
			else RestoreList();
			notice=copy?"Copy a saved placement to "+Id+". Use Undo to revert or Save fit to keep it.":"";
		}
		private bool Vanilla(string id)=>!sources.ContainsKey(id) && !id.Contains("_Variant_") &&
			!id.StartsWith("KC_Construct_",StringComparison.Ordinal) && !id.StartsWith("ECP_",StringComparison.Ordinal) &&
			!id.EndsWith("_TW",StringComparison.Ordinal);
		private string ParentFit(string id)
		{
			var parent=Standalone.FitParent(id);
			return parent!=null && !savedFits.Contains(id) && MountSettings.Inherits(id) ? parent:null;
		}
		private MountPlacement CopySaved(string name,MountPlacement target,GameObject source,bool inherited=false)
		{
			Require(PackReview.SafeName(name) && savedFits.Contains(name),"Choose a saved species.");
			string file=Path.Combine(Library,"Placement-"+name+".yaml");
			Require(new FileInfo(file).Length<=8192,"Oversized saved fit.");
			var p=MountDocument.Decode(File.ReadAllText(file));
			Require(inherited || target.Posture==p.Posture,"Choose a fit for the same saddle or carrier style.");
			if (!MountFit.Resolve(source.transform,p.Bone))
			{
				string alias="@"+p.Bone.Substring(p.Bone.LastIndexOf('/')+1).TrimStart('@');
				p.Bone=MountFit.Resolve(source.transform,alias)?alias:target.Bone;
			}
			p.CargoRows=target.CargoRows;
			p.MinHeight=target.MinHeight;
			p.MaxHeight=target.MaxHeight;
			p.Clearance=target.Clearance;
			p.Validate();
			MountFit.ValidateReference(source,p);
			return p;
		}
		private void CopyFrom(string name)
		{
			Require(Rig!=null && session.Drafts.ContainsKey(Id),"Select a fitting rig first.");
			var p=CopySaved(name,MountDocument.Decode(Draft.Draft),Rig.Source);
			drive=false; Rig.Off(); Draft.Gear="auto"; Draft.Trim=null; Draft.Baseline=false;
			Draft.Edit(MountDocument.Encode(p));
			chooser=copyMode=false; searchCache=null; CancelEdit(); Fields(); RefreshPage();
			notice="Copied "+name+" to "+Id+" on "+p.Bone+". Undo or Save fit.";
		}
		// Refresh only clean, unsaved descendants. A staged exception or local edit always wins.
		private void RefreshFamily(string parent,bool rebase)
		{
			if (!Standalone.FitBase(parent)) return;
			foreach(var pair in session.Drafts)
			{
				var id=pair.Key;
				if (Standalone.FitParent(id)!=parent || !MountSettings.Current.Species.TryGetValue(id,out var liveFit)) continue;
				var d=pair.Value;
				bool clean=!d.Dirty && d.Staged==null;
				if (rebase) d.Original=MountDocument.Encode(liveFit);
				if (!clean || ParentFit(id)!=parent) continue;
				try
				{
					var source=ZNetScene.instance.GetPrefab(id);
					var next=NewDraft(liveFit,id,source);
					d.Suggested=next.Suggested;
					d.Draft=next.Draft;
					foreach(var i in live.Keys.Where(i=>session.Queue[i].Split(':')[0]==id)) RefreshRig(i);
				}
				catch(Exception ex) { notice="Check "+id+". "+ex.GetBaseException().Message; }
			}
		}
	}
}
