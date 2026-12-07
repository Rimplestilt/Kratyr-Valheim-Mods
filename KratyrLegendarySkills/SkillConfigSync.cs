using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.LegendarySkills
{
	internal static class SkillConfigSync
	{
		private const int WireVersion = 6;
		private const string Request = "KratyrLegendarySkills.ConfigRequest.v6", Response = "KratyrLegendarySkills.ConfigResponse.v6";
		private static readonly Dictionary<long, float> nextResponse = new Dictionary<long, float>();
		private static ZRoutedRpc registered;
		private static long serverId;
		private static float nextRequest;
		private static int remoteRevision = -1;
		internal static SkillProgression Remote { get; private set; }
		internal static bool Received { get; private set; }

		internal static void Tick()
		{
			var net = ZNet.instance;
			var rpc = ZRoutedRpc.instance;
			if (!net || rpc == null)
			{
				if (registered != null) Reset();
				return;
			}
			if (!ReferenceEquals(registered, rpc))
			{
				Reset();
				rpc.Register<ZPackage>(Request, OnRequest);
				rpc.Register<ZPackage>(Response, OnResponse);
				registered = rpc;
			}
			if (net.IsServer()) return;
			var host = net.GetServerPeer();
			if (host == null || host.m_uid == 0L) return;
			if (host.m_uid != serverId)
			{
				ClearRemote();
				serverId = host.m_uid;
			}
			if (Time.unscaledTime < nextRequest) return;
			nextRequest = Time.unscaledTime + (Received ? 3f : 1f);
			var request = new ZPackage();
			request.Write(WireVersion);
			request.Write(remoteRevision);
			rpc.InvokeRoutedRPC(serverId, Request, request);
		}

		private static void OnRequest(long sender, ZPackage packet)
		{
			var net = ZNet.instance;
			if (!net || !net.IsServer() || net.GetPeer(sender) == null || packet?.Size() != 8) return;
			if (packet.ReadInt() != WireVersion) return;
			int known = packet.ReadInt();
			float now = Time.unscaledTime;
			if (nextResponse.TryGetValue(sender, out float next) && now < next) return;
			if (nextResponse.Count > 512) nextResponse.Clear();
			nextResponse[sender] = now + 0.75f;
			int revision = KratyrLegendarySkills.Revision;
			if (known == revision) return;
			var response = new ZPackage();
			response.Write(WireVersion);
			response.Write(revision);
			bool locked = KratyrLegendarySkills.LockConfig.Value;
			response.Write(locked);
			if (locked) SkillSettings.Write(response, KratyrLegendarySkills.LocalPolicy);
			registered.InvokeRoutedRPC(sender, Response, response);
		}

		private static void OnResponse(long sender, ZPackage packet)
		{
			var net = ZNet.instance;
			if (!net || net.IsServer() || sender == 0L || sender != serverId || net.GetServerPeer()?.m_uid != sender
				|| packet == null || packet.Size() < 9 || packet.Size() > 8192) return;
			try
			{
				if (packet.ReadInt() != WireVersion) return;
				int revision = packet.ReadInt();
				if (revision == remoteRevision) return;
				var next = packet.ReadBool() ? SkillSettings.ReadRemote(packet) : null;
				if (packet.GetPos() != packet.Size()) return;
				Remote = next;
				remoteRevision = revision;
				Received = true;
			}
			catch (Exception ex) { KratyrLegendarySkills.Instance.AdminWarn("Invalid host skill settings: " + ex.Message); }
		}

		private static void ClearRemote()
		{
			serverId = 0L;
			nextRequest = 0f;
			remoteRevision = -1;
			Received = false;
			Remote = null;
		}

		internal static void Reset()
		{
			registered = null;
			nextResponse.Clear();
			ClearRemote();
		}
	}
}
