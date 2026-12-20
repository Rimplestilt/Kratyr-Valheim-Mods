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
		Check(UpgradeRules.Reach(5,12)==12 && UpgradeRules.Reach(18,12)==18, "upgrade reach");
		Check(UpgradeRules.Gap(2,25)==.5f && UpgradeRules.Gap(2,0)==0, "compact upgrades");
		Check(UpgradeRules.Reach(5,0)==5 && UpgradeRules.Gap(2,100)==2, "vanilla upgrades");
		foreach (var group in new[] { "SFX", "SFX_LARGE", "GUI" })
		{
			Check(ItemAudioRules.Destination(false, "MasterMixer", group, false) == group, "repair bundled " + group);
			Check(ItemAudioRules.Destination(true, "MasterMixer", group, true) == null, "keep live " + group);
		}
		Check(ItemAudioRules.Destination(false, null, null, true) == "SFX", "unrouted effect");
		Check(ItemAudioRules.Destination(false, null, null, false) == null, "leave unrelated sources alone");
		Check(ItemAudioRules.Destination(false, "MasterMixer", "Music", true) == null, "preserve music");
		Check(ItemAudioRules.Destination(false, "Custom", "SFX", true) == null, "preserve custom mixer");
		Check(ContainerReachRules.Limit(4f, 2f) == 4f, "near chest retains normal range");
		Check(ContainerReachRules.Limit(4f, 5.5f) == 5.75f, "far chest includes surface-to-origin offset");
		Check(ContainerReachRules.Limit(4f, 5.5f) < 6f, "walking away still closes the chest");
		Check(ContainerReachRules.Limit(8f, 5.5f) == 8f, "wider modded range preserved");
		Check(ContainerReachRules.Limit(4f, float.NaN) == 4f, "invalid distance ignored");
		Check(BindingRules.Chord("F + LeftShift")==BindingRules.Chord("LeftShift + f"),"modifier order");
		Check(BindingRules.Chord("F + LeftShift")!=BindingRules.Chord("F"),"distinct shortcuts");
		Check(BindingRules.Chord("Not set")=="" && BindingRules.Normalize("None")=="","ignore unbound keys");
		Check(BindingRules.Normalize("<Mouse>/leftButton")==BindingRules.Chord("Mouse0"),"mouse alias");
		Check(BindingRules.Normalize("<Keyboard>/leftCtrl")==BindingRules.Chord("LeftControl"),"ctrl alias");
		Check(BindingRules.Normalize("<Keyboard>/1")==BindingRules.Chord("Alpha1"),"number alias");
		Check(BindingRules.Normalize("<Keyboard>/numpad1")==BindingRules.Chord("Keypad1"),"keypad alias");
		Check(BindingRules.Matches("Kratyr Companions / ClaimCreature N + LeftShift",new[]{"shift","CLAIM"}),"search");
		Check(BindingRules.Columns(1400,18)==3 && BindingRules.Columns(930,18)==2 && BindingRules.Columns(920,26)==1,"responsive columns");
		Check(BindingRules.Wheel(.01f)==1 && BindingRules.Wheel(-120f)==-1 && BindingRules.Wheel(0)==0,"wheel normalization");
		Check(BindingRules.Controller("<Gamepad>/buttonSouth") && BindingRules.Controller("JoystickButton9")
			&& !BindingRules.Controller("Mouse2"),"device filtering");
		Check(BindingRules.Columns(2300,18,6)==6 && BindingRules.Columns(2300,18,2)==2 &&
			BindingRules.Columns(880,26,6)==1,"preferred columns fit available width");
		var slots=new System.Collections.Generic.List<int>();
		for(int columns=1;columns<=6;columns++)
		{
			slots.Clear();
			for(int i=0;i<101;i++) BindingRules.Append(slots,columns,i,i%7==0);
			int next=0;
			for(int j=0;j<slots.Count;j++)
			{
				if(slots[j]==BindingRules.Blank)continue;
				if(slots[j]<0) Check(j%columns==0 && ~slots[j]==next && slots[j+columns]==next,"section on separate row");
				else Check(slots[j]==next++,"left to right order");
			}
			Check(next==101,"all bindings included");
			slots.Clear();
			for(int i=0;i<101;i++)BindingRules.Append(slots,columns,i,false);
			Check(slots.Count==101 && slots[100]==100,"no gaps in compact mode");
		}
		Check(!BindingRules.SingleToolbar(1737) && BindingRules.SingleToolbar(1738)
			&& BindingRules.SingleToolbar(3064),"toolbar wraps only below the full control width");
		var path=System.IO.Path.Combine(System.IO.Path.GetTempPath(),KeyProfile.FileName(Guid.NewGuid().ToString("N")));
		try
		{
			KeyProfile.Save(path,new(){{"game",""},{"staff","G + LeftAlt"}},false);
			Check(KeyProfile.Load(path)["staff"]=="G + LeftAlt" && KeyProfile.Load(path)["game"]=="","profile roundtrip");
			try {KeyProfile.Save(path,new(),false);throw new Exception("overwrote existing profile");} catch(System.IO.IOException){}
			KeyProfile.Save(path,new(){{"staff","Z"}},true);
			Check(KeyProfile.Load(path)["staff"]=="Z","confirmed overwrite");
			try {KeyProfile.FileName("../bad"); throw new Exception("unsafe name");} catch(System.IO.InvalidDataException){}
			System.IO.File.WriteAllText(path,"invalid");
			try {KeyProfile.Load(path);throw new Exception("corrupt profile");} catch(System.IO.IOException){}
		}
		finally {System.IO.File.Delete(path);}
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
		Console.WriteLine($"{passed} Tweaks checks passed. Stationary simulation {queries} queries, {paints} panel rebuild.");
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
