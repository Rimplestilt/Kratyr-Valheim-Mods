using System;
using System.Diagnostics;
using Kratyr.Companions;

internal static class FollowerLayoutTests
{
	internal static void Run()
	{
		void Check(bool ok) { if(!ok) throw new Exception("Follower HUD layout invariant failed."); }
		foreach(var pair in new[]{(12,6,6,10,2),(15,8,7,10,5),(20,10,10,10,10),(21,10,10,10,10)})
		{
			var b=new FollowerLayout(pair.Item1,HudPreset.Compact,ColumnFlow.Balanced,10,10,false,14,20,true);
			var f=new FollowerLayout(pair.Item1,HudPreset.Compact,ColumnFlow.FillFirst,10,10,false,14,20,true);
			Check(b.First==pair.Item2 && b.Second==pair.Item3 && f.First==pair.Item4 && f.Second==pair.Item5);
		}
		float Width(string s) => System.Globalization.StringInfo.ParseCombiningCharacters(s).Length*8;
		foreach(string label in new[]{"Frostbound Hoarding Brutus","Éclaireur des montagnes gelées","古い森のオオカミ","Boar 🐗 e\u0301","1000000000/9999999999"})
			foreach(int width in new[]{5,8,24,48,96,240}) Check(Width(FollowerLayout.FitText(label,width,Width))<=width);
		foreach(bool fromStart in new[]{false,true})
		foreach(float travel in new[]{0f,1f,180f,1600f,3440f})
		foreach(float drag in new[]{-10000f,0f,31f,790f,4000f})
		{
			float viewport=travel+330;
			int saved=FollowerLayout.Offset(drag,travel,viewport,fromStart,-1);
			float actual=FollowerLayout.Position(travel,viewport,saved,fromStart,12);
			Check(actual>=0 && actual<=travel);
			Check(Math.Abs(actual-Math.Max(0,Math.Min(travel,drag)))<=Math.Max(.001,viewport/10000));
		}
		for(int j=0;j<10;j++) Check(FollowerLayout.SlotRow(j,10,false)==9-j && FollowerLayout.SlotRow(j,10,true)==j);
		var five=new FollowerLayout(5,HudPreset.Compact,ColumnFlow.FillFirst,10,10,true,10,20,true);
		Check(five.First==5 && five.Second==0);
		var capped=new FollowerLayout(21,HudPreset.Compact,ColumnFlow.Balanced,10,10,false,10,5,true);
		Check(!capped.TwoColumns && capped.Overflow==16);
		foreach(float viewport in new[]{1080f,1920f,3440f})
		foreach(float zoom in new[]{.17f,.33f,.65f})
		foreach(bool fromStart in new[]{false,true})
		foreach(float fraction in new[]{-.2f,0f,.37f,.94f,1.5f})
		{
			float travel=viewport-425;
			int real=FollowerLayout.Offset(fraction*viewport,travel,viewport,fromStart,-1);
			int mini=FollowerLayout.Offset(fraction*viewport*zoom,travel*zoom,viewport*zoom,fromStart,-1);
			Check(Math.Abs(mini-real)<=1);
			float actual=FollowerLayout.Position(travel,viewport,mini,fromStart,0);
			Check(actual>=0 && actual<=travel);
		}
		int cases=0;
		foreach(var size in new[]{(1920,1080),(2560,1440),(3440,1440)})
		foreach(int percent in new[]{75,100,150})
		foreach(HudPreset preset in Enum.GetValues(typeof(HudPreset)))
		foreach(ColumnFlow flow in Enum.GetValues(typeof(ColumnFlow)))
		foreach(int n in new[]{0,1,5,10,12,15,20,21,50})
		foreach(bool forced in new[]{false,true})
		{
			double s=Math.Max(.8,Math.Min(1.5,size.Item2/1080d))*percent/100;
			int lines=FollowerLayout.Lines(preset);
			Check(lines==(preset==HudPreset.Detailed ? 3 : 2));
			double gap=3*s,h=(17*lines+12)*s,avail=size.Item2*.65,w=(330+42)*s;
			bool splits=2*w+gap<=size.Item1-24*s;
			int fit=(int)((avail+gap)/(h+gap));
			var layout=new FollowerLayout(n,preset,flow,10,10,forced,fit,20,splits);
			if(layout.Overflow>0) {fit=(int)((avail-17*s)/(h+gap));layout=new FollowerLayout(n,preset,flow,10,10,forced,fit,20,splits);}
			Check(layout.First+layout.Second+layout.Overflow==n && layout.First<=fit && layout.Second<=fit);
			Check(layout.Second==0 || preset==HudPreset.Compact && splits);
			Check(layout.Overflow==0 || layout.First+layout.Second<=20);
			cases++;
		}
		var watch=Stopwatch.StartNew();int total=0;
		for(int i=0;i<100000;i++)total+=new FollowerLayout(i%22,HudPreset.Compact,ColumnFlow.Balanced,10,10,false,12,20,true).Overflow;
		Check(total>0);
		Console.WriteLine($"PASS {cases} follower layout cases, 2/3/2 lines, Compact flow and overflow. 100,000 layout calculations {watch.Elapsed.TotalMilliseconds:F2} ms.");
	}
}
