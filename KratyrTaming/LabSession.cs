using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.IO;
using System.Text;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Core;

namespace Kratyr.Taming
{
	public sealed class LabSession
	{
		public string Version {get;set;}=Plugin.Version;
		internal static bool Compatible(string version)=>version==Plugin.Version || version is "0.8.0" or "0.7.34" or "0.7.33" or "0.7.32" or "0.7.31" or "0.7.30" or "0.7.29" or "0.7.28" or "0.7.27" or "0.7.26" or "0.7.25" or "0.7.24" or "0.7.23" or "0.7.22" or "0.7.21" or "0.7.19" or "0.7.20";
		internal static bool CanSave(string status)=>status is "Horizontal" or "Vertical" or "Custom" or "missing profile" or "native saddle" or "mounts disabled";
		public string Stamp {get;set;}
		public long World {get;set;}
		public int Page {get;set;}=6;
		public int Index {get;set;}
		public string Mode {get;set;}
		public string ListFilter {get;set;}="";
		public bool ListVanilla {get;set;}
		public int ListStart {get;set;}
		public string Picked {get;set;}
		internal bool ReturnToList=>Index>=0 && Index<Queue.Count && Queue[Index]==Picked;
		public List<string> Queue {get;set;}=new();
		public Dictionary<string,LabDraft> Drafts {get;set;}=new();
	}

	public sealed class LabDraft
	{
		public string Original {get;set;}
		public string Draft {get;set;}
		public string Staged {get;set;}
		public string Suggested {get;set;}
		public string Trim {get;set;}
		public string Note {get;set;}="";
		public string Gear {get;set;}="auto";
		public string Addon {get;set;}="";
		public int Variant {get;set;}
		internal bool Baseline;
		private readonly List<string> undo=new(),redo=new();
		internal bool Dirty => Trim!=null || (Draft!=(Staged??Original) && (Staged!=null || Draft!=Suggested));
		internal string State => Staged!=null ? (Dirty?"stale":"staged") : Dirty?"draft":Draft==Suggested && Draft!=Original?"aligned":"original";
		internal static void Align(MountPlacement p,bool includeSaddle)
		{
			if (p.Posture!="Horizontal") throw new FormatException("Use a horizontal saddle for this preset.");
			if (includeSaddle) { p.Saddle[1]=.25f; p.Saddle[2]=.11f; }
			p.Seat=new[]{p.Saddle[0],p.Saddle[1]+.135f,p.Saddle[2]+.405f};
			p.Validate();
		}
		internal void Edit(string next,bool gesture=false)
		{
			if (next==Draft) return;
			if (!gesture) { undo.Add(Draft); if (undo.Count>64) undo.RemoveAt(0); }
			Draft=next; redo.Clear(); Baseline=false;
		}
		internal void Undo(bool forward)
		{
			var from=forward?redo:undo;
			if (from.Count==0) throw new InvalidOperationException("No more history.");
			(forward?undo:redo).Add(Draft);
			Draft=from[from.Count-1]; from.RemoveAt(from.Count-1); Baseline=false;
		}
		internal static bool Arguments(string verb,int count,string arg) => verb switch {
			"spawn"=>count is 2 or 3, "group"=>count>=2, "compare"=>count>=3,
			"skip"=>count>=1, "move" or "rotate" or "scale"=>count==4,
			"addon"=>arg=="bags"?count is 2 or 3:count==(arg=="guard"?3:2),
			"list" or "all" or "rideable"=>count is 1 or 2,
			"physics" or "impact" or "load" or "page" or "select" or "style" or "gear" or "color" or "view" or "link" or "apply"=>count==2,
			_=>count==1
		};
		internal static float Number(string text)
		{
			if (!float.TryParse(text,NumberStyles.Float,CultureInfo.InvariantCulture,out float n) ||
				float.IsNaN(n) || float.IsInfinity(n)) throw new FormatException("Expected a finite decimal.");
			return n;
		}
		internal static void Set(MountPlacement p,int group,int axis,float value,bool link,bool rotate=true)
		{
			var v=p.Vectors[group];
			var offset=link && (group==1 || group==2)?LabRider.Offset(p):null;
			var previous=v[axis];
			var facing=p.SeatRotation;
			var old=rotate && group==1?(float[])p.Rotation.Clone():null;
			var seat=p.Seat;
			v[axis]=value;
			if (old!=null) p.SeatRotation=LabRider.Facing(old,facing,p.Rotation);
			if (offset!=null) LabRider.Position(p,offset);
			if (group==0 && link)
			{
				p.Seat=(float[])seat.Clone();
				p.Seat[axis]+=value-previous;
			}
			try { p.Validate(); }
			catch { v[axis]=previous; p.Seat=seat; p.SeatRotation=facing; throw; }
		}
	}

