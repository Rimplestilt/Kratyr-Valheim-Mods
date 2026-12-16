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
	internal static class MountSettings
	{
		internal static MountDocument Current
		{
			get; private set;
		}
		internal static string Raw { get; private set; } = "";
		private static CustomRPC rpc;
		private static string hostSource;
		private static readonly Dictionary<long, float> nextSave = new();
		private static string FileName => Path.Combine(Plugin.DirectoryPath, "Mounts.yaml");
		internal static void Install() => rpc = NetworkManager.Instance.AddRPC("KT_MountEdit1", Server, Client);
		internal static void Clear()
		{
			Current = null;
			Raw = "";
			hostSource = null;
			nextSave.Clear();
		}
		internal static void Accept(string text)
		{
			if (Raw == text && Current != null)
				return;
			var next = MountDocument.Parse(text);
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
				foreach (var row in Current.Species)
				{
					if (next.Species.TryGetValue(row.Key, out var candidate) && MountDocument.Encode(candidate) == MountDocument.Encode(row.Value))
						next.Species[row.Key] = row.Value;
					else
						different.Add(row.Key);
				}
				foreach (var key in next.Species.Keys)
				if (!Current.Species.ContainsKey(key))
				{
					discovery = true;
					different.Add(key);
				}
			}
			Current = next;
			Raw = text;
			MountRuntime.PolicyChanged(discovery, global, different);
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
				var next = MountDocument.Parse(raw);
				if (Current != null)
					foreach (var row in Current.Species)
						if ((next.Enabled != Current.Enabled || next.IndividualOverrides != Current.IndividualOverrides ||
							!next.Species.TryGetValue(row.Key, out var p) || MountDocument.Encode(p) != MountDocument.Encode(row.Value)) && HasRider(row.Key))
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
			if (HasRider(species))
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
