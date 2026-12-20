using System;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Audio;

namespace KratyrTweaks.Features
{
	internal static class ItemAudio
	{
		private static ManualLogSource log;
		private static AudioMixer mixer;
		private static AudioMixerGroup sfx, large, gui;
		private static bool warned;

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource logger)
		{
			if (!config.Bind("Audio", "RepairModdedEffects", true,
				"Route duplicate Valheim effect mixers and unassigned game sound effects through the live mixer. Restart to apply.").Value) return;
			log = logger;
			var scan = new HarmonyMethod(typeof(ItemAudio), nameof(Scan)) { priority = Priority.Last };
			harmony.Patch(AccessTools.Method(typeof(AudioMan), "Start"), postfix: scan);
			harmony.Patch(AccessTools.Method(typeof(ZNetScene), "Awake"), postfix: scan);
			harmony.Patch(AccessTools.Method(typeof(ZSFX), "Awake"),
				postfix: new HarmonyMethod(typeof(ItemAudio), nameof(OnEffect)));
		}

		private static AudioMixerGroup Find(string name)
		{
			foreach (var group in mixer.FindMatchingGroups(name))
				if (group && group.name == name) return group;
			return null;
		}

		// Include inactive assets so plain play-on-awake sources inherit the route on spawn.
		private static void Scan()
		{
			try
			{
				if (!AudioMan.instance || !AudioMan.instance.m_masterMixer) return;
				mixer = AudioMan.instance.m_masterMixer;
				sfx = Find("SFX");
				large = Find("SFX_LARGE");
				gui = Find("GUI");
				if (!sfx) { log.LogWarning("Valheim SFX mixer group unavailable."); return; }
				int count = 0;
				foreach (var source in Resources.FindObjectsOfTypeAll<AudioSource>())
					if (Route(source, false)) count++;
				log.LogInfo($"Routed {count} sound effects to the live Valheim mixer.");
			}
			catch (Exception ex) { Warn(ex); }
		}

		// Late-loaded effect prefabs may arrive after scene registration.
		private static void OnEffect(ZSFX __instance)
		{
			if (!sfx) return;
			try { Route(__instance.GetComponent<AudioSource>(), true); }
			catch (Exception ex) { Warn(ex); }
		}

		private static bool Route(AudioSource source, bool effect)
		{
			if (!source || source.ignoreListenerVolume) return false;
			var group = source.outputAudioMixerGroup;
			var owner = group ? group.audioMixer : null;
			if (owner == mixer) return false;
			if (!group && !effect)
				effect = source.GetComponent<ZSFX>() || source.name.StartsWith("sfx_", StringComparison.OrdinalIgnoreCase);
			string target = ItemAudioRules.Destination(owner == mixer, owner ? owner.name : null,
				group ? group.name : null, effect);
			if (target == null) return false;
			var output = target == "GUI" ? gui : target == "SFX_LARGE" ? large : sfx;
			source.outputAudioMixerGroup = output ? output : sfx;
			return true;
		}

		private static void Warn(Exception ex)
		{
			if (warned) return;
			warned = true;
			log.LogWarning("Could not route a sound effect. " + ex.Message);
		}
	}
}