	internal static partial class MountSettings
	{
		internal static string LabPath => FileName;
		// Expanded host YAML from 0.7.21 predates the additional default keys.
		// The disk bytes, registry and every existing setting still have to match.
		internal static string PriorImpactSchema(string raw)=>System.Text.RegularExpressions.Regex.Replace(raw,
			@"(?m)^  (?:preserveMomentum: true|fallDamage: true|mountedFallsOnly: false|carryStrength: true|fallReferenceHP: 100(?:\.0)?|impactRanges: \{\})\r?\n","");
		internal static string LabStamp(bool legacy=false,bool priorRoster=false,bool beforeAbomination=false,bool beforeBlobs=false,bool beforeElaking=false,bool beforeArchers=false,bool beforeLibrary=false)
		{
			if (hostSource==null || !File.Exists(FileName) || new FileInfo(FileName).Length>262144 || File.ReadAllText(FileName)!=hostSource) throw new IOException("Mounts.yaml changed. Reload before starting.");
			var raw=Raw;
			if ((priorRoster || beforeBlobs || beforeElaking || beforeArchers || beforeLibrary) && Standalone.Riding)
				raw=ExpandChassis(Standalone.ExpandMounts(hostSource,ZNetScene.instance.GetPrefabNames().Where(n=>!beforeAbomination || n!="Abomination"),
					beforeLibrary?PackReview.BeforeLibrary:beforeArchers?PackReview.BeforeArchers:PackReview.PriorFit,_=>{},priorRoster,beforeBlobs,beforeElaking,beforeArchers,beforeLibrary),!beforeArchers && !beforeLibrary);
			return Signature(Convert.ToBase64String(File.ReadAllBytes(FileName))+"|"+(legacy?PriorImpactSchema(raw):raw)+"|"+SpeciesRegistry.Signature);
		}

		// Change only scalar tokens and insert missing fields. Never serialize the whole host file.
		internal static string MergeLab(string source,Dictionary<string,MountPlacement> edits)
		{
			var expected=MountDocument.Parse(source);
			var yaml=new YamlStream();
			yaml.Load(new StringReader(source));
			var map=(YamlMappingNode)((YamlMappingNode)yaml.Documents[0].RootNode)["species"];
			var changes=new List<(int at,int length,string text)>();
			string nl=source.Contains("\r\n")?"\r\n":"\n";
			void Insert(YamlMappingNode node,string text)
			{
				if (node.Style==YamlDotNet.Core.Events.MappingStyle.Flow || node.Children.Count==0)
					throw new FormatException("Use a block mapping for species and placements before applying.");
				int pos=(int)node.Children.First().Key.Start.Index;
				string indent=new string(' ',pos-source.LastIndexOf('\n',pos)-1);
				changes.Add((pos,0,text.Replace("\n",nl+indent)+nl+indent));
			}
			void Replace(YamlNode node,string value)
			{
				if (node is not YamlScalarNode) throw new FormatException("Unsupported YAML value.");
				changes.Add(((int)node.Start.Index,(int)(node.End.Index-node.Start.Index),value));
			}
			foreach(var pair in edits)
			{
				var p=pair.Value;
				p.Validate();
				expected.Species[pair.Key]=p;
				string raw=MountDocument.Encode(p).Replace("\r","");
				if (!map.Children.TryGetValue(pair.Key,out var existing))
				{
					Insert(map,pair.Key+":\n  "+raw.TrimEnd().Replace("\n","\n  "));
					continue;
				}
				var row=(YamlMappingNode)existing;
				var single=new YamlStream();
				single.Load(new StringReader(raw));
				foreach(var field in ((YamlMappingNode)single.Documents[0].RootNode).Children)
				{
					string key=field.Key.ToString();
					string Scalar(YamlNode n) => key=="bone"?"'"+n.ToString().Replace("'","''")+"'":n.ToString();
					if (!row.Children.TryGetValue(field.Key,out var old))
					{
						string value=field.Value is YamlSequenceNode a ? "["+string.Join(", ",a.Children.Select(Scalar))+"]" : Scalar(field.Value);
						Insert(row,key+": "+value);
					}
					else if (field.Value is YamlSequenceNode seq)
					{
						for(int i=0;i<3;i++) Replace(((YamlSequenceNode)old).Children[i],Scalar(seq.Children[i]));
					}
					else Replace(old,Scalar(field.Value));
				}
			}
			var output=new StringBuilder(source);
			foreach(var c in changes.OrderByDescending(c=>c.at)) output.Remove(c.at,c.length).Insert(c.at,c.text);
			var result=output.ToString();
			var parsed=MountDocument.Parse(result);
			if (parsed.Species.Count!=expected.Species.Count || expected.Species.Any(pair=>
				!parsed.Species.TryGetValue(pair.Key,out var profile) || MountDocument.Encode(profile)!=MountDocument.Encode(pair.Value)))
				throw new FormatException("Species merge mismatch.");
			parsed.Species=expected.Species;
			if (MountDocument.Encode(parsed)!=MountDocument.Encode(expected))
				throw new FormatException("Merge verification failed. Source unchanged.");
			return result;
		}

