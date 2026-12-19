using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Kratyr.Companions
{
	internal static class CreaturePatches
	{
		[ThreadStatic] private static bool devTaming;
		private static Func<string, string, string> zephyrText;
		internal static void Install(Harmony harmony)
		{
			var awake = AccessTools.Method(typeof(Tameable), "Awake", Type.EmptyTypes);
			harmony.Patch(AccessTools.Method(typeof(Sadle),nameof(Sadle.Interact),new[]{typeof(Humanoid),typeof(bool),typeof(bool)}),
				prefix:Patch(nameof(CheckRide)));
			var interact = AccessTools.Method(typeof(Tameable), "Interact", new[] { typeof(Humanoid), typeof(bool), typeof(bool) });
			var command = AccessTools.Method(typeof(Tameable), "RPC_Command", new[] { typeof(long), typeof(ZDOID), typeof(bool) });
			var staffLimit = AccessTools.DeclaredMethod(typeof(Tameable), "UnsummonMaxInstances", new[] { typeof(int) });
			var hover = AccessTools.Method(typeof(Tameable), "GetHoverText", Type.EmptyTypes);
			var input = AccessTools.Method(typeof(Player), "TakeInput", Type.EmptyTypes);
			var tame = AccessTools.Method(typeof(Tameable), "Tame", Type.EmptyTypes);
			var consume = AccessTools.Method(typeof(Tameable), "OnConsumedItem", new[] { typeof(ItemDrop) });
			if (awake == null || interact == null || command == null || hover == null || tame == null || consume == null || input == null || input.ReturnType != typeof(bool)) throw new MissingMethodException("Required Tameable or Player methods not found.");
			harmony.Patch(awake, prefix: Patch(nameof(AwakePrefix)), postfix: Patch(nameof(AwakePostfix)));
			var petInteraction = Patch(nameof(InteractPrefix));
			petInteraction.after = new[] { ProviderCompatibility.Zephyrfit };
			var petMessage = Patch(nameof(PetMessageTranspiler));
			petMessage.priority = Priority.Last;
			harmony.Patch(interact, prefix: petInteraction, transpiler: petMessage, finalizer: Patch(nameof(InteractFinalizer)));
			harmony.Patch(tame, prefix: Patch(nameof(TamePrefix)), postfix: Patch(nameof(TamePostfix)));
			var tameArea = AccessTools.DeclaredMethod(typeof(Tameable), "TameAllInArea", new[] { typeof(Vector3), typeof(float) });
			if (tameArea?.IsStatic == true && tameArea.ReturnType == typeof(void))
				MarkDevTameScope(harmony, tameArea);
			if (Chainloader.PluginInfos.TryGetValue(ProviderCompatibility.Zephyrfit, out var zephyr) && zephyr.Instance)
			{
				var assembly = zephyr.Instance.GetType().Assembly;
				var administration = assembly.GetType("Zephyrfit.Taming.AdministrativeTaming");
				var grant = administration == null ? null : AccessTools.DeclaredMethod(administration, "Grant", new[] { typeof(long), typeof(ZPackage) });
				var nativeTame = administration == null ? null : AccessTools.DeclaredField(administration, "NativeTame");
				if (grant?.IsStatic == true && grant.ReturnType == typeof(void) && nativeTame?.FieldType == typeof(Action<Tameable>) &&
					PatchProcessor.GetOriginalInstructions(grant).Count(i => i.opcode == OpCodes.Ldsfld && Equals(i.operand, nativeTame)) == 1)
					MarkDevTameScope(harmony, grant);
				else Plugin.Log.LogWarning("Zephyrfit administrative tame did not match the Companion test-tame hook.");
				var texts = assembly.GetType("Zephyrfit.Taming.Texts");
				var translate = texts == null ? null : AccessTools.DeclaredMethod(texts, "T", new[] { typeof(string), typeof(string) });
				if (translate?.IsStatic == true && translate.ReturnType == typeof(string))
					zephyrText = (Func<string, string, string>)Delegate.CreateDelegate(typeof(Func<string, string, string>), translate, false);
			}
			harmony.Patch(consume, prefix: Patch(nameof(ConsumePrefix)), postfix: Patch(nameof(ConsumePostfix)));
			var eat = AccessTools.DeclaredMethod(typeof(MonsterAI), "UpdateConsumeItem", new[] { typeof(Humanoid), typeof(float) });
			if (eat != null) harmony.Patch(eat, transpiler: Patch(nameof(EatTranspiler)));
			harmony.Patch(command, prefix: Patch(nameof(CommandPrefix)), postfix: Patch(nameof(CommandPostfix)));
			if (staffLimit != null) harmony.Patch(staffLimit, transpiler: Patch(nameof(StaffLimitTranspiler)));
			var petHover = Patch(nameof(HoverPostfix));
			petHover.priority = Priority.Last;
			petHover.after = new[] { ProviderCompatibility.Zephyrfit };
			harmony.Patch(hover, postfix: petHover);
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), "GetHoverText"), postfix: Patch(nameof(CharacterHoverPostfix)));
			var crosshair = AccessTools.DeclaredMethod(typeof(Hud), "UpdateCrosshair", new[] { typeof(Player), typeof(float) });
			if (crosshair != null && AccessTools.DeclaredField(typeof(Hud), "m_hoverName")?.FieldType == typeof(TMPro.TextMeshProUGUI))
				harmony.Patch(crosshair, postfix: Patch(nameof(CrosshairPostfix)));
			harmony.Patch(input, postfix: Patch(nameof(InputPostfix)));
			var controllerInput = AccessTools.Method(typeof(PlayerController), "TakeInput", new[] { typeof(bool) });
			var cameraCapture = AccessTools.Method(typeof(GameCamera), "UpdateMouseCapture", Type.EmptyTypes);
			var playerControls = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetControls));
			if (controllerInput == null || controllerInput.ReturnType != typeof(bool) || cameraCapture == null || playerControls == null)
				throw new MissingMethodException("Companion menu input API probe failed.");
			harmony.Patch(controllerInput, prefix: Patch(nameof(ControllerInputPrefix)));
			harmony.Patch(cameraCapture, prefix: Patch(nameof(CameraCapturePrefix)));
			harmony.Patch(playerControls, prefix: new HarmonyMethod(AccessTools.Method(typeof(CreaturePatches), nameof(PlayerControlsPrefix))) { priority = Priority.Last });
			var keyState = AccessTools.DeclaredMethod(typeof(ZInput), "TryGetKeyStateLowLevel");
			if (keyState == null) throw new MissingMethodException("Companion menu mouse input API probe failed.");
			harmony.Patch(keyState, postfix: Patch(nameof(MouseKeyPostfix)));
			foreach (string suffix in new[] { "", "Down", "Up" })
			{
				harmony.Patch(AccessTools.DeclaredMethod(typeof(ZInput), "GetButton" + suffix), postfix: Patch(nameof(BoundButtonPostfix)));
				harmony.Patch(AccessTools.DeclaredMethod(typeof(ZInput), "GetMouseButton" + suffix), postfix: Patch(nameof(MouseButtonPostfix)));
			}
			var mouseLook = AccessTools.Method(typeof(Player), "SetMouseLook", new[] { typeof(Vector2) });
			if (mouseLook != null) harmony.Patch(mouseLook, prefix: Patch(nameof(MouseLookPrefix)));
			var menuUpdate = AccessTools.Method(typeof(Menu), "Update", Type.EmptyTypes);
			if (menuUpdate != null) harmony.Patch(menuUpdate, prefix: Patch(nameof(NativeMenuPrefix)));
			var chatUpdate = AccessTools.DeclaredMethod(typeof(Chat), "Update", Type.EmptyTypes);
			if (chatUpdate != null) harmony.Patch(chatUpdate, prefix: Patch(nameof(ChatInputPrefix)));
			var scroll = AccessTools.Method(typeof(ZInput), "GetMouseScrollWheel", Type.EmptyTypes);
			if (scroll != null && scroll.ReturnType == typeof(float)) harmony.Patch(scroll, prefix: Patch(nameof(ScrollPrefix)));
			// Suppress native rename RPC from non-owners where the signature can be verified.
			// Other interactions (feeding, saddles, damage) are not protected in this prototype.
			var rename = AccessTools.Method(typeof(Tameable), "RPC_SetName", new[] { typeof(long), typeof(string), typeof(string) }) ?? AccessTools.Method(typeof(Tameable), "RPC_SetName", new[] { typeof(long), typeof(string) });
			if (rename != null) harmony.Patch(rename, prefix: Patch(nameof(RenamePrefix)));
			else Plugin.Log.LogWarning("Native rename RPC signature not found; remote rename protection is incomplete.");
			StarLevelNameCompatibility.Install(harmony);
		}
		private static HarmonyMethod Patch(string name) => new HarmonyMethod(AccessTools.Method(typeof(CreaturePatches), name));
		private static void MarkDevTameScope(Harmony harmony, MethodInfo method)
		{
			var prefix = Patch(nameof(DevTamePrefix));
			prefix.priority = Priority.First;
			harmony.Patch(method, prefix: prefix, finalizer: Patch(nameof(DevTameFinalizer)));
		}
		private static bool Managed(Tameable tame) => Plugin.Active && GameAccess.Eligible(tame) && GameAccess.Tamed(GameAccess.Data(tame)) && (!GameAccess.IsSummon(tame) || Plugin.Settings.Summons.Value);
		private static void AwakePrefix(Tameable __instance)
		{
			if (Plugin.Active && Loyalty.BondBroken(GameAccess.Data(__instance))) __instance.m_startsTamed = false;
		}
		private static void AwakePostfix(Tameable __instance)
		{
			if (!Plugin.Active || !GameAccess.Eligible(__instance)) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid()) return;
			NeckRecovery.AddFood(__instance, view.GetZDO());
			Loyalty.RegisterPet(__instance, view);
			TamedProgression.Track(__instance.GetComponent<Character>());
			if (view.IsOwner()) GameAccess.RecordRuntimeTameable(__instance, view.GetZDO());
		}
		private static bool TamePrefix(Tameable __instance, out bool __state)
		{
			var data = Plugin.Active ? GameAccess.Data(__instance) : null;
			__state = data != null && !GameAccess.Tamed(data);
			return !Loyalty.RogueSummon(data);
		}
		private static void DevTamePrefix(out bool __state) { __state = devTaming; devTaming = true; }
		private static void DevTameFinalizer(bool __state) => devTaming = __state;
		private static void TamePostfix(Tameable __instance, bool __state)
		{
			if (!__state) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var data = view.GetZDO();
			GameAccess.RecordRuntimeTameable(__instance, data);
			Loyalty.OnTamed(__instance, data);
			TamedProgression.OnTamed(__instance.GetComponent<Character>(), __instance, devTaming);
		}
		private static void ConsumePrefix(Tameable __instance, ItemDrop __0, out (bool NeckMeal, (long Feeder, long Previous) TamingMeal, long BondFeeder, long FedBefore) __state)
			=> __state = (NeckRecovery.WillHealFromMeal(__instance), TamingExperience.BeforeFeed(__instance, __0),
				Plugin.Active && __instance.IsHungry() ? TamingExperience.FoodDropper(__0) : 0L,
				Plugin.Active ? GameAccess.Data(__instance)?.GetLong(ZDOVars.s_tameLastFeeding, 0L) ?? 0L : 0L);
		private static void ConsumePostfix(Tameable __instance, (bool NeckMeal, (long Feeder, long Previous) TamingMeal, long BondFeeder, long FedBefore) __state)
		{
			TamingExperience.EndMeal();
			if (!Plugin.Active) return;
			if (__state.NeckMeal) NeckRecovery.HealFromMeal(__instance);
			Loyalty.Feed(__instance, __state.BondFeeder);
			TamingExperience.AfterFeed(__instance, __state.TamingMeal);
			var data = GameAccess.Data(__instance);
			if (data?.IsOwner() == true && data.GetLong(ZDOVars.s_tameLastFeeding, 0L) > __state.FedBefore)
			{
				CompanionActivity.Interrupt(data);
				if (TamedProgression.ShadowEnabled) TamedProgression.Observe(__instance.GetComponent<Character>(),data)?.Meal(data.GetLong(ZDOVars.s_tameLastFeeding),data,__state.BondFeeder);
				Loyalty.BeginRetaming(__instance, data);
				if (!GameAccess.Tamed(data) || __instance.GetComponent<Growup>())
					TamedProgression.RememberCare(data, __state.BondFeeder);
				CreatureTraining.Award(data, 2f, TrainingActivity.Discipline);
				if (__state.BondFeeder != 0L && CompanionNetwork.SpecializationEnabled)
					CompanionNetwork.ReportSpecializationCare(data, __state.BondFeeder, SpecializationActivity.Feeding);
			}
		}
		private static IEnumerable<CodeInstruction> EatTranspiler(IEnumerable<CodeInstruction> source)
		{
			var remove = AccessTools.DeclaredMethod(typeof(ItemDrop), nameof(ItemDrop.RemoveOne), Type.EmptyTypes);
			var replace = AccessTools.DeclaredMethod(typeof(TamingExperience), nameof(TamingExperience.EatOne));
			var code = source.ToList();
			if (code.Count(i => i.Calls(remove)) != 1)
			{
				Plugin.Log.LogWarning("Food attribution may be unavailable for consumed stacks: native eat layout changed.");
				return code;
			}
			var call = code.Single(i => i.Calls(remove));
			call.opcode = OpCodes.Call;
			call.operand = replace;
			return code;
		}
		private static bool CheckRide(Sadle __instance,Humanoid __0,bool __1,bool __2,ref bool __result)
		{
			if (!Plugin.Active || __1 || __2 || __0 is not Player p || p!=Player.m_localPlayer ||
				!CompanionNetwork.WeightedFollowers || p.GetDoodadController()!=null) return true;
			var data=GameAccess.Data(__instance.GetCharacter());
			if (data==null || KratyrTamingIntegration.MountAdmissionV1(data,p.GetPlayerID())) return true;
			Plugin.Notify(CompanionNetwork.LocalLocked ? CompanionNetwork.LockMessage : "Claim this mount or have it follow you. Shared rides require an active owner follower.");
			__result=false;
			return false;
		}

		private static bool InteractPrefix(Tameable __instance, Humanoid __0, bool __1, bool __2, ref bool __result, out bool? __state)
		{
			__state = null;
			if (Plugin.Active && Loyalty.BondBroken(GameAccess.Data(__instance))) { __result = false; return false; }
			if (!Managed(__instance)) return true;
			if (__2 && __0 is Player) { __result = false; return false; }
			// Temporarily suppress native E-to-follow while the original pet behavior runs.
			__state = __instance.m_commandable;
			__instance.m_commandable = false;
			return true;
		}
		private static IEnumerable<CodeInstruction> PetMessageTranspiler(IEnumerable<CodeInstruction> source)
		{
			var code = source.ToList();
			var message = AccessTools.DeclaredMethod(typeof(Character), nameof(Character.Message), new[]
				{ typeof(MessageHud.MessageType), typeof(string), typeof(int), typeof(Sprite), typeof(bool) });
			if (message == null || code.Count(i => i.Calls(message)) != 1) return code;
			int index = code.FindIndex(i => i.Calls(message));
			var call = code[index];
			var tame = new CodeInstruction(OpCodes.Ldarg_0);
			call.MoveLabelsTo(tame);
			code.Insert(index, tame);
			call.opcode = OpCodes.Call;
			call.operand = AccessTools.DeclaredMethod(typeof(CreaturePatches), nameof(ShowPetMessage));
			return code;
		}
		private static void ShowPetMessage(Character speaker, MessageHud.MessageType type, string text, int amount, Sprite icon, bool alwaysShow, Tameable tame)
		{
			if (!(speaker is Player player) || !Managed(tame) || !Loyalty.Pet(tame, player))
				speaker.Message(type, text, amount, icon, alwaysShow);
		}
		private static Exception InteractFinalizer(Tameable __instance, bool? __state, Exception __exception)
		{
			if (__state.HasValue) __instance.m_commandable = __state.Value;
			return __exception;
		}
		private static bool CommandPrefix(Tameable __instance, out bool __state)
		{
			__state = false;
			if (CompanionFading.Blocking(__instance)) return false;
			if (Plugin.Active && Loyalty.BondBroken(GameAccess.Data(__instance))) return false;
			if (!Managed(__instance)) return true;
			var data = GameAccess.Data(__instance);
			if (data.GetLong(CompanionState.RevisionKey, 0L) != 0) return false;
			// Keep native staff setup and legacy follow restoration until the first companion command.
			var ai = __instance.GetComponent<MonsterAI>();
			if (!ai || ai.GetFollowTarget()) return false;
			bool summon = GameAccess.IsSummon(__instance, data);
			bool hasAssignment = GameAccess.SavedFollow(data).Length != 0;
			__state = summon && !hasAssignment && CompanionNetwork.TracksSummons;
			return summon || hasAssignment;
		}
		private static void CommandPostfix(Tameable __instance, long __0, ZDOID __1, bool __state)
		{
			if (!__state) return;
			var view = GameAccess.View(__instance);
			if (!view || !view.IsValid() || !view.IsOwner()) return;
			var ai = __instance.GetComponent<MonsterAI>();
			var data = view.GetZDO();
			var target = ai ? ai.GetFollowTarget() : null;
			var summoner = target ? target.GetComponent<Player>() : null;
			var playerData = GameAccess.Data(summoner);
			if (playerData == null || playerData.m_uid != __1 || playerData.GetOwner() != __0
				|| GameAccess.SavedFollow(data) != summoner.GetPlayerName()) return;
			long owner = summoner.GetPlayerID();
			if (owner == 0) return;
			var state = new CompanionState
			{
				Owner = owner, OwnerName = summoner.GetPlayerName(),
				Summon = 1, Revision = 1, AwaitingSlot = true
			};
			// The native RPC has already checked the staff cap and saved the original summoner.
			GameAccess.ApplyMovement(__instance, null, summon: true, patrol: false);
			data.Set(GameAccess.OriginalSummonerKey, owner);
			state.Write(data);
			GameAccess.RecordRuntimeTameable(__instance, data);
			CompanionNetwork.RequestSummonSlot(data);
		}
		private static IEnumerable<CodeInstruction> StaffLimitTranspiler(IEnumerable<CodeInstruction> instructions)
		{
			var characters = AccessTools.Method(typeof(Character), nameof(Character.GetAllCharacters), Type.EmptyTypes);
			var filter = AccessTools.DeclaredMethod(typeof(CreaturePatches), nameof(StaffReplacementCandidates));
			foreach (var instruction in instructions)
			{
				yield return instruction;
				if (!instruction.Calls(characters)) continue;
				yield return new CodeInstruction(OpCodes.Ldarg_0);
				yield return new CodeInstruction(OpCodes.Call, filter);
			}
		}
		private static List<Character> StaffReplacementCandidates(List<Character> characters, Tameable summon)
		{
			if (!Managed(summon) || !CompanionNetwork.TracksSummons) return characters;
			var data = GameAccess.Data(summon);
			if (!GameAccess.IsSummon(summon, data)) return characters;
			if (data.GetInt(GameAccess.StaffCastLimitKey, 0) > 0) return new List<Character>();
			var ai = summon.GetComponent<MonsterAI>();
			var target = ai.GetFollowTarget();
			var caster = target ? target.GetComponent<Player>() : null;
			long actor = caster ? caster.GetPlayerID() : 0L;
			if (actor == 0L) return characters;
			string name = caster.GetPlayerName();
			string legacyName = GameAccess.UniqueNativeName(name, actor) ? name : "";
			string family = summon.GetComponent<Character>().m_name;
			var allowed = new List<Character>();
			foreach (var character in characters)
			{
				if (!character || character.m_name != family) continue;
				var record = GameAccess.Data(character);
				if (record == data || record != null && GameAccess.SummonedBy(record, actor, legacyName) && GameAccess.IsSummon(record))
					allowed.Add(character);
			}
			return allowed;
		}
		private static bool RenamePrefix(Tameable __instance, long __0)
		{
			if (!Managed(__instance)) return true;
			var record = GameAccess.Data(__instance);
			long summoner = GameAccess.SummonerId(record);
			long owner = summoner != 0 ? summoner : record.GetLong(CompanionState.OwnerKey, 0L);
			if (owner == 0) return true;
			// Resolve RPC sender using its player ZDO when available. For the local owner,
			// native RPC sender equals the local ZDO session. Fail closed on unknown sender.
			// Player objects carry their simulation peer ID even on non-host clients.
			foreach (var player in Player.GetAllPlayers())
			{
				if (!player) continue;
				var data = player.GetComponent<ZNetView>()?.GetZDO();
				if (data != null && data.GetOwner() == __0 && player.GetPlayerID() == owner) return true;
			}
			if (ZNet.instance == null || !ZNet.instance.IsServer()) return false;
			var peer = ZNet.instance.GetPeers().FirstOrDefault(p => p.m_uid == __0);
			return peer != null && GameAccess.PlayerId(ZDOMan.instance.GetZDO(peer.m_characterID)) == owner;
		}
		private static void HoverPostfix(Tameable __instance, ref string __result)
		{
			if (ReplaceConstructHover(__instance, ref __result)) return;
			var localization = Localization.instance;
			string fading = CompanionFading.Hover(GameAccess.Data(__instance), Player.m_localPlayer);
			if (fading != null)
			{
				string text = FadingPatches.RedName(HoverSafe(__instance.GetComponent<Character>().GetHoverName())) + "\n" + fading;
				if (Plugin.Active && Plugin.Settings.Hover.Value) text += CompanionMenu.CreatureShortcutHints();
				__result = localization == null ? text : localization.Localize(text);
				return;
			}
			if (Plugin.Active && __instance.IsTamed() && !string.IsNullOrEmpty(__result))
			{
				AddNickname(__instance, ref __result);
				if (Managed(__instance)) RemoveRenameHint(localization, ref __result);
			}
			if (zephyrText != null && localization != null && !string.IsNullOrEmpty(__result) && Managed(__instance))
			{
				string use = localization.Localize("\n[<color=yellow>$KEY_Use</color>] ");
				bool following = GameAccess.SavedFollow(GameAccess.Data(__instance)).Length != 0;
				string command = zephyrText(following ? "Rester" : "Suivre", following ? "Stay" : "Follow");
				int start = __result.IndexOf(use + command + "\n", StringComparison.Ordinal);
				if (start >= 0)
					__result = __result.Remove(start + use.Length, command.Length)
						.Insert(start + use.Length, localization.Localize("$hud_pet"));
			}
			AppendHover(__instance, __instance, ref __result);
		}
		private static void AddNickname(Tameable tame, ref string text)
		{
			var data = GameAccess.Data(tame);
			bool hide = CreatureNames.ModifiersHidden(data);
			if (data == null || !hide && data.GetString(ZDOVars.s_tamedName, "").Length == 0) return;
			string nickname = tame.GetText().Trim();
			if (nickname.Length == 0 && !hide) return;
			int endOfName = text.IndexOf('\n');
			if (endOfName < 0) endOfName = text.Length;
			if (endOfName == 0) return;
			var creature = tame.GetComponent<Character>();
			string display = creature ? creature.GetHoverName() : nickname;
			if (string.IsNullOrEmpty(display)) display = nickname;
			if (nickname.Length > 0 && display.IndexOf(nickname, StringComparison.OrdinalIgnoreCase) < 0) display = nickname + " · " + display;
			int status = text.LastIndexOf(" (", endOfName - 1, endOfName, StringComparison.Ordinal);
			if (status <= 0 || text[endOfName - 1] != ')') status = endOfName;
			text = HoverSafe(display.Replace('\r', ' ').Replace('\n', ' ')) + text.Substring(status);
		}
		private static void RemoveRenameHint(Localization localization, ref string text)
		{
			string label = localization?.Localize("$hud_rename") ?? "$hud_rename";
			string[] lines = text.Split('\n');
			text = string.Join("\n", lines.Where(line => !line.StartsWith("[", StringComparison.Ordinal)
				|| !line.TrimEnd().EndsWith(" " + label, StringComparison.OrdinalIgnoreCase)));
		}
		private static void CharacterHoverPostfix(Character __instance, ref string __result)
		{
			if (ReplaceConstructHover(__instance, ref __result)) return;
			if (!__instance.GetComponent<Tameable>()) AppendHover(__instance, null, ref __result);
		}

		private static void CrosshairPostfix(Player __0, TMPro.TextMeshProUGUI ___m_hoverName)
		{
			if (!Plugin.Active || !Plugin.Settings.Hover.Value || !Plugin.Settings.Menu.Value || CompanionMenu.IsOpen
				|| !__0 || __0 != Player.m_localPlayer || !___m_hoverName || ___m_hoverName.text.Length != 0
				|| TextViewer.instance && TextViewer.instance.IsVisible()) return;
			var creature = GameAccess.Target(__0);
			if (!CompanionMenu.CanInspectTarget(creature)) return;
			string hints = CompanionMenu.CreatureShortcutHints();
			if (hints.Length > 0) ___m_hoverName.text = HoverSafe(creature.GetHoverName()) + hints;
		}
		private static bool ReplaceConstructHover(Component instance, ref string text)
		{
			if (!Plugin.Active || Construct.Loaded == 0 || !instance.TryGetComponent<Construct>(out var construct)
				|| !Construct.Valid(construct.Data)) return false;
			text = construct.GetHoverText();
			return true;
		}
		private static void AppendHover(Component creature, Tameable tame, ref string text)
		{
			var player = Player.m_localPlayer;
			if (!Plugin.Active || !Plugin.Settings.Hover.Value || !player || CompanionMenu.IsOpen) return;
			var animal = tame ? tame.GetComponent<Character>() : creature as Character;
			if (!CompanionMenu.CanInspectTarget(animal)) return;
			if (string.IsNullOrEmpty(text)) text = HoverSafe(animal.GetHoverName());
			var data = GameAccess.Data(creature);
			if (!GameAccess.Tamed(data)) { text += CompanionMenu.CreatureShortcutHints(); return; }
			long actor = player.GetPlayerID();
			string nativeFollow = GameAccess.SavedFollow(data);
			var state = GameAccess.ControlState(CompanionState.Read(data), GameAccess.IsSummon(tame, data), nativeFollow, actor, player.GetPlayerName());
			var loyalty = animal ? Loyalty.Display(animal, data) : null;
			if (loyalty.HasValue) text += "\n<color=#e2c28c>Trust " + loyalty.Value + "%</color>";
			if (loyalty.HasValue && CompanionMood.Current(data) != CreatureMood.Normal)
				text += "\n<color=#e2c28c>" + HoverSafe(animal.GetHoverName() + " " + CompanionMood.Text(animal, data)) + "</color>";
			text += "\n<color=#e2c28c>" + HoverSafe(GameAccess.OwnershipText(state)) + "</color>";
			var loan = GameAccess.LoanText(state);
			if (loan.Length != 0) text += "\n<color=#e2c28c>" + HoverSafe(loan) + "</color>";
			text += CompanionMenu.CreatureShortcutHints();
			if (state.Lost) text += "\n<color=#ff7f79>LOST</color>";
			if (!GameAccess.AllowsCommands(tame, state, nativeFollow, actor)) return;
			if (tame) text += CompanionMenu.ClaimHint(animal, player, data, state);
			bool following = state.Controller == actor;
			if (following ? state.CanControl(actor) : !Loyalty.RefusesFollow(data) && state.CanFollow(actor, Plugin.Settings.UnclaimedFollow.Value))
			{
				string action = following ? "Unfollow" : state.Owner != 0 && state.Owner != actor && state.Borrower == 0 ? "Borrow and follow" : "Follow me";
				text += "\n[<color=yellow>" + Plugin.Settings.QuickFollow.Value + "</color>] " + action;
			}
		}
		private static string HoverSafe(string text) => text.Replace('<', '‹').Replace('>', '›');
		private static void InputPostfix(ref bool __result) { if (CompanionMenu.BlocksMovement) __result = false; }
		private static bool ControllerInputPrefix(ref bool __result)
		{
			if (!CompanionMenu.BlocksMovement) return true;
			__result = false; return false;
		}
		private static void PlayerControlsPrefix(Player __instance, ref Vector3 __0, ref bool attack, ref bool attackHold,
			ref bool __3, ref bool __4, ref bool __5, ref bool __6, ref bool __7, ref bool __8, ref bool __9, ref bool __10, ref bool __11)
		{
			if (__instance != Player.m_localPlayer) return;
			if (Construct.OilClick) __5 = __6 = false;
			if (CompanionMenu.BlocksMouseButtons) attack = attackHold = false;
			if (!CompanionMenu.BlocksRenameKeys) return;
			__0 = Vector3.zero;
			attack = attackHold = __3 = __4 = __5 = __6 = __7 = __8 = __9 = __10 = __11 = false;
		}
		private static void BoundButtonPostfix(string __0, ref bool __result)
		{
			if (!__result || !CompanionMenu.BlocksMouseButtons) return;
			if (CompanionMenu.BlocksRenameKeys) { __result = false; return; }
			var action = ZInput.instance?.GetButtonDef(__0)?.ButtonAction;
			if (action == null) return;
			var activeControl = action.activeControl;
			if (activeControl != null)
			{
				if (activeControl.device is Mouse || CompanionMenu.GuideOpen && activeControl is UnityEngine.InputSystem.Controls.KeyControl key &&
					(key.keyCode==Key.Q || key.keyCode==Key.E)) __result = false;
				return;
			}
			var controls = action.controls;
			if (controls.Count == 0) return;
			foreach (var control in controls)
				if (!(control.device is Mouse)) return;
			__result = false;
		}
		private static void MouseButtonPostfix(ref bool __result)
		{
			if (__result && CompanionMenu.BlocksMouseButtons) __result = false;
		}
		private static void MouseKeyPostfix(KeyCode __0, ref bool __result)
		{
			if (__result && (CompanionMenu.BlocksRenameKeys || CompanionMenu.GuideOpen && (__0==KeyCode.Q || __0==KeyCode.E) || __0 >= KeyCode.Mouse0 && __0 <= KeyCode.Mouse6 && CompanionMenu.BlocksMouseButtons))
				__result = false;
		}
		private static bool CameraCapturePrefix()
		{
			if (!CompanionMenu.CapturesCursor) return true;
			CompanionMenu.UnlockCursor(); return false;
		}
		private static void MouseLookPrefix(Player __instance, ref Vector2 __0)
		{
			if (CompanionMenu.BlockInput && __instance == Player.m_localPlayer) __0 = Vector2.zero;
		}
		private static bool NativeMenuPrefix() => !CompanionMenu.BlockInput;
		private static bool ChatInputPrefix() => !CompanionMenu.BlocksRenameKeys;
		private static bool ScrollPrefix(ref float __result)
		{
			if (CompanionMenu.NativeMountInventory || !CompanionMenu.BlockInput) return true;
			__result = 0; return false;
		}
	}
}
