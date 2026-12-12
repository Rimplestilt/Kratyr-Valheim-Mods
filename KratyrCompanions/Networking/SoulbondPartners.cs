using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	// The tame may cross a zone boundary while its summon is still bonded to it.
	internal static class SoulbondPartners
	{
		private const string Key = "KC.Soulbond.Sources";
		private sealed class Snapshot
		{
			internal byte[] Bytes;
			internal readonly List<(ZDOID Source, long End, Vector2 Power)> Links = new();
		}
		private static readonly ConditionalWeakTable<ZDO, Snapshot> cache = new();

		private static Snapshot Read(ZDO ally)
		{
			var state = cache.GetValue(ally, _ => new Snapshot());
			var bytes = ally.GetByteArray(Key, (byte[])null);
			if (ReferenceEquals(state.Bytes, bytes)) return state;
			state.Bytes = bytes;
			state.Links.Clear();
			const int recordBytes = 12 + sizeof(long) + 2 * sizeof(float);
			if (bytes == null || bytes.Length % recordBytes != 0) return state;
			var packet = new ZPackage(bytes);
			while (packet.GetPos() < packet.Size())
			{
				var source = packet.ReadZDOID(); long end = packet.ReadLong();
				var power = new Vector2(packet.ReadSingle(), packet.ReadSingle());
				if (end > Loyalty.Now && TamedStatRules.Finite(power.x) && TamedStatRules.Finite(power.y))
					state.Links.Add((source, end, power));
			}
			return state;
		}

		internal static void Remember(ZDO ally, ZDO source, long end, Vector2 power)
		{
			if (!ally.IsOwner()) return;
			var state = Read(ally);
			foreach (var link in state.Links)
				if (link.Source == source.m_uid && link.End == end && link.Power == power) return;
			state.Links.RemoveAll(link => link.Source == source.m_uid || link.End <= Loyalty.Now);
			state.Links.Add((source.m_uid, end, power));
			var packet = new ZPackage();
			long latest = 0;
			foreach (var link in state.Links)
			{
				packet.Write(link.Source); packet.Write(link.End); packet.Write(link.Power.x); packet.Write(link.Power.y);
				latest = Math.Max(latest, link.End);
			}
			state.Bytes = packet.GetArray();
			ally.Set(Key, state.Bytes);
			ally.Set(SummonAuras.AllyEnd, latest);
		}

		internal static Vector2 Bonus(ZDO ally)
		{
			long now = Loyalty.Now;
			if (ally == null || ally.GetLong(SummonAuras.AllyEnd) <= now) return Vector2.zero;
			var bonus = Vector2.zero;
			foreach (var link in Read(ally).Links)
			{
				if (link.End <= now) continue;
				var source = ZDOMan.instance.GetZDO(link.Source);
				if (source != null && (!SummonAuras.Active(source, SummonAuras.BondEnd) || source.GetZDOID(SummonAuras.PartnerKey) != ally.m_uid)) continue;
				bonus.x = Mathf.Max(bonus.x, link.Power.x); bonus.y = Mathf.Max(bonus.y, link.Power.y);
			}
			return bonus;
		}
	}
}
