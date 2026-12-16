using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class BirthLedger
	{
		private static byte[] Digest(string lineage)
		{
			using var sha = SHA256.Create();
			return sha.ComputeHash(Encoding.UTF8.GetBytes(lineage));
		}

		internal static void Reserve(string path, ZDOID source, ZDOID output, string lineage)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
			try
			{
				using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
				using (var writer = new BinaryWriter(fs))
				{
					writer.Write(1); writer.Write(source.UserID); writer.Write(source.ID);
					writer.Write(output.UserID); writer.Write(output.ID); writer.Write(Digest(lineage)); writer.Flush(); fs.Flush(true);
				}
				File.Move(temp, path);
			}
			finally { if (File.Exists(temp)) File.Delete(temp); }
		}

		internal static bool Reconcile(string path, ZDOID source, string lineage, Func<ZDOID,bool> matches)
		{
			var output = Lookup(path,source,lineage);
			return output != ZDOID.None && matches(output);
		}

		internal static ZDOID Lookup(string path, ZDOID? source, string lineage)
		{
			using var fs = File.OpenRead(path);
			using var r = new BinaryReader(fs);
			if (fs.Length != 60 || r.ReadInt32() != 1) throw new InvalidDataException("Invalid lifecycle receipt.");
			var previous = new ZDOID(r.ReadInt64(), r.ReadUInt32());
			var output = new ZDOID(r.ReadInt64(), r.ReadUInt32());
			var digest = Digest(lineage);
			var saved = r.ReadBytes(digest.Length);
			for (int i = 0; i < digest.Length; i++) if (digest[i] != saved[i]) return ZDOID.None;
			return !source.HasValue || previous == source.Value ? output : ZDOID.None;
		}
	}

	internal static class BirthTransactions
	{
		private static CustomRPC rpc;
		private static readonly HashSet<string> reported = new();
		internal static void Install() => rpc = NetworkManager.Instance.AddRPC("KratyrTamingLifecycle1", OnServer, OnClient);
		private static readonly HashSet<ZDOID> held=new();
		internal static void Clear() { reported.Clear(); held.Clear(); }
		internal static bool Held(ZDO d) => held.Contains(d.m_uid);
		internal static void Hold(ZDO d)
		{
			if(held.Add(d.m_uid)) Plugin.Log.LogWarning("Holding unresolved breeding lifecycle "+d.m_uid+" (prefab "+d.GetPrefab()+"). Original data retained.");
		}

		private static bool Resolve(ZDO source, LifeStage stage, out Lineage child)
		{
			child = null;
			if (!OffspringProviders.Available || source == null || !Enum.IsDefined(typeof(LifeStage), stage) ||
				source.GetLong(Reproduction.Due) <= 0 || source.GetLong(Reproduction.Due) > Reproduction.Now) return false;
			bool birth = stage == LifeStage.Birth;
			string encoded = source.GetString(birth ? Reproduction.Pregnancy : Reproduction.Record);
			if (!Lineage.TryRead(encoded, ZNet.instance.GetWorldUID(), out var r) ||
				!SpeciesRegistry.Biology.TryGetValue(r.Species.GetStableHashCode(), out var profile) || !profile.Custom ||
				profile.Adult != r.Adult || profile.Offspring != r.Child || r.Egg != (profile.Mode == BirthMode.EggLaying)) return false;
			if (stage != LifeStage.Hatch && source.GetFloat(ZDOVars.s_health, 1f) <= 0) return false;
			if (birth)
			{
				int index = source.GetInt(Reproduction.Index);
				if ((uint)index >= r.Count || source.GetPrefab() != r.Species.GetStableHashCode() ||
					!source.GetBool(ZDOVars.s_tamed) || !BiologyRuntime.SavedSex(source,out var motherSex) || motherSex != BiologicalSex.Female) return false;
				child = r.Individual(index);
			}
			else
			{
				if (source.GetInt(Reproduction.Pending) != (int)stage) return false;
				if (stage == LifeStage.Growth && !OffspringProviders.GrowthReady(source)) return false;
				if (stage == LifeStage.Hatch && (!r.Egg || source.GetPrefab() != ReproductionContent.Egg.GetStableHashCode())) return false;
				if (stage == LifeStage.Growth && (source.GetPrefab() != r.Child.GetStableHashCode() ||
					source.GetInt(Reproduction.Stage) != (int)(r.Egg ? LifeStage.Hatch : LifeStage.Birth))) return false;
				child = r;
			}
			return true;
		}

		internal static ZPackage Packet(ZDOID source, LifeStage stage, string token)
		{
			var p = new ZPackage();
			p.Write(source); p.Write((int)stage); p.Write(token); return p;
		}

		private static bool Read(ZPackage p, out ZDO d, out LifeStage stage, out string token)
		{
			d = null;
			if (!TryReadPacket(p,out var id,out stage,out token) || !Plugin.Ready) return false;
			d = ZDOMan.instance.GetZDO(id); return d != null;
		}

		internal static bool TryReadPacket(ZPackage p, out ZDOID id, out LifeStage stage, out string token)
		{
			id = ZDOID.None; stage = default; token = null;
			if (p == null || p.GetPos() != 0 || p.Size() != 49) return false;
			try
			{
				id = p.ReadZDOID(); stage = (LifeStage)p.ReadInt(); token = p.ReadString();
				return id != ZDOID.None && Enum.IsDefined(typeof(LifeStage),stage) && p.GetPos() == p.Size() && Guid.TryParseExact(token, "N", out _);
			}
			catch (Exception ex) when (ex is IOException || ex is FormatException || ex is ArgumentException) { return false; }
		}

		internal static void Request(ZDO source, LifeStage stage)
		{
			if (!source.IsOwner()) return;
			if (!Resolve(source, stage, out var r))
			{
				if(source.GetLong(Reproduction.Due)>0 && source.GetLong(Reproduction.Due)<=Reproduction.Now) Hold(source);
				return;
			}
			held.Remove(source.m_uid);
			if (ZNet.instance.IsServer())
			{
				if (Commit(source, stage, r)) Finish(source, stage, r.Token);
			}
			else if (ZNet.instance.GetServerPeer() is ZNetPeer peer) rpc.SendPackage(peer.m_uid, Packet(source.m_uid, stage, r.Token));
		}

		private static IEnumerator OnServer(long sender, ZPackage package)
		{
			if (ZNet.instance && ZNet.instance.IsServer() && ZNet.instance.GetPeer(sender) is ZNetPeer peer && peer.IsReady())
			{
				try
				{
					if (Read(package, out var d, out var stage, out var token) && d.GetOwner() == sender &&
						Resolve(d,stage,out var child) && child.Token == token && Commit(d,stage,child))
						rpc.SendPackage(sender, Packet(d.m_uid,stage,token));
				}
				catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException) { }
			}
			yield break;
		}

		private static IEnumerator OnClient(long sender, ZPackage package)
		{
			if (ZNet.instance && !ZNet.instance.IsServer() && ZNet.instance.GetServerPeer()?.m_uid == sender &&
				Read(package,out var d,out var stage,out var token) && d.IsOwner()) Finish(d,stage,token);
			yield break;
		}

		private static void Finish(ZDO d, LifeStage stage, string token)
		{
			if (!d.IsOwner() || !Resolve(d,stage,out var child) || child.Token != token) return;
			if (stage == LifeStage.Birth)
			{
				int next = d.GetInt(Reproduction.Index) + 1;
				if (next >= child.Count) d.Set(Reproduction.Pregnancy, "");
				else d.Set(Reproduction.Index, next);
				return;
			}
			var view = ZNetScene.instance.FindInstance(d);
			if (view && view.IsOwner()) view.Destroy();
		}

		private static bool Commit(ZDO source, LifeStage stage, Lineage r)
		{
			string id = r.Token + "-" + (int)stage;
			ZDO output = null;
			try
			{
				string directory = Path.Combine(Plugin.DirectoryPath, "Lifecycle", r.World.ToString("X16"));
				string path = Path.Combine(directory, id + ".receipt");
				string encoded = r.Encode();
				if (stage != LifeStage.Birth)
				{
					var earlier = stage == LifeStage.Growth && r.Egg ? LifeStage.Hatch : LifeStage.Birth;
					string origin = Path.Combine(directory, r.Token + "-" + (int)earlier + ".receipt");
					if (!File.Exists(origin) || BirthLedger.Lookup(origin, null, encoded) == ZDOID.None)
						throw new InvalidDataException("The preceding stage has no matching host lineage receipt.");
				}
				if (File.Exists(path))
				{
					if (BirthLedger.Reconcile(path, source.m_uid, encoded, previous =>
					{
						var result = ZDOMan.instance.GetZDO(previous);
						return result != null && result.Persistent && result.GetPrefab() == r.Output(stage).GetStableHashCode() &&
							result.GetString("KT.Receipt.v1") == id;
					})) return true;
					throw new InvalidDataException("Reserved result or source identity could not be verified.");
				}
				if (stage == LifeStage.Birth && (LegacyGuard.Pregnancy(source) || OffspringProviders.BreedingPaused(source))) return false;
				var prefab = ZNetScene.instance.GetPrefab(r.Output(stage));
				if (!prefab || !prefab.TryGetComponent<ZNetView>(out var view)) return false;
				var pos = source.GetPosition();
				if (stage == LifeStage.Birth) pos += source.GetRotation() * Vector3.back * 1.2f + Vector3.up * .25f;
				// An untyped, nonpersistent allocation cannot stream as a creature. Reserve its ID first.
				output = ZDOMan.instance.CreateNewZDO(pos, 0);
				BirthLedger.Reserve(path, source.m_uid, output.m_uid, encoded);
				output.SetType(view.m_type); output.SetDistant(view.m_distant); output.SetRotation(source.GetRotation());
				output.Set(Reproduction.Record, encoded); output.Set(Reproduction.Stage, (int)stage);
				if (stage == LifeStage.Birth && r.Egg)
				{
					var item = prefab.GetComponent<ItemDrop>().m_itemData.Clone();
					item.m_customData = new Dictionary<string,string>(item.m_customData) { [Lineage.ItemKey] = encoded };
					item.m_stack = 1;
					ItemDrop.SaveToZDO(item, output);
				}
				else
				{
					output.Set(BiologyRuntime.SexKey, (int)r.Sex);
					output.Set(ZDOVars.s_level, stage == LifeStage.Growth ? Math.Max(1,source.GetInt(ZDOVars.s_level,r.Level)) : r.Level);
					output.Set(ZDOVars.s_tamed, true);
					if (stage != LifeStage.Growth) output.Set(Reproduction.Due, Reproduction.After(r.Growth));
					OffspringProviders.Prepare(stage, source, output, r);
					if (stage==LifeStage.Growth) RideBridge.Growth(source,output,prefab.name);
				}
				output.Set("KT.Receipt.v1", id);
				output.SetPrefab(prefab.name.GetStableHashCode()); output.Persistent = true;
				BiologyApi.Publish(r,stage,source,output);
				return true;
			}
			catch (Exception ex)
			{
				if (output != null && !output.Persistent && output.IsOwner()) ZDOMan.instance.DestroyZDO(output);
				if (reported.Add(id)) Plugin.Log.LogWarning("Holding lifecycle source " + source.m_uid + " for " + id + ": " + ex.GetBaseException().Message);
				return false;
			}
		}
	}
}
