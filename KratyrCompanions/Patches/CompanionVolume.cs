using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CompanionVolume
	{
		private static readonly Dictionary<ZDOID, int> levels = new();
		private static Player listener;
		private static long world;
		private static string key;
		internal static bool Available { get; private set; }

		internal static void Bind()
		{
			var player = Player.m_localPlayer;
			if (!Available || !player || !ZNet.instance || ZNet.instance.GetWorld() == null) return;
			long uid = ZNet.instance.GetWorldUID();
			if (listener == player && world == uid) return;
			levels.Clear();
			listener = player;
			world = uid;
			key = "KC.CompanionVolume." + uid;
			if (!player.m_customData.TryGetValue(key, out string saved)) return;
			try
			{
				var packet = new ZPackage(saved);
				while (packet.GetPos() < packet.Size())
				{
					var id = packet.ReadZDOID();
					int percent = packet.ReadInt();
					if (id != ZDOID.None && percent >= 0 && percent < 100) levels[id] = percent;
				}
			}
			catch (Exception ex) { levels.Clear(); Plugin.Log.LogWarning("Could not read companion volume: " + ex.Message); }
		}

		internal static void Reset()
		{
			listener = null;
			key = null;
			levels.Clear();
			sources = new();
			emitter = null;
		}

		internal static int Get(ZDOID id) => levels.TryGetValue(id, out int percent) ? percent : 100;
		internal static void Set(ZDOID id, int percent)
		{
			Bind();
			if (!listener || listener != Player.m_localPlayer || id == ZDOID.None) return;
			if (percent >= 100) levels.Remove(id);
			else levels[id] = Math.Max(0, percent);
			if (levels.Count == 0) { listener.m_customData.Remove(key); return; }
			var packet = new ZPackage();
			foreach (var pair in levels) { packet.Write(pair.Key); packet.Write(pair.Value); }
			listener.m_customData[key] = packet.GetBase64();
		}

		// Idle calls and animation sounds are often instantiated without a parent.
		// Capture their actual emitter during creation, including delayed playback.
		private sealed class Source { internal ZDOID Id; }
		private static ConditionalWeakTable<ZSFX, Source> sources = new();
		[ThreadStatic] private static Component emitter;

		private static void Enter(Component __instance, out Component __state)
		{
			__state = emitter;
			emitter = __instance;
		}
		private static void EnterAttack(Humanoid ___m_character, out Component __state)
		{
			__state = emitter;
			emitter = ___m_character;
		}
		private static void Leave(Component __state) => emitter = __state;

		private static void Created(ZSFX __instance)
		{
			if (emitter) Remember(__instance, emitter);
		}
		private static void Remember(ZSFX sound, Component origin)
		{
			var actor = origin.GetComponentInParent<Character>();
			if (actor && !actor.IsPlayer() && GameAccess.Data(actor) is ZDO data)
				sources.GetOrCreateValue(sound).Id = data.m_uid;
		}
		private static void Playing(ZSFX __instance, ZDOID ___m_sfxCreator)
		{
			if (___m_sfxCreator != ZDOID.None) sources.GetOrCreateValue(__instance).Id = ___m_sfxCreator;
			else if (!sources.TryGetValue(__instance, out _)) Remember(__instance, __instance);
		}
		private static float Scale(float volume, ZSFX sound)
			=> levels.Count > 0 && sources.TryGetValue(sound, out var source) && levels.TryGetValue(source.Id, out int percent)
				? volume * (percent / 100f) : volume;

		// Scale the final mix on both initial play and subsequent fades. Never
		// multiply an already attenuated value or change a shared sound prefab.
		private static IEnumerable<CodeInstruction> Mix(IEnumerable<CodeInstruction> instructions)
		{
			var scale = typeof(CompanionVolume).GetMethod(nameof(Scale), BindingFlags.NonPublic | BindingFlags.Static);
			foreach (var i in instructions)
			{
				if (i.operand is MethodInfo m && m.Name == "set_volume" && m.DeclaringType?.FullName == "UnityEngine.AudioSource")
				{
					yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(i);
					yield return new CodeInstruction(OpCodes.Call, scale);
				}
				yield return i;
			}
		}

		internal static void Install(Harmony harmony)
		{
			if (Application.isBatchMode) return;
			HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(CompanionVolume), name);
			void Track(Type type, params string[] methods)
			{
				foreach (string name in methods)
					harmony.Patch(AccessTools.DeclaredMethod(type, name),
						prefix: Hook(type == typeof(Attack) ? nameof(EnterAttack) : nameof(Enter)), finalizer: Hook(nameof(Leave)));
			}
			Track(typeof(BaseAI), "DoIdleSound", "SetAlerted");
			Track(typeof(MonsterAI), "Wakeup", "Sleep");
			Track(typeof(AnimationEffect), "Effect", "Attach");
			Track(typeof(FootStep), "DoEffect");
			Track(typeof(Character), "ApplyDamage", "OnDeath");
			Track(typeof(Attack), "OnTrailStart", "DoMeleeAttack", "DoAreaAttack", "FireProjectileBurst");
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZSFX), "Awake"), postfix: Hook(nameof(Created)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZSFX), "Play"), prefix: Hook(nameof(Playing)), transpiler: Hook(nameof(Mix)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZSFX), "CustomUpdate"), transpiler: Hook(nameof(Mix)));
			Available = true;
		}
	}
}
