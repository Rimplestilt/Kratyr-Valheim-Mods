namespace Kratyr.Companions
{
	internal static class ConstructCommands
	{
		internal static void Install()
		{
			new Terminal.ConsoleCommand("kratyr_artificer_name", "<name> renames the owned construct you are looking at.", args =>
			{
				var player = Player.m_localPlayer;
				var construct = Target(player);
				if (!construct || !construct.CanOrder(player) || args.Length < 2) return;
				CreatureNames.Rename(construct.Body, string.Join(" ", args.Args, 1, args.Length - 1));
			});
			new Terminal.ConsoleCommand("kratyr_artificer_inspect", "Show the aimed construct's identity and health.", args =>
			{
				var player = Player.m_localPlayer;
				var construct = Target(player);
				if (!construct || !construct.CanOrder(player)) return;
				var body = construct.Body;
				var data = construct.Data;
				args.Context.AddString($"{construct.GetHoverName()} | Construct | Greydwarf | {construct.Materials.MixText} | {body.GetHealth():0.#}/{body.GetMaxHealth():0.#} HP"
					+ $" | owner {Construct.State(data).Owner} | ZDO {data.m_uid}"
					+ $" | Artificer {player.GetSkillLevel(Specializations.Skill(CompanionKind.Construct)):0.#}");
				string repair = construct.RepairStatus();
				if (repair.Length > 0) args.Context.AddString(Localization.instance.Localize(repair));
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
