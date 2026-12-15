using System;
using System.Globalization;

namespace Kratyr.Companions
{
	internal enum HudPreset { Simple, Detailed, Compact }
	internal enum ColumnFlow { Balanced, FillFirst }
	internal enum HealthFormat { Exact, Rounded, Percent, Hidden }
	internal enum HudCorner { BottomRight, BottomLeft, TopRight, TopLeft }
	internal enum BookStart { Overview, Temperament, Stats }
	internal readonly struct FollowerLayout
	{
		internal readonly int First, Second, Overflow;
		internal readonly bool TwoColumns;
		internal FollowerLayout(int count, HudPreset preset, ColumnFlow flow, int limit, int threshold, bool alwaysTwo, int fit, int maxVisible, bool canSplit)
		{
			int cap = Math.Max(1,Math.Min(limit,fit));
			TwoColumns = preset == HudPreset.Compact && canSplit && (alwaysTwo || Math.Min(count,maxVisible) > Math.Min(cap,threshold));
			int shown = Math.Min(count,Math.Min(maxVisible,cap*(TwoColumns ? 2 : 1)));
			if (!TwoColumns) First=shown;
			else if (flow==ColumnFlow.Balanced) First=(shown+1)/2;
			else
			{
				int firstTarget=Math.Max(shown-cap,Math.Min(cap,Math.Max(1,threshold)));
				First=Math.Min(firstTarget,shown);
			}
			Second = shown-First;
			Overflow = count-shown;
		}
		internal static int SlotRow(int index,int rows,bool growDown) => growDown ? index : rows-1-index;
		// Store the chosen edge as a fraction of the viewport. A width change keeps that edge fixed until the grid meets a screen boundary.
		internal static float Position(float travel,float viewport,int saved,bool fromStart,float inset)
		{
			travel=Math.Max(0,travel);
			float distance=saved<0 ? Math.Min(travel,inset) : Math.Min(travel,viewport*Math.Min(10000,saved)/10000f);
			return fromStart ? distance : travel-distance;
		}
		internal static int Offset(float coordinate,float travel,float viewport,bool fromStart,int fallback)
		{
			if(travel<=0 || viewport<=0) return fallback;
			float clamped=Math.Max(0,Math.Min(travel,coordinate));
			return (int)Math.Round((fromStart ? clamped : travel-clamped)*10000/viewport);
		}
		internal static string FitText(string value,float width,Func<string,float> measure)
		{
			if(string.IsNullOrEmpty(value) || width<=0) return "";
			if(measure(value)<=width) return value;
			if(measure("…")>width) return "";
			var starts=StringInfo.ParseCombiningCharacters(value);
			int low=0,high=starts.Length-1;
			while(low<high)
			{
				int mid=(low+high+1)/2;
				if(measure(value.Substring(0,starts[mid])+"…")<=width) low=mid;
				else high=mid-1;
			}
			return value.Substring(0,starts[low])+"…";
		}
		internal static int Lines(HudPreset preset) => preset == HudPreset.Detailed ? 3 : 2;
	}
}
