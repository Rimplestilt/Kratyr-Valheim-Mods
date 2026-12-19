using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		internal readonly struct FollowerEffects
		{
			private const int LegacyBytes = 2 + 5 * sizeof(long);
			private const int ClimbBytes = LegacyBytes + sizeof(long);
			internal const int Bytes = ClimbBytes + 2 * sizeof(byte);
			internal readonly CareStatus Care;
			internal readonly TacticalOrder Task;
			internal readonly RetreatReason Retreat;
			internal readonly int Activity;
			internal const string ActivityKey = "KC.Follower.Activity";
			internal readonly long TaskEnds, Trailblaze, Ward, Enrage, Guardian, IronClimb;
			internal readonly bool Holding;
			private FollowerEffects(TacticalOrder task, long taskEnds, long trailblaze, long ward, long enrage, long guardian, bool holding, long ironClimb, RetreatReason retreat, CareStatus care)
			{ Task = task; TaskEnds = taskEnds; Trailblaze = trailblaze; Ward = ward; Enrage = enrage; Guardian = guardian; Holding = holding; IronClimb = ironClimb; Retreat = (RetreatReason)((int)retreat & 3); Activity = (int)retreat >> 2; Care = care; }
			internal static bool HasLegacyFooter(int bytes, int count) => bytes == (2 + LegacyBytes) * count;
			internal static bool HasClimbFooter(int bytes, int count) => bytes == (2 + ClimbBytes) * count;
			internal static FollowerEffects For(ZDO data)
			{
				if (data == null || CompanionFading.Blocking(data)) return default;
				long now = Loyalty.Now;
				long ends = TacticEnd(data);
				return new FollowerEffects(ends > now ? (TacticalOrder)data.GetInt(TacticKey, 0) : default, ends,
					TrailEnd(data), SummonActions.WardEnds(data), LeadershipAbilities.EnrageEnds(data), LeadershipAbilities.GuardianEnds(data),
					LeadershipAbilities.Holding(data), BeastUtilities.ClimbEnd(data), (RetreatReason)((int)FollowerRetreat.Current(data, now) | data.GetInt(ActivityKey) << 2), CompanionContext.Care(data, now));
			}
			internal bool Matches(FollowerEffects other) => Task == other.Task && Retreat == other.Retreat && Activity == other.Activity && Holding == other.Holding && Care == other.Care
				&& TaskEnds == other.TaskEnds && Trailblaze == other.Trailblaze && Ward == other.Ward && Enrage == other.Enrage
				&& Guardian == other.Guardian && IronClimb == other.IronClimb;
			internal void Write(ZPackage packet)
			{
				packet.Write((byte)Task); packet.Write(TaskEnds); packet.Write(Trailblaze); packet.Write(Ward);
				packet.Write(Enrage); packet.Write(Guardian); packet.Write(Holding);
				packet.Write(IronClimb);
				packet.Write((byte)((int)Retreat | Activity << 2));
				packet.Write((byte)Care);
			}
			internal static FollowerEffects Read(ZPackage packet, bool hasClimb, bool hasRetreat, bool hasCare) => new FollowerEffects((TacticalOrder)packet.ReadByte(), packet.ReadLong(),
				packet.ReadLong(), packet.ReadLong(), packet.ReadLong(), packet.ReadLong(), packet.ReadBool(), hasClimb ? packet.ReadLong() : 0L,
				hasRetreat ? (RetreatReason)packet.ReadByte() : RetreatReason.None, hasCare ? (CareStatus)packet.ReadByte() : 0);
		}

		internal readonly struct FollowerHudEntry
		{
			internal readonly ZDOID Id;
			internal readonly string Name;
			internal readonly Vector3 Position;
			internal readonly float Health, MaxHealth;
			internal readonly CreatureMood Mood;
			internal readonly bool Lost;
			internal readonly CombatMode? Mode;
			internal readonly CompanionKind Kind;
			internal readonly FollowerEffects Effects;
			internal readonly FollowerSummary Summary;

			internal FollowerHudEntry(ZDOID id, string name, Vector3 position, float health, float maxHealth, CreatureMood mood, bool lost,
				CombatMode? mode, CompanionKind kind = CompanionKind.Beast, FollowerEffects effects = default, FollowerSummary summary = default)
			{
				Id = id; Name = name; Position = position;
				Health = health; MaxHealth = maxHealth; Mood = mood; Lost = lost; Mode = mode; Kind = kind; Effects = effects; Summary = summary;
			}

			internal bool Matches(FollowerHudEntry other) => Name == other.Name && Position.Equals(other.Position)
				&& Health.Equals(other.Health) && MaxHealth.Equals(other.MaxHealth) && Mood == other.Mood && Lost == other.Lost
				&& Mode == other.Mode && Kind == other.Kind && Effects.Matches(other.Effects) && Summary.Matches(other.Summary);

			internal FollowerHudEntry WithSummary(FollowerSummary summary) =>
				new FollowerHudEntry(Id,Name,Position,Health,MaxHealth,Mood,Lost,Mode,Kind,Effects,summary);
			internal FollowerHudEntry WithMode(CombatMode? mode) =>
				new FollowerHudEntry(Id, Name, Position, Health, MaxHealth, Mood, Lost, mode, Kind);
			internal FollowerHudEntry WithKind(CompanionKind kind, FollowerEffects effects) =>
				new FollowerHudEntry(Id, Name, Position, Health, MaxHealth, Mood, Lost, Mode, kind, effects);
		}

		private static IReadOnlyList<FollowerHudEntry> remoteFollowerHud = Array.Empty<FollowerHudEntry>();

		// The host supplies this client's follower list even outside the loaded zone.
		// Used for display only, never to settle a reward or authorize a command.
		internal static bool RemoteFollowerForMarker(ZDOID id)
		{
			for (int i = 0; i < remoteFollowerHud.Count; ++i)
				if (remoteFollowerHud[i].Id == id) return !remoteFollowerHud[i].Lost;
			return false;
		}

		internal static bool FollowerHudAssigned(ZDO data, long actor, string legacyName) =>
			data.GetLong(CompanionState.ControllerKey, 0L) == actor
			|| CompanionMood.ReportsIndependent(data, actor)
			|| legacyName.Length != 0 && data.GetLong(CompanionState.RevisionKey, 0L) == 0
				&& GameAccess.SavedFollow(data) == legacyName && GameAccess.Eligible(data);

		internal static CombatMode? FollowerHudCombatMode(ZDO data) =>
			DecodeFollowerHudCombatMode(data?.GetLong(CompanionState.CombatKey, 0L) ?? -1L);

		private static CombatMode? DecodeFollowerHudCombatMode(long mode) =>
			(ulong)mode <= (ulong)CombatMode.GuardFollowers ? (CombatMode?)mode : null;

		internal static void RefreshFollowerHudSnapshot(Player player, List<FollowerHudEntry> destination)
		{
			destination.Clear();
			if (IsHost)
				CountRoster(player.GetPlayerID(), player.GetPlayerName(), Leadership.Level(player), followers: destination, unloadedHudOnly: true);
			else destination.AddRange(remoteFollowerHud);
		}

		private static FollowerHudEntry DescribeFollowerHud(ZDO data)
		{
			float max = data.GetFloat(ZDOVars.s_maxHealth, -1f);
			return new FollowerHudEntry(data.m_uid, RosterName(data), data.GetPosition(), data.GetFloat(ZDOVars.s_health, max),
				max, CompanionMood.Current(data), data.GetLong(CompanionState.LostKey, 0L) == 1, FollowerHudCombatMode(data), Specializations.Classify(data), FollowerEffects.For(data),FollowerSummary.Read(data));
		}

		private sealed class HudBaseline
		{
			internal int Revision;
			internal Dictionary<ZDOID, FollowerHudEntry> Rows = new();
			internal Dictionary<ZDOID, FollowerHudEntry> Next = new();
			internal readonly List<FollowerHudEntry> Sample = new();
			internal readonly List<FollowerHudEntry> Changes = new();
			internal readonly List<ZDOID> Removed = new();
		}

		private static ConditionalWeakTable<ZNetPeer, HudBaseline> hudBaselines = new();
		internal static bool TryRemoteFollower(ZDOID id, out FollowerHudEntry entry) => receivedHud.TryGetValue(id, out entry);
		private static readonly Dictionary<ZDOID, FollowerHudEntry> receivedHud = new();
		private static int remoteHudRevision;

		private static void ResetHudChanges()
		{
			hudBaselines = new();
			receivedHud.Clear();
			remoteHudRevision = 0;
		}

		// Most polls see the same rows. A different enumeration order falls through to the ID-based delta.
		private static bool SameHudSnapshot(Dictionary<ZDOID,FollowerHudEntry> previous,List<FollowerHudEntry> rows)
		{
			if (previous.Count!=rows.Count) return false;
			int index=0;
			foreach (var pair in previous)
			{
				var row=rows[index++];
				if (row.Id!=pair.Key || !row.Matches(pair.Value)) return false;
			}
			return true;
		}

		private static void WriteHudChanges(ZPackage packet, ZNetPeer peer, int known, List<FollowerHudEntry> rows)
		{
			var cache = hudBaselines.GetOrCreateValue(peer);
			bool full = known == 0 || known != cache.Revision;
			if (!full && SameHudSnapshot(cache.Rows,rows))
			{
				packet.Write(known);
				packet.Write(known);
				return;
			}
			cache.Next.Clear();
			cache.Changes.Clear();
			cache.Removed.Clear();
			foreach (var row in rows)
			{
				cache.Next[row.Id] = row;
				if (full || !cache.Rows.TryGetValue(row.Id, out var old) || !row.Matches(old)) cache.Changes.Add(row);
			}
			if (!full)
				foreach (var id in cache.Rows.Keys)
					if (!cache.Next.ContainsKey(id)) cache.Removed.Add(id);
			packet.Write(full ? 0 : known);
			if (full || cache.Removed.Count != 0 || cache.Changes.Count != 0)
				cache.Revision = cache.Revision == int.MaxValue ? 1 : cache.Revision + 1;
			packet.Write(cache.Revision);
			if (!full && known == cache.Revision) return;
			packet.Write(cache.Removed.Count);
			foreach (var id in cache.Removed) packet.Write(id);
			WriteFollowerHud(packet, cache.Changes);
			foreach (var row in cache.Changes) row.Summary.Write(packet);
			(cache.Rows, cache.Next) = (cache.Next, cache.Rows);
		}

		private static void ReadHudChanges(ZPackage packet)
		{
			int baseline = packet.ReadInt(), revision = packet.ReadInt();
			if (baseline != 0 && baseline != remoteHudRevision) { remoteHudRevision = 0; return; }
			if (revision <= 0) throw new FormatException("Invalid HUD revision.");
			if (baseline == revision) return;
			// An incomplete update requests a full snapshot on the next heartbeat.
			remoteHudRevision = 0;
			int count = packet.ReadInt();
			if ((uint)count > MaximumRosterSize) throw new FormatException("Invalid HUD removals.");
			var removals=count==0 ? Array.Empty<ZDOID>() : new ZDOID[count];
			for (int i = 0; i < count; i++) removals[i]=packet.ReadZDOID();
			ReadHudRows(packet, requireCurrentFooter: true);
			if (baseline == 0) receivedHud.Clear();
			foreach (var id in removals) receivedHud.Remove(id);
			foreach (var row in remoteFollowerHud) receivedHud[row.Id] = row;
			remoteFollowerHud = new List<FollowerHudEntry>(receivedHud.Values);
			remoteHudRevision = revision;
		}

		private static void WriteFollowerHud(ZPackage packet, List<FollowerHudEntry> followers)
		{
			packet.Write(followers.Count);
			foreach (var entry in followers)
			{
				packet.Write(entry.Id); packet.Write(entry.Name); packet.Write(entry.Position);
				packet.Write(entry.Health); packet.Write(entry.MaxHealth);
				packet.Write((int)entry.Mood); packet.Write(entry.Lost);
			}
			// Keep the original rows intact for hosts and clients running older builds.
			foreach (var entry in followers)
				packet.Write(entry.Mode.HasValue ? (byte)entry.Mode.Value : byte.MaxValue);
			foreach (var entry in followers) packet.Write((byte)entry.Kind);
			foreach (var entry in followers) entry.Effects.Write(packet);
		}

		private static void ReadFollowerHud(ZPackage packet) => ReadHudRows(packet, requireCurrentFooter: false);

		private static void ReadHudRows(ZPackage packet, bool requireCurrentFooter)
		{
			int count = packet.ReadInt();
			if (count < 0 || count > MaximumRosterSize) throw new FormatException("Invalid HUD row count.");
			var followers = new List<FollowerHudEntry>(count);
			for (int i = 0; i < count; i++)
			{
				var id = packet.ReadZDOID();
				string name = packet.ReadString();
				var position = packet.ReadVector3();
				float health = packet.ReadSingle(), maxHealth = packet.ReadSingle();
				int mood = packet.ReadInt();
				bool lost = packet.ReadBool();
				bool valid = (uint)mood <= (uint)CreatureMood.SocialDistress
					&& TamedStatRules.Finite(position.x) && TamedStatRules.Finite(position.y) && TamedStatRules.Finite(position.z);
				followers.Add(valid ? new FollowerHudEntry(id, name, position, health, maxHealth, (CreatureMood)mood, lost, null) : default);
			}
			// The optional footer contains one mode per original row, including any invalid rows.
			int footer = packet.Size() - packet.GetPos();
			int extra = footer - (2 + FollowerEffects.Bytes + FollowerSummary.Bytes) * count;
			bool hasSummary = extra >= 0 && extra <= sizeof(long) * count && extra % sizeof(long) == 0;
			if (hasSummary) footer -= FollowerSummary.Bytes * count + extra;
			bool legacyEffects = FollowerEffects.HasLegacyFooter(footer, count);
			bool hasCare = footer == (2 + FollowerEffects.Bytes) * count;
			bool hasRetreat = hasCare || footer == (1 + FollowerEffects.Bytes) * count;
			if (requireCurrentFooter && !hasSummary) throw new FormatException("Incomplete HUD effect data.");
			bool hasClimb = hasRetreat || FollowerEffects.HasClimbFooter(footer, count);
			bool hasEffects = hasClimb || legacyEffects;
			if (footer == count || footer == 2 * count || hasEffects)
				for (int i = 0; i < count; i++)
					followers[i] = followers[i].WithMode(DecodeFollowerHudCombatMode(packet.ReadByte()));
			if (footer == 2 * count || hasEffects)
				for (int i = 0; i < count; i++)
				{
					byte kind = packet.ReadByte();
					if (kind < SpecializationRules.KindCount) followers[i] = followers[i].WithKind((CompanionKind)kind, default);
				}
			if (hasEffects)
				for (int i = 0; i < count; i++) followers[i] = followers[i].WithKind(followers[i].Kind, FollowerEffects.Read(packet, hasClimb, hasRetreat, hasCare));
			if (hasSummary) for (int i=0;i<count;i++) followers[i] = followers[i].WithSummary(FollowerSummary.Decode(packet));
			if (hasSummary && packet.GetPos() != packet.Size()) throw new FormatException("Trailing HUD effect data.");
			followers.RemoveAll(entry => entry.Id == ZDOID.None);
			remoteFollowerHud = followers;
		}
	}
}
