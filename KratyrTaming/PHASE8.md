# Phase 8 performance and release report

**Disposition: local test build.** KT 0.6.1 passed 183 offline checks. Thirty-two concurrent receipt trials and 800 KC access decisions also passed. Active-game frame cost, copied-world integrity and connected-peer behavior are open gates. Keep Zephyrfit Taming and LetMeTameYou in the established pack until those gates pass.

## Candidate evidence

The tested DLL has SHA-256 `ED8F1CD9E06E9EEE200F4AC79A60D06EF90F1DAEF98F30B75D8823DF9F8DCFF1`. The installed DLL matches the Release build. The checkout was at `ae6bb40` with local KT source outside that commit. Game references were Valheim 1.0.32 and the installed Companions plugin was 0.25.4. The live process still reported KT 0.5.0 in catalog mode. The reference machine reported an i9-13900K and RTX 5080. Graphics settings for the historical run are unknown.

The mount authorization adapter previously used reflection twice per check plus a reflected field read. KT now binds a typed delegate once. Every decision still reads fresh KC state and calls its own permission method. Expired cargo recovery and rate-limit entries are pruned on subsequent recovery activity and cleared at world shutdown. The `kt_perf` console command records a one-time local workload sample to the console and log, including peer role, provider mode, loaded/owned animals, tameables, saddled animals, KT riders, pregnancies and sleepers. Sampling requires a loaded world.

### KC authorization benchmark

The 64-bit .NET 11 offline runner uses the installed KC state type and its real `CanControl` method. Prepared snapshots stand in for the Unity ZDO read. Both paths use the same snapshots and short circuit while awaiting a slot. Checks cover owners, borrowers, controllers, lost status, waiting and unrelated actors. The measurement covers adapter dispatch after warmup. It excludes Unity, network, reading world state, and the rest of a rendered frame.

| Snapshots per batch | KT 0.6.0 µs/batch | KT 0.6.1 µs/batch | Allocated bytes/check, old → new |
|---:|---:|---:|---:|
| 20 | 2.693 | 0.241 | 260.0 → 0 |
| 50 | 7.562 | 0.493 | 262.4 → 0 |
| 100 | 8.193 | 0.938 | 262.4 → 0 |
| 200 | 18.978 | 1.645 | 262.8 → 0 |

Each value is the median of three trial means. Each path warms up for 64 batches and each measured trial runs 256 batches. Trial order alternates. Allocations use the calling thread's byte counter. Production checks are demand-driven, so multiplying these rows by a farm's creature count would misstate gameplay cost.

The receipt stress test runs three competing writers against the same absent receipt for each of 32 separate transactions. Exactly one output ID won each race. Reopening the file confirmed the same output, a missing output held the transaction, a different source was rejected, and no temporary receipt remained. This exercises the file commit boundary shared by offspring and saddlebags. Actual inventory moves, scene ownership changes and process or machine crashes still need separate tests.

## Historical ValPerfMonitor evidence

The available pack capture is `BepInEx/ValPerfMonitor/2026-12-14_15-44-13`, suite 1546. ValPerfMonitor 1.6.1 recorded a solo host, KC 0.23.36, Zephyrfit Taming 0.1.71, LetMeTameYou 0.1.1 and catalog-only KT 0.1.0. Each mode measured about 60 seconds. The table uses the profiler's whole-capture percentiles and corrected FPS. Population is the sampled character range. The monitor's 1% low in Baseline was 16.45 FPS.

| Mode | Counted / excluded frames | Characters | FPS | p50 / p95 / p99 ms | Max ms |
|---|---:|---:|---:|---|---:|
| Baseline | 2,961 / 122 | 80 | 49.55 | 19.20 / 28.85 / 40.64 | 181.53 |
| Timing | 2,045 / 959 | 68–80 | 39.76 | 24.04 / 34.34 / 45.76 | 186.57 |
| Allocations | 2,172 / 84 | 1–80 | 40.48 | 21.89 / 35.19 / 67.04 | 563.71 |
| Trace | 2,059 / 77 | 75–80 | 40.10 | 24.30 / 32.58 / 41.02 | 96.99 |

