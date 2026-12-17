using System;
using System.Collections;
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class CargoRecovery
	{
		internal static readonly AccessTools.FieldRef<ZDOMan, Dictionary<ZDOID,ZDO>> Records =
			AccessTools.FieldRefAccess<ZDOMan, Dictionary<ZDOID,ZDO>>("m_objectsByID");
		private static readonly Dictionary<long,float> retryAfter = new();
		private static float nextCleanup;
		private static readonly Dictionary<(ZDOID,long),float> grants = new();
		private static CustomRPC rpc;
		internal static void Install()
		{
			rpc = NetworkManager.Instance.AddRPC("KratyrCargoRecovery1",Server,Client);
			new Terminal.ConsoleCommand("kt_cargo_recover","Authorize physical access to stranded saddlebags for 30 seconds", a =>
			{
				var p = Player.m_localPlayer;
				var hit = p ? p.GetHoverObject() : null;
				var bag = hit ? hit.GetComponentInParent<CargoCarrier>() : null;
				if (!bag) { a.Context.AddString("Aim at the physical saddlebags."); return; }
				var packet = MountCargo.RequestPacket(bag.GetComponent<ZNetView>().GetZDO().m_uid);
				if (ZNet.instance.IsServer()) Authorize(ZNet.GetUID(),packet);
				else rpc.SendPackage(ZNet.instance.GetServerPeer().m_uid,packet);
				a.Context.AddString("Use the bags after the host grants access.");
			});
		}
		internal static void Clear() { grants.Clear(); retryAfter.Clear(); nextCleanup=0; }
		internal static void RemoveExpired<TKey>(Dictionary<TKey,float> entries,float now)
		{
			List<TKey> expired=null;
			foreach (var entry in entries)
				if (entry.Value<=now) (expired ??= new List<TKey>()).Add(entry.Key);
			if (expired!=null) foreach (var key in expired) entries.Remove(key);
		}
		private static void Cleanup(float now)
		{
			if (now<nextCleanup) return;
			nextCleanup=now+30f;
			RemoveExpired(grants,now);
			RemoveExpired(retryAfter,now);
		}
		internal static bool Allows(ZDOID vault,long actor)
		{
			var key = (vault,actor);
			if (!grants.TryGetValue(key,out float until)) return false;
			if (Time.unscaledTime < until) return true;
			grants.Remove(key);
			return false;
		}
		internal static bool Permitted(int sources, long liveOwner, long keeper, long actor) =>
			actor != 0 && sources <= 1 && (sources == 1 && liveOwner != 0 ? liveOwner : keeper) == actor;
		private static void Authorize(long sender,ZPackage packet)
		{
			if (!Plugin.Ready || packet.Size() != 12) return;
			float now=Time.unscaledTime;
			Cleanup(now);
			if (retryAfter.TryGetValue(sender,out float until) && now<until) return;
			retryAfter[sender]=now+4f;
			var d = ZDOMan.instance.GetZDO(packet.ReadZDOID());
			if (d == null || d.GetString(MountCargo.Archived).Length!=0 || d.GetPrefab() != MountCargo.Prefab.GetStableHashCode()) return;
			string token = d.GetString(MountCargo.Token);
			if (!MountCargo.Valid(token)) return;
			var p = ZNet.instance.GetAllCharacterZDOS().Find(x => x.m_uid.UserID == sender && x.GetOwner() == sender);
			if (p == null || (p.GetPosition()-d.GetPosition()).sqrMagnitude > 25) return;
			long actor = p.GetLong(ZDOVars.s_playerID);
			int count = 0;
			long owner = 0;
			foreach (var source in Records(ZDOMan.instance).Values)
			{
				if (source.GetString(MountCargo.Token) != token || !RidingItems.Bags(source.GetString(GroundMount.Bags))) continue;
				owner = source.GetLong("KratyrCompanions.Owner");
				if (++count > 1) break;
			}
			if (!Permitted(count,owner,d.GetLong(MountCargo.Keeper),actor)) return;
			Grant(d.m_uid,actor);
			var reply = new ZPackage(); reply.Write(d.m_uid); reply.Write(actor);
			long server = ZNet.GetUID(), writer = d.GetOwner();
			if (writer != 0 && writer != server && writer != sender) rpc.SendPackage(writer,reply);
			if (sender != server) rpc.SendPackage(sender,reply);
		}
		private static void Grant(ZDOID id,long actor)
		{
			float now=Time.unscaledTime;
			Cleanup(now);
			grants[(id,actor)] = now+30f;
			if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == actor)
				MountRuntime.Message("Recovery authorized. Use the saddlebags.");
		}
		private static IEnumerator Server(long sender,ZPackage packet)
		{
			if (ZNet.instance && ZNet.instance.IsServer() && ZNet.instance.GetPeer(sender)?.IsReady() == true)
				Authorize(sender,packet);
			yield break;
		}
		private static IEnumerator Client(long sender,ZPackage packet)
		{
			if (ZNet.instance && !ZNet.instance.IsServer() && ZNet.instance.GetServerPeer()?.m_uid == sender && packet.Size() == 20)
				Grant(packet.ReadZDOID(),packet.ReadLong());
			yield break;
		}
	}
}
