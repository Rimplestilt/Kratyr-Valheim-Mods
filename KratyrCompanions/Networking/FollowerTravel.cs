using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class RecallNetwork
	{
		internal const string GreatestPortalGuid = "DeathMonger.TheGreatestPortal";
		private const string TravelBeginRpc = "KC_TravelBegin_v1", TravelArrivalRpc = "KC_TravelArrival_v1", TravelResultRpc = "KC_TravelResult_v2";
		[ThreadStatic] private static int travelScope;
		private static TravelState localTravel;
		private static long travelToken;
		private static readonly Dictionary<long, float> lastTravelRejection = new Dictionary<long, float>();

		private static void TravelRejected(long peer, string reason)
		{
			if (lastTravelRejection.TryGetValue(peer, out float previous) && Time.unscaledTime - previous < 3f) return;
			lastTravelRejection[peer] = Time.unscaledTime;
			Plugin.Log.LogInfo($"Follower travel on peer {peer}: {reason}");
		}
		private static TravelNotice pendingTravelNotice;

		private sealed class TravelNotice
		{
			internal Vector3 Destination;
			internal int TooFar, Missed;
			internal float Deadline, NextCheck;
			internal readonly List<ZDOID> Remaining = new List<ZDOID>();
			internal int Visible;
		}

		private sealed class TravelState
		{
			internal long Token;
			internal bool Dungeon, Arrived;
			internal Vector3 Origin, Destination;
			internal int TooFar, Eligible;
			internal List<Vector3> Points;
			internal readonly List<Arrival> LeftBehind = new List<Arrival>();
		}

		internal static void InstallFollowerTravel(Harmony harmony)
		{
			var portal = AccessTools.DeclaredMethod(typeof(TeleportWorld), "Teleport", new[] { typeof(Player) });
			var dungeon = AccessTools.DeclaredMethod(typeof(Teleport), nameof(Teleport.Interact), new[] { typeof(Humanoid), typeof(bool), typeof(bool) });
			var teleport = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.TeleportTo), new[] { typeof(Vector3), typeof(Quaternion), typeof(bool) });
			var update = AccessTools.DeclaredMethod(typeof(Player), "UpdateTeleport", new[] { typeof(float) });
			if (portal == null || dungeon == null || teleport == null || update == null)
				throw new MissingMethodException("Follower travel requires the native portal, dungeon and player teleport methods.");
			harmony.Patch(portal, prefix: TravelPatch(nameof(PortalPrefix), Priority.First), finalizer: TravelPatch(nameof(ExitTravelScope)));
			harmony.Patch(dungeon, prefix: TravelPatch(nameof(DungeonPrefix), Priority.First), finalizer: TravelPatch(nameof(ExitTravelScope)));
			harmony.Patch(teleport, postfix: TravelPatch(nameof(TeleportStarted)));
			harmony.Patch(update, postfix: TravelPatch(nameof(TeleportUpdated)));
			InstallMagicPluginTravel(harmony);
			if (Chainloader.PluginInfos.TryGetValue(GreatestPortalGuid, out var portalMod))
			{
				var assembly = portalMod.Instance?.GetType().Assembly;
				var travel = assembly?.GetType("TheGreatestPortal.Travel");
				var info = assembly?.GetType("TheGreatestPortal.PortalInfo");
				var go = travel == null || info == null ? null : AccessTools.DeclaredMethod(travel, "Go", new[] { info, typeof(bool), typeof(long) });
				var nativeTeleport = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.TeleportTo), new[] { typeof(Vector3), typeof(Quaternion), typeof(bool) });
				if (go?.ReturnType == typeof(bool) && PatchProcessor.GetOriginalInstructions(go).Count(i => i.Calls(nativeTeleport)) == 1)
					{
					harmony.Patch(go, prefix: TravelPatch(nameof(PortalPrefix), Priority.First), finalizer: TravelPatch(nameof(ExitTravelScope)));
					Plugin.Log.LogInfo("Registered The Greatest Portal follower travel bridge.");
				}
				else Plugin.Log.LogWarning("The Greatest Portal travel signature changed. Its custom selection route could not be registered.");
			}
		}

		private static void InstallMagicPluginTravel(Harmony harmony)
		{
			if (!Chainloader.PluginInfos.TryGetValue("blacks7ar.MagicPlugin", out var plugin)) return;
			try
			{
				var patch = plugin.Instance?.GetType().Assembly.GetType("MagicPlugin.Patches.PlayerPatch");
				var teleport = patch == null ? null : AccessTools.DeclaredMethod(patch, "TeleportTo_Postfix",
					new[] { typeof(Player), typeof(Vector3).MakeByRefType(), typeof(Quaternion).MakeByRefType() });
				var move = AccessTools.PropertySetter(typeof(Transform), nameof(Transform.position));
				if (teleport?.IsStatic != true || PatchProcessor.GetOriginalInstructions(teleport).Count(i => i.Calls(move)) != 1) return;
				harmony.Patch(teleport, prefix: TravelPatch(nameof(AllowMagicPluginTravel)), transpiler: TravelPatch(nameof(FilterMagicTravel)));
				Plugin.Log.LogInfo("Kratyr manages MagicPlugin follower travel at portals and dungeon entrances.");
			}
			catch (Exception ex) { Plugin.Log.LogWarning("MagicPlugin follower travel compatibility: " + ex.Message); }
		}

		// MagicPlugin can also run outside the synchronous portal scope, including on a remote player's teleport.
		private static IEnumerable<CodeInstruction> FilterMagicTravel(IEnumerable<CodeInstruction> instructions)
		{
			var characters = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.GetAllCharacters));
			var filter = AccessTools.DeclaredMethod(typeof(RecallNetwork), nameof(MagicTravelCandidates));
			foreach (var instruction in instructions)
			{
				yield return instruction;
				if (instruction.Calls(characters)) yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Call, filter);
			}
		}

		private static IEnumerable<Character> MagicTravelCandidates(List<Character> characters)
		{
			foreach (var character in characters)
				if (character && (!Plugin.Active || !HeldForTravel(GameAccess.Data(character)))) yield return character;
		}

		private static bool AllowMagicPluginTravel(Player __0)
			=> !Plugin.Active || !NetworkReady || travelScope == 0 || __0 != Player.m_localPlayer;

		private static HarmonyMethod TravelPatch(string method, int priority = Priority.Normal)
			=> new HarmonyMethod(typeof(RecallNetwork), method) { priority = priority };

		private static void PortalPrefix(out int __state) { __state = travelScope; travelScope = 1; }
		private static void DungeonPrefix(out int __state) { __state = travelScope; travelScope = 2; }
		private static void ExitTravelScope(int __state) => travelScope = __state;

		private static void TeleportStarted(Player __instance, Vector3 __0, bool __result)
		{
			if (!Plugin.Active || __instance != Player.m_localPlayer) return;
			if (!NetworkReady || !__result || !__instance.IsTeleporting())
			{
				if (travelScope != 0) TravelRejected(LocalPeer, $"native teleport result={__result}, teleporting={__instance.IsTeleporting()}, networkReady={NetworkReady}.");
				return;
			}
			CompanionNetwork.RecordSpecializationTeleport(__instance);
			if (travelScope == 0) return;
			pendingTravelNotice = null;
			bool dungeon = travelScope == 2;
			if (Host && !TravelEnabled(dungeon) && !CompanionNetwork.FollowerLoss.Enabled) return;
			travelToken = Math.Max(travelToken + 1L, DateTime.UtcNow.Ticks);
			localTravel = new TravelState { Token = travelToken, Origin = __instance.transform.position, Destination = __0, Dungeon = dungeon };
			var packet = new ZPackage();
			packet.Write(localTravel.Token); packet.Write(dungeon); packet.Write(localTravel.Origin); packet.Write(__0);
			CompanionFading.SyncRevivalPosition(__instance);
			Plugin.Log.LogInfo($"Follower departure {travelToken}: {localTravel.Origin} to {__0}, dungeon={dungeon}.");
			ToHost(TravelBeginRpc, packet);
		}

		private static void TeleportUpdated(Player __instance)
		{
			if (localTravel == null || __instance != Player.m_localPlayer || __instance.IsTeleporting()) return;
			var travel = localTravel;
			localTravel = null;
			var destination = __instance.transform.position;
			if (!Plugin.Active || !NetworkReady || __instance.IsDead() || !MeaningfulTravel(travel.Origin, travel.Destination, destination)) return;
			var packet = new ZPackage();
			packet.Write(travel.Token); packet.Write(destination);
			WriteGround(packet, destination, travel: true, dungeon: travel.Dungeon);
			CompanionFading.SyncRevivalPosition(__instance);
			ToHost(TravelArrivalRpc, packet);
		}

		private static bool MeaningfulTravel(Vector3 origin, Vector3 target, Vector3 destination)
			=> (destination - origin).sqrMagnitude >= 1f && (destination - target).sqrMagnitude <= 16f * 16f;

		private static bool TravelEnabled(bool dungeon)
			=> dungeon ? Plugin.Settings.FollowDungeonEntrances.Value : Plugin.Settings.FollowPortals.Value;

		internal static bool IsTravelling(long actor) => active.TryGetValue(actor, out var recall) && recall.Action == Request.Travel;

		private static void ReceiveTravelBegin(long sender, ZPackage packet)
		{
			if (!Plugin.Active || !Host || !NetworkReady) return;
			try
			{
				var player = PlayerData(sender);
				long actor = GameAccess.PlayerId(player);
				if (actor == 0 || player.GetBool(ZDOVars.s_dead, false) || active.ContainsKey(actor)
					|| sender != LocalPeer && !(ZNet.instance.GetPeer(sender) is ZNetPeer peer && TamedProgression.SupportsPeer(peer)))
				{
					TravelRejected(sender, $"departure refused for actor {actor}, busy={active.ContainsKey(actor)}, player={player?.m_uid}, ready={sender == LocalPeer || (ZNet.instance.GetPeer(sender) is ZNetPeer link && TamedProgression.SupportsPeer(link))}.");
					return;
				}
				long token = packet.ReadLong();
				bool dungeon = packet.ReadBool();
				var origin = packet.ReadVector3();
				var destination = packet.ReadVector3();
				bool canTravel = TravelEnabled(dungeon);
				if (!canTravel && !CompanionNetwork.FollowerLoss.Enabled || !((origin - player.GetPosition()).sqrMagnitude <= 64f)
					|| !MeaningfulTravel(origin, destination, destination))
				{
					TravelRejected(sender, $"departure {token} skipped: actor={actor}, origin={origin}, replicated={player.GetPosition()}, destination={destination}, enabled={canTravel}.");
					return;
				}
				var objects = GameAccess.Objects;
				if (objects == null) return;
				int leadership = sender == LocalPeer ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player);
				var settings = Plugin.Settings;
				float range = Rules.LeadershipRadius(settings.PortalRadius.Value, settings.PortalLeadershipMinimum.Value,
					settings.LeadershipEnabled.Value ? settings.PortalMetresPerLevel.Value : 0f, leadership);
				var travel = new TravelState { Token = token, Dungeon = dungeon, Origin = origin, Destination = destination };
				var recall = new Recall { Action = Request.Travel, Id = ++nextId, Actor = actor, Peer = sender, Player = player.m_uid,
					Travel = travel, Deadline = Time.unscaledTime + 30f };
				var nearby = new List<(ZDO Data, float Distance)>();
				foreach (var data in RosterIndex.Entries(objects))
				{
					bool construct = Construct.Valid(data);
					if ((!construct && !GameAccess.Tamed(data)) || data.GetBool(ZDOVars.s_dead, false) || HeldForTravel(data)) continue;
					var state = construct ? Construct.State(data) : CompanionState.Read(data, readNames: false);
					if (state.Controller != actor) continue;
					if (!RecallRules.CanRecall(state, actor, staff: true) || state.IsSummon && !Plugin.Settings.Summons.Value
						|| !construct && !GameAccess.Eligible(data) || CompanionFading.Blocking(data) || TargetBusy(data.m_uid)) continue;
					var instance = GameAccess.Instance(data.m_uid);
					var tame = instance ? instance.GetComponent<Tameable>() : null;
					if (tame && tame.HaveRider()) continue;
					float distance = (data.GetPosition() - origin).sqrMagnitude;
					float portalRange = range + Specializations.BenefitsFor(data, actor)[HandlingEffect.PortalRange];
					if (distance > portalRange * portalRange || !canTravel || !construct && Loyalty.RefusesFollow(data) && LeadershipAbilities.EnrageRank(data) == 0)
					{
						if (distance > portalRange * portalRange) travel.TooFar++;
						else travel.Eligible++;
						travel.LeftBehind.Add(new Arrival { Id = data.m_uid, Revision = state.Revision });
					}
					else nearby.Add((data, distance));
				}
				travel.Eligible += nearby.Count;
				if (travel.Eligible == 0 && travel.TooFar == 0)
				{
					TravelRejected(sender, $"departure {token}: actor {actor} has no eligible followers for this trip.");
					return;
				}
				nearby.Sort((a, b) => a.Distance.CompareTo(b.Distance));
				for (int i = 0; i < nearby.Count; i++)
				{
					var data = nearby[i].Data;
					if (i < RecallRules.MaxBatch) TravelHealth(data,"departure");
					(i < RecallRules.MaxBatch ? recall.Arrivals : travel.LeftBehind).Add(new Arrival
						{ Id = data.m_uid, Revision = data.GetLong(CompanionState.RevisionKey, 0L) });
				}
				active.Add(actor, recall);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Follower departure: " + ex.Message); }
		}

		private static void ReceiveTravelArrival(long sender, ZPackage packet)
		{
			if (!Plugin.Active || !Host || !NetworkReady) return;
			try
			{
				var player = PlayerData(sender);
				long token = packet.ReadLong();
				if (!active.TryGetValue(GameAccess.PlayerId(player), out var recall) || recall.Peer != sender || recall.Travel == null
					|| recall.Travel.Token != token)
				{
					TravelRejected(sender, $"arrival {token} has no matching departure for actor {GameAccess.PlayerId(player)}.");
					return;
				}
				if (recall.Moving || recall.Travel.Points != null) return;
				var travel = recall.Travel;
				var destination = packet.ReadVector3();
				if (!MeaningfulTravel(travel.Origin, travel.Destination, destination))
				{
					TravelRejected(sender, $"arrival {token} at {destination} differs from expected {travel.Destination}.");
					return;
				}
				travel.Destination = destination;
				travel.Points = ReadGround(packet, destination, dungeon: travel.Dungeon);
				recall.Deadline = Time.unscaledTime + 5f;
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Follower arrival: " + ex.Message); }
		}

		private static bool AdvanceTravel(Recall recall)
		{
			var travel = recall.Travel;
			if (travel.Points == null) return false;
			var player = PlayerData(recall.Peer);
			if (player == null || player.m_uid != recall.Player || player.GetBool(ZDOVars.s_dead, false)) return true;
			Vector3 position = recall.Peer == LocalPeer && Player.m_localPlayer ? Player.m_localPlayer.transform.position : player.GetPosition();
			if (!((position - travel.Destination).sqrMagnitude <= 10f * 10f)) return false;
			travel.Arrived = true;
			int spot = 0;
			foreach (var arrival in recall.Arrivals)
			{
				var data = ZDOMan.instance.GetZDO(arrival.Id);
				if (HeldForTravel(data)) arrival.Done = true;
				else if (data != null && (data.GetPosition() - travel.Destination).sqrMagnitude <= 64f
					&& (data.GetPosition() - travel.Origin).sqrMagnitude > 64f)
				{
					if (CompanionNetwork.TravelingToMark(data)) arrival.Point = data.GetPosition();
					else arrival.Done = arrival.Moved = true;
				}
				else if (TravelEnabled(travel.Dungeon) && spot < travel.Points.Count) arrival.Point = travel.Points[spot++];
				else arrival.Done = true;
			}
			StartMoves(recall);
			return false;
		}

		private static void MarkMissedFollowers(Recall recall)
		{
			var travel = recall.Travel;
			if (!travel.Arrived || !CompanionNetwork.FollowerLoss.Enabled) return;
			var player = PlayerData(recall.Peer);
			if (player == null || player.m_uid != recall.Player || player.GetBool(ZDOVars.s_dead, false)) return;
			int leadership = recall.Peer == LocalPeer ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player);
			string name = GameAccess.PlayerName(recall.Actor, "");
			foreach (var follower in travel.LeftBehind)
				Mark(follower);
			foreach (var follower in recall.Arrivals)
				if (!follower.Moved)
					Mark(follower);

			void Mark(Arrival follower)
			{
				var data = ZDOMan.instance.GetZDO(follower.Id);
				if (HeldForTravel(data)) return;
				float recovery = CompanionNetwork.CommandRangeFor(leadership, data, recall.Actor);
				CompanionNetwork.MarkFollowerLost(follower.Id, follower.Revision, recall.Actor, name, travel.Destination, recovery);
			}
		}

		// Zephyrfit remembers the last handler independently of the native AI target.
		// Only veto its own positive decisions. Leave unmanaged animals and mounted travel alone.
		internal static bool AllowsProviderFollow(ZDO data, long actor)
		{
			if (!Plugin.Active || data == null || data.GetLong(CompanionState.RevisionKey, 0L) == 0L) return true;
			return RecallRules.AllowsPortalFollow(CompanionState.Read(data, readNames: false), actor, HeldForTravel(data));
		}

		private static bool HeldForTravel(ZDO data)
			=> data != null && (LeadershipAbilities.HoldingForTravel(data) || CompanionNetwork.HasStationOrder(data));

		private static bool ReadyForTravelMove(Recall recall, Arrival arrival, ZDO data)
		{
			if (CompanionNetwork.HasPendingCommand(arrival.Id))
			{
				arrival.Peer = data.GetOwner();
				arrival.NextRetry = Time.unscaledTime + 0.5f;
				return false;
			}
			bool construct = Construct.Valid(data);
			var state = construct ? Construct.State(data) : CompanionState.Read(data, readNames: false);
			if ((!construct && !GameAccess.Eligible(data)) || data.GetBool(ZDOVars.s_dead, false) || CompanionFading.Blocking(data)
				|| HeldForTravel(data) || !RecallRules.CanRecall(state, recall.Actor, staff: true))
			{
				arrival.Done = true;
				return false;
			}
			arrival.Revision = state.Revision;
			return true;
		}

		private static void LogTravelResult(Recall recall, int moved)
		{
			var travel = recall.Travel;
			string route = travel.Dungeon ? "Dungeon" : "Portal";
			if (!travel.Arrived)
			{
				Plugin.Log.LogInfo($"{route} follower transfer {travel.Token} ended before the host verified the player's arrival.");
				return;
			}
			if(Chronicle.Enabled && !travel.Dungeon && moved>0)
			{
				Chronicle.HostActivity(recall.Actor,"deed.first_portal");
				foreach(var arrival in recall.Arrivals) if(arrival.Moved)
					Chronicle.Credit(recall.Actor,ZDOMan.instance.GetZDO(arrival.Id),ChronicleFact.PortalForms);
			}
			foreach (var arrival in recall.Arrivals)
			{
				if (!arrival.Moved) continue;
				TravelHealth(ZDOMan.instance.GetZDO(arrival.Id),"arrival");
				healthChecks.Add((arrival.Id,Time.unscaledTime+5f));
			}
			int missed = travel.Eligible - moved;
			Plugin.Log.LogInfo($"{route} follower transfer {travel.Token}: moved {moved}, too far {travel.TooFar}, could not move {missed}, "
				+ $"landing spots {travel.Points.Count}.");
			if (moved > 0) Plugin.Log.LogDebug($"{route} follower transfer {travel.Token} for {GameAccess.PlayerName(recall.Actor, "player")}: "
				+ string.Join(", ", recall.Arrivals.Where(arrival => arrival.Moved).Select(arrival => arrival.Id)));
		}

		private static readonly List<(ZDOID Id,float Due)> healthChecks=new();
		private static void TravelHealth(ZDO data,string stage)
		{
			if (data==null) return;
			Plugin.Log.LogInfo($"Follower health {stage} {data.m_uid} HP {data.GetFloat(ZDOVars.s_health,-1):0.##}/{data.GetFloat(ZDOVars.s_maxHealth,-1):0.##} at {data.GetPosition()}");
		}
		private static void CheckTravelHealth()
		{
			for(int i=healthChecks.Count-1;i>=0;i--)
			{
				var check=healthChecks[i];
				if(Time.unscaledTime<check.Due) continue;
				healthChecks.RemoveAt(i);
				TravelHealth(ZDOMan.instance.GetZDO(check.Id),"after load");
			}
		}

		private static void SendTravelResult(Recall recall, int moved)
		{
			var packet = new ZPackage();
			packet.Write(recall.Travel.Token);
			packet.Write(recall.Travel.Destination);
			packet.Write(recall.Travel.TooFar);
			packet.Write(recall.Travel.Eligible - moved);
			packet.Write(moved);
			foreach (var arrival in recall.Arrivals)
			{
				if (!arrival.Moved) continue;
				packet.Write(arrival.Id);
				if (recall.Peer != LocalPeer) ZDOMan.instance.ForceSendZDO(recall.Peer, arrival.Id);
			}
			rpc.InvokeRoutedRPC(recall.Peer, TravelResultRpc, packet);
		}

		private static void ReceiveTravelResult(long sender, ZPackage packet)
		{
			if (!FromHost(sender) || !Plugin.Settings.PortalNotices.Value || packet == null || packet.Size() < 32
				|| packet.ReadLong() != travelToken) return;
			var notice = new TravelNotice { Destination = packet.ReadVector3(), TooFar = packet.ReadInt(), Missed = packet.ReadInt(),
				Deadline = Time.unscaledTime + 8f };
			int count = packet.ReadInt();
			if (count < 0 || count > RecallRules.MaxBatch || packet.Size() - packet.GetPos() != count * 12) return;
			for (int i = 0; i < count; i++) notice.Remaining.Add(packet.ReadZDOID());
			pendingTravelNotice = notice;
		}

		private static void CheckTravelNotice()
		{
			var notice = pendingTravelNotice;
			if (notice == null || Time.unscaledTime < notice.NextCheck) return;
			var player = Player.m_localPlayer;
			if (!player || player.IsDead() || player.IsTeleporting() || (player.transform.position - notice.Destination).sqrMagnitude > 40f * 40f)
			{ pendingTravelNotice = null; return; }
			notice.NextCheck = Time.unscaledTime + 0.25f;
			for (int i = notice.Remaining.Count - 1; i >= 0; i--)
			{
				var instance = GameAccess.Instance(notice.Remaining[i]);
				if (!instance || !instance.activeInHierarchy || (instance.transform.position - notice.Destination).sqrMagnitude > 24f * 24f) continue;
				notice.Visible++;
				notice.Remaining.RemoveAt(i);
			}
			if (notice.Remaining.Count != 0 && Time.unscaledTime < notice.Deadline) return;
			pendingTravelNotice = null;
			if (notice.Remaining.Count > 0)
				Plugin.Log.LogWarning($"Follower travel {travelToken}: {notice.Remaining.Count} moved but were not visible at the destination "
					+ $"({string.Join(", ", notice.Remaining)}).");
			if (MessageHud.instance == null) return;
			string message = $"<color=#95d979>{notice.Visible} followers arrived</color>";
			if (notice.TooFar > 0) message += $"  <color=#ff827b>{notice.TooFar} too far away</color>";
			if (notice.Missed > 0) message += $"  <color=#ffca78>{notice.Missed} could not arrive</color>";
			if (notice.Remaining.Count > 0) message += $"  <color=#ffca78>{notice.Remaining.Count} not visible at the destination</color>";
			MessageHud.instance.ShowMessage(MessageHud.MessageType.TopLeft, message);
		}
	}
}