Baseline CPU main-thread samples spanned 16.31–23.30 ms, GPU samples 5.93–16.78 ms, and world ZDOs 373,095–373,111. The monitor associated the largest Baseline spike with GC and reported about eight GC events/minute. The Allocations capture includes a teleport and its largest spike had no attributed cause. The monitor describes allocation attribution as an approximate heap-block measurement. Zero remote peers were present.

| Provider | Timing ms/frame | Timing calls/frame | Allocations KB/frame |
|---|---:|---:|---:|
| Zephyrfit Taming | 2.0234 | 2,911.8 | 79.2836 |
| LetMeTameYou | 0.0099 | 38.0 | 0.3481 |
| Combined legacy providers | 2.0333 | 2,949.8 | 79.6317 |
| KC, recorded separately | 1.5670 | 3,580.9 | 2.9576 |

The older suite 1338 with KC 0.23.23 is documented separately at 1.8427 ms and 70.4871 KB/frame for the two legacy providers. Raw mode data for suite 1546 was re-read for this report. The two historical captures differ in workload and KC version. Method attribution cannot predict a change in FPS. The KT whole-mod goals of approximately 0.5 ms/frame and under 5 KB/frame remain unmeasured. [Historical Phase 0 evidence](../docs/KratyrTaming/Phase_00_Evidence.md)

## Reproduction

From the Git checkout, use the designated profile's installed assemblies.

```powershell
.\KratyrTaming\Tests\test.ps1
.\KratyrTaming\Tests\test.ps1 -Stress
python .\KratyrTaming\Tests\summarize_capture.py <ValPerfMonitor-session-or-mode-folder>
```

The analyzer accepts multiple capture folders and retains each mode's results individually, including frame distribution, peer counts, sampled CPU/GPU/heap and ZDO ranges, owner attribution and the largest logged spike. The local raw outputs for this build are `BepInEx/KratyrTaming-reports/phase8-0.6.1-a52e251c/stress.txt` and `legacy-captures.json`.

### Outstanding live release gates

Use a restored disposable world or equivalent purpose-built farms. Keep a fresh world/character/config/sidecar snapshot, retain the same settings, route, weather and mods unrelated to the A/B change, and record exact plugin versions for each run. The designated profile currently has a disabled ValPerfMonitor DLL. Enable the profiler in the test copy. Record a `kt_perf` sample outside the measured interval on each KT peer. Use one warmup pass, log cold first-use spikes separately, then run at least three comparable full suites per scenario. Compare Baseline to Baseline, Timing to Timing, and Allocations to Allocations. Keep excluded frames, trace files, saves, GC and streaming annotations.

| Open gate | Evidence required |
|---|---|
| Fixed and population cost | Empty and 20/50/100/200 loaded creatures, separating wild, tamed, saddled-idle and sleeping populations. Compare legacy + KC, KT + KC, standalone KT and KC controls. |
| Active simulation and presentation | Feed at a trough, run breeding pairs through egg/growth commit, wake sleepers, ride and attack, repeat KC size changes, open/close the book and editor. Measure cold/warm behavior and hidden UI. Check horizontal, upright and a reviewed modded rig. |
| Multiplayer state integrity | Two to three independent peers, including a remote owner. Compete for saddle/cargo control, transfer a metadata-bearing stack, disconnect during transfer, interrupt birth, then save/reload. Reconcile identities, item counts/metadata and offspring. Exercise death, lending, portal/dungeon transitions and KC storage. |
| Integrations and long-session behavior | Repeat with KC and optional BES/SLS combinations. Capture repeated sector loads, ownership changes, login/logout and a long session. Record memory census trend, GC, pathfinding tiles, ZDOs/instances, custom RPC counts and bytes, plus actual peer send/receive. Separate ordinary ZDO replication from routed RPCs. |
| Migration and rollout | Restore a matched copied save set, inventory legacy tames, timers, eggs, fitted gear and cargo, exercise supported policy rollback, reconcile unsupported categories, then verify a legacy-free copied world. Keep established-world cutover on hold. |

Attach the build hash, exact host/client plugin lists, affected prefab, role and owner, steps and expected/actual results, workload samples, relevant log window and capture folder to a bug report. The source README records the plugin ID, dependencies, reviewed defaults and runtime-generated model provenance. The migration guide describes backup scope and supported mappings. [Local build and asset details](README.md) · [Migration and rollback](MIGRATION.md)
