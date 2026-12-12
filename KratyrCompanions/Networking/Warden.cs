using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class Warden
	{
		private const string ShoutRpc = "KC_WardenRally_v1";
		internal static readonly int RallyReady = Beastmaster.Key("WardenRallyReady"), WorkSpeed = Beastmaster.Key("LaborSpeed"),
			NextWork = Beastmaster.Key("NextLaborPulseMs"), RallyPower = Beastmaster.Key("RallyBonuses"),
			RallyStart = Beastmaster.Key("RalliedAt"), MoodCredit = Beastmaster.Key("RallyRecoveryFraction"),
			MoodSample = Beastmaster.Key("RallyRecoverySample");
		private static readonly int Until = Beastmaster.Key("RalliedUntil");
		internal static bool Labor(CompanionAbility ability) => ability is CompanionAbility.WorkDetail or CompanionAbility.Haul or CompanionAbility.Stockpile;
		internal static bool IsWarden(ZDO data) => GameAccess.Tamed(data) && Specializations.Classify(data) == CompanionKind.Enemy;
		internal static long Handler(ZDO data)
		{
			long actor = CompanionNetwork.HandlingActor(data, false);
			return actor != 0 ? actor : data?.GetLong(CompanionState.OwnerKey) ?? 0;
		}
		internal static float Commanded(ZDO data) => IsWarden(data) ? Beastmaster.Strength(Handler(data), Subclass.Commander) : 0f;
		internal static float Industry(long actor) => 1f + .1f * Beastmaster.Strength(actor, Subclass.Industrialist);
		internal static float Support(long actor) => 1f + .1f * Beastmaster.Strength(actor, Subclass.Quartermaster);
		internal static float SupportCooldown(long actor) => 1f - .05f * Beastmaster.Strength(actor, Subclass.Quartermaster);
		internal static long RallyEnd(ZDO data) => data == null || data.GetLong(RallyStart) > Loyalty.Now ? 0L : data.GetLong(Until);
		internal static Vector3 RallyBonuses(ZDO data) => RallyEnd(data) > Loyalty.Now ? data.GetVec3(RallyPower, Vector3.zero) : Vector3.zero;
		private static Vector3 Bonuses(int rank, float commander, bool construct = false) => (1f + .1f * commander) *
			new Vector3(AbilityProgression.RallyResistance(rank, construct), AbilityProgression.RallyRecovery(rank), AbilityProgression.RallyDiscipline(rank));
		internal static string RallyDescription(int rank, ZDO payer, int previous = 0)
		{
			var stat = new RankStat(rank, previous);
			float strength = SubclassProgress.Strength(payer, Subclass.Commander);
			return $"+{stat.Show(r => 100f * Math.Min(1f, Bonuses(r, strength).x), "%")} stagger resistance (+{stat.Show(r => 100f * Math.Min(1f, Bonuses(r, strength, true).x), "%")} for golems) · +{stat.Show(r => 100f * Bonuses(r, strength).y, "%")} negative mood recovery"
				+ $" · {stat.Show(r => -100f * Math.Min(1f, Bonuses(r, strength).z), "%")} refusal · {stat.Show(r => AbilityProgression.RallyRadius(r), " m")}"
				+ $" · {stat.Show(r => AbilityProgression.RallyDuration(r), "s")} duration · {stat.Show(r => AbilityProgression.RallyCooldown(r), "s")} cooldown";
		}
		internal static void Register(ZRoutedRpc rpc) => rpc.Register<ZPackage>(ShoutRpc, Receive);
		private static bool Eligible(ZDO target) => (GameAccess.Tamed(target) || Construct.Valid(target))
			&& !target.GetBool(ZDOVars.s_dead) && !Loyalty.BondBroken(target) && !CompanionFading.Blocking(target);
		// The host snapshots recipients once, so movement after the shout cannot add or remove the buff.
		internal static void Rally(ZDOID id, long actor, int rank)
		{
			var source = ZDOMan.instance.GetZDO(id);
			if (!CompanionNetwork.IsHost || !IsWarden(source) || rank < 1 || GameAccess.Objects is not { } world) return;
			var payer = Specializations.PlayerRecord(actor);
			float commander = SubclassProgress.Strength(payer, Subclass.Commander);
			bool pvp = payer?.GetBool(ZDOVars.s_pvp) == true;
			float radius = AbilityProgression.RallyRadius(rank);
			long now = Loyalty.Now;
			var origin = source.GetPosition();
			foreach (var target in RosterIndex.Entries(world))
			{
				if (target.GetOwner() == 0 || !Eligible(target) || (target.GetPosition() - origin).sqrMagnitude > radius * radius
					|| Character.InInterior(origin) != Character.InInterior(target.GetPosition())) continue;
				long owner = target.GetLong(CompanionState.OwnerKey);
				if (pvp && owner != 0 && owner != actor && Specializations.PlayerRecord(owner)?.GetBool(ZDOVars.s_pvp) == true) continue;
				var packet = new ZPackage();
				packet.Write(target.m_uid); packet.Write(now); packet.Write(rank); packet.Write((byte)Mathf.RoundToInt(commander == 0f ? 0 : 1f + 99f * (commander - 1f)));
				ZRoutedRpc.instance.InvokeRoutedRPC(target.GetOwner(), ShoutRpc, packet);
			}
		}
		private static void Receive(long sender, ZPackage packet)
		{
			if (sender != (CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid) || packet == null || packet.Size() != 25) return;
			var target = ZDOMan.instance.GetZDO(packet.ReadZDOID());
			long started = packet.ReadLong();
			int rank = packet.ReadInt();
			float commander = SubclassRules.Strength(packet.ReadByte());
			long until = started + AbilityProgression.RallyDuration(rank);
			if (rank < 1 || until <= Loyalty.Now || target?.IsOwner() != true || !Eligible(target)) return;
			bool construct = Construct.Valid(target);
			var power = Bonuses(rank, commander, construct);
			if (construct) { power.y = 0f; power.z = 0f; }
			var existing = RallyBonuses(target);
			if (existing.x > power.x || existing.x == power.x && RallyEnd(target) >= until) return;
			target.Set(RallyPower, power);
			target.Set(RallyStart, started);
			target.Set(Until, until);
		}
	}
}
