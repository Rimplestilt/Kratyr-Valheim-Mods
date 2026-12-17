using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Globalization;
using UnityEngine;
using Jotunn.Managers;

namespace Kratyr.Taming
{
	[DefaultExecutionOrder(15000)]
	internal sealed partial class MountLab : MonoBehaviour
	{
		private static MountLab lab;
		internal static bool Busy => lab && (lab.session!=null || lab.visible);
		internal static void Stop() { PhysicsRecord.Stop(); if (lab) lab.End(); }
		private static readonly string[] verbs="help status physics load impact list all rideable spawn group compare next prev page select target edit hide ride off park style gear addon color view overlay move rotate scale link undo redo reset ab stage skip review export resume apply rollback clear end recover retry confirm cancel".Split(' ');
		private readonly Dictionary<string,string> sources=new();
		private readonly Dictionary<string,string> roster=new(StringComparer.Ordinal);
		private readonly Dictionary<int,LabRig> live=new();
		private readonly Queue<int> pending=new();
		private readonly Dictionary<int,string> errors=new();
		private readonly Dictionary<string,MountPlacement> last=new();
		private LabSession session;
		private string folder,notice="",error="",confirmation,replace,nav,report;
		private string[] approved;
		private bool visible,linked=true,linkRotation=true,overlay,drive;
		private float saveAt;
		private int Index=>session.Index;
		private string Id=>session.Queue[Index].Split(':')[0];
		private int PageStart=>Index/session.Page*session.Page;
		private LabRig Rig=>session!=null && live.TryGetValue(Index,out var r)?r:null;
		private LabDraft Draft=>session.Drafts[Id];
		private string DirectoryRoot=>Path.Combine(Plugin.DirectoryPath,"MountLab",ZNet.instance.GetWorldUID().ToString());
		private static bool Host=>Player.m_localPlayer && !Player.m_localPlayer.IsDead() && Plugin.Ready && ZNet.instance &&
			ZNet.instance.IsServer() && !ZNet.instance.IsDedicated() && MountSettings.Current!=null;
		private static void Require(bool ok,string reason="Invalid arguments. Use ktf help.")
		{ if (!ok) throw new InvalidOperationException(reason); }
		internal static void Install(Plugin plugin,HarmonyLib.Harmony harmony)
		{
			if (HarmonyLib.AccessTools.Field(typeof(Terminal),"commands")?.GetValue(null) is System.Collections.IDictionary commands && commands.Contains("ktf")) { Plugin.Log.LogWarning("ktf already registered."); return; }
			var setting=plugin.Config.Bind("Development","MountFitLab",false,"Local host fitting workbench. Use ktf enable or ktf disable in game.");
			void SetEnabled(bool on)
			{
				if ((lab && lab.enabled)==on) return;
				var camera=HarmonyLib.AccessTools.DeclaredMethod(typeof(GameCamera),"UpdateCamera",new[]{typeof(float)});
				var hook=HarmonyLib.AccessTools.DeclaredMethod(typeof(MountLab),nameof(AfterGameCamera));
				if (on)
				{
					if (!lab)
					{
						lab=plugin.gameObject.AddComponent<MountLab>();
						lab.enabled=false;
					}
					lab.Keys(plugin);
					harmony.Patch(camera,postfix:new HarmonyLib.HarmonyMethod(hook){priority=HarmonyLib.Priority.Last});
					lab.enabled=true;
				}
				else
				{
					Stop();
					lab.enabled=false;
					harmony.Unpatch(camera,hook);
				}
			}
			if (setting.Value) SetEnabled(true);
			new Terminal.ConsoleCommand("ktf","Local host mount lab. ktf enable | disable | help",a=>
			{
				var args=a.Args.Skip(1).ToArray();
				string verb=args.Length==1 ? args[0].ToLowerInvariant() : "";
				if (verb is "enable" or "disable")
				{
					if (!Host) { a.Context.AddString("Requires a local host in the active world."); return; }
					try
					{
						bool on=verb=="enable";
						SetEnabled(on);
						setting.Value=on;
						a.Context.AddString(on ? "Mount Lab enabled. Press Num 7 or use ktf help." : "Mount Lab disabled.");
					}
					catch (Exception e) { a.Context.AddString(e.GetBaseException().Message); }
					return;
				}
				if (!lab || !lab.enabled) { a.Context.AddString("Mount Lab is off. Local host: ktf enable"); return; }
				lab.Run(args,line=>a.Context.AddString(line));
			},optionsFetcher:()=>!lab || !lab.enabled ? new List<string>{"enable"} :
				verbs.Concat(new[]{"disable"}).Concat(Host?ZNetScene.instance.GetPrefabNames().Where(n=>ZNetScene.instance.GetPrefab(n)?.GetComponent<Character>()):Array.Empty<string>())
				.Concat(RidingGear.All.Where(x=>x.Guard>0).Select(x=>x.Id.Split('_').Last())).ToList(),alwaysRefreshTabOptions:true);
		}
		private void Run(string command)=>Run(command.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries),null);
		private void Run(string[] args,Action<string> print)
		{
			try
			{
				notice="";
				string v=args.Length==0?"edit":args[0].ToLowerInvariant();
				Require(verbs.Contains(v) && LabDraft.Arguments(v,Math.Max(1,args.Length),args.Length>1?args[1].ToLowerInvariant():""));
				if (v=="help") notice="ktf disable | "+string.Join(" | ",verbs)+"\nktf spawn Wolf   /   ktf move saddle forward 0.05   /   ktf stage\nLocal visual rigs only. Host access: "+Host;
				else
				{
					Require(Host && (session==null || session.World==ZNet.instance.GetWorldUID()),"Requires a local host in the active world.");
					if (session==null && (v is "list" or "edit" or "all" or "rideable" or "spawn" or "group" or "compare" or "resume")) Catalog();
					Command(v,args);
				}
			}
			catch(Exception e) { notice=error=e.GetBaseException().Message; }
			if (print!=null) foreach(var s in notice.Split('\n')) print(s);
		}
		private void LateUpdate()
		{
			if (session==null) return;
			foreach (var rig in live.Values) rig.SyncRider();
		}

