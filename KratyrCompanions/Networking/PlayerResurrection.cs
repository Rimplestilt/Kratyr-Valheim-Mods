using System;
using System.Globalization;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class PlayerResurrection
	{
		internal static PlayerResurrectionConfig Config;
		private static readonly int TokenKey = "KratyrCompanions.DownedPlayer".GetStableHashCode();
		private const string EndKey = "KratyrCompanions.DownedPlayerUntil";
		private const string CooldownKey = "KratyrCompanions.PlayerReviveReady", AppliedKey = "KratyrCompanions.PlayerReviveApplied";
		private const string DownedSave = "Kratyr.DownedPlayer", CooldownSave = "Kratyr.PlayerReviveReady", AppliedSave = "Kratyr.PlayerReviveApplied";
		private static Player tracked;
		private static bool restored, changingHealth, releasing;
		private static float graceUntil, nextPose, releaseStarted = -1f;
		private static long sequence;
		private static Policy remote;
		private static bool receivedPolicy;
		private static string lastPotionSetting;
		private static string[] hostPotions = Array.Empty<string>();
		private static GUIStyle overlay;
		private const string SicknessName = "Kratyr_ResurrectionSickness";
		private static readonly int SicknessHash = SicknessName.GetStableHashCode();
		private static SE_Stats sickness;
		private static float nextSicknessCheck;
		private static double Now => ZNet.instance ? ZNet.instance.GetTimeSeconds() : 0d;
		private static long Seconds => (long)Now;
		private static bool Host => CompanionNetwork.IsHost;
		private static bool KnownPolicy => Host || receivedPolicy;
		private static Policy Current => Host ? HostPolicy() : remote;
		internal static bool CanOfferAlly => Plugin.Active && KnownPolicy && Current.Enabled && Current.Ally && PlayerResurrectionPatches.Available;

		private struct Policy
		{
			internal bool Enabled, Self, Ally, SelfPotion, AllyPotion;
			internal int Window, Cooldown;
			internal float Range, Health, AllyHold;
			internal string[] Potions;
		}

		private static Policy HostPolicy()
		{
			string potionSetting = Config.Potions.Value;
			if (lastPotionSetting != potionSetting)
			{
				lastPotionSetting = potionSetting;
				hostPotions = PlayerResurrectionRules.PotionOrder(potionSetting);
			}
			return new Policy
			{
				Enabled = Config.Enabled.Value && PlayerResurrectionPatches.Available,
				Self = Config.Self.Value, Ally = Config.Ally.Value, SelfPotion = Config.SelfPotion.Value && hostPotions.Length != 0,
				AllyPotion = Config.AllyPotion.Value && hostPotions.Length != 0, Window = Config.DownedSeconds.Value,
				Cooldown = Config.CooldownSeconds.Value, Range = Config.Range.Value, Health = Config.HealthFraction.Value,
				AllyHold = Config.AllyHold.Value, Potions = hostPotions
			};
		}

		internal static void WritePolicy(ZPackage packet)
		{
			var policy = HostPolicy();
			packet.Write(policy.Enabled); packet.Write(policy.Self); packet.Write(policy.Ally);
			packet.Write(policy.SelfPotion); packet.Write(policy.AllyPotion);
			packet.Write(policy.Window); packet.Write(policy.Cooldown); packet.Write(policy.Range); packet.Write(policy.Health);
			packet.Write(policy.AllyHold);
			packet.Write(string.Join(",", policy.Potions));
		}

		internal static void ReadPolicy(ZPackage packet)
		{
			bool first = !receivedPolicy;
			remote = new Policy
			{
				Enabled = packet.ReadBool(), Self = packet.ReadBool(), Ally = packet.ReadBool(),
				SelfPotion = packet.ReadBool(), AllyPotion = packet.ReadBool(), Window = packet.ReadInt(),
				Cooldown = packet.ReadInt(), Range = packet.ReadSingle(), Health = packet.ReadSingle(),
				AllyHold = packet.ReadSingle(),
				Potions = PlayerResurrectionRules.PotionOrder(packet.ReadString())
			};
			receivedPolicy = true;
			if (first && remote.Enabled && !PlayerResurrectionPatches.Available)
				Plugin.Log.LogWarning("The host uses Kratyr player resurrection, but this client cannot use it. Check that the host and clients use the same resurrection provider.");
		}

		internal static void Reset()
		{
			tracked = null;
			restored = changingHealth = releasing = receivedPolicy = false;
			remote = default;
			graceUntil = nextPose = nextSicknessCheck = 0f;
			releaseStarted = -1f;
			ResetAttempts();
			PlayerResurrectionPatches.Reset();
		}

		internal static bool Downed(Player player) => Plugin.Active && DownedToken(GameAccess.Data(player)) != 0L;
		internal static bool IsDownedRecord(ZDO data) => DownedToken(data) != 0L;
		private static long DownedToken(ZDO data) => data?.GetLong(TokenKey, 0L) ?? 0L;
		private static bool InWindow(ZDO data) => DownedToken(data) != 0L && data.GetLong(EndKey, 0L) > Seconds;
		internal static bool BlockHealthChange(Player player) => !changingHealth && Downed(player);
		internal static bool Protected(Player player) => Downed(player)
			|| player == tracked && Plugin.Active && Time.unscaledTime < graceUntil;
		private static bool PressedUse() => ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("JoyUse");
		private static bool HoldingUse() => ZInput.GetButton("Use") || ZInput.GetButton("JoyUse");
		private static bool HoldingRun() => ZInput.GetButton("Run") || ZInput.GetButton("JoyRun");
		private static bool InputBlocked => CompanionMenu.BlockInput || CompanionMenu.NativeUiOpen();
		private static long Ticket() => sequence = Math.Max(sequence + 1L, DateTime.UtcNow.Ticks);
		private static string WorldKey(string key) => key + "." + ZNet.instance.GetWorldUID().ToString(CultureInfo.InvariantCulture);

		internal static bool TryDown(Player player)
		{
			if (!Plugin.Active || releasing || !player || player != Player.m_localPlayer || player.IsDead() || !KnownPolicy
				|| !PlayerResurrectionPatches.Available || GameAccess.Data(player) is not ZDO data || !data.IsOwner()) return false;
			var policy = Current;
			if (!policy.Enabled) return false;
			Restore(player, data, policy);
			if (DownedToken(data) != 0L) return true;
			if (player.GetHealth() > 0f) return false;
			if (!PlayerResurrectionRules.CanDown(true, DownedToken(data), data.GetLong(CooldownKey, 0L), Seconds, policy.Cooldown))
			{
				if (PlayerResurrectionRules.Remaining(data.GetLong(CooldownKey, 0L), Seconds, policy.Cooldown) > 0L)
					Plugin.Log.LogDebug($"{player.GetPlayerName()} cannot be revived while Resurrection Sickness is active.");
				return false;
			}
			EnterDowned(player, data, Ticket(), Seconds + policy.Window);
			CompanionMenu.Close();
			Message(player, "You are downed. You can still be revived.");
			Plugin.Log.LogInfo($"{player.GetPlayerName()} entered the Downed state for {policy.Window}s.");
			return true;
		}

		private static void EnterDowned(Player player, ZDO data, long token, long end)
		{
			data.Set(TokenKey, token);
			data.Set(EndKey, end);
			player.m_customData[WorldKey(DownedSave)] = FormattableString.Invariant($"{token}:{end}");
			PlayerResurrectionPatches.ClearNativeDeath(player);
			SetHealth(player, 1f);
			PlayerResurrectionPatches.StopActions(player);
			if (InventoryGui.instance) InventoryGui.instance.Hide();
			player.GetSEMan()?.RemoveAllStatusEffects(true);
			nextPose = 0f;
			releaseStarted = -1f;
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		private static void Restore(Player player, ZDO data, Policy policy)
		{
			if (tracked != player)
			{
				tracked = player;
				restored = false;
				graceUntil = 0f;
			}
			if (restored || Seconds <= 0L || !KnownPolicy) return;
			restored = true;
			string cooldownKey = WorldKey(CooldownSave);
			if (player.m_customData.TryGetValue(cooldownKey, out string expiration)
				&& long.TryParse(expiration, NumberStyles.None, CultureInfo.InvariantCulture, out long end))
			{
				long remaining = PlayerResurrectionRules.Remaining(end, Seconds, policy.Cooldown);
				if (remaining > 0L)
				{
					data.Set(CooldownKey, Seconds + remaining);
					player.m_customData[cooldownKey] = (Seconds + remaining).ToString(CultureInfo.InvariantCulture);
				}
				else player.m_customData.Remove(cooldownKey);
			}
			if (player.m_customData.TryGetValue(WorldKey(AppliedSave), out string application)) data.Set(AppliedKey, application);
			if (!player.m_customData.TryGetValue(WorldKey(DownedSave), out string pending) || !ReadPair(pending, out long token, out long until)) return;
			EnterDowned(player, data, token, Math.Min(until, Seconds + policy.Window));
		}

		internal static void Update()
		{
			var player = Player.m_localPlayer;
			if (!player || player.IsDead() || !KnownPolicy || GameAccess.Data(player) is not ZDO data || !data.IsOwner()) return;
			var policy = Current;
			bool available = PlayerResurrectionPatches.Available;
			if (available)
			{
				Restore(player, data, policy);
				if (Time.unscaledTime >= nextSicknessCheck)
				{
					nextSicknessCheck = Time.unscaledTime + 0.5f;
					SyncSickness(player, data, policy);
				}
			}
			UpdateAllyAttempt(player);
			if (DownedToken(data) == 0L)
			{
				if (!InputBlocked && CanOfferAlly && PressedUse() && AimedPatient(player) is Player patient)
					TryAlly(player, patient);
				return;
			}
			if (!policy.Enabled || !available || !InWindow(data))
			{
				if (available) GiveUp(player, data);
				else EndDowned(player, data);
				return;
			}
			player.SetMoveDir(Vector3.zero);
			if (Time.unscaledTime >= nextPose && !player.InEmote())
			{
				nextPose = Time.unscaledTime + 0.5f;
				player.StartEmote("sit", false);
			}
			if (InputBlocked || !HoldingRun() || !HoldingUse()) releaseStarted = -1f;
			else if (releaseStarted < 0f) releaseStarted = Time.unscaledTime;
			else if (Time.unscaledTime - releaseStarted >= 2f)
			{
				GiveUp(player, data);
				return;
			}
			if (InputBlocked || HoldingRun() || !PressedUse()) return;
			if (!policy.Self) { Message(player, "Self-revival is disabled."); return; }
			if (!PayPotion(player, policy, policy.SelfPotion, out _)) return;
			Revive(player, data, policy, 0L, 0L);
		}

		private static void GiveUp(Player player, ZDO data)
		{
			EndDowned(player, data);
			releasing = true;
			try { PlayerResurrectionPatches.Release(player); }
			finally { releasing = false; }
		}

		private static void SetHealth(Player player, float health)
		{
			changingHealth = true;
			try { player.SetHealth(health); }
			finally { changingHealth = false; }
		}

		private static void EndDowned(Player player, ZDO data)
		{
			data.Set(TokenKey, 0L);
			data.Set(EndKey, 0L);
			player.m_customData.Remove(WorldKey(DownedSave));
			PlayerResurrectionPatches.EndPose(player);
			releaseStarted = -1f;
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		private static void Revive(Player player, ZDO data, Policy policy, long actor, long ticket)
		{
			if (ticket != 0L)
			{
				string applied = FormattableString.Invariant($"{actor}:{ticket}");
				data.Set(AppliedKey, applied);
				player.m_customData[WorldKey(AppliedSave)] = applied;
			}
			long ready = Seconds + policy.Cooldown;
			data.Set(CooldownKey, ready);
			player.m_customData[WorldKey(CooldownSave)] = ready.ToString(CultureInfo.InvariantCulture);
			PlayerResurrectionPatches.ClearNativeDeath(player);
			SetHealth(player, Mathf.Min(player.GetMaxHealth(), Mathf.Max(1f, player.GetMaxHealth() * policy.Health)));
			graceUntil = Time.unscaledTime + 3f;
			EndDowned(player, data);
			Kratyr.EquipmentEffects.Refresh(player);
			SyncSickness(player, data, policy);
			Message(player, policy.Cooldown > 0 ? $"Revived · revival cooldown {Duration(policy.Cooldown)}" : "Revived");
		}

		private static void SyncSickness(Player player, ZDO data, Policy policy)
		{
			var effects = player.GetSEMan();
			if (effects == null) return;
			long remaining = policy.Enabled ? PlayerResurrectionRules.Remaining(data.GetLong(CooldownKey, 0L), Seconds, policy.Cooldown) : 0L;
			var effect = effects.GetStatusEffect(SicknessHash);
			if (remaining <= 0L)
			{
				if (effect) effects.RemoveStatusEffect(SicknessHash, true);
				return;
			}
			if (!effect)
			{
				if (!sickness)
				{
					var iconSource = ObjectDB.instance ? ObjectDB.instance.GetStatusEffect("CorpseRun".GetStableHashCode()) : null;
					if (!iconSource || !iconSource.m_icon) return;
					sickness = ScriptableObject.CreateInstance<SE_Stats>();
					sickness.name = SicknessName;
					sickness.m_name = "Resurrection Sickness";
					sickness.m_tooltip = "A lethal hit will cause a normal death until Resurrection Sickness wears off.";
					sickness.m_icon = iconSource.m_icon;
				}
				effect = effects.AddStatusEffect(sickness);
			}
			if (effect && Mathf.Abs(effect.GetRemaningTime() - remaining) > 1f)
			{
				effect.m_ttl = remaining;
				effect.ResetTime();
			}
		}

		private static bool PayPotion(Player player, Policy policy, bool required, out string used)
		{
			used = "";
			if (!required) return true;
			var inventory = player.GetInventory();
			var selected = FindPotion(inventory, policy);
			if (selected == null || !inventory.RemoveItem(selected, 1))
			{
				Message(player, "You need an eligible health mead to revive.");
				return false;
			}
			used = Utils.GetPrefabName(selected.m_dropPrefab);
			return true;
		}

		private static ItemDrop.ItemData FindPotion(Inventory inventory, Policy policy)
		{
			ItemDrop.ItemData selected = null;
			PlayerResurrectionRules.FirstAvailable(policy.Potions, prefab =>
			{
				selected = inventory.GetAllItems().Find(item => item.m_stack > 0 && item.m_dropPrefab
					&& string.Equals(Utils.GetPrefabName(item.m_dropPrefab), prefab, StringComparison.Ordinal));
				return selected != null;
			});
			return selected;
		}

		private static string Duration(long time) => $"{time / 60}:{time % 60:D2}";
		private static void Message(Player player, string message) { if (player) player.Message(MessageHud.MessageType.Center, message); }
		private static bool ReadPair(string text, out long first, out long second)
		{
			first = second = 0L;
			int separator = text?.IndexOf(':') ?? -1;
			return separator > 0 && long.TryParse(text.Substring(0, separator), NumberStyles.None, CultureInfo.InvariantCulture, out first)
				&& first > 0L && long.TryParse(text.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out second);
		}

		internal static string Hover(Player target)
		{
			var data = GameAccess.Data(target);
			long left = PlayerResurrectionRules.Remaining(data?.GetLong(EndKey, 0L) ?? 0L, Seconds, 1800);
			string text = $"{target.GetPlayerName()} · <color=#ff9b85>Downed {Duration(left)}</color>";
			if (CanOfferAlly && Player.m_localPlayer && !Downed(Player.m_localPlayer))
				text += "\nHold [<color=yellow><b>$KEY_Use</b></color>] to revive" + (Current.AllyPotion ? " (1 health mead)" : "");
			return Localization.instance?.Localize(text) ?? text;
		}

		private static int sightMask;
		private static Player AimedPatient(Player player)
		{
			if (GameAccess.Target(player) is Player hovered && hovered != player && InWindow(GameAccess.Data(hovered))) return hovered;
			if (!GameCamera.instance) return null;
			var camera = GameCamera.instance.transform;
			Vector3 position = camera.position;
			float best = 0.25f;
			Player nearest = null;
			if (sightMask == 0) sightMask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");
			foreach (var candidate in Player.GetAllPlayers())
			{
				if (!candidate || candidate == player || candidate.IsDead() || !InWindow(GameAccess.Data(candidate))
					|| !InRange(player.transform.position, candidate.transform.position, Current.Range)) continue;
				Vector3 center = candidate.transform.position + Vector3.up * 0.6f;
				Vector3 offset = center - position;
				float depth = Vector3.Dot(camera.forward, offset);
				float distance = (offset - camera.forward * depth).sqrMagnitude;
				if (depth <= 0f || distance >= best || Physics.Linecast(position, center, sightMask, QueryTriggerInteraction.Ignore)) continue;
				best = distance;
				nearest = candidate;
			}
			return nearest;
		}

		private static void DrawAllyAttempt(Player player)
		{
			if (!player || player.IsDead() || !CanOfferAlly || InputBlocked) return;
			string text;
			if (draft != null)
			{
				float progress = Mathf.Clamp01((Time.unscaledTime - draftStarted) / Current.AllyHold);
				text = progress < 1f ? $"Reviving · {progress:P0}" : "Finishing revival…";
			}
			else if (pending != null) text = "Finishing revival…";
			else
			{
				if (Time.unscaledTime >= nextAim)
				{
					nextAim = Time.unscaledTime + 0.15f;
					aimedPatient = AimedPatient(player);
				}
				if (!aimedPatient || !InWindow(GameAccess.Data(aimedPatient))) return;
				text = Hover(aimedPatient);
			}
			DrawNotice(text, 54f);
		}

		internal static void Draw()
		{
			var player = Player.m_localPlayer;
			if (Event.current.type != EventType.Repaint) return;
			if (!Downed(player)) { DrawAllyAttempt(player); return; }
			long left = PlayerResurrectionRules.Remaining(GameAccess.Data(player).GetLong(EndKey, 0L), Seconds, 1800);
			var policy = Current;
			string prompt = policy.Self ? (policy.SelfPotion ? "[$KEY_Use] Revive (1 health mead)" : "[$KEY_Use] Revive") + "\n" : "";
			string release = releaseStarted >= 0f ? $"Releasing in {Mathf.Max(0f, 2f - (Time.unscaledTime - releaseStarted)):0.0}s"
				: "Hold [$KEY_Run] + [$KEY_Use] to give up";
			DrawNotice($"<b><color=#ff9b85>Downed · {Duration(left)}</color></b>\n{prompt}{release}", 76f);
		}

		private static void DrawNotice(string text, float height)
		{
			var safe = Screen.safeArea;
			float width = Mathf.Min(420f, safe.width - 20f);
			var bounds = new Rect(safe.center.x - width / 2f, Screen.height - safe.center.y + 42f, width, height);
			overlay ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 15, richText = true, wordWrap = true };
			overlay.normal.textColor = CompanionPalette.Highlight;
			CompanionPalette.Fill(bounds, CompanionPalette.Menu.Dark);
			CompanionPalette.Outline(bounds, FadingPatches.FadingNameColor);
			GUI.Label(bounds, Localization.instance?.Localize(text) ?? text, overlay);
		}
	}
}
