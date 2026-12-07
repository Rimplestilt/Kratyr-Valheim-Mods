using System;
using System.Diagnostics;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class PerformanceTrace
	{
		private static double lastFrame;
		private static readonly List<float> frameTimes = new List<float>();
		private static readonly Dictionary<long, (int Count, long Bytes)> replies = new();
		private static double windowStart;
		private static readonly Func<long> allocationCount = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes)
			?.CreateDelegate(typeof(Func<long>)) as Func<long>;
		private static long allocatedAtStart;
		private static long candidates, senses, enumerated;
		internal static bool Sampling { get; private set; }

		internal static void Search(int count) { if (Sampling) candidates += count; }
		internal static void Sense() { if (Sampling) senses++; }
		internal static void Roster(int count) { if (Sampling) enumerated += count; }
		internal static void Reply(long peer, int bytes)
		{
			if (!Sampling) return;
			replies.TryGetValue(peer, out var traffic);
			replies[peer] = (traffic.Count + 1, traffic.Bytes + bytes);
		}

		internal static void Frame()
		{
			if (!Plugin.Settings.LogSlowFrames.Value) { if (Sampling) Reset(); return; }
			Sampling = true;
			double now = Time.realtimeSinceStartupAsDouble;
			double gap = now - lastFrame;
			if (lastFrame > 0d && gap >= 0.5d)
				Plugin.Log.LogInfo($"Frame gap {gap * 1000d:0} ms at {DateTime.Now:HH:mm:ss.fff}.");
			if (lastFrame == 0d)
			{
				windowStart = now;
				allocatedAtStart = allocationCount?.Invoke() ?? 0L;
			}
			else frameTimes.Add((float)(gap * 1000d));
			lastFrame = now;
			if (now - windowStart < 10d || frameTimes.Count == 0) return;
			long allocated = allocationCount?.Invoke() ?? 0L;
			frameTimes.Sort();
			float Percentile(double fraction) => frameTimes[(int)Math.Ceiling(fraction * frameTimes.Count) - 1];
			Plugin.Log.LogInfo($"Frames {frameTimes.Count}, p95 {Percentile(0.95):0.0} ms, p99 {Percentile(0.99):0.0} ms. AI candidates {candidates}, sense checks {senses}, roster candidates {enumerated}.");
			if (allocationCount != null)
				Plugin.Log.LogInfo($"Main thread managed allocations {(allocated - allocatedAtStart) / 1024d:0} KiB in {now - windowStart:0.0}s.");
			allocatedAtStart = allocated;
			foreach (var peer in replies)
				Plugin.Log.LogInfo($"Peer {peer.Key} settings/HUD payloads {peer.Value.Count}, total {peer.Value.Bytes} bytes.");
			frameTimes.Clear();
			replies.Clear();
			candidates = senses = enumerated = 0;
			windowStart = now;
		}

		internal static void Reset()
		{
			Sampling = false;
			lastFrame = windowStart = 0d;
			candidates = senses = enumerated = 0;
			frameTimes.Clear();
			replies.Clear();
		}

		internal static Timing Measure(string task) => Plugin.Settings.LogSlowFrames.Value ? new Timing(task) : default;

		internal readonly struct Timing : IDisposable
		{
			private readonly string task;
			private readonly long start;

			internal Timing(string task) { this.task = task; start = Stopwatch.GetTimestamp(); }

			public void Dispose()
			{
				if (task == null) return;
				double milliseconds = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
				if (milliseconds >= 20d)
					Plugin.Log.LogInfo($"{task} took {milliseconds:0.0} ms at {DateTime.Now:HH:mm:ss.fff}.");
			}
		}
	}
}
