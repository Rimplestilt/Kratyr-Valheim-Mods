using System;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static partial class MountRuntime
	{
		internal const string LastRide = "KT.LastRide.v1";
		private const string RideKey = "KT.LoginRide.v1.";
		private static LoginRide loginRide;
		private static bool spawnSeen;

		internal sealed class LoginRide
		{
			// The saved session stamp survives world reloads that renumber ZDOs.
			internal long Actor, Epoch, Peer;
			internal int Prefab;
			internal Vector3 Position, Rider;
			internal string Session;
			internal bool Native;
			internal float Deadline, Next;

			internal static bool InRange(float mountSquared, float riderSquared) =>
				mountSquared <= 9f && riderSquared <= 9f && mountSquared >= 0f && riderSquared >= 0f;

			internal string Encode()
			{
				var z = new ZPackage();
				z.Write(Actor); z.Write(Prefab); z.Write(Epoch); z.Write(Peer);
				z.Write(Position); z.Write(Rider); z.Write(Native); z.Write(Session);
				return z.GetBase64();
			}

			internal static LoginRide Decode(string text, long actor)
			{
				if (string.IsNullOrEmpty(text) || text.Length > 256 || actor == 0) return null;
				try
				{
					var z = new ZPackage(text);
					var ride = new LoginRide { Actor=z.ReadLong(), Prefab=z.ReadInt(),
						Epoch=z.ReadLong(), Peer=z.ReadLong(), Position=z.ReadVector3(), Rider=z.ReadVector3(),
						Native=z.ReadBool(), Session=z.ReadString() };
					return z.GetPos()==z.Size() && ride.Actor==actor && ride.Peer!=0
						&& Guid.TryParseExact(ride.Session,"N",out _) ? ride : null;
				}
				catch (Exception) { return null; }
			}
		}

		// Store with the character and its logout point, including disconnect saves.
		[HarmonyPatch(typeof(Player), nameof(Player.Save), typeof(ZPackage))]
		private static class SaveRide
		{
			private static void Prefix(Player __instance)
			{
				try { SaveSnapshot(__instance); }
				catch (Exception ex) { loginRide = null; Plugin.Log.LogWarning("Login saddle SaveSnapshot failed: " + ex.Message); }
			}

			private static void SaveSnapshot(Player __instance)
			{
				var p = __instance;
				if (p != Player.m_localPlayer || !ZNet.instance) return;
				string key = RideKey + ZNet.instance.GetWorldUID();
				p.m_customData.Remove(key);
				if (p.IsDead() || p.IsTeleporting() || !p.IsAttached() ||
					!(p.GetDoodadController() is Sadle saddle) || !saddle) return;
				var c = saddle.GetCharacter();
				if (!c || c.IsDead() || c.GetComponent<ZNetView>()?.GetZDO() is not ZDO d || MountAccess.Fading(d)) return;
				long peer = p.GetZDOID().UserID;
				bool native = !Controllers.TryGetValue(saddle, out var mount);
				if (d.GetLong(ZDOVars.s_user) != peer || !native && mount.LocalRide != d.GetString(GroundMount.Session)) return;
				string stamp = d.GetString(LastRide);
				if (native && d.IsOwner() && stamp.Length == 0)
				{
					stamp = Guid.NewGuid().ToString("N");
					d.Set(LastRide, stamp);
				}
				if (string.IsNullOrEmpty(stamp) || !native && stamp != mount.LocalRide) return;
				p.m_customData[key] = new LoginRide { Actor=p.GetPlayerID(), Prefab=d.GetPrefab(),
					Epoch=d.GetLong(GroundMount.Epoch), Peer=peer, Position=c.transform.position, Rider=p.transform.position,
					Native=native, Session=stamp }.Encode();
			}
		}

		[HarmonyPatch(typeof(Player), nameof(Player.OnSpawned), typeof(bool))]
		private static class LoadRide
		{
			private static void Postfix(Player __instance)
			{
				try { ReadSnapshot(__instance); }
				catch (Exception ex) { loginRide = null; Plugin.Log.LogWarning("Login saddle ReadSnapshot failed: " + ex.Message); }
			}

			private static void ReadSnapshot(Player __instance)
			{
				if (__instance != Player.m_localPlayer || !ZNet.instance) return;
				loginRide = null;
				bool first = !spawnSeen;
				spawnSeen = true;
				string key = RideKey + ZNet.instance.GetWorldUID();
				if (!__instance.m_customData.TryGetValue(key, out var text)) return;
				__instance.m_customData.Remove(key);
				if (!first) return;
				loginRide = LoginRide.Decode(text, __instance.GetPlayerID());
				if (loginRide == null) return;
				loginRide.Deadline = Time.unscaledTime + 12f;
				if (Plugin.Ready) TryLoginRide();
			}
		}

		private static void TryLoginRide()
		{
			var ride = loginRide;
			var p = Player.m_localPlayer;
			float now = Time.unscaledTime;
			if (!p || now >= ride.Deadline || p.GetPlayerID()!=ride.Actor || p.IsDead() || p.IsTeleporting()
				|| p.IsAttached() || p.GetDoodadController()!=null || pending!=null)
			{ loginRide = null; return; }
			if (now < ride.Next || !ZNetScene.instance || ZDOMan.instance == null || Policy == null) return;
			ride.Next = now + .1f;
			Character c = null;
			ZDO d = null;
			foreach (var candidate in Character.GetAllCharacters())
			{
				if (!candidate || (candidate.transform.position-ride.Position).sqrMagnitude > 9f ||
					!candidate.TryGetComponent<ZNetView>(out var view) || !view.IsValid() ||
					view.GetZDO().GetString(LastRide) != ride.Session) continue;
				if (c) { loginRide = null; return; }
				c = candidate;
				d = view.GetZDO();
			}
			if (!c) return;
			if (d.GetPrefab()!=ride.Prefab || d.GetLong(GroundMount.Epoch)!=ride.Epoch || c.IsDead() || MountAccess.Fading(d)
				|| !LoginRide.InRange((c.transform.position-ride.Position).sqrMagnitude,(p.transform.position-ride.Rider).sqrMagnitude))
			{ loginRide=null; return; }
			if (ride.Native)
			{
				var saddle = c.GetComponent<Tameable>()?.m_saddle;
				if (!saddle || !saddle.isActiveAndEnabled || Controllers.ContainsKey(saddle) || d.GetLong(ZDOVars.s_user)!=0
					|| !MountAccess.Allows(d,p) || !MountAccess.Admitted(d,ride.Actor)) return;
				loginRide=null;
				saddle.Interact(p,false,false);
				return;
			}
			var m = Bind(c);
			if (m == null || !m.Near(p)) return;
			if (m.Occupied)
			{
				// Only clean our own abandoned session. Never clear a seat taken since the save.
				if (!d.IsOwner() || d.GetLong(ZDOVars.s_user)!=ride.Peer || d.GetString(GroundMount.Session)!=ride.Session
					|| (ride.Peer!=p.GetZDOID().UserID && MountAccess.Sender(ride.Peer))) return;
				m.Release(ride.Peer,ride.Session);
			}
			m.Refresh();
			if (m.Occupied || CreatureCargo.Busy(d) || !m.CanRide(p)) return;
			loginRide = null;
			Begin(m,"ride",null);
		}
	}
}
