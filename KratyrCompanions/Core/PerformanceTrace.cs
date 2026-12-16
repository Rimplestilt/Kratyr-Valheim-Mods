using System;
using System.Diagnostics;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class PerformanceTrace
	{
		private static readonly Dictionary<Action, string> stepNames = new();
		private static readonly Dictionary<string, (int Calls, long Total, long Peak)> scopes = new();

		internal static Timing MeasureStep(Action step)
		{
			if (!stepNames.TryGetValue(step, out var name))
				stepNames[step] = name = step.Method.DeclaringType.Name + "." + step.Method.Name;
			return new Timing(name);
		}

		private static void ReportScopes()
		{
			if (scopes.Count == 0) return;
			var line = new System.Text.StringBuilder("Companion timings (inclusive, calls/total ms/peak ms)");
			double scale = 1000d / Stopwatch.Frequency;
			foreach (var pair in scopes)
			{
				var value = pair.Value;
				line.AppendFormat(System.Globalization.CultureInfo.InvariantCulture, " | {0} {1}/{2:F3}/{3:F3}",
					pair.Key, value.Calls, value.Total * scale, value.Peak * scale);
			}
			scopes.Clear();
			Plugin.Log.LogInfo(line.ToString());
		}

		private static double lastFrame;
		private static readonly List<float> frameTimes = new List<float>();
		private static readonly Dictionary<long, (int Count, long Bytes)> replies = new();
		private static double windowStart;
		private static readonly Func<long> allocationCount = typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread", Type.EmptyTypes)
			?.CreateDelegate(typeof(Func<long>)) as Func<long>;
		private static long allocatedAtStart;
		private static readonly int[] collections = new int[3];
		private static long candidates, senses, enumerated;
		private static long previousHudBinds;
		private const int MaxExamplesPerWindow = 4;
		private static int frameGaps, slowScopes;
		internal static long OriginSamples, OriginMoodWrites, DriveHesitations;
		internal static long CareRoofChecks, CareResponses, ExceptionalTrials, ExceptionalGrants;
		internal static long DetailPayloadBytes, EpisodeCpu, EpisodeChecks, EpisodeTransitions;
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
			if (lastFrame > 0d && gap >= 0.5d && ++frameGaps <= MaxExamplesPerWindow)
				Plugin.Log.LogInfo($"Frame gap {gap * 1000d:0} ms at {DateTime.Now:HH:mm:ss.fff}.");
			if (lastFrame == 0d)
			{
				windowStart = now;
				previousHudBinds=FollowerHud.Bindings;
				for (int i=0;i<collections.Length;i++) collections[i]=GC.CollectionCount(i);
				allocatedAtStart = allocationCount?.Invoke() ?? 0L;
			}
			else frameTimes.Add((float)(gap * 1000d));
			lastFrame = now;
			if (now - windowStart < 10d || frameTimes.Count == 0) return;
			long allocated = allocationCount?.Invoke() ?? 0L;
			if (frameGaps>MaxExamplesPerWindow || slowScopes>MaxExamplesPerWindow)
				Plugin.Log.LogInfo($"Slow diagnostics window totals: {frameGaps} frame gaps, {slowScopes} slow scopes (first {MaxExamplesPerWindow} examples of each logged).");
			frameGaps=slowScopes=0;
			ReportScopes();
			frameTimes.Sort();
			long binds=FollowerHud.Bindings;
			Plugin.Log.LogInfo($"Follower presentation row binds {Math.Max(0,binds-previousHudBinds)}, selected-book sample payload {DetailPayloadBytes} bytes this window.");
			previousHudBinds=binds; DetailPayloadBytes=0;
			if (EpisodeCpu != 0)
				Plugin.Log.LogInfo($"Dynamic behavior controller {1000d * EpisodeCpu / Stopwatch.Frequency:F3} ms, {EpisodeChecks} checks, {EpisodeTransitions} state publications.");
			EpisodeCpu = EpisodeChecks = EpisodeTransitions = 0;
			if (CareRoofChecks + CareResponses + ExceptionalTrials != 0)
				Plugin.Log.LogInfo($"Temperament care: {CareRoofChecks} shelter probes, {CareResponses} responses, {ExceptionalTrials} benefit trials, {ExceptionalGrants} grants.");
			CareRoofChecks = CareResponses = ExceptionalTrials = ExceptionalGrants = 0;
			if(HabitatObservation.Probes+HabitatObservation.BiomeMisses+HabitatObservation.BiomeHits>0)
				Plugin.Log.LogInfo($"Temperament surroundings: {HabitatObservation.Probes} bounded neighborhood probes, {HabitatObservation.BiomeHits} cached terrain reads, {HabitatObservation.BiomeMisses} terrain samples, {HabitatObservation.Skipped} probes skipped by frame budget.");
			HabitatObservation.Probes=HabitatObservation.BiomeHits=HabitatObservation.BiomeMisses=HabitatObservation.Skipped=0;
			if(OriginSamples+OriginMoodWrites+DriveHesitations>0) Plugin.Log.LogInfo($"Origin temperament: {OriginSamples} affinity samples, {OriginMoodWrites} mood writes, {DriveHesitations} drive hesitations.");
			OriginSamples=OriginMoodWrites=DriveHesitations=0;
			float Percentile(double fraction) => frameTimes[(int)Math.Ceiling(fraction * frameTimes.Count) - 1];
			Plugin.Log.LogInfo($"Frames {frameTimes.Count}, p50 {Percentile(0.50):0.0} ms, p95 {Percentile(0.95):0.0} ms, p99 {Percentile(0.99):0.0} ms. AI candidates {candidates}, sense checks {senses}, roster candidates {enumerated}.");
			if (allocationCount != null)
				Plugin.Log.LogInfo($"Main thread managed allocations {(allocated - allocatedAtStart) / 1024d:0} KiB in {now - windowStart:0.0}s.");
			Plugin.Log.LogInfo($"GC collections in window (gen 0/1/2): {GC.CollectionCount(0)-collections[0]}/{GC.CollectionCount(1)-collections[1]}/{GC.CollectionCount(2)-collections[2]}.");
			for (int i=0;i<collections.Length;i++) collections[i]=GC.CollectionCount(i);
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
			scopes.Clear();
			stepNames.Clear();
			frameGaps=slowScopes=0;
			OriginSamples=OriginMoodWrites=DriveHesitations=0;
			HabitatObservation.Probes=HabitatObservation.BiomeHits=HabitatObservation.BiomeMisses=HabitatObservation.Skipped=0;
			CareRoofChecks = CareResponses = ExceptionalTrials = ExceptionalGrants = 0;
			EpisodeCpu = EpisodeChecks = EpisodeTransitions = 0;
			previousHudBinds=FollowerHud.Bindings; DetailPayloadBytes=0;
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
				long ticks = Stopwatch.GetTimestamp() - start;
				scopes.TryGetValue(task, out var stats);
				scopes[task] = (stats.Calls + 1, stats.Total + ticks, Math.Max(stats.Peak, ticks));
				double milliseconds = ticks * 1000d / Stopwatch.Frequency;
				if (milliseconds >= 20d && ++slowScopes <= MaxExamplesPerWindow)
					Plugin.Log.LogInfo($"{task} took {milliseconds:0.0} ms at {DateTime.Now:HH:mm:ss.fff}.");
			}
		}
	}
}
