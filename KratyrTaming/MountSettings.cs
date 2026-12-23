using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static partial class MountSettings
	{
		internal static MountDocument Current
		{
			get; private set;
		}
		internal static bool CustomLox {get;private set;}
		internal static string Raw { get; private set; } = "";
		private static CustomRPC rpc;
		private static string hostSource;
		private static readonly Dictionary<long, float> nextSave = new();
		private static string FileName => Path.Combine(Plugin.DirectoryPath, "Mounts.yaml");
		internal static void Install() => rpc = NetworkManager.Instance.AddRPC("KT_MountEdit1", Server, Client);
		internal static void Clear()
		{
			Current = null;
			CustomLox=false;
			Raw = "";
			hostSource = null;
			nextSave.Clear();
		}
		private static bool CompatibleVariant(string id,MountPlacement basis)
		{
			var prefab=ZNetScene.instance.GetPrefab(id);
			if (!prefab || prefab.name!=id || prefab.GetComponent<Growup>() || !prefab.GetComponent<MonsterAI>() ||
				SpeciesRegistry.ValidateCreature(prefab,false)!=null || prefab.GetComponent<Character>().m_flying ||
				prefab.GetComponent<BaseAI>().m_randomFly || prefab.GetComponentInChildren<Sadle>(true)) return false;
			try { MountFit.ValidateReference(prefab,basis); return true; }
			catch (FormatException) { return false; }
		}
		internal static bool Inherits(string id)=>Standalone.FitParent(id) is string parent && Current!=null &&
			Current.Species.TryGetValue(parent,out var basis) && Current.Species.TryGetValue(id,out var child) && ReferenceEquals(basis,child);
		private static bool SameFit(MountDocument next,string id,MountPlacement old)
		{
			if (!next.Species.TryGetValue(id,out var candidate)) return false;
			if (Inherits(id) && next.Species.TryGetValue(Standalone.FitParent(id),out var basis) &&
				ReferenceEquals(candidate,basis)) return SameBase(Standalone.FitParent(id),basis,old);
			return MountDocument.Encode(candidate)==MountDocument.Encode(old);
		}
		private static readonly Dictionary<string,bool> baseMatches=new();
		private static bool SameBase(string id,MountPlacement next,MountPlacement old)
		{
			if (!baseMatches.TryGetValue(id,out var match))
				baseMatches[id]=match=MountDocument.Encode(next)==MountDocument.Encode(old);
			return match;
		}
		internal static bool MonstrumMount(string id) => id is "Prowler_TW" or "GrizzlyBear_TW";
		internal static bool CustomSaddle(string id) => id=="Lox" ? CustomLox :
			MonstrumMount(id) && Current?.Enabled==true && Current.Species.ContainsKey(id);
		internal static bool CustomSaddle(int? hash) =>
			hash=="Lox".GetStableHashCode() ? CustomLox :
			hash=="Prowler_TW".GetStableHashCode() ? CustomSaddle("Prowler_TW") :
			hash=="GrizzlyBear_TW".GetStableHashCode() && CustomSaddle("GrizzlyBear_TW");

		private static void AddNativeFits(MountDocument doc)
		{
			if (!doc.Enabled || !ZNetScene.instance) return;
			if (!doc.Species.ContainsKey("Wraith") && doc.Species.Count<256)
			{
				var wraith=ZNetScene.instance.GetPrefab("Wraith");
				if (wraith)
				try
				{
					var fit=PackReview.FitBody(wraith,"Vertical",false);
					fit.CargoRows=2;
					doc.Species.Add("Wraith",fit);
				}
				catch (FormatException e) { Plugin.Log.LogWarning("Wraith fit unavailable: "+e.Message); }
			}
			foreach (var id in new[]{"Prowler_TW","GrizzlyBear_TW"})
			{
				if (doc.Species.ContainsKey(id)) continue;
				var prefab=ZNetScene.instance.GetPrefab(id);
				if (!prefab || prefab.GetComponent<Growup>()) continue;
				try
				{
					// Keep native seat coordinates in adult metres, independent of animated bone names.
					var root=prefab.transform;
					var saddle=prefab.GetComponent<Tameable>()?.m_saddle;
					var point=saddle ? saddle.m_attachPoint : null;
					var capsule=prefab.GetComponent<CapsuleCollider>();
					if (!capsule) continue;
					var top=capsule.center+Vector3.up*(capsule.direction==1 ? Mathf.Max(capsule.height*.5f,capsule.radius) : capsule.radius);
					var seat=point && point.IsChildOf(root) ? root.InverseTransformPoint(point.position) : Vector3.zero;
					var offset=Vector3.Scale(seat.y>0 ? seat : top,root.lossyScale);
					var fit=new MountPlacement { Bone="$body", Pose="native",
						Saddle=new[]{offset.x,offset.y-.17f,offset.z}, Seat=new[]{offset.x,offset.y,offset.z} };
					fit.Validate();
					MountFit.ValidateReference(prefab,fit);
					doc.Species.Add(id,fit);
				}
				catch (FormatException ex) { Plugin.Log.LogWarning(id+" saddle unavailable: "+ex.Message); }
			}
			if (!doc.Enabled || !ZNetScene.instance || !doc.Species.ContainsKey("Bjorn") ||
				doc.Species.ContainsKey(MountIdentity.BearSummon) ||
				MountIdentity.Counterpart(MountIdentity.BearSummon,MountIdentity.BearSummon,doc)!="Bjorn") return;
			var bear=ZNetScene.instance.GetPrefab(MountIdentity.BearSummon);
			if (!bear) return;
			var bearFit=MountIdentity.BearPlacement();
			if (MountFit.Resolve(bear.transform,bearFit.Bone)) doc.Species.Add(MountIdentity.BearSummon,bearFit);
		}

		internal static void Accept(string text)
		{
			if (Raw == text && Current != null)
				return;
			var next = MountDocument.Parse(text);
			AddNativeFits(next);
			bool customLox=next.Enabled && next.Species.ContainsKey("Lox");
			if (ZNetScene.instance) next.ExpandFits(CompatibleVariant);
			// Lox and Asksvin have native saddles, so the ordinary profile generator
			// skips them. Their construct and summon counterparts still need a rig.
			if (MountAccess.ManagedSource!=null && next.Enabled && ZNetScene.instance)
			foreach (string source in new[]{"Lox","Asksvin"})
			{
				if (next.Species.ContainsKey(source)) continue;
				var prefab=ZNetScene.instance.GetPrefab(source);
				if (!prefab) continue;
				try
				{
					var fit=PackReview.FitBody(prefab,"Horizontal",true);
					fit.CargoRows=2;
					next.Species.Add(source,fit);
				}
				catch (FormatException ex) { Plugin.Log.LogWarning(source+" companion mount unavailable: "+ex.Message); }
			}
			var different = new HashSet<string>(StringComparer.Ordinal);
			bool discovery = Current == null || next.Enabled && !Current.Enabled;
			bool global = Current == null || Current.Enabled != next.Enabled || Current.IndividualOverrides != next.IndividualOverrides;
			if (Current != null)
			{
				baseMatches.Clear();
				foreach (var row in Current.Species)
				{
					if (!SameFit(next,row.Key,row.Value)) different.Add(row.Key);
					else if (!Standalone.FitBase(row.Key) && Standalone.FitParent(row.Key)==null)
						next.Species[row.Key]=row.Value;
				}
				foreach (var key in next.Species.Keys)
				if (!Current.Species.ContainsKey(key))
				{
					discovery = true;
					different.Add(key);
				}
			}
			CustomLox=customLox;
			Current = next;
			RideBridge.TraitRevision++;
			Raw = text;
			MountRuntime.PolicyChanged(discovery, global, different);
		}
		// Fill only missing chassis, without enabling the corresponding wild species.
		internal static string ChassisPosture(string source) => source switch
		{
			"Neck" or "Boar" or "Wolf" or "Bjorn" or "Moose" or "Seal" or "Blob" or "BlobLava" or "Gjall" or "Seeker" or "SeekerBrute" or "Morgen" or "Abomination" => "Horizontal",
			"Lox" or "Asksvin" => null, // Native counterpart handled by Accept.
			_ => "Vertical"
		};
		private static string ExpandChassis(string raw,bool prior=false)
		{
			var doc=MountDocument.Parse(raw);
			if (!doc.Enabled) return raw;
			int before=doc.Species.Count;
			if (doc.Riding.BalanceVersion==3 && !doc.Species.ContainsKey("Neck") && doc.Species.Count<256)
			{
				var adult=ZNetScene.instance.GetPrefab("Neck");
				if (adult && !adult.GetComponent<Growup>())
				try
				{
					var fit=PackReview.FitBody(adult,"Horizontal",false);
					fit.CargoRows=2;
					doc.Species.Add("Neck",fit);
				}
				catch (FormatException e) { Plugin.Log.LogWarning("Neck fit unavailable: "+e.Message); }
			}
			if (MountAccess.Chassis!=null)
			foreach (var pair in MountAccess.Chassis())
			{
				string posture=prior && pair.Value=="ElakingMole"?"Horizontal":ChassisPosture(pair.Value);
				bool aerial = pair.Key is "KC_Construct_Gjall" or "KC_Construct_Wraith";
				if (posture==null || (!aerial && doc.Species.ContainsKey(pair.Value) && (pair.Key!="KC_Construct_Neck" || doc.Riding.BalanceVersion!=3)) || doc.Species.ContainsKey(pair.Key)) continue;
				var prefab=ZNetScene.instance.GetPrefab(pair.Key);
				if (!prefab || doc.Species.Count>=256) continue;
				try
				{
					var fit=PackReview.FitBody(prefab,posture,false);
					fit.CargoRows=pair.Key=="KC_Construct_Gjall" ? 5 : 2;
					doc.Species.Add(pair.Key,fit);
				}
				catch (FormatException) { /* Keep forms without a verified attachment point read-only. */ }
			}
			if (before==doc.Species.Count) return raw;
			string expanded=MountDocument.Encode(doc);
			return expanded.Length<=196608 && System.Text.Encoding.UTF8.GetByteCount(expanded)<=262144 ? expanded : raw;
		}
		internal static void LoadHost()
		{
			try
			{
				if (!File.Exists(FileName))
					Plugin.WriteFile(FileName, MountDocument.Defaults());
				if (new FileInfo(FileName).Length > 262144)
					throw new FormatException("Mount file too large.");
				string source = File.ReadAllText(FileName);
				if (source == hostSource) return;
				string raw = Standalone.Riding ? Standalone.ExpandMounts(source, ZNetScene.instance.GetPrefabNames(),
					PackReview.Fit, warning => Plugin.Log.LogWarning("Ground profile skipped: " + warning)) : source;
				if (Standalone.Riding) raw=ExpandChassis(raw);
				var next = MountDocument.Parse(raw);
				AddNativeFits(next);
				baseMatches.Clear();
				if (Current!=null) next.ExpandFits(CompatibleVariant);
				if (Current != null)
					foreach (var row in Current.Species)
						if ((next.Enabled != Current.Enabled || next.IndividualOverrides != Current.IndividualOverrides ||
							!SameFit(next,row.Key,row.Value)) && (Inherits(row.Key)?MountRuntime.OccupiedSpecies(row.Key):HasRider(row.Key)))
							throw new InvalidOperationException("Dismount " + row.Key + " before changing its profile.");
				Accept(raw);
				hostSource = source;
				if (Plugin.Ready)
					Plugin.MountRevision();
			}
			catch (Exception e)
			{
				Plugin.Log.LogWarning("Mount configuration: " + e.GetBaseException().Message);
				if (Current == null)
					Accept(MountDocument.Defaults());
			}
		}
		private static bool HasRider(string species)
		{
			var records = new List<ZDO>();
			int index = 0;
			while (true)
			{
				int before = index;
				if (ZDOMan.instance.GetAllZDOsWithPrefabIterative(species, records, ref index))
					break;
				if (index == before)
					throw new InvalidOperationException("World rider query could not advance.");
			}
			var players = ZNet.instance.GetAllCharacterZDOS();
			return records.Exists(d => d.GetString(GroundMount.Session).Length != 0 &&
				players.Exists(p => p.m_uid.UserID == d.GetLong(ZDOVars.s_user) && (p.GetPosition() - d.GetPosition()).sqrMagnitude < 400));
		}
		internal static string Signature(string value)
		{
			using var hash = System.Security.Cryptography.SHA256.Create();
			return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(value)));
		}
		internal static void Individual(GroundMount m, long sender, string prior, string raw)
		{
			if (m.Data?.IsOwner() != true || raw == null || raw.Length > 4096)
				return;
			void Reply(string message) => m.View.InvokeRPC(sender, "KT_FitResult1", message);
			if (m.Occupied || !m.Allowed(MountAccess.Sender(sender)) || !m.Profile(out var basic) || !Current.IndividualOverrides || prior != IndividualStamp(m, basic))
			{
				Reply("Placement rejected. Check permission, rider and revision, then reopen the editor.");
				return;
			}
			if (Time.unscaledTime < m.NextEdit)
			{
				Reply("Wait briefly before saving another placement.");
				return;
			}
			m.NextEdit = Time.unscaledTime + .5f;
			try
			{
				var p = raw.Length == 0 ? basic : MountDocument.Decode(raw);
				if (p.Posture != basic.Posture)
					throw new FormatException("Individual posture must match its species.");
				var probe = new MountFit(m.Body, p, true);
				try
				{
					if (!probe.Safe(m.Body))
						throw new FormatException("Unsafe mount size or seat.");
				}
				finally { probe.Dispose(); }
				m.Data.Set(GroundMount.Override, raw);
				m.Refresh();
				Reply("Individual placement saved.");
			}
			catch (Exception e) { Reply(e.GetBaseException().Message); }
		}
		internal static string IndividualStamp(GroundMount m, MountPlacement basic) => Signature(MountDocument.Encode(basic) + "|" + m.Data.GetString(GroundMount.Override));
		internal static void SaveSpecies(string species, string prior, string raw)
		{
			if (ZNet.instance.IsServer())
			{
				ApplySpecies(species, prior, raw);
				return;
			}
			var packet = new ZPackage();
			packet.Write(species);
			packet.Write(prior);
			packet.Write(raw);
			rpc.SendPackage(ZNet.instance.GetServerPeer().m_uid, packet);
		}
		private static void ApplySpecies(string species, string prior, string raw)
		{
			if (Current == null || !Current.Enabled || !Current.Species.TryGetValue(species, out var prev) || Signature(MountDocument.Encode(prev)) != prior)
				throw new InvalidOperationException("Profile changed. Reopen the editor.");
			if (HasRider(species) || MountRuntime.FamilyOccupied(species))
				throw new InvalidOperationException("Dismount this species before saving.");
			var p = MountDocument.Decode(raw);
			if (p.Posture != prev.Posture)
				throw new FormatException("Change species posture in the host file.");
			var prefab = ZNetScene.instance.GetPrefab(species);
			MountFit.ValidateReference(prefab, p);
			if (File.ReadAllText(FileName) != hostSource)
				throw new IOException("Mounts.yaml changed on disk. Run kt_reload first.");
			string text = WithOverride(Raw, species, p);
			// Persist only the edited override and user entries. Generated rigs belong to this world.
			string saved = WithOverride(hostSource, species, p);
			Plugin.WriteFile(FileName, saved);
			hostSource = saved;
			Accept(text);
			Plugin.MountRevision();
		}
		internal static string WithOverride(string source, string species, MountPlacement placement)
		{
			var doc = MountDocument.Parse(source);
			doc.Species[species] = placement;
			string text = MountDocument.Encode(doc);
			MountDocument.Parse(text);
			return text;
		}

		private static IEnumerator Server(long sender, ZPackage packet)
		{
			var peer = ZNet.instance.GetPeer(sender);
			if (Plugin.Ready && ZNet.instance.IsServer() && peer != null && peer.IsReady() && ZNet.instance.IsAdmin(peer.m_socket.GetHostName()) && packet.Size() <= 4608)
			{
				if (nextSave.TryGetValue(sender, out float next) && Time.unscaledTime < next)
					yield break;
				nextSave[sender] = Time.unscaledTime + 1;
				string message;
				try
				{
					ApplySpecies(packet.ReadString(), packet.ReadString(), packet.ReadString());
					message = "Species placement saved.";
				}
				catch (Exception e) { message = e.GetBaseException().Message; }
				var reply = new ZPackage();
				reply.Write(message);
				rpc.SendPackage(sender, reply);
			}
			yield break;
		}
		private static IEnumerator Client(long sender, ZPackage packet)
		{
			if (ZNet.instance.GetServerPeer()?.m_uid == sender && packet.Size() < 2048)
				MountRuntime.Message(packet.ReadString());
			yield break;
		}
	}
}