		private static byte[] backup,after;
		private static string previous,afterStamp;
		internal static void CommitLab(string stamp,Dictionary<string,MountPlacement> edits,bool rollback)
		{
			if (!ZNet.instance.IsServer() || !Player.m_localPlayer || !Plugin.Ready || stamp!=LabStamp())
				throw new InvalidOperationException("World or host revision changed.");
			if (rollback && (backup==null || afterStamp!=stamp || !after.SequenceEqual(File.ReadAllBytes(FileName))))
				throw new IOException("No matching lab commit this session.");
			MountRuntime.CheckGearChange(edits);
			var doc=MountDocument.Parse(Raw);
			foreach(var pair in edits)
			{
				if (HasRider(pair.Key) || MountRuntime.FamilyOccupied(pair.Key)) throw new InvalidOperationException("Dismount "+pair.Key+" first.");
				if (rollback) continue;
				if (!Current.Species.TryGetValue(pair.Key,out var original) || (original.Posture!=pair.Value.Posture && (original.Posture=="Custom" || pair.Value.Posture=="Custom")) ||
					original.CargoRows!=pair.Value.CargoRows) throw new FormatException("Profile mismatch.");
				MountFit.ValidateReference(ZNetScene.instance.GetPrefab(pair.Key),pair.Value);
				doc.Species[pair.Key]=pair.Value;
			}
			var next=rollback?previous:MountDocument.Encode(doc);
			MountDocument.Parse(next);
			var before=File.ReadAllBytes(FileName);
			var old=Raw;
			string authored=File.ReadAllText(FileName);
			if (authored!=hostSource || !before.SequenceEqual(Encoding.UTF8.GetBytes(authored)) &&
				!before.SequenceEqual(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(authored))))
				throw new IOException("Mounts.yaml must be unchanged UTF-8.");
			var text=rollback?null:MergeLab(hostSource,edits);
			bool bom=before.Take(3).SequenceEqual(Encoding.UTF8.GetPreamble());
			var bytes=rollback?backup:(bom?Encoding.UTF8.GetPreamble():Array.Empty<byte>()).Concat(Encoding.UTF8.GetBytes(text)).ToArray();
			var temp=FileName+"."+Guid.NewGuid().ToString("N");
			var saved=temp+".bak";
			try
			{
				File.WriteAllBytes(temp,bytes);
				MountDocument.Parse(File.ReadAllText(temp));
				if (LabStamp()!=stamp || !before.SequenceEqual(File.ReadAllBytes(FileName))) throw new IOException("External config change.");
				File.Replace(temp,FileName,saved);
				try
				{
					hostSource=File.ReadAllText(FileName);
					Accept(next);
					Plugin.MountRevision();
					afterStamp=LabStamp();
				}
				catch
				{
					File.Replace(saved,FileName,null);
					hostSource=File.ReadAllText(FileName);
					Accept(old);
					Plugin.MountRevision();
					throw;
				}
				backup=rollback?null:before; previous=old; after=bytes;
			}
			finally { if (File.Exists(temp)) File.Delete(temp); }
		}
	}
}
