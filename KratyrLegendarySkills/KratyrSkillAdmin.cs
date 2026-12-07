using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.LegendarySkills
{
	// Skill data belongs to the character's client, not the host's player object.
	// Authorized admin -> server authorization -> targeted RPC -> owning client.
	// The recipient accepts mutation RPCs ONLY from its current server peer.
	internal static class KratyrSkillAdmin
	{
		private const int Protocol = 4;
		private const int MaximumResultLength = 15000;
		private const long LocalHostRequester = long.MinValue;
		private const string AdminRequest = "KratyrLS_AdminRequest_v4";
		private const string ClientOperation = "KratyrLS_ClientOperation_v4";
		private const string ClientReport = "KratyrLS_ClientReport_v4";
		private const string AdminResult = "KratyrLS_AdminResult_v4";
		private static ZRoutedRpc _registered;
		private static int _nextTicket;
		private static readonly Dictionary<int, Pending> PendingOperations = new Dictionary<int, Pending>();

		private struct Pending
		{
			public long Target;
			public long Requester;
			public string Action;
			public float SentAt;
		}

		// ZRoutedRpc is not a Unity MonoBehaviour and has no reliable Awake hook.
		// These game lifecycle hooks run after ZNet builds the routed RPC instance.
		[HarmonyPatch(typeof(ZNet), "Awake")]
		private static class ZNetRegisterPatch
		{
			[HarmonyPostfix]
			private static void Postfix() { Register(ZRoutedRpc.instance); }
		}

		[HarmonyPatch(typeof(ZNetScene), "Awake")]
		private static class SceneRegisterPatch
		{
			[HarmonyPostfix]
			private static void Postfix() { Register(ZRoutedRpc.instance); }
		}

		private static void Register(ZRoutedRpc rpc)
		{
			if (rpc == null || ReferenceEquals(_registered, rpc)) return;
			try
			{
				rpc.Register<ZPackage>(AdminRequest, OnAdminRequest);
				rpc.Register<ZPackage>(ClientOperation, OnClientOperation);
				rpc.Register<ZPackage>(ClientReport, OnClientReport);
				rpc.Register<ZPackage>(AdminResult, OnAdminResult);
				_registered = rpc;
				PendingOperations.Clear();
				KratyrLegendarySkills.Instance.AdminLog("Host-authorized skill administration RPC endpoints registered.");
			}
			catch (Exception ex)
			{
				KratyrLegendarySkills.Instance.AdminWarn("Cannot register skill admin RPCs (remote management unavailable): " + ex);
			}
		}

		internal static void ExecuteConsole(Terminal terminal, string action, string target, string skillName, string rawLevel)
		{
			if (!KratyrLegendarySkills.Instance.ActiveForAdmin)
			{
				terminal.AddString("Skill administration disabled: plugin initialization failed.");
				return;
			}
			if (ZNet.instance == null || ZRoutedRpc.instance == null || Player.m_localPlayer == null)
			{
				terminal.AddString("Enter a hosted or joined world before using skill admin commands.");
				return;
			}
			Register(ZRoutedRpc.instance);
			if (!ReferenceEquals(_registered, ZRoutedRpc.instance))
			{
				terminal.AddString("Admin RPC registration failed; see LogOutput.log. No changes made.");
				return;
			}
			if (action != "players" && string.IsNullOrWhiteSpace(target))
			{
				terminal.AddString("Specify a player: kskills " + action + " <player name or peer UID>. Use 'kskills players' to see connected players.");
				return;
			}
			if (action == "set" && (string.IsNullOrWhiteSpace(skillName) || string.IsNullOrWhiteSpace(rawLevel)))
			{
				terminal.AddString("Usage: kskills set <player> <existing skill ID/name> <level>.");
				return;
			}
			if (ZNet.instance.IsServer())
			{
				// Listen-server host is always authorized; no client can spoof this path.
				string message = Dispatch(LocalHostRequester, action, target, skillName, rawLevel);
				terminal.AddString(message);
			}
			else
			{
				ZPackage request = new ZPackage();
				request.Write(Protocol);
				request.Write(action);
				request.Write(target ?? "");
				request.Write(skillName ?? "");
				request.Write(rawLevel ?? "");
				ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
				if (serverPeer == null) { terminal.AddString("Cannot identify the host connection; no request sent."); return; }
				Send(serverPeer.m_uid, AdminRequest, request);
				terminal.AddString("Requested '" + action + "' from host. Only server-approved admins can use these commands. Await response.");
			}
		}

		private static void OnAdminRequest(long sender, ZPackage package)
		{
			if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
			if (!IsAuthorizedOnServer(sender))
			{
				KratyrLegendarySkills.Instance.AdminWarn("Rejected unauthorized remote kskills request from peer " + sender);
				Reply(sender, "Denied: only the host or players authorized in Valheim's server admin list can manage skills.");
				return;
			}
			try
			{
				if (package.ReadInt() != Protocol) { Reply(sender, "Skill admin protocol mismatch. Install the same Kratyr mod version on all clients."); return; }
				string action = package.ReadString();
				string target = package.ReadString();
				string skill = package.ReadString();
				string level = package.ReadString();
				Reply(sender, Dispatch(sender, action, target, skill, level));
			}
			catch (Exception ex)
			{
				KratyrLegendarySkills.Instance.AdminWarn("Malformed skill admin request from " + sender + ": " + ex);
				Reply(sender, "Malformed administration request rejected.");
			}
		}

		private static bool IsAuthorizedOnServer(long sender)
		{
			if (ZNet.instance == null || !ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return false;
			ZNetPeer peer = ZNet.instance.GetPeers().FirstOrDefault(p => p.m_uid == sender);
			if (peer == null) return false;
			try
			{
				// Prefer the game's own administrator check. Never use a client-provided admin flag.
				MethodInfo checkByPeer = AccessTools.Method(typeof(ZNet), "PlayerIsAdmin", new[] { typeof(long) });
				if (checkByPeer != null && checkByPeer.ReturnType == typeof(bool))
					return (bool)checkByPeer.Invoke(ZNet.instance, new object[] { sender });
				MethodInfo checkByHost = AccessTools.Method(typeof(ZNet), "IsAdmin", new[] { typeof(string) });
				if (checkByHost == null || checkByHost.ReturnType != typeof(bool)) return false;
				string hostID = peer.m_rpc?.GetSocket()?.GetHostName();
				return !string.IsNullOrWhiteSpace(hostID) && (bool)checkByHost.Invoke(ZNet.instance, new object[] { hostID });
			}
			catch (Exception ex)
			{
				KratyrLegendarySkills.Instance.AdminWarn("Admin authorization check unavailable (DENIED): " + ex.Message);
				return false;
			}
		}

		private static string Dispatch(long requester, string action, string target, string skill, string value)
		{
			if (action != "players" && !IsCharacterAction(action))
				return "Unknown admin command. Use players, inspect, preview, preview-reset, half, reset or set.";
			if (action == "players")
			{
				var names = new List<string>();
				Player local = Player.m_localPlayer;
				string localName = local == null ? "Host" : SafeName(local);
				names.Add("Host: " + localName + " [me]");
				foreach (ZNetPeer peer in ZNet.instance.GetPeers())
					names.Add((peer.m_playerName ?? "(connecting)") + " [" + peer.m_uid.ToString(CultureInfo.InvariantCulture) + "]");
				return "Connected characters: " + string.Join("; ", names.ToArray());
			}
			if (string.IsNullOrWhiteSpace(target) || target.Length > 128) return "Specify one connected player name or peer UID; use kskills players.";
			if ((action == "reset" || action == "preview" || action == "preview-reset") && !string.IsNullOrWhiteSpace(skill) && skill.Length > 80)
				return "Skill ID/name is too long. Use the exact skill name or numeric ID.";
			if (action == "set")
			{
				if (!KratyrLegendarySkills.AllowHostTestSet.Value) return "kskills set is disabled on the host. Enable 'Allow Host Test Set Command' for testing.";
				if (string.IsNullOrWhiteSpace(skill) || skill.Length > 80 || !float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed)
					|| float.IsNaN(parsed) || float.IsInfinity(parsed)) return "Usage: kskills set <player> <existing skill ID/name> <finite raw level>.";
			}
			// Exact match ONLY. Names are not unique in Valheim; use numeric UID to disambiguate.
			bool localTarget = target.Equals("me", StringComparison.OrdinalIgnoreCase);
			Player host = Player.m_localPlayer;
			if (!localTarget && host != null && target.Equals(SafeName(host), StringComparison.OrdinalIgnoreCase)) localTarget = true;
			var matches = ZNet.instance.GetPeers().Where(peer =>
				peer.m_uid.ToString(CultureInfo.InvariantCulture) == target ||
				string.Equals(peer.m_playerName, target, StringComparison.OrdinalIgnoreCase)).ToList();
			if ((localTarget && matches.Count > 0) || matches.Count > 1) return "Ambiguous player name. Use kskills players and target a numeric peer UID.";
			if (!localTarget && matches.Count == 0) return "Player not connected: " + target + ". Use kskills players. Offline characters cannot be edited.";
			if (localTarget)
			{
				if (host == null || host.GetSkills() == null) return "Host character is not available.";
				string result = ApplyToLocal(action, skill, value);
				KratyrLegendarySkills.Instance.AdminLog("Host kskills " + action + " on " + SafeName(host) + ": " + result);
				return result;
			}
			ZNetPeer recipient = matches[0];
			int ticket = unchecked(++_nextTicket);
			if (ticket == 0) ticket = unchecked(++_nextTicket);
			// Offline/incompatible clients will never acknowledge; expire old tickets.
			float now = Time.realtimeSinceStartup;
			foreach (int stale in PendingOperations.Where(entry => now - entry.Value.SentAt > 30f).Select(entry => entry.Key).ToArray())
				PendingOperations.Remove(stale);
			if (PendingOperations.Count >= 64) return "Too many outstanding skill operations; check if target clients have this mod installed.";
			PendingOperations[ticket] = new Pending { Requester = requester, Target = recipient.m_uid, Action = action, SentAt = now };
			ZPackage request = new ZPackage();
			request.Write(Protocol);
			request.Write(ticket);
			request.Write(action);
			request.Write(skill ?? "");
			request.Write(value ?? "");
			Send(recipient.m_uid, ClientOperation, request);
			KratyrLegendarySkills.Instance.AdminLog("Host authorized kskills " + action + " on " + recipient.m_playerName + " (UID " + recipient.m_uid + ") request=" + ticket);
			return "Sent '" + action + "' to " + recipient.m_playerName + " (" + recipient.m_uid + "), request #" + ticket + ". The target must use the same mod release.";
		}

		private static void OnClientOperation(long sender, ZPackage package)
		{
			if (ZNet.instance == null || ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return;
			// Critical: only trust the host peer, never a message from another client.
			ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
			if (serverPeer == null || sender != serverPeer.m_uid)
			{
				KratyrLegendarySkills.Instance.AdminWarn("Rejected skill modification RPC from NON-SERVER peer " + sender);
				return;
			}
			int ticket = 0;
			string result;
			try
			{
				if (package.ReadInt() != Protocol) return;
				ticket = package.ReadInt();
				string action = package.ReadString();
				string skill = package.ReadString();
				string value = package.ReadString();
				result = IsCharacterAction(action)
					? ApplyToLocal(action, skill, value) : "Rejected unknown operation";
			}
			catch (Exception ex)
			{
				KratyrLegendarySkills.Instance.AdminWarn("Failed host-requested skill operation: " + ex);
				result = "Target error: " + ex.Message;
			}
			ZPackage report = new ZPackage();
			report.Write(Protocol);
			report.Write(ticket);
			report.Write(result.Length > MaximumResultLength ? result.Substring(0, MaximumResultLength) : result);
			Send(sender, ClientReport, report);
		}

		// Resolve ONLY an existing skill on the TARGET character. No partial matches,
		// no guessing, and no creation of missing entries. A numeric ID always wins.
		// Custom skill names come from the same ID/name registry as skill sorting.
		private static bool TryResolveExistingSkill(
			List<KeyValuePair<Skills.SkillType, Skills.Skill>> entries,
			string requested,
			out KeyValuePair<Skills.SkillType, Skills.Skill> resolved,
			out string error)
		{
			resolved = default(KeyValuePair<Skills.SkillType, Skills.Skill>);
			error = "";
			if (string.IsNullOrWhiteSpace(requested))
			{
				error = "Specify an exact skill name or numeric ID.";
				return false;
			}
			string query = requested.Trim();
			if (int.TryParse(query, NumberStyles.Integer, CultureInfo.InvariantCulture, out int requestedID))
			{
				foreach (var record in entries)
				{
					if (record.Value == null || (int)record.Key != requestedID) continue;
					resolved = record;
					return true;
				}
				error = "Skill ID " + requestedID + " is not recorded on the target character. No change made.";
				return false;
			}
			string normalized = NormalizeSkillName(query);
			if (normalized.Length == 0)
			{
				error = "Invalid skill name; no change made.";
				return false;
			}
			var matches = new List<KeyValuePair<Skills.SkillType, Skills.Skill>>();
			foreach (var record in entries)
			{
				if (record.Value == null) continue;
				string enumName = NormalizeSkillName(record.Key.ToString());
				string displayName = NormalizeSkillName(KratyrSkillSorting.GetSkillDisplayName(record.Value));
				if (string.Equals(normalized, enumName, StringComparison.OrdinalIgnoreCase) ||
					string.Equals(normalized, displayName, StringComparison.OrdinalIgnoreCase))
					matches.Add(record);
			}
			if (matches.Count != 1)
			{
				error = matches.Count == 0 ? "Skill not found on target: " + query + ". Use its numeric ID from kskills inspect <player>." :
					"Ambiguous skill name: " + query + ". Use its numeric skill ID from kskills inspect <player>.";
				return false;
			}
			resolved = matches[0];
			return true;
		}

		private static string NormalizeSkillName(string value)
		{
			return new string((value ?? "").Where(char.IsLetterOrDigit).ToArray());
		}

		internal static bool IsCharacterAction(string action)
			=> action == "inspect" || action == "preview" || action == "preview-reset" || action == "half" || action == "reset" || action == "set";

		private static string ApplyToLocal(string action, string skillName, string rawLevel)
		{
			Player player = Player.m_localPlayer;
			if (player == null || player.GetSkills() == null) return "Target character is not loaded; no change made.";
			Skills skills = player.GetSkills();
			var entries = KratyrLegendarySkills.GetSkillEntries(skills);
			if (entries == null) return "Skill records unavailable; no change made.";
			if (action == "preview") return PreviewDeath(player, skills, entries, skillName);
			if (action == "set")
			{
				if (string.IsNullOrEmpty(skillName) || !float.TryParse(rawLevel, NumberStyles.Float, CultureInfo.InvariantCulture, out float requested)
					|| float.IsNaN(requested) || float.IsInfinity(requested)) return "Invalid set value; no change made.";
				if (!TryResolveExistingSkill(entries, skillName, out var found, out string error)) return error;
				float old = found.Value.m_level;
				if (KratyrLegendarySkills.Policy.IsGodRank((int)found.Key, old)) return "This skill is locked at God rank.";
				if (!KratyrLegendarySkills.Instance.TrySetSkillLevel(skills, found.Key, requested, out float actual)) return "Skill could not be set.";
				return "Set " + KratyrSkillSorting.GetSkillDisplayName(found.Value) + " (" + (int)found.Key + ") " + F(old) + " -> " + F(actual) + " for " + SafeName(player);
			}
			if ((action == "reset" || action == "preview-reset") && !string.IsNullOrWhiteSpace(skillName))
			{
				// With a specified skill, reset means exactly ONE recorded skill,
				// regardless of whether its value is negative or positive. This is
				// intentional; the untargeted reset still clears NEGATIVE skills only.
				if (!TryResolveExistingSkill(entries, skillName, out var found, out string error)) return error;
				float old = found.Value.m_level;
				if (float.IsNaN(old) || float.IsInfinity(old)) return "Invalid stored skill level; no change made.";
				string label = KratyrSkillSorting.GetSkillDisplayName(found.Value) + " (ID " + (int)found.Key + ")";
				if (KratyrLegendarySkills.Policy.IsGodRank((int)found.Key, old)) return label + " is locked at God rank.";
				if (action == "preview-reset")
					return "Preview: reset " + label + " on " + SafeName(player) + ": " + F(old) + " -> 0 (NO change made).";
				if (old == 0f) return "Skill " + label + " on " + SafeName(player) + " is already at 0; no change made.";
				if (!KratyrLegendarySkills.Instance.TrySetSkillLevel(skills, found.Key, 0f, out float actual))
					return "Could not reset " + label + ".";
				string targetedResponse = "Reset ONLY " + label + " on " + SafeName(player) + ": " + F(old) + " -> " + F(actual) + ". Other skills unchanged.";
				KratyrLegendarySkills.Instance.AdminLog(targetedResponse);
				return targetedResponse;
			}
			var filtered = entries.Where(entry => entry.Value != null && !float.IsNaN(entry.Value.m_level) && !float.IsInfinity(entry.Value.m_level)
				&& (action == "inspect" || entry.Value.m_level < 0f)).OrderBy(entry => (int)entry.Key).ToList();
			int changed = 0, failed = 0;
			var changedSummary = new List<string>();
			foreach (var entry in filtered)
			{
				float previous = entry.Value.m_level;
				if (action == "half" || action == "reset")
				{
					float requested = action == "reset" ? 0f : previous * .5f;
					if (KratyrLegendarySkills.Instance.TrySetSkillLevel(skills, entry.Key, requested, out float actual))
					{
						changed++;
						changedSummary.Add(entry.Key + "[" + (int)entry.Key + "]:" + F(previous) + "->" + F(actual));
					}
					else failed++;
				}
				else if (changedSummary.Count < 24)
					changedSummary.Add(entry.Key + "[" + (int)entry.Key + "]=" + F(previous) + (action == "preview-reset" ? " -> 0" : ""));
			}
			string response = "kskills " + action + " on " + SafeName(player) + ": " + filtered.Count + " records; changed " + changed + ", failed " + failed + ". " + string.Join(", ", changedSummary.Take(24).ToArray());
			KratyrLegendarySkills.Instance.AdminLog(response);
			return response;
		}

		private static string PreviewDeath(Player player, Skills skills, List<KeyValuePair<Skills.SkillType, Skills.Skill>> entries, string skillName)
		{
			if (!string.IsNullOrWhiteSpace(skillName))
			{
				if (!TryResolveExistingSkill(entries, skillName, out var found, out string error)) return error;
				entries = new List<KeyValuePair<Skills.SkillType, Skills.Skill>> { found };
			}
			if (ZoneSystem.instance && ZoneSystem.instance.GetGlobalKey(GlobalKeys.DeathSkillsReset))
				return "The current world uses a full skill reset on death.";
			bool noDrain = GameSkillPatches.HasNoSkillDrain(player);
			float factor = skills.m_DeathLowerFactor * Game.m_skillReductionRate;
			long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
			var lines = new List<string> { $"Death loss preview for {SafeName(player)}" };
			int length = lines[0].Length;
			foreach (var entry in entries.OrderBy(entry => (int)entry.Key))
			{
				if (entry.Value == null || !SkillProgression.Finite(entry.Value.m_level)) continue;
				int id = (int)entry.Key;
				var loss = GameSkillPatches.EvaluateDeath(player, id, entry.Value, factor, now);
				string line = $"{KratyrSkillSorting.GetSkillDisplayName(entry.Value)} [{id}] · {GameSkillPatches.DescribeDeath(loss, noDrain)}";
				if (length + line.Length + 1 > MaximumResultLength - 200)
				{
					lines.Add("Use kskills preview <player> <skill> to see a specific record.");
					break;
				}
				lines.Add(line);
				length += line.Length + 1;
			}
			if (lines.Count == 1) lines.Add("This character has no recorded skills.");
			return string.Join("\n", lines);
		}

		private static void OnClientReport(long sender, ZPackage package)
		{
			if (ZNet.instance == null || !ZNet.instance.IsServer()) return;
			try
			{
				if (package.ReadInt() != Protocol) return;
				int ticket = package.ReadInt();
				string message = package.ReadString();
				if (!PendingOperations.TryGetValue(ticket, out Pending pending) || pending.Target != sender) return;
				PendingOperations.Remove(ticket);
				Reply(pending.Requester, "Remote " + pending.Action + " completed [#" + ticket + "]: " + message);
			}
			catch (Exception ex) { KratyrLegendarySkills.Instance.AdminWarn("Malformed target result: " + ex); }
		}

		private static void OnAdminResult(long sender, ZPackage package)
		{
			if (ZNet.instance == null || ZNet.instance.IsServer() || ZRoutedRpc.instance == null) return;
			ZNetPeer serverPeer = ZNet.instance.GetServerPeer();
			if (serverPeer == null || sender != serverPeer.m_uid) return;
			try
			{
				if (package.ReadInt() != Protocol) return;
				ShowResult(package.ReadString());
			}
			catch (Exception ex) { KratyrLegendarySkills.Instance.AdminWarn("Malformed admin response: " + ex); }
		}

		private static void Reply(long requester, string message)
		{
			if (requester == LocalHostRequester) { ShowResult(message); return; }
			ZPackage reply = new ZPackage();
			reply.Write(Protocol);
			reply.Write(message.Length > MaximumResultLength ? message.Substring(0, MaximumResultLength) : message);
			Send(requester, AdminResult, reply);
		}

		private static void Send(long target, string method, ZPackage package)
		{
			if (ZRoutedRpc.instance != null) ZRoutedRpc.instance.InvokeRoutedRPC(target, method, package);
		}

		private static void ShowResult(string message)
		{
			KratyrLegendarySkills.Instance.AdminLog(message);
			// Console is a Terminal subclass in Valheim; resolve the singleton via reflection
			// so the administrative RPC has no new compile-time UI dependencies.
			try
			{
				Type consoleType = AccessTools.TypeByName("Console");
				FieldInfo field = consoleType == null ? null : AccessTools.Field(consoleType, "instance");
				object singleton = field == null ? null : field.GetValue(null);
				if (singleton == null && consoleType != null)
				{
					PropertyInfo property = AccessTools.Property(consoleType, "instance");
					if (property != null) singleton = property.GetValue(null, null);
				}
				if (singleton is Terminal console) console.AddString(message);
			}
			catch { /* LogOutput.log is always available as the reliable fallback. */ }
		}

		private static string SafeName(Player player)
		{
			try
			{
				MethodInfo getName = AccessTools.Method(typeof(Player), "GetPlayerName", Type.EmptyTypes);
				if (getName != null) return (getName.Invoke(player, null) as string) ?? "Host";
			}
			catch { }
			return "Host";
		}

		private static string F(float value) { return value.ToString("0.###", CultureInfo.InvariantCulture); }
	}
}
