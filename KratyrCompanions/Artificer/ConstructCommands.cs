namespace Kratyr.Companions
{
	internal static class ConstructCommands
	{
		internal static void Install()
		{
			new Terminal.ConsoleCommand("kratyr_artificer_name", "<name> renames the owned golem you are looking at.", args =>
			{
				var player = Player.m_localPlayer;
				var construct = Target(player);
				if (!construct || !construct.CanOrder(player) || args.Length < 2) return;
				CreatureNames.Rename(construct.Body, string.Join(" ", args.Args, 1, args.Length - 1));
			});
			new Terminal.ConsoleCommand("kratyr_artificer_inspect", "Show the aimed golem's identity and health.", args =>
			{
				var player = Player.m_localPlayer;
				var construct = Target(player);
				if (!construct || construct.Data == null)
				{
					var creature = player ? player.GetHoverCreature() : null;
					args.Context.AddString(creature ? $"Aimed creature {Utils.GetPrefabName(creature.gameObject)} has no networked Kratyr golem here." : "Aim at a nearby golem.");
					return;
				}
				var body = construct.Body;
				var data = construct.Data;
				string shape = Construct.ShapeOf(data)?.Name ?? Utils.GetPrefabName(construct.gameObject);
				string identity = Construct.Valid(data) ? "deployed" : Construct.IsEmptyShell(data) ? "empty shell" : "incomplete or inactive";
				string report=$"{shape} | {identity} | {body.GetHealth():0.#}/{body.GetMaxHealth():0.#} HP | owner {Construct.State(data).Owner} | ZDO {data.m_uid}";
				args.Context.AddString(report);
				Plugin.Log.LogInfo($"Inspected {construct.name} at {construct.transform.position}: {report}");
				if (identity == "empty shell" && CompanionNetwork.IsHost)
					args.Context.AddString($"To remove this shell, keep aiming and enter kratyr_artificer_remove_shell {data.m_uid}");
				if (!construct.CanOrder(player)) return;
				string repair = construct.RepairStatus();
				if (repair.Length > 0) args.Context.AddString(Localization.instance.Localize(repair));
			});
			new Terminal.ConsoleCommand("kratyr_artificer_remove_shell", "<ZDO> removes the aimed empty golem shell on the host.", args =>
			{
				var construct = Target(Player.m_localPlayer);
				var data = construct ? construct.Data : null;
				if (!CompanionNetwork.IsHost || !Construct.IsEmptyShell(data) || args.Length != 2 || args[1] != data.m_uid.ToString())
				{
					args.Context.AddString("Removal requires the host to aim at the same empty shell and supply its inspected ZDO.");
					return;
				}
				data.SetOwner(ZNet.GetUID());
				Plugin.Log.LogInfo($"Host removed empty golem shell {data.m_uid} ({Construct.ShapeOf(data)?.Name}).");
				ZNetScene.instance.Destroy(construct.gameObject);
				args.Context.AddString("Removed the empty golem shell.");
			});
		}

		internal static Construct Target(Player player)
		{
			if (!player) return null;
			var hover = player.GetHoverObject();
			var creature = player.GetHoverCreature();
		return (hover ? hover.GetComponentInParent<Construct>() : null) ?? (creature ? creature.GetComponent<Construct>() : null);
		}
	}
}
