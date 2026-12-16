using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Kratyr.Taming;

internal static class Phase8Checks
{
	private static readonly Func<long> allocated = (Func<long>)typeof(GC)
		.GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes).CreateDelegate(typeof(Func<long>));

	internal static void Run(string be)
	{
		System.Console.WriteLine("Offline .NET {0}; {1}-bit; stopwatch frequency {2} Hz.", Environment.Version, IntPtr.Size*8, Stopwatch.Frequency);
		TestReceipts();
		var dll = Directory.GetFiles(Path.Combine(be,"plugins"),"KratyrCompanions.dll",SearchOption.AllDirectories).SingleOrDefault();
		if (dll == null) { System.Console.WriteLine("KC benchmark skipped: optional assembly absent."); return; }
		var kc = Assembly.LoadFrom(dll);
		var bridge = kc.GetType("Kratyr.Companions.KratyrTamingIntegration");
		var register = bridge?.GetMethod("SetPassiveAnimalType");
		if (register != null)
		{
			register.Invoke(null,new object[]{typeof(PassiveBrain)});
			var type = bridge.GetProperty("PassiveAnimalType",BindingFlags.NonPublic|BindingFlags.Static);
			if ((Type)type?.GetValue(null)!=typeof(PassiveBrain)) throw new Exception("KC passive AI bridge failed.");
			System.Console.WriteLine("KC passive animal registration passed.");
		}
		var state = kc.GetType("Kratyr.Companions.CompanionState",true);
		if (MountAccess.BindControl(state)==null) throw new Exception("Installed KC mount access contract does not match.");
		System.Console.WriteLine("KC assembly {0}. Real KC state and CanControl; replayed snapshots replace Unity world reads.",kc.GetName().Version);
		typeof(Phase8Checks).GetMethod(nameof(Benchmark),BindingFlags.Static|BindingFlags.NonPublic)
			.MakeGenericMethod(state).Invoke(null,null);
	}

	// Identical signature to KC's Read. An offline process has no Unity world or native ZDO initializer.
	private static class Snapshot<T>
	{
		internal static T Current;
		public static T Read(ZDO data,bool names) => Current;
	}

	private static void Benchmark<T>()
	{
		const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
		var state=typeof(T);
		var read=typeof(Snapshot<T>).GetMethod("Read");
		var awaiting=state.GetField("AwaitingSlot",flags);
		var control=state.GetMethod("CanControl",flags,null,new[]{typeof(long)},null);
		var compiled=MountAccess.CompileControl(state,read,control,awaiting);
		bool Previous(ZDO data,long actor)
		{
			var value=read.Invoke(null,new object[]{data,false});
			return !(bool)awaiting.GetValue(value) && (bool)control.Invoke(value,new object[]{actor});
		}
		var animals=new T[200];
		for (int i=0;i<animals.Length;i++)
		{
			object value=Activator.CreateInstance(state,true);
			long owner=i%5==0 ? 0 : 13, borrower=i%7==0 ? 17 : 0, controller=i%3==0 ? 13 : 0;
			bool lost=i%11==0, waiting=i%9==0;
			state.GetField("Owner",flags).SetValue(value,owner);
			state.GetField("Borrower",flags).SetValue(value,borrower);
			state.GetField("Controller",flags).SetValue(value,controller);
			state.GetField("Lost",flags).SetValue(value,lost);
			awaiting.SetValue(value,waiting);
			Snapshot<T>.Current=animals[i]=(T)value;
			foreach (long actor in new long[]{0,13,17,99})
			{
				bool expected=actor!=0 && !lost && !waiting && (borrower!=0 ? actor==borrower : owner==0 || actor==owner) && (controller==0 || controller==actor);
				if (Previous(null,actor)!=expected || compiled(null,actor)!=expected) throw new Exception("Access disagreement.");
			}
		}
		System.Console.WriteLine("800 matching authorization decisions.");
		Func<ZDO,long,bool> previous=Previous;
		System.Console.WriteLine("trial,population,path,checks,us_per_batch,bytes_per_check,allowed");
		foreach (int population in new[]{20,50,100,200})
		{
			Batch(animals,population,previous,64);
			Batch(animals,population,compiled,64);
			for (int trial=1;trial<=3;trial++)
			{
				if ((trial&1)==1) Measure(animals,population,trial,"0.6.0",previous);
				Measure(animals,population,trial,"candidate",compiled);
				if ((trial&1)==0) Measure(animals,population,trial,"0.6.0",previous);
			}
		}
	}

	private static int Batch<T>(T[] animals,int count,Func<ZDO,long,bool> allowed,int loops)
	{
		int sum=0;
		for (int round=0;round<loops;round++)
			for (int i=0;i<count;i++)
			{
				Snapshot<T>.Current=animals[i];
				if (allowed(null,13)) sum++;
			}
		return sum;
	}
	private static void Measure<T>(T[] animals,int count,int trial,string path,Func<ZDO,long,bool> allowed)
	{
		const int loops=256;
		long bytes=allocated(), start=Stopwatch.GetTimestamp();
		int sum=Batch(animals,count,allowed,loops);
		long elapsed=Stopwatch.GetTimestamp()-start, used=allocated()-bytes;
		System.Console.WriteLine(string.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4:F3},{5:F1},{6}",
			trial,count,path,count*loops,elapsed*1e6/Stopwatch.Frequency/loops,(double)used/(count*loops),sum));
	}

	private static void TestReceipts()
	{
		string root=Path.Combine(Path.GetTempPath(),"Kratyr-receipts-"+Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);
		try
		{
			for (int trial=0;trial<32;trial++)
			{
				string token=Guid.NewGuid().ToString("N");
				string path=Path.Combine(root,token+".receipt");
				var source=new ZDOID(71,(uint)trial+1);
				var ids=new[]{new ZDOID(72,1),new ZDOID(72,2),new ZDOID(72,3)};
				using var start=new Barrier(ids.Length);
				var writers=ids.Select(id=>Task.Factory.StartNew(()=>
				{
					start.SignalAndWait();
					try { BirthLedger.Reserve(path,source,id,token); return true; }
					catch (IOException) when (File.Exists(path)) { return false; }
				},CancellationToken.None,TaskCreationOptions.LongRunning,TaskScheduler.Default)).ToArray();
				Task.WaitAll(writers);
				if (writers.Count(w=>w.Result)!=1) throw new Exception("Receipt has multiple or missing winners.");
				var winner=ids[Array.FindIndex(writers,w=>w.Result)];
				if (BirthLedger.Lookup(path,source,token)!=winner ||
					BirthLedger.Reconcile(path,source,token,_=>false) ||
					!BirthLedger.Reconcile(path,source,token,id=>id==winner) ||
					BirthLedger.Reconcile(path,new ZDOID(73,1),token,_=>true))
					throw new Exception("Receipt retry or interrupted-output reconciliation failed.");
			}
			if (Directory.EnumerateFiles(root,"*.tmp").Any()) throw new Exception("Abandoned reservation temp files.");
			System.Console.WriteLine("32 three-writer receipt races passed; one winner, missing output held, replay and competing source checked.");
		}
		finally { Directory.Delete(root,true); }
	}
}
