using System;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class RecallContent
	{
		internal const string Staff = "Kratyr_StaffRecall", Monument = "Kratyr_RecallMonument", Bank = "Kratyr_RecallBank";
		internal const string StaffName = "$kratyr_recall_staff";
		internal const string CoreItem = "SurtlingCore", CoreName = "$item_surtlingcore";
		private const string ExpandWorldPrefabs = "expand_world_prefabs";
		private const string CooldownKey = "KratyrCompanions.RecallCooldown", SicknessKey = "KratyrCompanions.MagicSickness";
		internal static readonly int StaffHash = Staff.GetStableHashCode(), MonumentHash = Monument.GetStableHashCode(), BankHash = Bank.GetStableHashCode();
		private static readonly int SicknessHash = "Kratyr_MagicSickness".GetStableHashCode();
		private static Action<ZDO, long> delayedSectorOwner;
		internal static bool Registered { get; private set; }
		internal static bool SummonLedgerReady { get; private set; }
		internal static bool FadingLedgerReady { get; private set; }
		internal static long Now => DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond;

		internal static void Install(Harmony harmony)
		{
			PrefabManager.OnVanillaPrefabsAvailable += Register;
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.StartAttack), new[] { typeof(Character), typeof(bool) }),
				prefix: new HarmonyMethod(typeof(RecallContent), nameof(StaffAttack)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZDOMan), "ReleaseNearbyZDOS", new[] { typeof(Vector3), typeof(long) }),
				transpiler: new HarmonyMethod(typeof(RecallContent), nameof(PinBankOwnership)) { after = new[] { ExpandWorldPrefabs } });
			harmony.Patch(AccessTools.DeclaredMethod(typeof(ZDOMan), "HandleDestroyedZDO"),
				postfix: new HarmonyMethod(typeof(RecallContent), nameof(OnDestroyed)));
		}

		private static void Register()
		{
			try
			{
				LocalizationManager.Instance.GetLocalization().AddTranslation("English", new Dictionary<string, string>
				{
					["kratyr_recall_staff"] = "Staff of Recall",
					["kratyr_recall_staff_description"] = "Calls your distant followers. Powered by health and Eitr. Afflicts you with Magic Sickness."
				});
				var staff = new CustomItem(Staff, "StaffSkeleton", new ItemConfig
				{
					Name = StaffName, Description = "$kratyr_recall_staff_description",
					CraftingStation = "forge", RepairStation = "forge", MinStationLevel = 1,
					Requirements = new[]
					{
						new RequirementConfig(CoreItem, 5, 0), new RequirementConfig("ElderBark", 20, 1),
						new RequirementConfig("Iron", 10, 0), new RequirementConfig("Crystal", 20, 1),
						new RequirementConfig("Upgrader0Weapon", 1, 0)
					}
				});
				var shared = staff.ItemDrop.m_itemData.m_shared;
				shared.m_maxQuality = RecallRules.MaxQuality;
				shared.m_skillType = Skills.SkillType.BloodMagic;
				shared.m_upgradeChance = 1f;
				shared.m_breakChance = 0f;
				shared.m_successUpgradeSteps = 1;
				shared.m_useDurability = false;
				shared.m_damages = shared.m_damagesPerLevel = default;
				shared.m_projectileToolTip = false;
				shared.m_attack.m_attackEitr = Plugin.Settings.RecallEitrCost.Value;
				shared.m_attack.m_attackHealth = Plugin.Settings.RecallHealthCost.Value;
				shared.m_attack.m_attackHealthPercentage = 0f;
				staff.Recipe.Recipe.m_resources[4].m_upgraderResource = true;

				var monument = new CustomPiece(Monument, "guard_stone", new PieceConfig
				{
					Name = "Creature Recall Monument", Description = "Spend stored Surtling Cores to call your claimed companions and summons.",
					PieceTable = PieceTables.Hammer, Category = "Misc", CraftingStation = "forge",
					Requirements = new[]
					{
						new RequirementConfig("Iron", 20, 0, true), new RequirementConfig("Stone", 50, 0, true),
						new RequirementConfig(CoreItem, 10, 0, true), new RequirementConfig("ElderBark", 20, 0, true)
					}
				});
				UnityEngine.Object.DestroyImmediate(monument.PiecePrefab.GetComponent<PrivateArea>());
				monument.PiecePrefab.AddComponent<RecallMonument>();

				var bank = PrefabManager.Instance.CreateEmptyPrefab(Bank, true);
				UnityEngine.Object.DestroyImmediate(bank.GetComponent<Collider>());
				UnityEngine.Object.DestroyImmediate(bank.GetComponent<Renderer>());
				UnityEngine.Object.DestroyImmediate(bank.GetComponent<MeshFilter>());
				bank.GetComponent<ZNetView>().m_persistent = true;
				PrefabManager.Instance.AddPrefab(bank);
				var lifetime = PrefabManager.Instance.CreateEmptyPrefab(SummonLifetime.Ledger, true);
				UnityEngine.Object.DestroyImmediate(lifetime.GetComponent<Collider>());
				UnityEngine.Object.DestroyImmediate(lifetime.GetComponent<Renderer>());
				UnityEngine.Object.DestroyImmediate(lifetime.GetComponent<MeshFilter>());
				lifetime.GetComponent<ZNetView>().m_persistent = true;
				PrefabManager.Instance.AddPrefab(lifetime);
				SummonLedgerReady = true;
				var fading = PrefabManager.Instance.CreateEmptyPrefab(CompanionFading.LedgerPrefab, true);
				UnityEngine.Object.DestroyImmediate(fading.GetComponent<Collider>());
				UnityEngine.Object.DestroyImmediate(fading.GetComponent<Renderer>());
				UnityEngine.Object.DestroyImmediate(fading.GetComponent<MeshFilter>());
				fading.GetComponent<ZNetView>().m_persistent = true;
				PrefabManager.Instance.AddPrefab(fading);
				FadingLedgerReady = true;
				var essence = PrefabManager.Instance.CreateEmptyPrefab(SoulEssence.LedgerPrefab, true);
				UnityEngine.Object.DestroyImmediate(essence.GetComponent<Collider>());
				UnityEngine.Object.DestroyImmediate(essence.GetComponent<Renderer>());
				UnityEngine.Object.DestroyImmediate(essence.GetComponent<MeshFilter>());
				essence.GetComponent<ZNetView>().m_persistent = true;
				PrefabManager.Instance.AddPrefab(essence);
				SoulEssence.Ready = true;
				var sickness = ScriptableObject.CreateInstance<SE_Stats>();
				sickness.name = "Kratyr_MagicSickness";
				sickness.m_name = "Magic Sickness";
				sickness.m_tooltip = "Health and Eitr regenerate at 10% of their usual rate.";
				sickness.m_icon = staff.ItemDrop.m_itemData.GetIcon();
				sickness.m_ttl = RecallRules.Sickness(1);
				sickness.m_healthRegenMultiplier = sickness.m_eitrRegenMultiplier = 0.10f;
				ItemManager.Instance.AddStatusEffect(new CustomStatusEffect(sickness, false));
				Registered = ItemManager.Instance.AddItem(staff) && PieceManager.Instance.AddPiece(monument);
				if (Registered) Plugin.Log.LogInfo("Staff of Recall and Creature Recall Monument registered.");
				else Plugin.Log.LogWarning("Could not register both recall items.");
			}
			catch (Exception ex) { Plugin.Log.LogError("Recall content registration: " + ex); }
			finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
		}

		private static bool StaffAttack(Humanoid __instance, bool __1, ref bool __result)
		{
			if (!Plugin.Active || !(__instance is Player player) || player != Player.m_localPlayer || !IsStaff(player.GetCurrentWeapon())) return true;
			__result = false;
			if (!__1 && !player.IsDead() && !player.IsTeleporting() && !CompanionMenu.BlockInput) RecallNetwork.CastStaff(player);
			return false;
		}
		internal static bool IsStaff(ItemDrop.ItemData item) => item?.m_shared?.m_name == StaffName;

		private static IEnumerable<CodeInstruction> PinBankOwnership(IEnumerable<CodeInstruction> instructions)
		{
			var setOwner = typeof(ZDO).GetMethod(nameof(ZDO.SetOwner), new[] { typeof(long) });
			const BindingFlags wrapper = BindingFlags.Static | BindingFlags.NonPublic;
			var setNative = typeof(RecallContent).GetMethod(nameof(SetSectorOwner), wrapper);
			var setDelayed = typeof(RecallContent).GetMethod(nameof(SetDelayedSectorOwner), wrapper);
			var code = new List<CodeInstruction>(instructions);
			int matched = 0;
			foreach (var instruction in code)
			{
				if (instruction.Calls(setOwner)) instruction.operand = setNative;
				else if (instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo method &&
					method.IsStatic && method.ReturnType == typeof(void) && method.Name == "ReleaseSetOwner" &&
					method.DeclaringType?.FullName == "ExpandWorld.Prefab.DelayedOwner" &&
					method.DeclaringType.Assembly.GetName().Name == "ExpandWorldPrefabs")
				{
					if (delayedSectorOwner == null)
					{
						var parameters = method.GetParameters();
						if (parameters.Length != 2 || parameters[0].ParameterType != typeof(ZDO) ||
							parameters[1].ParameterType != typeof(long)) continue;
						delayedSectorOwner = (Action<ZDO, long>)method.CreateDelegate(typeof(Action<ZDO, long>));
					}
					instruction.operand = setDelayed;
				}
				else continue;
				instruction.opcode = OpCodes.Call;
				matched++;
			}
			if (matched == 0) Plugin.Log.LogWarning("Recall bank ownership guard found no supported sector ownership calls.");
			return code;
		}
		private static void SetSectorOwner(ZDO data, long owner)
		{
			if (!HostLedger(data)) data.SetOwner(owner);
		}
		private static void SetDelayedSectorOwner(ZDO data, long owner)
		{
			if (!HostLedger(data)) delayedSectorOwner(data, owner);
		}
		private static bool HostLedger(ZDO data)
		{
			int prefab = data.GetPrefab();
			return prefab == BankHash || prefab == SummonLifetime.LedgerHash || prefab == CompanionFading.LedgerHash || prefab == SoulEssence.LedgerHash;
		}
		private static void OnDestroyed(ZDOID __0)
		{
			RecallNetwork.MonumentDestroyed(__0);
		}

		internal static long CooldownUntil(Player player) => ReadTime(player, CooldownKey);
		internal static void FinishCast(Player player, int cooldown, int sickness)
		{
			WriteTime(player, CooldownKey, Now + cooldown);
			WriteTime(player, SicknessKey, Now + sickness);
			RestoreSickness(player);
		}
		internal static void RestoreSickness(Player player)
		{
			if (!player || player.IsDead()) return;
			long remaining = ReadTime(player, SicknessKey) - Now;
			var effects = player.GetSEMan();
			if (remaining > 0 && !effects.HaveStatusEffect(SicknessHash))
			{
				var sickness = effects.AddStatusEffect(SicknessHash);
				if (sickness) sickness.m_ttl = remaining;
			}
		}

		private static long ReadTime(Player player, string key) =>
			player.m_customData.TryGetValue(key, out var value) && long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result) ? result : 0L;
		private static void WriteTime(Player player, string key, long time) => player.m_customData[key] = time.ToString(CultureInfo.InvariantCulture);
	}

	public sealed class RecallMonument : MonoBehaviour, Interactable, Hoverable
	{
		public string GetHoverName() => "Creature Recall Monument";
		public float GetHoverOffset() => 0f;
		public string GetHoverText() => Localization.instance.Localize(GetHoverName() + "\n[<color=yellow><b>$KEY_Use</b></color>] Choose companions");
		public bool Interact(Humanoid user, bool hold, bool alt)
		{
			if (!Plugin.Active || hold || user != Player.m_localPlayer || !Plugin.Settings.Menu.Value) return false;
			var data = GameAccess.Data(this);
			if (data == null || !PrivateArea.CheckAccess(transform.position, 0f, true, false)) return false;
			CompanionMenu.OpenMonument(data.m_uid);
			return true;
		}
		public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
	}
}
