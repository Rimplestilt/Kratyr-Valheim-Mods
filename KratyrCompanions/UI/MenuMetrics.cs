using System;

namespace Kratyr.Companions
{
	internal static class MenuMetrics
	{
		internal const int Width = 1640, Height = 950, Inset = 16, Row = 56;
		internal const int ListWidth=710, Gutter=16, BookX=Inset+ListWidth+Gutter, BookWidth=Width-BookX-Inset, BookHeight=734;
		internal const int ListTop=284, VisibleRows=6, ListHeight=VisibleRows*Row, SelectionTop=ListTop+ListHeight+12;
		private static readonly int[] heights = {720,900,1080,1200,1440,1600,2160,2880};
		private static readonly int[] percentages = {65,80,100,110,125,140,185,250};

		// Pointer offsets are in the grid's own GUI group, after scrolling and scaling.
		internal static int InventorySlot(float x, float y, float side, float gap, int columns, int count)
		{
			if (x < 0 || y < 0 || side <= 0 || columns <= 0) return -1;
			float pitch = side + gap;
			int column = (int)(x / pitch), row = (int)(y / pitch);
			if (column >= columns || x - column * pitch >= side || y - row * pitch >= side) return -1;
			int slot = row * columns + column;
			return slot < count ? slot : -1;
		}

		internal static double Auto(int height)
		{
			if (height <= heights[0]) return percentages[0];
			for (int i=1;i<heights.Length;i++)
				if (height <= heights[i])
					return percentages[i-1] + (double)(height-heights[i-1]) * (percentages[i]-percentages[i-1]) / (heights[i]-heights[i-1]);
			return percentages[percentages.Length-1];
		}
		internal static int Valid(int preference) => preference >= 50 && preference <= 300 ? preference : 100;
		internal static double Request(int height,bool auto,int preference) => (auto ? Auto(height) : 100) * Valid(preference) / 10000d;
		internal static double Scale(int width,int height,bool auto,int preference,bool protect,double previous)
		{
			if (width <= 24 || height <= 24) return previous;
			// Even with the margin disabled, essential controls must stay reachable.
			int edge = protect ? 24 : 0;
			return Math.Min(Request(height,auto,preference),Math.Min((width-edge)/(double)Width,(height-edge)/(double)Height));
		}
		// Host quotes are tenths of a command point. Keep fractional card boundaries exact.
		internal const int Point=CommandCosts.Point;
		internal static long RailUnits(long budget,long spent,int bodies,bool pending)
			=> pending ? (long)bodies*Point : budget<0 ? spent+Point : Math.Max(budget,spent);
		internal static long RailStep(long units) => Point*Math.Max(1L,(units+799)/800);
		internal static float Meter(long units,long scale) => scale <= 0 ? 0 : (float)Math.Max(0,Math.Min(1,(double)units/scale));
	}
}
