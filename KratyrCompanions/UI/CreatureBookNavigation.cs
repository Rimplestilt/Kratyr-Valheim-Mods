namespace Kratyr.Companions
{
	internal static class MenuCycle
	{
		internal static CreatureTab Book(CreatureTab[] order, CreatureTab current, int step, bool temperament)
		{
			if (current==CreatureTab.Modifications) current=CreatureTab.Repair;
			int hidden = temperament ? -1 : System.Array.IndexOf(order, CreatureTab.Temperament);
			int mask = hidden < 0 ? -1 : ~(1 << hidden);
			return order[Next(System.Array.IndexOf(order, current), step, order.Length, mask)];
		}

		internal static int Next(int current, int step, int count, int visible = -1)
		{
			int index = current;
			for (int i = 0; i < count; i++)
			{
				index = (index + step + count) % count;
				if ((visible & (1 << index)) != 0) return index;
			}
			return current;
		}
	}

	internal enum CreatureTab { Overview, Details, Ability, Attributes, Traits, History, Repair, Modifications, Temperament, Mount = 9 }
	internal struct CreatureBookNavigation
	{
		private CreatureTab requested;
		internal void ResetService()
		{
			if (requested==CreatureTab.Modifications) requested=CreatureTab.Repair;
		}

		internal void Choose(CreatureTab page)
		{
			requested = page;
		}
		internal CreatureTab Page(bool construct, bool temperamentAvailable)
		{
			if (requested is not (CreatureTab.Repair or CreatureTab.Modifications or CreatureTab.Temperament)) return requested;
			if (construct) return requested==CreatureTab.Modifications ? CreatureTab.Modifications : CreatureTab.Repair;
			return temperamentAvailable ? CreatureTab.Temperament : CreatureTab.Overview;
		}
	}
}
