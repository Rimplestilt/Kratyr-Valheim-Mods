using System;
using System.Globalization;

namespace Kratyr.Companions
{
	internal static class PlayerAbilityCooldowns
	{
		private static readonly CompanionAbility[] abilities = { CompanionAbility.Guardian, CompanionAbility.Enrage, CompanionAbility.Console, CompanionAbility.FocusFire, CompanionAbility.Regroup, CompanionAbility.SpiritRecall,
			CompanionAbility.SoulLink, CompanionAbility.BindCircle, CompanionAbility.SoulWard, CompanionAbility.Subsume };
		private static ZDO bound;
		private static long boundWorld;
		private static string SaveKey(string key, long world) => key + "." + world.ToString(CultureInfo.InvariantCulture);

		internal static void Record(string key, long end)
		{
			var p = Player.m_localPlayer;
			if (!p || !ZNet.instance || end <= 0) return;
			var data = GameAccess.Data(p);
			if (data?.IsOwner() == true) data.Set(key, end);
			p.m_customData[SaveKey(key, ZNet.instance.GetWorldUID())] = end.ToString(CultureInfo.InvariantCulture);
		}

		internal static void Bind()
		{
			var p = Player.m_localPlayer;
			var data = GameAccess.Data(p);
			if (data?.IsOwner() != true || !ZNet.instance || !CompanionNetwork.IsReady || Loyalty.Now <= 0) return;
			long world = ZNet.instance.GetWorldUID();
			if (ReferenceEquals(data, bound) && world == boundWorld) return;
			bound = data;
			boundWorld = world;
			foreach (var ability in abilities)
			{
				bool leadership = CompanionAbilities.IsLeadership(ability);
				string key = leadership ? LeadershipAbilities.ReadyKey(ability) : SummonActions.CooldownKey(ability);
				string save = SaveKey(key, world);
				long now = leadership ? Loyalty.Now : ZNet.instance.GetTime().Ticks;
				p.m_customData.TryGetValue(save, out var value);
				long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long saved);
				long cap = leadership ? LeadershipAbilities.Cooldown(ability, 1) : SummonActions.CooldownLimit(ability);
				long left = CompanionDeadlines.BoundCooldown(Math.Max(saved, data.GetLong(key)), now, cap);
				if (left <= 0) { p.m_customData.Remove(save); continue; }
				long end = now + left;
				if (end != data.GetLong(key)) data.Set(key, end);
				p.m_customData[save] = end.ToString(CultureInfo.InvariantCulture);
			}
		}
	}
}
