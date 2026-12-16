using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed partial class MountLab
	{
		private readonly HashSet<string> savedFits=new(StringComparer.Ordinal);
		private string Library=>Path.Combine(DirectoryRoot,"Fits");
		private void ReadFits()
		{
			savedFits.Clear();
			if (!Directory.Exists(Library)) return;
			foreach(string file in Directory.EnumerateFiles(Library,"Placement-*.yaml"))
				savedFits.Add(Path.GetFileNameWithoutExtension(file).Substring("Placement-".Length));
		}
		private string FitPath()
		{
			Require(Id.Length>0 && Id.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'),"Unsupported prefab name.");
			return Path.Combine(DirectoryRoot,"Fits","Placement-"+Id+".yaml");
		}
		private void SaveFit()
		{
			string path=FitPath();
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			if (File.Exists(path) && File.ReadAllText(path)!=Draft.Draft)
			{
				string archives=Path.Combine(Library,"History");
				Directory.CreateDirectory(archives);
				File.Copy(path,Path.Combine(archives,Id+"-"+Guid.NewGuid().ToString("N")+".yaml"));
			}
			Plugin.WriteFile(path,Draft.Draft);
			savedFits.Add(Id); historyIndex=0; searchCache=null; RefreshFamily(Id,false);
		}
		private int historyIndex;
		private string historyId;
		private void LoadFit(bool history=false)
		{
			Require(Rig!=null && session.Drafts.ContainsKey(Id),"Choose a preview first.");
			string path=FitPath();
			string label="Saved fit";
			if (history)
			{
				string archives=Path.Combine(Library,"History");
				Require(Directory.Exists(archives),"No earlier saves for "+Id+".");
				var files=Directory.GetFiles(archives,Id+"-*.yaml")
					.Where(s=>Path.GetFileNameWithoutExtension(s).Length==Id.Length+33)
					.OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
				Require(files.Length>0,"No earlier saves for "+Id+".");
				if (historyId!=Id) historyIndex=0;
				historyId=Id;
				int selected=historyIndex++%files.Length;
				path=files[selected];
				label=$"History {selected+1}/{files.Length}. Save fit to keep it.";
			}
			else historyIndex=0;
			Require(File.Exists(path) && new FileInfo(path).Length<=8192,"No saved fit for "+Id+". Use Save fit first.");
			var p=MountDocument.Decode(File.ReadAllText(path));
			var original=MountDocument.Decode(Draft.Original);
			MountFit.ValidateReference(Rig.Source,p);
			p.CargoRows=original.CargoRows;
			if (Id=="Abomination" && p.MaxHeight==4.5f) p.MaxHeight=original.MaxHeight;
			drive=false;
			Draft.Gear="auto"; Draft.Trim=null; Draft.Baseline=false;
			Draft.Edit(MountDocument.Encode(p));
			if (!history) Draft.Staged=Draft.Draft;
			Draft.Note="";
			Fields(); RefreshPage(); Save();
			notice=label+"  "+Id+" / Undo to go back.";
		}
		private void Save()
		{
			saveAt=0;
			string data=MountDocument.Encode(session);
			Plugin.WriteFile(Path.Combine(folder,"session.yaml"),data);
			Plugin.WriteFile(Path.Combine(DirectoryRoot,"latest.txt"),Path.GetFileName(folder));
		}
		private void Resume()
		{
			Require(session==null,"End the current session first.");
			var token=File.ReadAllText(Path.Combine(DirectoryRoot,"latest.txt"));
			Require(Guid.TryParseExact(token,"N",out var guid));
			string root=Path.Combine(DirectoryRoot,guid.ToString("N"));
			string path=Path.Combine(root,"session.yaml");
			Require(new FileInfo(path).Length<16*1024*1024);
			var s=MountDocument.ReadLab(File.ReadAllText(path));
			string stamp=MountSettings.LabStamp();
			bool upgrade=LabSession.Compatible(s.Version) && s.Version!=Plugin.Version;
			bool oldRoster=upgrade && s.Stamp!=stamp && (s.Version=="0.7.29" && s.Stamp==MountSettings.LabStamp(beforeLibrary:true) || s.Version=="0.7.28" && s.Stamp==MountSettings.LabStamp(beforeArchers:true) || s.Version=="0.7.27" && s.Stamp==MountSettings.LabStamp(beforeElaking:true) || s.Stamp==MountSettings.LabStamp(beforeBlobs:true) || s.Stamp==MountSettings.LabStamp(false,true) ||
				s.Stamp==MountSettings.LabStamp(false,true,true) || s.Stamp==MountSettings.LabStamp(true,true,true));
			Require(LabSession.Compatible(s.Version) && (s.Stamp==stamp || oldRoster || upgrade && s.Stamp==MountSettings.LabStamp(true)) && s.World==ZNet.instance.GetWorldUID() &&
				s.Page>=1 && s.Page<=12 && s.Index>=0 && s.Index<s.Queue.Count && s.Queue.Count<=2048,"Session schema, world or configuration changed.");
			var members=new HashSet<string>();
			foreach(string key in s.Queue)
			{
				var bits=key.Split(':');
				Require(bits.Length==2 && roster.ContainsKey(bits[0]) && Eligible(bits[0]),"Roster changed: "+key);
				LabRig.Factor(ZNetScene.instance.GetPrefab(bits[0]),Integer(bits[1],0,100));
				members.Add(bits[0]);
			}
			foreach(var pair in s.Drafts)
			{
				var d=pair.Value;
				Require(members.Contains(pair.Key) && TackArt.ValidVariant(d.Variant) &&
					(d.Addon=="" || RidingGear.Accessory(d.Addon)),"Bad recipe.");
				Gear(d,MountDocument.Decode(d.Draft));
				if (oldRoster && Rideable(pair.Key) && (Standalone.LibraryPosture(pair.Key)!=null || MountSettings.Inherits(pair.Key)))
				{
					var profile=MountSettings.Current.Species[pair.Key];
					// A saved exception moved to History no longer shadows the parent after upgrade.
					if (MountSettings.Inherits(pair.Key) && !savedFits.Contains(pair.Key) && d.Staged!=null && !d.Dirty)
					{ d.Draft=d.Original; d.Staged=null; }
					string Refresh(string text)
					{
						if (text==null) return null;
						var fitted=MountDocument.Decode(text);
						fitted.CargoRows=profile.CargoRows;
						fitted.MaxHeight=profile.MaxHeight;
						return MountDocument.Encode(fitted);
					}
					d.Draft=d.Dirty || d.Staged!=null?Refresh(d.Draft):MountDocument.Encode(profile);
					d.Staged=Refresh(d.Staged);
					d.Original=MountDocument.Encode(profile);
				}
				if (Rideable(pair.Key)) Require(d.Original==MountDocument.Encode(MountSettings.Current.Species[pair.Key]),"Baseline changed.");
				if (d.Trim!=null) MountDocument.Decode(d.Trim);
				if (d.Staged!=null) { Require(LabSession.CanSave(roster[pair.Key])); MountDocument.Decode(d.Staged); }
			}
			// Upgrades get a new working directory. Keep the older snapshot untouched.
			if (s.Version!=Plugin.Version)
			{
				s.Stamp=stamp;
				s.Version=Plugin.Version;
				root=Path.Combine(DirectoryRoot,Guid.NewGuid().ToString("N"));
				Directory.CreateDirectory(root);
			}
			MountEditor.Close(); folder=root; session=s; RestoreList(); foreach (var parent in Standalone.FitBases) RefreshFamily(parent,false); Page(); Fields();
		}
		private string FitState(string id,LabDraft d)=>d.Staged!=null && !d.Dirty && !Rideable(id)?"saved for export":
			d.Staged==null && !d.Dirty && ParentFit(id) is string parent?"from "+parent:d.State;
		private string Review(IEnumerable<string> ids)
		{
			var lines=new List<string>();
			foreach(string id in ids)
			{
				var d=session.Drafts[id];
				if (!d.Dirty && d.Staged==null && d.Note=="") continue;
				var before=MountDocument.Decode(d.Original);
				var after=MountDocument.Decode(d.Draft);
				lines.Add(id+" / "+FitState(id,d)+" "+d.Note);
				for(int i=0;i<9;i++)
				{
					string Vec(float[] f)=>string.Join(", ",f.Select(F));
					if (!before.Vectors[i].SequenceEqual(after.Vectors[i]))
						lines.Add(MountEditor.labels[i]+"  "+Vec(before.Vectors[i])+" -> "+Vec(after.Vectors[i]));
				}
				if (before.Bone!=after.Bone) lines.Add(before.Bone+" -> "+after.Bone);
				if (before.Pose!=after.Pose) lines.Add(before.Pose+" -> "+after.Pose);
				if (before.Posture!=after.Posture) lines.Add(before.Posture+" -> "+after.Posture+" (requires matching gear)");
			}
			return lines.Count==0?"No changes.":string.Join("\n",lines);
		}
		private void Export()
		{
			Save();
			string bundle=Path.Combine(DirectoryRoot,"review-"+Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(bundle);
			Plugin.WriteFile(Path.Combine(bundle,"diff.txt"),Review(session.Drafts.Keys));
			ReadFits();
			var fits=new SortedDictionary<string,MountPlacement>(StringComparer.Ordinal);
			var issues=new List<string>();
			foreach (var name in savedFits)
			{
				try
				{
					string file=Path.Combine(Library,"Placement-"+name+".yaml");
					Require(new FileInfo(file).Length<=8192,"Oversize fit");
					var p=MountDocument.Decode(File.ReadAllText(file));
					if (MountSettings.Current.Species.TryGetValue(name,out var basis))
					{
						p.CargoRows=basis.CargoRows;
						p.MaxHeight=basis.MaxHeight;
					}
					fits.Add(name,p);
					if (!roster.ContainsKey(name) || !Rideable(name) || !MountSettings.Current.Species.ContainsKey(name))
						issues.Add(name+" / export only, check species before merging");
				}
				catch(Exception ex) { issues.Add(name+" / "+ex.GetBaseException().Message); }
			}
			string content=MountDocument.Encode(fits);
			Plugin.WriteFile(Path.Combine(bundle,"SavedFits.yaml"),content);
			if (fits.Count==savedFits.Count && fits.Count>0) Plugin.WriteFile(Path.Combine(DirectoryRoot,"SavedFits.yaml"),content);
			Plugin.WriteFile(Path.Combine(bundle,"ReviewNotes.txt"),string.Join("\n",issues));
			string drafts=Path.Combine(bundle,"WorkingDrafts");
			Directory.CreateDirectory(drafts);
			var csv=new List<string>{"prefab,source,policy,stars,state,gear,addon,color,motions,notes"};
			string Q(string s)=>"\""+(s??"").Replace("\"","\"\"")+"\"";
			foreach(var pair in roster)
			{
				session.Drafts.TryGetValue(pair.Key,out var d);
				if (d!=null && pair.Key.All(c=>char.IsLetterOrDigit(c)||c=='_'||c=='-'))
					Plugin.WriteFile(Path.Combine(drafts,"Placement-"+pair.Key+".yaml"),d.Draft);
				var specimens=session.Queue.Select((s,i)=>(s,i)).Where(x=>x.s.StartsWith(pair.Key+":",StringComparison.Ordinal)).ToList();
				if (specimens.Count==0) specimens.Add(("",-1));
				foreach(var item in specimens)
				{
					errors.TryGetValue(item.i,out string why);
					csv.Add(string.Join(",",new[]{pair.Key,Source(pair.Key),pair.Value,item.i<0?"":item.s.Split(':')[1],
						why!=null?"deferred":d==null?"untouched":d.Note.StartsWith("Skipped")?"skipped":FitState(pair.Key,d),
						d?.Gear,d?.Addon,d==null?"":TackArt.Names[d.Variant],"visual only",why??d?.Note}.Select(Q)));
				}
			}
			Plugin.WriteFile(Path.Combine(bundle,"roster.csv"),string.Join("\n",csv));
			notice=$"Exported {fits.Count} saved fits, {issues.Count} notes. SavedFits.yaml in "+Path.GetFileName(bundle); Plugin.Log.LogInfo("Mount lab export "+bundle);
		}
	}
}
