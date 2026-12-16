using System;
using System.Diagnostics;
using KratyrTweaks.Features;

internal static class ComfortChecks
{
	private static int passed;
	private static void Check(bool result,string name)
	{
		if (!result) throw new InvalidOperationException(name);
		passed++;
	}
	private static void Main()
	{
		var a=new ComfortRoom();
		var b=new ComfortRoom();
		a.Begin(false);
		a.Include(2,"Bed",5);
		Check(a.Total==1 && a.Difference(2,"Bed",6)==0,"outdoors");
		a.Begin(true);
		a.Include(1,"Fire",0);
		Check(a.Total==2 && a.Entries.Count==0,"unlit fire");
		a.Include(2,"Bed",1);
		a.Include(2,"Fine bed",3);
		a.Include(2,"Bed",1);
		Check(a.Total==5 && a.Entries.Count==1 && a.Entries[0].Name=="Fine bed","highest contributor");
		Check(a.Difference(2,"Bed",1)==-2 && a.Difference(2,"Bed",3)==0 && a.Difference(2,"Bed",4)==1,"badge deltas");
		a.Include(0,"Chest",1);
		a.Include(0,"Chest",1);
		a.Include(0,"Statue",2);
		Check(a.Total==8 && a.Difference(0,"Statue",2)==0 && a.Difference(0,"Chair",2)==2,"unique and duplicate");
		b.Begin(true);
		b.Include(2,"Fine bed",3);
		b.Include(0,"Chest",1);
		b.Include(0,"Statue",2);
		Check(a.Same(b),"unchanged room");
		b.Include(1,"Fire",1);
		Check(!a.Same(b),"lit fire");
		Check(!ComfortRoom.NeedQuery(80,80,0,9) && ComfortRoom.NeedQuery(80,80,0,10),"idle timeout");
		Check(ComfortRoom.NeedQuery(80,81,0,1) && ComfortRoom.NeedQuery(80,80,.1f,1) &&
			ComfortRoom.NeedQuery(-1,-1,0,0),"change invalidation");
		int queries=0, paints=0;
		float last=-100;
		for(int sec=0;sec<60;sec++)
		{
			if(ComfortRoom.NeedQuery(100,100,0,sec-last)) { queries++; last=sec; }
			a.Begin(true);
			a.Include(1,"Hearth",2);
			if (!a.Same(b)) { paints++; (a,b)=(b,a); }
		}
		Check(queries==6 && paints==1,"one stationary minute");
		Console.WriteLine($"{passed} comfort checks passed. Stationary simulation {queries} queries, {paints} panel rebuild.");
		var names=new string[128];
		for(int i=0;i<names.Length;i++) names[i]="Piece"+i;
		void Sample()
		{
			a.Begin(true);
			for(int i=0;i<names.Length;i++) a.Include(i%12,names[i],i%4+1);
			if (!a.Same(b)) (a,b)=(b,a);
		}
		for(int i=0;i<5000;i++) Sample();
		var sw=new Stopwatch();
		long alloc=GC.GetAllocatedBytesForCurrentThread();
		sw.Start();
		for(int i=0;i<100000;i++) Sample();
		sw.Stop();
		long bytes=GC.GetAllocatedBytesForCurrentThread()-alloc;
		Console.WriteLine($"128 synthetic pieces, 100000 scoring passes. {bytes} allocated bytes, {sw.Elapsed.TotalMilliseconds/100:F2} us/pass. Excludes Unity, world queries and rendering.");
		Check(bytes==0,"steady scoring allocations");
	}
}
