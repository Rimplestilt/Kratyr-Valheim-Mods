using System;
using System.Linq;
using System.Collections.Generic;
using BepInEx;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CommandStaff
	{
		internal const string Prefab = "Kratyr_CommandStaff";
		internal const string Oath=Prefab+"_Oathmark";
		private const string Name = "$kratyr_command_staff";
		private static readonly int PrefabHash = Prefab.GetStableHashCode();
		private const float VerticalMarkThreshold = 0.9961947f; // cos(5 degrees)
		private static readonly Color32 SummonMark = new Color32(203, 139, 255, 255), BeastMark = new Color32(126, 249, 136, 255),
			EnemyTameMark = new Color32(205, 109, 86, 255);
		internal static readonly Color32 ObjectMark = new Color32(113, 235, 212, 255);
		private static readonly List<(ZDOID Id, MarkKind Kind, Vector3? Surface)> marks = new List<(ZDOID, MarkKind, Vector3?)>();
		private static readonly RaycastHit[] hits = new RaycastHit[32];
		private static readonly int aimMask = LayerMask.GetMask("character", "character_net", "character_noenv", "character_ghost", "item", "Default", "Default_small", "static_solid", "terrain", "piece", "piece_nonsolid", "vehicle", "vegetation", "pickable");
		internal static readonly int GroundLayers = LayerMask.GetMask("terrain", "Default", "Default_small", "static_solid", "piece");
		private enum MarkKind { Companion, Resource, Chest, Drop, Enemy, Friendly }
		private static Player user;
		private static bool wasAimingUp;
		private static float lastHeld;
		private static bool rightClickPending, rightClickUsedForDodge;
		// Only for retaining existing marks while a client unloads a distant follower.
		// Orders always resolve the live target again through ValidMark and the host.
		private static bool rangeChanged;
		private static readonly Dictionary<ZDOID, (float Range, float Limit, string Name, bool InRange)> markedRanges = new();
		private static float nextPrune, groundMarkUntil;
		private static readonly Dictionary<ZDOID,float> targetExpiry=new();
		internal static void TimeTargetMarks(ZDOID[] targets)
		{
			foreach (var id in targets) targetExpiry[id]=Time.time+TargetPursuit.Duration;
		}
		private static bool PruneMark(Player player,ZDOID id,MarkKind kind)
		{
			if (kind==MarkKind.Companion) return !KeepMark(player,id);
			if (kind!=MarkKind.Enemy) return !ValidMark(player,id,kind);
			if (ValidMark(player,id,kind) && (!targetExpiry.TryGetValue(id,out var end) || Time.time<end)) return false;
			targetExpiry.Remove(id);
			return true;
		}
		private static Vector3 groundMark, groundNormal;

		private static readonly int OathHash=Oath.GetStableHashCode();
		private const string OathName="$kratyr_staff_oath";
		private static string StaffId(ItemDrop.ItemData item) => item?.m_shared?.m_name switch
		{
			Name=>Prefab, OathName=>Oath, _=>null
		};

		internal static bool IsCommandStaff(ItemDrop.ItemData item)
		{
			if(item==null) return false;
			if(item.m_dropPrefab) return item.m_dropPrefab.name is Prefab or Oath;
			return RepairStaff(item);
		}

		// Older crafted items may have the correct shared data but no prefab.
		// Preserve the existing ItemData, including its crafter and dye.
		internal static bool RepairStaff(ItemDrop.ItemData item)
		{
			string id=StaffId(item);
			if(id==null || !ObjectDB.instance) return false;
			var prefab=ObjectDB.instance.GetItemPrefab(id);
			if(!prefab || prefab.name!=id || !prefab.TryGetComponent<ItemDrop>(out var drop) ||
				drop.m_itemData.m_shared.m_name!=item.m_shared.m_name) return false;
			item.m_dropPrefab=prefab;
			return true;
		}

		private static bool BeforeDrop(Humanoid __instance,ItemDrop.ItemData __1,ref bool __result)
		{
			if(__1==null || __1.m_dropPrefab || StaffId(__1)==null || RepairStaff(__1)) return true;
			// Valheim removes the stack before it instantiates the world object.
			__result=false;
			if(__instance==Player.m_localPlayer) __instance.Message(MessageHud.MessageType.Center,"Staff unavailable. Kept in inventory.");
			Plugin.Log.LogWarning("Prevented drop of unresolved command staff "+StaffId(__1));
			return false;
		}
		internal static bool Equipped(Player player) => player && IsCommandStaff(player.GetCurrentWeapon());
		internal static bool Equipped(ZDO player) => player != null && (player.IsOwner() && GameAccess.Data(Player.m_localPlayer) == player
			? Equipped(Player.m_localPlayer) : IsStaffHash(player.GetInt(ZDOVars.s_rightItem, 0)));

		private static bool IsStaffHash(int hash)=>hash==PrefabHash || hash==OathHash;
		internal static void Install(Harmony harmony)
		{
			PrefabManager.OnVanillaPrefabsAvailable += Register;
			StaffSocket.Install(harmony);
			harmony.Patch(AccessTools.Method(typeof(Humanoid),"DropItem",new[]{typeof(Inventory),typeof(ItemDrop.ItemData),typeof(int)}),
				prefix:new HarmonyMethod(typeof(CommandStaff),nameof(BeforeDrop)){priority=Priority.First});
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.SetControls)), prefix: new HarmonyMethod(typeof(CommandStaff), nameof(BlockAttacks)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Humanoid), nameof(Humanoid.StartAttack), new[] { typeof(Character), typeof(bool) }),
				prefix: new HarmonyMethod(typeof(CommandStaff), nameof(BlockStartAttack)),
				postfix: new HarmonyMethod(typeof(CommandStaff), nameof(TrackRefill)));
		}

		private static void Register()
		{
			try
			{
				LocalizationManager.Instance.GetLocalization().AddTranslation("English", new Dictionary<string, string>
				{
					["kratyr_command_staff"] = "Shepherd\u2019s Command Staff",
					["kratyr_staff_oath"] = "Oathmark Command Staff",
					["kratyr_command_staff_description"] = "Left-click to mark a companion or ability target. Middle-click the ground to send marked companions there. Click right mouse to open their orders. Hold right mouse and press Jump to dodge. Look straight up to mark followers in command range. Look straight down and left-click to clear marks."
				});
				foreach(bool oath in new[]{false,true})
				{
				var item = new CustomItem(oath?Oath:Prefab, "StaffGreenRoots", new ItemConfig
				{
					Name = oath?OathName:Name, Description = "$kratyr_command_staff_description", CraftingStation = "piece_workbench", MinStationLevel = 1,
					Requirements = oath ? new[] { new RequirementConfig("Wood",6),new RequirementConfig("TrollHide",2),new RequirementConfig("Bronze",1) } : new[] { new RequirementConfig("Wood",6),new RequirementConfig("LeatherScraps",2) }
				});
				// Crafting clones the template ItemData, including the drop reference.
				item.ItemDrop.m_itemData.m_dropPrefab=item.ItemDrop.gameObject;
				var shared = item.ItemDrop.m_itemData.m_shared;
				shared.m_weight = 1f;
				shared.m_maxQuality = 1;
				shared.m_useDurability = false;
				shared.m_skillType = Skills.SkillType.None;
				shared.m_damages = shared.m_damagesPerLevel = default;
				shared.m_movementModifier = shared.m_eitrRegenModifier = 0f;
				shared.m_blockPower = shared.m_blockPowerPerLevel = shared.m_deflectionForce = 0f;
				shared.m_timedBlockBonus = 1f;
				shared.m_equipStatusEffect = shared.m_attackStatusEffect = shared.m_setStatusEffect = null;
				shared.m_projectileToolTip = false;
				shared.m_equipEffect = new EffectList();
				shared.m_unequipEffect = new EffectList();
				shared.m_startEffect = new EffectList();
				shared.m_holdStartEffect = new EffectList();
				shared.m_triggerEffect = new EffectList();
				shared.m_trailStartEffect = new EffectList();
				shared.m_attack = new Attack();
				shared.m_secondaryAttack = new Attack();
				StaffArt.Build(item.ItemDrop,oath);
				if (!ItemManager.Instance.AddItem(item)) Plugin.Log.LogWarning("Command Staff registration failed.");
				}
			}
			catch (Exception ex) { Plugin.Log.LogError("Command Staff registration: " + ex); }
			finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
		}

		private static void BlockAttacks(Player __instance, ref Vector3 movedir, ref bool attack, ref bool attackHold,
			ref bool secondaryAttack, ref bool secondaryAttackHold, ref bool block, ref bool blockHold, ref bool jump, ref bool dodge)
		{
			if (!Plugin.Active || __instance != Player.m_localPlayer || !Equipped(__instance)) return;
			attack = attackHold = secondaryAttack = secondaryAttackHold = block = blockHold = false;
			if (!jump || !UnityInput.Current.GetKey(KeyCode.Mouse1) || CompanionMenu.BlockInput || CompanionMenu.NativeUiOpen()
				|| __instance.IsDead() || __instance.IsTeleporting() || PlayerResurrection.Downed(__instance) || __instance.GetDoodadController() != null) return;
			// Pass the dedicated dodge input to Valheim so its stamina, animation and invulnerability still apply.
			rightClickUsedForDodge = true;
			jump = false;
			dodge = true;
			if (movedir.sqrMagnitude < 0.01f) movedir = Vector3.back;
		}
		private static bool BlockStartAttack(Humanoid __instance, ref bool __1, out StaffCastingPatches.Refill __state)
		{
			__state = null;
			if (!Plugin.Active || __instance is not Player player) return true;
			if (Equipped(player)) return false;
			if (player!=Player.m_localPlayer || !CompanionNetwork.TracksSummons || !Plugin.Settings.Summons.Value) return true;
			var item=player.GetCurrentWeapon();
			if (item?.m_shared==null || string.IsNullOrEmpty(item.m_shared.m_name) ||
				SummonStaffCatalog.Find(item.m_shared.m_name.GetStableHashCode()) is not { } family) return true;
			if (__1 && StaffCastingPatches.SecondaryReady && SummonLifetime.Enabled)
			{
				// Use the actual summoning attack, including its skill-adjusted costs.
				bool secondary = !SummonStaffCatalog.Casts(item, false, family);
				if (secondary && !SummonStaffCatalog.Casts(item, true, family)) return true;
				__state = StaffCastingPatches.PrepareRefill(player, item, family);
				if (__state == null) return false;
				__1 = secondary;
				return true;
			}
			if (!SummonStaffCatalog.Casts(item,__1,family) || !CompanionNetwork.ClaimsFull(player)) return true;
			// Replenishing a full staff's existing summons does not create a new claim.
			if (StaffCastingPatches.CanRefillAtCapacity(player,item,family)) return true;
			Plugin.Notify(CompanionNetwork.ClaimsMessage);
			return false;
		}

		private static void TrackRefill(bool __result, Attack ___m_currentAttack, StaffCastingPatches.Refill __state)
		{
			if (__result && __state != null && ___m_currentAttack != null)
				StaffCastingPatches.TrackRefill(___m_currentAttack, __state);
		}

		internal static void Reset()
		{
			CompanionMenu.CloseStaffMenu();
			marks.Clear();
			targetExpiry.Clear();
			markedRanges.Clear();
			user = null;
			wasAimingUp = false;
			rightClickPending = rightClickUsedForDodge = false;
			nextPrune = groundMarkUntil = 0f;
		}

		internal static void Update()
		{
			var player = Player.m_localPlayer;
			if (!Equipped(player) || player.IsDead() || PlayerResurrection.Downed(player) || player.IsTeleporting()
				|| !Plugin.Settings.Menu.Value || !CompanionNetwork.IsReady)
			{
				// Allow the brief unequipped interval between hotbar staff styles.
				if(user && user==player && !player.IsDead() && !player.IsTeleporting() && !PlayerResurrection.Downed(player)
					&& Time.unscaledTime-lastHeld<1f && CompanionNetwork.IsReady)
				{
					rightClickPending=rightClickUsedForDodge=false;
					return;
				}
				if (user || CompanionMenu.StaffMenuOpen) Reset();
				return;
			}
			lastHeld=Time.unscaledTime;
			if (CompanionNetwork.TravelOnly)
			{
				if (user || CompanionMenu.StaffMenuOpen) Reset();
				return;
			}
			if (user != player) { Reset(); user = player; }
			if (Time.unscaledTime >= nextPrune)
			{
				nextPrune = Time.unscaledTime + 0.4f;
				if (marks.RemoveAll(mark => PruneMark(player,mark.Id,mark.Kind)) > 0 || rangeChanged)
					AbilityUi.RefreshTargets();
				rangeChanged = false;
			}
			var input = UnityInput.Current;
			if (CompanionMenu.StaffMenuOpen)
			{
				if (input.GetKeyDown(KeyCode.Escape) || input.GetKeyDown(KeyCode.Mouse1) && Time.frameCount != CompanionMenu.StaffOpenedFrame
					|| CompanionMenu.NativeUiOpen()) CompanionMenu.CloseStaffMenu();
				return;
			}
			if (CompanionMenu.BlockInput || CompanionMenu.NativeUiOpen())
			{
				rightClickPending = rightClickUsedForDodge = false;
				return;
			}
			bool aimingUp = Vector3.Dot(player.GetLookDir(), Vector3.up) >= VerticalMarkThreshold;
			if (aimingUp && !wasAimingUp) MarkFollowers(player);
			wasAimingUp = aimingUp;
			bool primary = input.GetKeyDown(KeyCode.Mouse0);
			// Opening on release leaves a held click available for the jump-and-dodge chord.
			if (input.GetKeyDown(KeyCode.Mouse1)) rightClickPending = !Construct.OilClick;
			bool secondary = false;
			if (!input.GetKey(KeyCode.Mouse1))
			{
				secondary = input.GetKeyUp(KeyCode.Mouse1) && rightClickPending && !rightClickUsedForDodge;
				rightClickPending = rightClickUsedForDodge = false;
			}
			if (input.GetKeyDown(KeyCode.Mouse2))
			{
				if (CompanionNetwork.BlockLocalOrder()) return;
				var hit = Aim(player);
				if (hit.Id != ZDOID.None && hit.Kind is MarkKind.Companion or MarkKind.Friendly &&
					GameAccess.Instance(hit.Id)?.GetComponent<Character>() is Character ally && !ally.IsPlayer() &&
					(ally.IsTamed() || Construct.Valid(GameAccess.Data(ally))))
				{
					if (ValidMark(player,hit.Id,MarkKind.Friendly)) ToggleMark(player,(hit.Id,MarkKind.Friendly,null));
					else Plugin.Notify("Target outside command range");
					return;
				}
				PlaceGroundOrder(player);
				return;
			}
			if (!primary && !secondary) return;
			if (primary && AimingDown(player))
			{
				marks.Clear();
				targetExpiry.Clear();
				markedRanges.Clear();
				groundMarkUntil = 0f;
				AbilityUi.RefreshTargets();
				return;
			}
			if (aimingUp && primary && !secondary) return;
			var aimed = Aim(player);
			if (secondary)
			{
				var companions = Marked(MarkKind.Companion, forMenu: true);
				if (companions.Length == 0 && aimed.Id != ZDOID.None && aimed.Kind == MarkKind.Companion) companions = new[] { aimed.Id };
				if (companions.Length != 0) CompanionMenu.OpenStaffMenu(companions);
				else
				{
					var id=aimed.Kind==MarkKind.Friendly ? aimed.Id : Marked(MarkKind.Friendly).FirstOrDefault();
					if(id!=ZDOID.None && LeadershipAbilities.UnclaimedCommand(ZDOMan.instance.GetZDO(id),player.GetPlayerID()))
						CompanionMenu.OpenUnclaimedAbilities(GameAccess.Instance(id)?.GetComponent<Character>());
					else if (player.GetDoodadController() is Sadle seat && seat.GetCharacter() is Character mount && mount &&
						ValidMark(player,mount.GetZDOID(),MarkKind.Companion))
						CompanionMenu.OpenStaffMenu(new[]{mount.GetZDOID()});
				}
				return;
			}
			ToggleMark(player,aimed);
		}

		internal static bool MountedSelection(Character body,bool toggle)
		{
			var player=Player.m_localPlayer;
			if (!Plugin.Active || !player || !body || !Equipped(player) || !CompanionNetwork.IsReady ||
				player.GetDoodadController() is not Sadle seat || seat.GetCharacter()!=body) return false;
			if (CompanionNetwork.LocalOrdersBlocked) return false;
			if (!toggle) return true;
			if (CompanionMenu.BlockInput || CompanionMenu.NativeUiOpen()) return false;
			if (user!=player) { Reset(); user=player; }
			var id=body.GetZDOID();
			if (!ValidMark(player,id,MarkKind.Companion))
			{
				player.Message(MessageHud.MessageType.Center,"You cannot command this mount.");
				return false;
			}
			ToggleMark(player,(id,MarkKind.Companion,null));
			return true;
		}

		private static void ToggleMark(Player player,(ZDOID Id, MarkKind Kind, Vector3? Surface) aimed)
		{
			if (aimed.Id == ZDOID.None) return;
			targetExpiry.Remove(aimed.Id);
			int existing = marks.FindIndex(mark => mark.Id == aimed.Id && mark.Kind == aimed.Kind);
			if (existing >= 0) { if (aimed.Kind == MarkKind.Companion) markedRanges.Remove(aimed.Id); marks.RemoveAt(existing); AbilityUi.RefreshTargets(); return; }
			int limit = aimed.Kind == MarkKind.Companion ? CompanionNetwork.StaffSelectionLimit : AbilityProgression.StaffObjectMarks;
			int count = 0;
			bool replacing = false;
			bool objectMark = IsObject(aimed.Kind);
			foreach (var mark in marks)
			{
				if (objectMark ? IsObject(mark.Kind) : mark.Kind == aimed.Kind) count++;
				if (mark.Kind == aimed.Kind && aimed.Kind is MarkKind.Drop or MarkKind.Chest or MarkKind.Friendly) replacing = true;
			}
			if (count >= limit)
			{
				if (!replacing) { player.Message(MessageHud.MessageType.Center, $"Command Staff mark limit ({limit}). Click a mark again to remove it."); return; }
			}
			if (replacing) marks.RemoveAll(mark => mark.Kind == aimed.Kind);
			marks.Add(aimed);
			if (aimed.Kind == MarkKind.Companion) KeepMark(player, aimed.Id);
			AbilityUi.RefreshTargets();
		}

		private static void MarkFollowers(Player player)
		{
			int remaining = CompanionNetwork.StaffSelectionLimit;
			foreach (var mark in marks) if (mark.Kind == MarkKind.Companion) remaining--;
			long actor = player.GetPlayerID();
			string name = player.GetPlayerName();
			int leadership = Leadership.Level(player);
			Vector3 origin = player.transform.position;
			var candidates = new List<(ZDOID Id, float Distance)>();
			foreach (var creature in Character.GetAllCharacters())
			{
				if (!creature || creature.IsPlayer() || creature.IsDead()) continue;
				var data = GameAccess.Data(creature);
				if (data == null || !CompanionNetwork.StaffTarget(data, actor, name, origin, leadership, followersOnly: true)
					|| marks.Exists(mark => mark.Id == data.m_uid && mark.Kind == MarkKind.Companion)) continue;
				candidates.Add((data.m_uid, (data.GetPosition() - origin).sqrMagnitude));
			}
			candidates.Sort((a, b) => a.Distance.CompareTo(b.Distance));
			int added = Math.Min(remaining, candidates.Count);
			for (int i = 0; i < added; i++)
			{
				marks.Add((candidates[i].Id, MarkKind.Companion, null));
				KeepMark(player, candidates[i].Id);
			}
			if (added > 0) AbilityUi.RefreshTargets();
			player.Message(MessageHud.MessageType.Center, added < candidates.Count
				? $"Marked {added} more followers (staff limit {CompanionNetwork.StaffSelectionLimit})."
				: added > 0 ? $"Marked {added} more followers." : "No additional followers in command range.");
		}

		private static bool IsObject(MarkKind kind) => kind is MarkKind.Resource or MarkKind.Chest or MarkKind.Drop;
		private static bool AimingDown(Player player) => Vector3.Dot(player.GetLookDir(), Vector3.down) >= VerticalMarkThreshold;

		private static void PlaceGroundOrder(Player player)
		{
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player));
			if (!AimHit(player, range + 48f, out var hit) || (GroundLayers & (1 << hit.collider.gameObject.layer)) == 0
				|| hit.normal.y < 0.5f || !CompanionNetwork.GroundPointInRange(player.transform.position, hit.point, range)) return;
			groundMark = hit.point + hit.normal * 0.07f;
			groundNormal = hit.normal;
			groundMarkUntil = Time.unscaledTime + 7f;
			var companions = SelectedCompanions();
			if (companions.Length != 0) CompanionNetwork.RequestStaffGroundOrder(player, hit.point, companions);
			else player.Message(MessageHud.MessageType.Center, "Mark companions with the Command Staff first.");
		}

		private static bool AimHit(Player player, float range, out RaycastHit nearest)
		{
			nearest = default;
			if (!GameCamera.instance) return false;
			var camera = GameCamera.instance.transform;
			int count = Physics.RaycastNonAlloc(camera.position, camera.forward, hits, range, aimMask, QueryTriggerInteraction.Ignore);
			float distance = float.PositiveInfinity;
			var ridden = (player.GetDoodadController() as Sadle)?.GetCharacter();
			for (int i = 0; i < count; i++)
			{
				var hit = hits[i];
				if (hit.distance >= distance || hit.collider.transform.IsChildOf(player.transform)
					|| ridden && hit.collider.transform.IsChildOf(ridden.transform)) continue;
				nearest = hit;
				distance = hit.distance;
			}
			return nearest.collider;
		}
		private static (ZDOID Id, MarkKind Kind, Vector3? Surface) Aim(Player player)
		{
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player)) + 48f;
			if (!GameCamera.instance) return default;
			bool hasHit = AimHit(player, range, out var hit);
			var exact = hasHit ? MarkTarget(player, hit.collider.gameObject, hit.point) : default;
			if (exact.Id != ZDOID.None) return exact;
			var hover = MarkTarget(player, player.GetHoverObject());
			if (hover.Kind == MarkKind.Drop && hover.Id != ZDOID.None) return hover;
			var camera = GameCamera.instance.transform;
			int count = Physics.SphereCastNonAlloc(camera.position, 0.35f, camera.forward, hits, hasHit ? hit.distance : range,
				aimMask, QueryTriggerInteraction.Collide);
			float distance = float.PositiveInfinity;
			var best = exact;
			for (int i = 0; i < count; i++)
			{
				if (hits[i].distance >= distance || hits[i].distance <= 0f) continue;
				var candidate = MarkTarget(player, hits[i].collider.gameObject, hits[i].point);
				if (candidate.Id == ZDOID.None || candidate.Kind is not (MarkKind.Resource or MarkKind.Drop)) continue;
				if (candidate.Kind == MarkKind.Resource && Physics.Linecast(camera.position, hits[i].point, out var obstruction, GroundLayers, QueryTriggerInteraction.Ignore))
				{
					var view = obstruction.collider.GetComponentInParent<ZNetView>();
					if (!view || !view.IsValid() || view.GetZDO().m_uid != candidate.Id) continue;
				}
				distance = hits[i].distance;
				best = candidate;
			}
			return best;
		}

		private static (ZDOID Id, MarkKind Kind, Vector3? Surface) MarkTarget(Player player, GameObject target, Vector3? surface = null)
		{
			if (!target) return default;
			var log = target.GetComponentInParent<TreeLog>();
			var view = log ? GameAccess.View(log) : null;
			if (!view) view = target.GetComponentInParent<ZNetView>();
			if (!view || !view.IsValid()) return default;
			var data = view.GetZDO();
			var obj = view.gameObject;
			MarkKind kind;
			if (obj.GetComponent<Character>() is Character creature && creature)
			{
				if (creature == player || creature.IsDead()) return default;
				if (!creature.IsPlayer() && (creature.IsTamed() || Construct.Valid(data)) && ValidMark(player, data.m_uid, MarkKind.Companion))
					return (data.m_uid, MarkKind.Companion, null);
				kind = StaffFriendlies.FriendlyTo(player, creature) ? MarkKind.Friendly : MarkKind.Enemy;
			}
			else if (obj.GetComponent<Container>()) kind = MarkKind.Chest;
			else if (obj.GetComponent<ItemDrop>()) kind = MarkKind.Drop;
			else if (log || AbilityWork.IsResource(data)) kind = MarkKind.Resource;
			else return default;
			return ValidMark(player, data.m_uid, kind) ? (data.m_uid, kind, kind == MarkKind.Resource && surface.HasValue ? (Vector3?)obj.transform.InverseTransformPoint(surface.Value) : null) : default;
		}

		private static bool KeepMark(Player player, ZDOID id)
		{
			var data = ZDOMan.instance?.GetZDO(id);
			if (data != null && !data.GetBool(ZDOVars.s_dead) && !CompanionFading.PermanentlyLost(data))
			{
				long actor = player.GetPlayerID();
				bool construct = Construct.Valid(data);
				var state = construct ? Construct.State(data) : GameAccess.ControlState(CompanionState.Read(data, readNames: false),
					GameAccess.IsSummon(data), GameAccess.SavedFollow(data), actor, player.GetPlayerName());
				if ((construct || GameAccess.Tamed(data)) && !state.AwaitingSlot && state.Handler == actor && state.CanControl(actor))
				{
					float range = CompanionNetwork.LocalCommandRange(data);
					float follow = CompanionNetwork.TryBounds(out var bounds) ? bounds.Effective(data.GetLong(CompanionState.DistanceKey)) / 100f : 0f;
					float limit = Rules.LostDistance(CompanionNetwork.FollowerLoss.Distance, range, follow);
					float distanceSquared = (data.GetPosition() - player.transform.position).sqrMagnitude;
					if (distanceSquared <= limit * limit)
					{
						bool inRange = distanceSquared <= range * range;
						if (!markedRanges.TryGetValue(id, out var saved))
							saved.Name = construct ? Construct.DisplayName(data) : CompanionNetwork.SummonRosterName(data);
						if (saved.InRange != inRange) rangeChanged = true;
						markedRanges[id] = (range, limit, saved.Name, inRange);
						return true;
					}
				}
			}
			else if (data == null && !CompanionNetwork.IsHost && markedRanges.TryGetValue(id, out var last)
				&& RemotePosition(id, out var position)
				&& (position - player.transform.position).sqrMagnitude <= last.Limit * last.Limit) return true;
			markedRanges.Remove(id);
			return false;
		}

		private static bool RemotePosition(ZDOID id, out Vector3 position)
		{
			if (CompanionNetwork.TryRemoteFollower(id, out var remote))
			{
				position = remote.Position;
				return !remote.Lost;
			}
			var fading = CompanionFading.Inspect(id);
			position = fading.Position;
			return fading.Stage == FadingStage.Fading && fading.Remaining > 0;
		}

		internal static string MarkName(ZDOID id) => markedRanges.TryGetValue(id, out var last) ? last.Name : null;

		internal static string RangeLabel(Player player, ZDOID id)
		{
			var data = ZDOMan.instance?.GetZDO(id);
			if (data != null) return Format(data.GetPosition(), CompanionNetwork.LocalCommandRange(data));
			if (RemotePosition(id, out var position))
			{
				if (markedRanges.TryGetValue(id, out var last)) return Format(position, last.Range);
				return $"Outside loaded area ({Vector3.Distance(position, player.transform.position):0.#} m)";
			}
			return "Range unavailable";

			string Format(Vector3 position, float range)
			{
				float distance = Vector3.Distance(position, player.transform.position);
				return $"{(distance <= range ? "In range" : "Out of range")} ({distance:0.#}/{range:0.#} m)";
			}
		}

		private static bool ValidMark(Player player, ZDOID id, MarkKind kind)
		{
			var data = ZDOMan.instance?.GetZDO(id);
			var instance = GameAccess.Instance(id);
			if (!instance || data == null || data.GetBool(ZDOVars.s_dead, false)) return false;
			if (kind == MarkKind.Drop && FeedingTroughCompatibility.IsBait(data, instance.GetComponent<ItemDrop>())) return false;
			long actor = player.GetPlayerID();
			int leadership = Leadership.Level(player);
			var origin = player.transform.position;
			if (kind == MarkKind.Companion) return CompanionNetwork.StaffTarget(data, actor, player.GetPlayerName(), origin, leadership)
				|| RecallNetwork.FallenStaffTarget(data, actor, player.GetPlayerName(), origin, leadership);
			float range = CompanionNetwork.CommandRangeFor(leadership);
			if (kind == MarkKind.Resource) return AbilityWork.InWorkRange(data, origin, range);
			if ((data.GetPosition() - origin).sqrMagnitude > range * range) return false;
			if (kind is not (MarkKind.Friendly or MarkKind.Enemy)) return true;
			var body = instance.GetComponent<Character>();
			bool friendly = StaffFriendlies.FriendlyTo(player, body);
			return kind == MarkKind.Friendly ? friendly && body != player : !friendly && BehaviorPatches.IsWildCombatTarget(body, data);
		}

		internal static ZDOID[] SelectedCompanions() => Marked(MarkKind.Companion);
		internal static bool IsCompanionMarked(ZDOID id) => Equipped(user) && marks.Exists(mark => mark.Kind == MarkKind.Companion && mark.Id == id);
		internal static Color CompanionMarkColor(CompanionKind kind) => kind switch
		{
			CompanionKind.Summon => SummonMark, CompanionKind.Beast => BeastMark,
			CompanionKind.Construct => ArtificerPalette.Ice, _ => EnemyTameMark
		};
		// Ability cards use a fixed-size target key. Active world and HUD marks use the player's scale.
		internal static readonly Color32 EnemyMarkInk=new(255,88,52,255);
		internal static readonly Color32 FriendlyInk = new(255,222,72,255);
		internal static bool DrawAbilityMark(CompanionAbility ability, float x, float y)
		{
			if (StaffFriendlies.Supports(ability)) DrawMark(x,y,10f,FriendlyInk,StaffMarkShape.Friendly);
			else if (StaffEnemies.Supports(ability)) DrawMark(x,y,10f,EnemyMarkInk,StaffMarkShape.Enemy);
			else return false;
			return true;
		}
		private static void DrawMark(float x,float y,float size,Color color,StaffMarkShape shape=StaffMarkShape.Selection)
		{
			if(Event.current.type!=EventType.Repaint) return;
			var previous=GUI.color;
			GUI.color=Color.white;
			GUI.DrawTexture(StaffMarkIcon.Bounds(x,y,size,shape),StaffMarkIcon.Get(color,shape));
			GUI.color=previous;
		}
		internal static ZDOID AimedWorkTarget(Player player)
		{
			var target = Aim(player);
			return target.Kind == MarkKind.Resource ? target.Id : ZDOID.None;
		}
		internal static ZDOID[] EnemyMarks() => Marked(MarkKind.Enemy);
		internal static ZDOID[] LeadershipMarks(CompanionAbility ability) => ability switch
		{
			CompanionAbility.Guardian => Marked(MarkKind.Friendly),
			CompanionAbility.Target or CompanionAbility.FocusFire or CompanionAbility.Enrage => EnemyMarks(),
			_ => Array.Empty<ZDOID>()
		};
		internal static ZDOID[] WorkMarks() => Marked(MarkKind.Resource);
		internal static void RemoveWorkMarks(HashSet<ZDOID> completed) => marks.RemoveAll(mark => mark.Kind == MarkKind.Resource && completed.Contains(mark.Id));
		private static ZDOID[] Marked(MarkKind kind, bool forMenu = false)
		{
			if (!Equipped(user) || marks.Count == 0) return Array.Empty<ZDOID>();
			var result = new List<ZDOID>();
			foreach (var mark in marks)
				if (mark.Kind == kind && (forMenu && kind == MarkKind.Companion ? KeepMark(user, mark.Id)
					: ValidMark(user, mark.Id, kind) && (kind != MarkKind.Companion || !CompanionFading.Blocking(ZDOMan.instance.GetZDO(mark.Id)))))
					result.Add(mark.Id);
			return result.ToArray();
		}

		internal static ZDOID TargetFor(CompanionAbility ability, ZDOID fallback)
		{
			if (!Equipped(user)) return fallback;
			MarkKind? kind = ability switch
			{
				CompanionAbility.WorkDetail => MarkKind.Resource,
				CompanionAbility.Stockpile => MarkKind.Chest,
				CompanionAbility.RevivalDuty or CompanionAbility.Recharge => MarkKind.Friendly,
				CompanionAbility.Haul => MarkKind.Drop,
				_ when StaffEnemies.Supports(ability) => MarkKind.Enemy,
				_ => null
			};
			if (!kind.HasValue) return fallback;
			for (int i = marks.Count - 1; i >= 0; i--)
				if (marks[i].Kind == kind.Value && ValidMark(user, marks[i].Id, kind.Value)) return marks[i].Id;
			return fallback;
		}

		internal static bool Cast(CompanionAbility ability, ZDOID fallback, ZDOID[] workers = null)
		{
			if (!Equipped(user) || CompanionAbilities.IsLeadership(ability) || CompanionAbilities.Kind(ability) == CompanionKind.Summon) return false;
			if (ability == CompanionAbility.RevivalDuty && workers == null && SelectedCompanions() is { Length: > 0 } medics)
				workers = medics;
			if (workers == null && (StaffEnemies.Supports(ability) || ability is CompanionAbility.Forage or CompanionAbility.WorkDetail or CompanionAbility.PreventBreeding) && SelectedCompanions() is { Length: > 0 } selected)
				workers = selected;
			var targets = ability == CompanionAbility.WorkDetail ? WorkMarks()
				: ability == CompanionAbility.Haul ? Marked(MarkKind.Drop) : StaffEnemies.Supports(ability) ? EnemyMarks() : Array.Empty<ZDOID>();
			ZDOID target = TargetFor(ability, fallback);
			if (workers == null && targets.Length == 0 && target == fallback) return false;
			if (targets.Length == 0 && target != ZDOID.None) targets = new[] { target };
			CompanionNetwork.RequestStaffOrder(StaffOrder.Ability, (int)ability, 0, workers, targets);
			return true;
		}

		internal static void DrawMarks()
		{
			bool drawGround = groundMarkUntil > Time.unscaledTime;
			if (Event.current.type != EventType.Repaint || !Equipped(user) || !GameCamera.instance) return;
			if (!CompanionMenu.BlockInput && !CompanionMenu.NativeUiOpen() && AimingDown(user))
				GUI.Box(new Rect(Screen.width * 0.5f - 60f, Screen.height * 0.5f + 23f, 120f, 24f), "Clear marks");
			if (!drawGround && marks.Count == 0) return;
			var camera = GameCamera.instance.GetComponent<Camera>();
			if (!camera) return;
			if (drawGround) DrawGroundMark(camera);
			foreach (var mark in marks)
			{
				var obj = GameAccess.Instance(mark.Id);
				if (!obj) continue;
				var creature = obj.GetComponent<Character>();
				bool item = mark.Kind == MarkKind.Drop;
				Vector3 anchor = creature ? creature.GetTopPoint() : item ? DropMarkAnchor(obj) : mark.Surface.HasValue ? obj.transform.TransformPoint(mark.Surface.Value) : obj.transform.position + Vector3.up * 1.5f;
				Vector3 point = camera.WorldToScreenPoint(anchor);
				if (point.z <= 0f) continue;
				if (mark.Kind == MarkKind.Enemy) { DrawMark(point.x, Screen.height - point.y - 13f,10f*StaffMarkIcon.Scale,EnemyMarkInk,StaffMarkShape.Enemy); continue; }
				if (mark.Kind == MarkKind.Friendly) { DrawMark(point.x, Screen.height - point.y - (IsCompanionMarked(mark.Id) ? 29f : 13f),10f*StaffMarkIcon.Scale,FriendlyInk,StaffMarkShape.Friendly); continue; }
				Color color = mark.Kind != MarkKind.Companion ? ObjectMark : CompanionMarkColor(Specializations.Classify(GameAccess.Data(creature)));
				DrawMark(point.x, Screen.height - point.y - (item ? 7f : 13f), 12f*StaffMarkIcon.Scale, color);
			}
		}

		private static Vector3 DropMarkAnchor(GameObject drop)
		{
			var collider = drop.GetComponentInChildren<Collider>();
			if (!collider) return drop.transform.position + Vector3.up * 0.10f;
			var bounds = collider.bounds;
			return new Vector3(bounds.center.x, bounds.max.y + 0.04f, bounds.center.z);
		}

		private static void DrawGroundMark(Camera camera)
		{
			var across = Vector3.Cross(groundNormal, Vector3.forward).normalized;
			var along = Vector3.Cross(across, groundNormal);
			DrawGroundStroke(camera, (across + along) * (0.52f*StaffMarkIcon.Scale));
			DrawGroundStroke(camera, (across - along) * (0.52f*StaffMarkIcon.Scale));
		}
		private static void DrawGroundStroke(Camera camera, Vector3 diagonal)
		{
			var from = camera.WorldToScreenPoint(groundMark - diagonal);
			var to = camera.WorldToScreenPoint(groundMark + diagonal);
			if (from.z <= 0f || to.z <= 0f) return;
			var start = new Vector2(from.x, Screen.height - from.y);
			var delta = new Vector2(to.x - from.x, from.y - to.y);
			var matrix = GUI.matrix;
			GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, start);
			float scale=StaffMarkIcon.Scale;
			if(Plugin.Settings.Presentation.MarkOutline.Value) CompanionPalette.Fill(new Rect(start.x, start.y - 2f*scale, delta.magnitude, 4f*scale), new Color32(75, 16, 17, 255));
			CompanionPalette.Fill(new Rect(start.x, start.y - 1.25f*scale, delta.magnitude, 2.5f*scale), new Color32(255, 61, 68, 255));
			GUI.matrix = matrix;
		}
	}
}
