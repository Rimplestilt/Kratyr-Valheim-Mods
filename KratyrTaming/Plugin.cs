using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using Jotunn.Utils;
using UnityEngine;

namespace Kratyr.Taming
{
	// Jötunn reads this attribute at the network compatibility check. The legacy
	// profile can still join a host without KT while the plugin is diagnostic-only.
	internal sealed class TamingNetworkAttribute : NetworkCompatibilityAttribute
	{
		public TamingNetworkAttribute() : base(Plugin.HasLegacy ? CompatibilityLevel.VersionCheckOnly :
			CompatibilityLevel.EveryoneMustHaveMod, VersionStrictness.Patch) { }
	}

	[BepInPlugin(Id, "Kratyr Taming", Version)]
	[BepInDependency("DeathMonger.TheGreatestPortal", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("com.jotunn.jotunn")]
	[BepInDependency("com.ValheimModding.YamlDotNetDetector")]
	[BepInDependency(SkillProvider.BesId, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("MidnightsFX.StarLevelSystem", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("com.kratyr.legendaryskills", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("com.kratyr.companions", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(MountOwnership.Id, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency(MagicRiding.Id, BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("Zephyrfit.Taming", BepInDependency.DependencyFlags.SoftDependency)]
	[BepInDependency("meldurson.LetMeTameYou", BepInDependency.DependencyFlags.SoftDependency)]
	[TamingNetwork]
	public sealed class Plugin : BaseUnityPlugin
	{
		public const string Id = "com.kratyr.taming", Version = "0.9.36";
		internal static bool HasLegacy => Chainloader.PluginInfos.ContainsKey("Zephyrfit.Taming")
			|| Chainloader.PluginInfos.ContainsKey("meldurson.LetMeTameYou");
		internal static bool HasCompanions => Chainloader.PluginInfos.ContainsKey("com.kratyr.companions");
		internal static ManualLogSource Log;
		internal static bool Passive, Ready;
		internal static string DirectoryPath => Path.Combine(BepInEx.Paths.ConfigPath, "KratyrTaming");
		private static CustomRPC policyRpc;
		private static string acceptedYaml;
		internal static bool Fallback;
		private static float nextRequest;
		private static bool awaiting;
		private static int revision;
		internal static bool RetryLateSpecies;
		private Harmony harmony;

		private void Awake()
		{
			Log = Logger;
			Passive = HasLegacy;
			Standalone.Taming = Config.Bind("Standalone", "ExpandedTaming", true,
				"Host: use Kratyr diets on known untameable enemies and beasts. Explicit Species.yaml entries win. Restart required.").Value;
			bool replaceMagicRiding = Config.Bind("Standalone", "DisableMagicPluginRiding", true,
                "Local: disable MagicPlugin mount controls and saddle hints while Kratyr Taming is active. Keeps spells and summons. Restart required.").Value;
            Standalone.Riding = Config.Bind("Standalone", "ExpandedGroundMounts", true,
				"Host: fit extra ground mounts when Mounts.yaml is enabled. Explicit placements win. Restart required.").Value;
			Directory.CreateDirectory(DirectoryPath);
			string path = Path.Combine(DirectoryPath, "Species.yaml");
			if (!File.Exists(path))
				using (var input = typeof(Plugin).Assembly.GetManifestResourceStream("KratyrTaming.Species.yaml"))
				using (var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write)) input.CopyTo(output);
			if (!Passive) SkillProvider.Register(Config.Bind("Skills", "FallbackWhenBalrondDisabled", true,
				"Use the Kratyr Taming skill if BES explicitly disables its Taming skill. Restart all peers to change providers.").Value);
			policyRpc = NetworkManager.Instance.AddRPC("KratyrTamingPolicy1", OnServer, OnClient);
			harmony = new Harmony(Id);
			harmony.PatchAll(typeof(SceneShutdown));
			if (!Passive)
			{
				BiologyRuntime.Install(harmony);
				Reproduction.Install(harmony);
				MagicRiding.InstallSummonScale(harmony);
				if (replaceMagicRiding) MagicRiding.Install(harmony);
				RideView.StabilizeRider=Config.Bind("Riding","StabilizeRider",true,
					"Align local and remote rider visuals with the animated seat when rendering. Restart required.").Value;
				MountRuntime.Install(harmony);
				MountLab.Install(this,harmony);
				MountCargo.Install(harmony);
				CargoRecovery.Install();
				MountedControls.Install(this, harmony);
				harmony.PatchAll(typeof(CreatureSetup));
				PassiveAnimals.Install(harmony);
				harmony.PatchAll(typeof(ConsumeUpdate));
				harmony.PatchAll(typeof(ConsumeFilter));
				harmony.PatchAll(typeof(FeedCallback));
				harmony.PatchAll(typeof(TamingTick));
				harmony.PatchAll(typeof(TamedChange));
				harmony.PatchAll(typeof(Hover));
				harmony.PatchAll(typeof(SkillArchive.Load));
				harmony.PatchAll(typeof(SkillArchive.Save));
				new Terminal.ConsoleCommand("kt_skill", "Preview both saved Taming skill records", args => { args.Context.AddString(SkillArchive.Preview(Player.m_localPlayer)); });
				new Terminal.ConsoleCommand("kt_reload", "Reload host diets and gates (structural changes require world reload)", args =>
				{
					if (!Ready || !ZNet.instance || !ZNet.instance.IsServer()) { args.Context.AddString("Host world required."); return; }
					int before = revision;
					LoadHostPolicy();
					args.Context.AddString(before == revision ? "Policy unchanged. See LogOutput.log for any validation errors." : "Applied policy revision " + revision);
				});
			}
			MigrationPreview.Install();
            FeedingTrough.Install();
			PackReview.Install();
			new Terminal.ConsoleCommand("kt_biology_export","Host only. Write Biology.tsv for registered species and loaded creatures.",args =>
			{
				try {args.Context.AddString(BiologyAudit.Export());}
				catch(Exception ex) {args.Context.AddString("Biology export failed. "+ex.GetBaseException().Message);}
			});
			new Terminal.ConsoleCommand("kt_perf", "Record this peer's loaded creature workload in the console and BepInEx log", args =>
			{
				string sample=PerformanceSnapshot();
				args.Context.AddString(sample);
				Log.LogInfo(sample);
			});
			PrefabManager.OnPrefabsRegistered += SceneReady;
			Log.LogInfo(Passive ? "Catalog only: an existing taming provider is loaded." : "Skill provider: " + SkillProvider.Name);
		}

		private static string PerformanceSnapshot()
		{
			if (!ZNet.instance || !ZNetScene.instance) return "kt_perf requires a loaded world.";
			int animals=0, owned=0, tameable=0, tamed=0, equipped=0, ridden=0, pregnant=0, sleeping=0;
			foreach (var c in Character.GetAllCharacters())
			{
				if (!c || c is Player || !c.TryGetComponent<ZNetView>(out var view) || !view.IsValid()) continue;
				var d=view.GetZDO();
				animals++;
				if (d.IsOwner()) owned++;
				if (c.TryGetComponent<Tameable>(out _)) tameable++;
				if (c.IsTamed()) tamed++;
				if (d.GetBool(ZDOVars.s_haveSaddleHash)) equipped++;
				if (d.GetLong(ZDOVars.s_user)!=0 && d.GetString(GroundMount.Session).Length!=0) ridden++;
				if (d.GetLong(ZDOVars.s_pregnant)!=0 || d.GetString(Reproduction.Pregnancy).Length!=0) pregnant++;
				if (c.GetBaseAI() && c.GetBaseAI().IsSleeping() || d.GetLong("KC.Activity.SleepSince")!=0) sleeping++;
			}
			string mode=Passive ? "catalog" : Ready ? "active" : "initializing";
			return $"kt_perf KT={Version} mode={mode} host={ZNet.instance.IsServer()} playerZDOs={ZNet.instance.GetAllCharacterZDOS().Count} " +
				$"loadedAnimals={animals} locallyOwned={owned} tameable={tameable} tamed={tamed} saddled={equipped} ktRidden={ridden} pregnant={pregnant} sleeping={sleeping}" +
				(Passive ? "" : $" crowdedScans={Reproduction.CrowdedScans} saturatedScans={Reproduction.SaturatedScans}");
		}

		private static void SceneReady()
		{
			if (!ZNetScene.instance || !ZNet.instance) return;
			if (Passive) { SpeciesRegistry.WriteCatalog(); PackReview.FirstCatalog(); awaiting = !ZNet.instance.IsServer(); return; }
			if (!ZNet.instance.IsServer()) { awaiting = !Ready; return; }
			LoadHostPolicy();
		}

		private static void LoadHostPolicy()
		{
			string good = Path.Combine(DirectoryPath, Standalone.Taming ? "Species.expanded.last-good.yaml" : "Species.last-good.yaml");
			string path = Path.Combine(DirectoryPath, "Species.yaml");
			MountSettings.LoadHost();
			bool hadPolicy = Ready;
			try
			{
				string yaml = ReadPolicy(path);
				if (Standalone.Taming)
					yaml = Standalone.ExpandSpecies(yaml, ZNetScene.instance.GetPrefabNames(), Standalone.CanAdd);
				if (Ready && acceptedYaml == yaml && SpeciesRegistry.FullyResolved) return;
				Install(yaml, hadPolicy || File.Exists(good));
				Fallback=false;
				Log.LogInfo($"Standalone host: expanded diets={Standalone.Taming}, expanded ground profiles={Standalone.Riding}, " +
					$"resolved species={SpeciesRegistry.Count}, enabled mount profiles={(MountSettings.Current?.Enabled == true ? MountSettings.Current.Species.Count : 0)}.");
				revision++;
				if (hadPolicy) policyRpc.SendPackage(ZNet.instance.GetPeers(), Snapshot());
				// Cache only a fully resolved revision. A partial first catalog can
				// still enable reviewed, available entries while reporting missing ones.
				if (SpeciesRegistry.FullyResolved && (!File.Exists(good) || ReadPolicy(good) != yaml))
					WriteFile(good, yaml);
			}
			catch (Exception ex)
			{
				Log.LogWarning("Host policy rejected: " + ex.GetBaseException().Message);
				if (Ready) return;
				Fallback=true;
				try
				{
					string yaml = File.Exists(good) ? ReadPolicy(good) : "schemaVersion: 1\nspecies: {}";
					Install(yaml, false);
				}
				catch (Exception fallback)
				{
					Log.LogError("Previous policy unavailable: " + fallback.GetBaseException().Message);
					Install("schemaVersion: 1\nspecies: {}", false);
				}
			}
		}

		private static string ReadPolicy(string path)
		{
			if (new FileInfo(path).Length > 1024 * 1024) throw new InvalidDataException("Species file exceeds 1 MiB.");
			return File.ReadAllText(path);
		}

		internal static void WriteFile(string path, string value)
		{
			// A Gale profile plus the export tree can leave little room for a temp suffix.
			string temporary = Path.Combine(Path.GetDirectoryName(path) ?? "", Guid.NewGuid().ToString("N") + ".tmp");
			try
			{
				File.WriteAllText(temporary, value);
				if (File.Exists(path)) File.Replace(temporary, path, null);
				else File.Move(temporary, path);
			}
			finally { if (File.Exists(temporary)) File.Delete(temporary); }
		}

		private static void Install(string yaml, bool strict, string expected = null, bool late = false)
		{
			SpeciesRegistry.Resolve(yaml, strict, expected, late);
			acceptedYaml = yaml;
			Ready = true;
			awaiting = false;
			foreach (var creature in Character.GetAllCharacters())
			{
				if (!creature) continue;
				BiologyRuntime.Bind(creature);
				if (creature.GetBaseAI() is not MonsterAI ai) continue;
				try { CreatureSetup.Bind(ai); MountRuntime.Bind(creature); RideBridge.Ensure(creature,false); }
				catch (Exception ex) { Log.LogWarning("Could not configure " + creature.name + ": " + ex.GetBaseException().Message); }
			}
			SpeciesRegistry.WriteCatalog();
		}

		private void Update()
		{
			if (Ready && !Passive) { MountedControls.SyncNative(); SexHud.Refresh(); }
			if (RetryLateSpecies && Ready && ZNet.instance && ZNet.instance.IsServer())
			{
				RetryLateSpecies = false;
				try
				{
					string before = SpeciesRegistry.Signature;
					Install(acceptedYaml, false, null, true);
					if (before != SpeciesRegistry.Signature) { revision++; policyRpc.SendPackage(ZNet.instance.GetPeers(), Snapshot()); }
				}
				catch (Exception ex) { Log.LogWarning("Late prefab resolution: " + ex.Message); }
			}
			if (awaiting && Time.unscaledTime >= nextRequest && ZNet.instance && ZNet.instance.GetServerPeer() is ZNetPeer peer)
			{
				nextRequest = Time.unscaledTime + 3f;
				if (Passive && !ModCompatibility.IsModuleOnServer(Id)) { awaiting = false; return; }
				var request = new ZPackage();
				request.Write(2);
				request.Write(Passive);
				request.Write(SkillProvider.Name);
				policyRpc.SendPackage(peer.m_uid, request);
			}
			if (Ready) { Reproduction.Tick(); MountRuntime.Tick(); MountCargo.Tick(); }
			if (Ready && SpeciesRegistry.UsesSkillGate) SkillProvider.PublishLocalLevel();
		}

		internal static void MountRevision() { revision++; policyRpc.SendPackage(ZNet.instance.GetPeers(), Snapshot()); }

		private static ZPackage Snapshot()
		{
			var reply = new ZPackage();
			reply.Write(Passive);
			reply.Write(SkillProvider.Name);
			reply.Write(revision);
			reply.Write(SpeciesRegistry.Signature);
			reply.Write(acceptedYaml ?? "");
			reply.Write(MountSettings.Raw);
			return reply;
		}

		private static IEnumerator OnServer(long sender, ZPackage request)
		{
			if (ZNet.instance && ZNet.instance.IsServer() && ZNet.instance.GetPeer(sender) is ZNetPeer peer && peer.IsReady()
				&& request.Size() >= 6 && request.Size() < 128 && (Passive || Ready))
			{
				bool matches;
				try { matches = request.ReadInt() == 2 && request.ReadBool() == Passive && request.ReadString() == SkillProvider.Name; }
				catch (Exception) { matches = false; }
				if (matches) policyRpc.SendPackage(sender, Snapshot());
				else { Plugin.Log.LogWarning("Peer has a different taming provider or policy protocol."); ZNet.instance.Disconnect(peer); }
			}
			yield break;
		}

		private static IEnumerator OnClient(long sender, ZPackage reply)
		{
			if (!ZNet.instance || ZNet.instance.IsServer() || ZNet.instance.GetServerPeer() is not ZNetPeer peer
				|| peer.m_uid != sender) yield break;
			try
			{
				if (reply.Size() > 1024 * 1024 || reply.ReadBool() != Passive || reply.ReadString() != SkillProvider.Name)
					throw new InvalidDataException("Host and client taming providers differ.");
				int incoming = reply.ReadInt();
				if (!Passive && (awaiting || incoming > revision))
				{
					string expected = reply.ReadString();
					string yaml = reply.ReadString();
					MountSettings.Accept(reply.ReadString());
					Install(yaml, false, expected, true);
					revision = incoming;
				}
				awaiting = false;
			}
			catch (Exception ex)
			{
				Log.LogError("Could not apply the host's taming rules: " + ex.GetBaseException().Message);
				awaiting = false;
				ZNet.instance.Disconnect(peer);
			}
			yield break;
		}

		[HarmonyPatch(typeof(ZNetScene), nameof(ZNetScene.Shutdown))]
		private static class SceneShutdown
		{
			private static void Prefix()
			{
				Ready = awaiting = false;
				revision = 0;
				RetryLateSpecies = false;
				nextRequest = 0;
				acceptedYaml = null;
				SexHud.Clear();
				if (!Passive) { MountedControls.ResetRide(); MountRuntime.Clear(); }
				Reproduction.Clear();
				SpeciesRegistry.Clear();
				CreatureSetup.Clear();
				MountedControls.ClearReport();
				SkillProvider.ClearWorld();
			}
		}

		private void OnDestroy()
		{
			PrefabManager.OnVanillaPrefabsAvailable -= MountEquipment.Register;
			PrefabManager.OnVanillaPrefabsAvailable -= ReproductionContent.Register;
			PrefabManager.OnPrefabsRegistered -= SceneReady;
			FeedingTrough.Uninstall();
			TackArt.Unload();
			RideMobility.Reset();
			SexHud.Clear();
			harmony?.UnpatchSelf();
		}
	}
}