		private void Catalog()
		{
			roster.Clear(); sources.Clear(); searchCache=null; ReadFits();
			try
			{
				foreach(var mod in Jotunn.Utils.ModQuery.GetPrefabs())
					if (mod.Prefab && mod.SourceMod!=null) sources[mod.Prefab.name]=mod.SourceMod.Name;
			}
			catch(Exception ex) { Plugin.Log.LogWarning("Lab source lookup: "+ex.Message); }
			foreach(var id in ZNetScene.instance.GetPrefabNames().Concat(MountSettings.Current.Species.Keys)
				.Concat(SpeciesRegistry.CatalogIds).Distinct().OrderBy(n=>n,StringComparer.Ordinal))
			try
			{
				var obj=ZNetScene.instance.GetPrefab(id);
				if (!obj) { roster[id]="missing prefab"; continue; }
				if (!obj.TryGetComponent<Character>(out var c)) continue;
				SpeciesRegistry.TryGet(id.GetStableHashCode(),out var policy);
				string why=SpeciesRegistry.ValidateCreature(obj,policy?.Rules.PassiveAnimal==true);
				// Preview only. Keep summon exclusions in the taming registry.
				if (why=="starts tamed / summon" && id=="BMP_BjornFriendly") why=null;
				var tame=obj.GetComponent<Tameable>();
				roster[id]=obj.GetComponent<Growup>()?"juvenile":why??(!RideFlight.Supported(id) && (c.m_flying || obj.GetComponent<BaseAI>().m_randomFly)?"flight":
					policy?.Rules.Policy=="deny"?"denied":(!tame && policy?.Rules.Policy!="enable")?"wild only":
					tame && tame.m_saddle && !(id=="Lox" && MountSettings.CustomLox)?"native saddle":!MountSettings.Current.Enabled?"mounts disabled":
					MountSettings.Current.Species.TryGetValue(id,out var fit)?CheckFit(obj,fit):"missing profile");
			}
			catch(Exception e){ roster[id]="error "+e.GetBaseException().Message; }
		}
		private string Source(string id)=>sources.TryGetValue(id,out var source)?source:"vanilla / unregistered";
		private string CheckFit(GameObject o,MountPlacement p)
		{
			try { MountFit.ValidateReference(o,p); return p.Posture; }
			catch(Exception e) { return "invalid rig "+e.Message; }
		}
		private bool Rideable(string id)=>roster[id] is "Horizontal" or "Vertical" or "Custom";
		private bool Eligible(string id)=>LabSession.CanSave(roster[id]);
		private string Resolve(string name)
		{
			if (roster.ContainsKey(name)) return name;
			var hits=roster.Keys.Where(k=>k.Equals(name,StringComparison.OrdinalIgnoreCase)).ToArray();
			Require(hits.Length==1,hits.Length==0?"Unknown creature "+name:"Ambiguous: "+string.Join(", ",hits));
			return hits[0];
		}
		private static int Integer(string s,int lo,int hi)
		{
			Require(int.TryParse(s,NumberStyles.None,CultureInfo.InvariantCulture,out int n) && n>=lo && n<=hi,$"Expected {lo} to {hi}.");
			return n;
		}
		private void StartQueue(string v,string[] a)
		{
			a[0]=v;
			string mode=string.Join(" ",a);
			if (session!=null)
			{
				if (session.Mode==mode) { chooser=false; visible=true; if (live.Count+pending.Count==0) Page(); return; }
			}
			var s=new LabSession{Mode=mode,World=ZNet.instance.GetWorldUID(),Stamp=MountSettings.LabStamp()};
			void Add(string name,int stars)
			{
				string id=Resolve(name);
				Require(Eligible(id),id+" / "+roster[id]);
				LabRig.Factor(ZNetScene.instance.GetPrefab(id),stars);
				s.Queue.Add(id+":"+stars);
			}
			if (v=="spawn") s.Page=1;
			if (v is "all" or "rideable")
			{
				Require(a.Length<=2);
				if (a.Length==2) s.Page=Integer(a[1],1,12);
				foreach(string id in roster.Keys.Where(n=>v=="all"?Eligible(n):Rideable(n)).OrderBy(n=>n,StringComparer.Ordinal)) Add(id,0);
			}
			else if (v=="spawn") { Require(a.Length==2 || a.Length==3); Add(a[1],a.Length==3?Integer(a[2],0,100):0); }
			else if (v=="group")
			{
				foreach(var n in a.Skip(1)) try { Add(n,0); } catch(Exception e){ notice+=e.Message+"\n"; }
			}
			else
			{
				Require(a.Length>=3);
				foreach(var n in a.Skip(2)) Add(a[1],Integer(n,0,100));
			}
			Require(s.Queue.Count>0 && s.Queue.Count<=2048,notice+" No valid queue (limit 2048).");
			if (session!=null)
			{
				replace=mode;
				Ask("replace","Export and replace current lineup with "+mode+"?");
				return;
			}
			MountEditor.Close();
			session=s;
			folder=Path.Combine(DirectoryRoot,Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(folder);
			last.Clear(); errors.Clear(); Page(); Save();
		}
		private Vector3 origin,forward;
		private float[] offsets;
		private void Page()
		{
			Clear(true); visible=true; chooser=false;
			if (view==null) View("side");
			origin=Player.m_localPlayer.transform.position;
			forward=Player.m_localPlayer.transform.forward; forward.y=0; forward.Normalize();
			float total=0;
			offsets=new float[session.Page];
			pending.Enqueue(Index);
			for(int i=PageStart;i<Math.Min(PageStart+session.Page,session.Queue.Count);i++)
			{
				var bits=session.Queue[i].Split(':');
				float width=4;
				try
				{
					var b=LabRig.Size(ZNetScene.instance.GetPrefab(bits[0]),int.Parse(bits[1]));
					width=Mathf.Max(b.size.x,b.size.z)+3;
				}
				catch { }
				offsets[i-PageStart]=total+width*.5f; total+=width;
				if (i!=Index) pending.Enqueue(i);
			}
			for(int i=0;i<offsets.Length;i++) offsets[i]-=total*.5f;
		}
		// Local mannequin only. No native saddle, cargo inventory or host policy changes.
		private MountPlacement PreviewPlacement(GameObject source,string id)
		{
			if (id=="BMP_BjornFriendly" && MountSettings.Current.Species.TryGetValue(
				MountIdentity.Counterpart(id,id,MountSettings.Current),out var bear))
			{
				var copy=MountDocument.Decode(MountDocument.Encode(bear));
				if (copy.Bone.Contains("/") && !MountFit.Resolve(source.transform,copy.Bone))
				{
					var alias="@"+copy.Bone.Substring(copy.Bone.LastIndexOf('/')+1);
					if (MountFit.Resolve(source.transform,alias)) copy.Bone=alias;
				}
				return copy;
			}
			string posture=Standalone.Posture(id)??"Horizontal";
			try { return PackReview.FitBody(source,posture,roster[id]=="native saddle"); }
			catch (FormatException)
			{
				// Unusual rigs may lack a named spine. Start from a unique bone near the back.
				var capsule=source.GetComponent<CapsuleCollider>();
				if (!capsule) throw;
				bool vertical=posture=="Vertical";
				var axis=vertical?Vector3.back:Vector3.up;
				float radius=capsule.direction==(vertical?2:1)?Mathf.Max(capsule.radius,capsule.height*.5f):capsule.radius;
				var root=source.transform;
				var target=root.TransformPoint(capsule.center+axis*radius);
				var bones=source.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s=>s.bones)
					.Where(t=>t && t!=root && t.IsChildOf(root)).Distinct().GroupBy(t=>t.name)
					.Where(g=>g.Count()==1).Select(g=>g.First()).OrderBy(t=>(target-t.position).sqrMagnitude);
				foreach (var bone in bones)
				{
					var delta=Quaternion.Inverse(root.rotation)*(target-bone.position);
					var seat=delta+axis*.17f;
					var p=new MountPlacement { Bone="@"+bone.name,Posture=posture,Pose=vertical?"attach_chair":"native",
						Saddle=new[]{delta.x,delta.y,delta.z},Seat=new[]{seat.x,seat.y,seat.z},CargoRows=0 };
					try { p.Validate(); MountFit.ValidateReference(source,p); return p; }
					catch(FormatException) { }
				}
				throw;
			}
		}
		private void Spawn(int i)
		{
			var bits=session.Queue[i].Split(':');
			string id=bits[0]; int stars=int.Parse(bits[1]);
			try
			{
				var source=ZNetScene.instance.GetPrefab(id);
				var b=LabRig.Size(source,stars);
				float x=offsets[i-PageStart];
				Require(Math.Abs(x)<42 && b.size.magnitude<(session.Page==1?32:16),"Oversize. Retry with fewer slots.");
				var at=origin+Vector3.Cross(Vector3.up,forward)*x+forward*(6+Math.Abs(x)*.18f+b.extents.z);
				var position=LabRig.FindGround(at,b,forward,session.Page==1);
				var rig=new LabRig(source,i,stars,position,Quaternion.LookRotation(forward));
				live.Add(i,rig);
				if (!session.Drafts.ContainsKey(id))
				{
					if (!Eligible(id)) throw new FormatException(roster[id]+" / body only");
					var p=Rideable(id)?MountSettings.Current.Species[id]:PreviewPlacement(source,id);
					session.Drafts[id]=NewDraft(p,id,source);
				}
				RefreshRig(i);
			}
			catch(Exception e)
			{
				errors[i]=e.GetBaseException().Message;
				if (i==Index) notice=id+": "+errors[i];
			}
		}
		private string Gear(LabDraft d,MountPlacement p)=>d.Gear switch {
			"auto" or "makeshift"=>RidingGear.DefaultSeat(p.Posture),
			"riding"=>MountEquipment.Riding,"carrier"=>MountEquipment.Carrier,
			"wayfarer" or "mistbound"=>RidingGear.All.Single(g=>!g.Legacy && !RidingGear.Accessory(g.Id) &&
				g.Tier.ToString().Equals(d.Gear,StringComparison.OrdinalIgnoreCase) && MountEquipment.Fits(g.Id,p.Posture)).Id,
			"none"=>"",_=>throw new FormatException("Native or unknown model unavailable.")};
		private void RefreshRig(int index)
		{
			string id=session.Queue[index].Split(':')[0];
			var d=session.Drafts[id];
			var p=MountDocument.Decode(d.Baseline?d.Original:d.Draft);
			var gear=Gear(d,p);
			Require(gear!="" || d.Addon=="","Remove addon first.");
			live[index].Preview(p,gear,d.Addon,d.Variant);
			live[index].Trim(d.Baseline?null:d.Trim);
			errors.Remove(index);
		}
		private void RefreshPage()
		{
			foreach(int i in live.Keys.Where(i=>session.Queue[i].Split(':')[0]==Id))
				try { RefreshRig(i); } catch(Exception e){ errors[i]=e.GetBaseException().Message; }
			saveAt=Time.unscaledTime+.6f;
		}
		private void Clear(bool keepView=false)
		{
			drive=false; rigIndex=-1; joints=Array.Empty<Joint>(); paths=Array.Empty<string>(); pending.Clear();
			foreach(var r in live.Values) r.Dispose();
			live.Clear(); if (!keepView) RestoreCamera();
		}
		private void End()
		{
			try { if (session!=null && Directory.Exists(folder)) Save(); }
			catch(Exception e) { Plugin.Log.LogWarning("Mount lab save: "+e.Message); }
			finally
			{
				Clear(); session=null; visible=false; chooser=equipment=copyMode=false; report=confirmation=action=invalidField=null; CancelEdit(); sliderAxis=-1; needsRefresh=false; saveAt=0;
				last.Clear(); roster.Clear(); errors.Clear(); Lock(false);
			}
		}
	}
}
