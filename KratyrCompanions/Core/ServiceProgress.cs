using System;

namespace Kratyr.Companions
{
	// One persistent high-water mark per character and logical companion.
	internal class ServiceProgress
	{
		internal int Borrowed, Flags;
		internal float Peak, Growth;
		internal const int Qualified=1, LenderBond=2, Returned=4, LongBond=8, LongLent=16, Transferred=32;
		internal bool Once(int flag)
		{
			if((Flags&flag)!=0) return false;
			Flags|=flag;
			return true;
		}
		internal bool Observe(float previous,float current,bool loan)
		{
			if(!(previous>=0 && previous<=100 && current>=0 && current<=100)) return false;
			Peak=Math.Max(Peak,previous);
			if(current<=Peak) return false;
			if(loan) Growth+=current-Peak;
			Peak=current;
			return loan && current>=100 && Growth>=10 && Borrowed>=3600 && Once(Qualified);
		}
	}
}
