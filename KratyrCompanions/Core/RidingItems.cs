#if KRATYR_TAMING
namespace Kratyr.Taming
#else
namespace Kratyr.Companions
#endif
{
	// Saved item IDs are permanent. Trail and Masterwork are load-only aliases.
	internal static class RidingItems
	{
		internal const string BasicBag="Kratyr_Saddlebags", WayBag="Kratyr_WayfarerSaddlebags", MistBag="Kratyr_MistboundSaddlebags";
		internal static int Rows(string id)=>id switch { BasicBag=>2, WayBag=>3, MistBag=>5, _=>0 };
		internal static bool Bags(string id)=>Rows(id)>0;
		internal static bool Vertical(string id)=>id is "Kratyr_BackCarrier" or "Kratyr_WayfarerBackCarrier" or "Kratyr_MistboundBackCarrier"
			or "Kratyr_TrailBackCarrier" or "Kratyr_MasterworkBackCarrier";
		internal static bool Horizontal(string id)=>id is "Kratyr_MakeshiftSaddle" or "Kratyr_RidingSaddle" or "Kratyr_MistboundSaddle"
			or "Kratyr_TrailSaddle" or "Kratyr_MasterworkSaddle";
	}
}
