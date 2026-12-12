namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		private const string OilKey = "KC_Construct.OiledUntil";
		private const long OilDuration = 300L;

		internal static long OilRemaining(ZDO data) => CompanionDeadlines.CooldownRemaining(data, OilKey.GetStableHashCode(), Loyalty.Now, (long)System.Math.Ceiling(OilDuration * 1.5d * 1.1d * 1.9d));

		internal static long OilSeconds(long actor, bool wardenMaintenance)
		{
			float support = wardenMaintenance ? Warden.Support(actor) : 1f;
			return UnityEngine.Mathf.RoundToInt(OilDuration * support * ((1f + .25f * Beastmaster.Strength(actor, Subclass.Mechanist))));
		}

		private bool CheckCondition(Player player)
		{
			if (!CanInspect(player)) return false;
			float condition = LowestCondition(Data);
			string description = condition <= 0f ? "has a broken component."
				: condition < 10f ? "rattles badly. A component is in critical condition."
				: condition < 30f ? "clanks as it moves. Its parts are badly worn."
				: condition < 50f ? "feels stiff and could use maintenance."
				: condition < 90f ? "is working well, with a little wear."
				: "feels sturdy and runs smoothly.";
			Deployment.Tell(player, $"{GetHoverName()} {description}");
			return true;
		}

		private bool RequestOil(Player player)
		{
			if (!CanOrder(player)) { Deployment.Tell(player, "Only the current handler can oil this golem."); return false; }
			var data = Data;
			long left = OilRemaining(data);
			if (left > 0) { Deployment.Tell(player, $"Still oiled for {left / 60}:{left % 60:D2}."); return false; }
			if (pendingService.ContainsKey(data.m_uid)) { Deployment.Tell(player, "Waiting for golem service control."); return false; }
			var pack = player.GetInventory();
			var resin = FindMaterial(pack, "Resin");
			if (resin == null) { Deployment.Tell(player, "Carry one resin to oil the golem."); return false; }
			if (!data.IsOwner()) return QueueService(player, "Resin", oil: true);
			long now = Loyalty.Now;
			if (now <= 0L || !pack.RemoveItem(resin, 1)) return false;
			data.Set(OilKey, now + OilSeconds(player.GetPlayerID(), false));
			CompanionBond.Gain(data, State(data), player.GetPlayerID(), 0.5f, now);
			UpdatePartPerformance(Integrity(data));
			if (!CompanionNetwork.IsHost) ZDOMan.instance.ForceSendZDO(data.m_uid);
			Deployment.Tell(player, $"{GetHoverName()} is freshly oiled and moves more smoothly.");
			return true;
		}
	}
}
