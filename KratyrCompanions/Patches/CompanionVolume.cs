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
		private static readonly Dictionary<ZDOID, int> stepLevels = new();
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
			listener = player;
			world = uid;
			key = "KC.CompanionVolume." + uid;
			Load(key, levels);
			Load(key + ".Steps", stepLevels);
		}

		private static void Load(string storageKey, Dictionary<ZDOID, int> settings)
		{
			settings.Clear();
			if (!listener.m_customData.TryGetValue(storageKey, out string saved)) return;
			try
			{
				var packet = new ZPackage(saved);
				while (packet.GetPos() < packet.Size())
				{
					var id = packet.ReadZDOID();
					int percent = packet.ReadInt();
					// Legacy load IDs are reassigned on every world load and can belong
					// to another animal now. Original creator IDs are still valid.
					if (id != ZDOID.None && id.UserID!=1 && percent >= 0 && percent < 100) settings[id] = percent;
				}
			}
			catch (Exception ex) { settings.Clear(); Plugin.Log.LogWarning("Could not read companion volume: " + ex.Message); }
		}

		internal static void Reset()
		{
			listener = null;
			key = null;
			levels.Clear();
			stepLevels.Clear();
			sources = new();
			emitter = null;
		}

		internal static int Get(ZDOID id, bool steps)
			=> (steps ? stepLevels : levels).TryGetValue(id, out int percent) ? percent : 100;
		internal static void Set(ZDO data, int percent, bool steps)
		{
			Bind();
			if (data==null) return;
			Chronicle.PinBodyIdentity(data);
			var id=Chronicle.Identity(data);
			if (!listener || listener != Player.m_localPlayer || id == ZDOID.None) return;
			var settings = steps ? stepLevels : levels;
			string storageKey = steps ? key + ".Steps" : key;
			if (percent >= 100) settings.Remove(id);
			else settings[id] = Math.Max(0, percent);
			if (settings.Count == 0) { listener.m_customData.Remove(storageKey); return; }
			var packet = new ZPackage();
			foreach (var pair in settings) { packet.Write(pair.Key); packet.Write(pair.Value); }
			listener.m_customData[storageKey] = packet.GetBase64();
		}

		// Idle calls and animation sounds are often instantiated without a parent.
		// Capture their actual emitter during creation, including delayed playback.
		private sealed class Source { internal ZDOID Id; internal bool Step; }
		private static ConditionalWeakTable<ZSFX, Source> sources = new();
		[ThreadStatic] private static Component emitter;
		private static readonly KeyValuePair<int, int> OriginKey = ZDO.GetHashZDOID("KC.SoundOrigin");
		private static readonly int FootstepKey = "KC.SoundStep".GetStableHashCode();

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
				BindSource(sound, Chronicle.Identity(data), MovementSound(origin, sound, data));
		}

		// Hatchling and BMP_HatchlingFriendly share the FlyForward animation event.
		// Classify the exact sound at creation, never all effects from the animation.
		private static bool DrakeFlap(string name) =>
			name == "sfx_hatchling_flap(Clone)" || name == "sfx_hatchling_flap";

		private static bool MovementSound(Component origin, ZSFX sound, ZDO actor) =>
			origin is FootStep || (origin is AnimationEffect && DrakeFlap(sound.name)
				&& (GameAccess.Tamed(actor) || GameAccess.IsSummon(null, actor)));

		private static ZDOID Origin(ZDOID id)
		{
			var data=ZDOMan.instance?.GetZDO(id);
			return data!=null ? Chronicle.Identity(data) : id;
		}
		private static void PlayerLoaded(Player __instance)
		{
			// Bind can run before the character's custom data has finished loading.
			if (listener==__instance) listener=null;
		}
		private static void BindSource(ZSFX sound, ZDOID id, bool step)
		{
			var source = sources.GetOrCreateValue(sound);
			source.Id = id;
			source.Step = step;
		}

		// A networked effect (e.g. Goblin idle) arrives on other peers without its
		// parent or creation stack. Tag the temporary effect before its first sync,
		// independent of ZSFX.Awake order and the spawning player's volume.
		private static void NetworkEffectCreated(ZNetView __instance)
		{
			if (ReferenceEquals(emitter, null) || !__instance.IsOwner()) return;
			var effect = __instance.GetZDO();
			if (effect.Persistent || !emitter) return;
			var actor = emitter.GetComponentInParent<Character>();
			if (!actor || actor.IsPlayer()) return;
			var data = GameAccess.Data(actor);
			if (data == null || data.m_uid == effect.m_uid ||
				(!data.GetBool(ZDOVars.s_tamed, false) && !Construct.IsPrefab(data) && !GameAccess.IsSummon(null, data))) return;
			var sound = __instance.GetComponentInChildren<ZSFX>(true);
			if (sound) Stamp(effect, data.m_uid, MovementSound(emitter, sound, data));
		}

		private static void Stamp(ZDO effect, ZDOID actor, bool step)
		{
			effect.Set(OriginKey, actor);
			if (step) effect.Set(FootstepKey, true);
		}

		private static bool ReadOrigin(ZSFX sound, ZDO effect)
		{
			if (effect == null || effect.Persistent) return false;
			var id = effect.GetZDOID(OriginKey);
			if (id == ZDOID.None) return false;
			BindSource(sound, Origin(id), effect.GetBool(FootstepKey, false));
			return true;
		}

		private static void Playing(ZSFX __instance, ZDOID ___m_sfxCreator)
		{
			// Preserve the emitter's footstep flag when the engine also sets a creator.
			if (sources.TryGetValue(__instance, out var known))
			{
				if (___m_sfxCreator!=ZDOID.None) known.Id=Origin(___m_sfxCreator);
				return;
			}
			if (levels.Count != 0 || stepLevels.Count != 0)
			{
				var view = __instance.GetComponentInParent<ZNetView>();
				if (view && view.IsValid() && ReadOrigin(__instance, view.GetZDO())) return;
			}
			if (___m_sfxCreator!=ZDOID.None) BindSource(__instance,Origin(___m_sfxCreator),false);
			else Remember(__instance, __instance);
		}
		private static float Scale(float volume, ZSFX sound)
		{
			if ((levels.Count == 0 && stepLevels.Count == 0) || !sources.TryGetValue(sound, out var source)) return volume;
			if (levels.TryGetValue(source.Id, out int master)) volume *= master / 100f;
			if (source.Step && stepLevels.TryGetValue(source.Id, out int steps)) volume *= steps / 100f;
			return volume;
		}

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
			HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(CompanionVolume), name);
			void Track(Type type, params string[] methods)
			{
				foreach (string name in methods)
					harmony.Patch(AccessTools.DeclaredMethod(type, name),
						prefix: Hook(type == typeof(Attack) ? nameof(EnterAttack) : nameof(Enter)), finalizer: Hook(nameof(Leave)));
			}
			Track(typeof(BaseAI), "DoIdleSound", "SetAlerted");
			Track(typeof(MonsterAI), "Wakeup", "Sleep", "UpdateConsumeItem");
			Track(typeof(RandomSpeak), "Speak");
			Track(typeof(Tameable), "Interact", "OnConsumedItem", "RPC_UnSummon");
			Track(typeof(AnimationEffect), "Effect", "Attach");
			Track(typeof(FootStep), "DoEffect");
			Track(typeof(Character), "ApplyDamage", "OnDeath", "ForceJump", "TakeOff");
			Track(typeof(Humanoid), "BlockAttack");
			Track(typeof(Attack), "OnTrailStart", "DoMeleeAttack", "DoAreaAttack", "FireProjectileBurst", "ProjectileAttackTriggered", "DoNonAttack");
			// A headless host can spawn sounds for clients but has no local mix.
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZNetView), "Awake"), postfix: Hook(nameof(NetworkEffectCreated)));
			if (Application.isBatchMode) return;
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Player),nameof(Player.Load),new[]{typeof(ZPackage)}),postfix:Hook(nameof(PlayerLoaded)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZSFX), "Awake"), postfix: Hook(nameof(Created)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZSFX), "Play"), prefix: Hook(nameof(Playing)), transpiler: Hook(nameof(Mix)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZSFX), "CustomUpdate"), transpiler: Hook(nameof(Mix)));
			Available = true;
		}
	}
}
