using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class AbilityWork
	{
		private static readonly ConditionalWeakTable<Component, Collider[]> colliders = new ConditionalWeakTable<Component, Collider[]>();
		private static readonly ConditionalWeakTable<ZDO, Approach> approaches = new ConditionalWeakTable<ZDO, Approach>();
		private sealed class Approach
		{
			internal ZDOID Target;
			internal Vector3 Position, Point;
			internal Collider Part, Stalled;
			internal float LastProgress, CheckAt, SkipUntil, BlockedUntil;
		}
		private sealed class SectionUse { internal ZDOID Worker; internal float Until; }
		private static readonly ConditionalWeakTable<Collider, SectionUse> occupied = new();

		internal static void BeginOrder(ZDO worker) => approaches.Remove(worker);
		private static AccessTools.FieldRef<List<PrivateArea>> wards;
		private static Func<PrivateArea, bool> enabled;
		private static Func<PrivateArea, Vector3, float, bool> inside;
		private static Func<PrivateArea, long, bool> permitted;
		private static int solidMask;
		private const float StrikeRange = 1.75f, ApproachOffset = 0.85f;
		private enum SmallResource { None, WildSapling, PlantedSapling, Stone }
		private static readonly HashSet<int> wildSaplings = PrefabHashes("Beech_small1", "Beech_small2", "FirTree_small", "FirTree_small_dead", "SnowFirTree_small");
		private static readonly HashSet<int> shrubs = PrefabHashes("Bush01", "Bush01_heath", "Bush02_en", "Bush02_en2", "RaspberryBush", "BlueberryBush", "CloudberryBush");
		private static readonly HashSet<int> smallRocks = PrefabHashes("rock4_forest", "rock4_heath", "rock2_heath", "rock4_coast", "rock1_mistlands",
			"rock1_mountain", "rock2_mountain", "rock3_mountain", "rock3_mountain_1", "rock3_ice", "Ashlands_rock2", "MineRock_Stone",
			"widestone", "widestone_2", "highstone", "highstone_2", "Stone1", "Stone1_interior", "Stone1_huge");
		internal static bool Available => permitted != null;
		internal static bool IsWildSapling(int prefab) => wildSaplings.Contains(prefab);

		private static HashSet<int> PrefabHashes(params string[] names) => new HashSet<int>(Array.ConvertAll(names, name => name.GetStableHashCode()));

		internal static void Probe()
		{
			try
			{
				wards = AccessTools.StaticFieldRefAccess<List<PrivateArea>>(AccessTools.DeclaredField(typeof(PrivateArea), "m_allAreas"));
				enabled = AccessTools.MethodDelegate<Func<PrivateArea, bool>>(AccessTools.DeclaredMethod(typeof(PrivateArea), "IsEnabled"));
				inside = AccessTools.MethodDelegate<Func<PrivateArea, Vector3, float, bool>>(AccessTools.DeclaredMethod(typeof(PrivateArea), "IsInside"));
				permitted = AccessTools.MethodDelegate<Func<PrivateArea, long, bool>>(AccessTools.DeclaredMethod(typeof(PrivateArea), "IsPermitted"));
				solidMask = LayerMask.GetMask("Default", "Default_small", "static_solid", "terrain", "piece");
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Work Detail is unavailable. " + ex.Message); }
		}

		private static Component Resource(GameObject obj)
		{
			if (!obj) return null;
			var tree = obj.GetComponentInParent<TreeBase>();
			if (tree) return tree;
			var log = obj.GetComponentInParent<TreeLog>();
			if (log) return log;
			var rock = obj.GetComponentInParent<MineRock5>();
			if (rock) return rock;
			var mineRock = obj.GetComponentInParent<MineRock>();
			if (mineRock) return mineRock;
			var view = obj.GetComponentInParent<ZNetView>();
			if (!view) return null;
			log = view.GetComponentInChildren<TreeLog>();
			if (log) return log;
			rock = view.GetComponentInChildren<MineRock5>();
			if (rock && rock.GetComponentInParent<ZNetView>() == view) return rock;
			mineRock = view.GetComponentInChildren<MineRock>();
			if (mineRock && mineRock.GetComponentInParent<ZNetView>() == view) return mineRock;
			var small = ClassifySmall(view.gameObject);
			if (small == SmallResource.None) return null;
			var destructible = view.GetComponent<Destructible>();
			return destructible ? destructible : small == SmallResource.PlantedSapling ? (Component)view.GetComponent<WearNTear>() : null;
		}

		private static SmallResource ClassifySmall(GameObject root)
		{
			if (root.GetComponent<Plant>() is Plant plant && plant && plant.m_grownPrefabs != null
				&& Array.Exists(plant.m_grownPrefabs, grown => grown && grown.GetComponent<TreeBase>())) return SmallResource.PlantedSapling;
			if (root.GetComponent<Piece>()) return SmallResource.None;
			var view = root.GetComponent<ZNetView>();
			int prefab = view && view.IsValid() ? view.GetZDO().GetPrefab() : Utils.GetPrefabName(root).GetStableHashCode();
			if (IsWildSapling(prefab) || shrubs.Contains(prefab)) return SmallResource.WildSapling;
			if (smallRocks.Contains(prefab)) return SmallResource.Stone;
			if (!root.GetComponent<Destructible>()) return SmallResource.None;
			var name = Utils.GetPrefabName(root);
			if (name.StartsWith("rock", StringComparison.OrdinalIgnoreCase) || name.StartsWith("MineRock", StringComparison.OrdinalIgnoreCase))
				return SmallResource.Stone;
			var drops = root.GetComponent<DropOnDestroyed>()?.m_dropWhenDestroyed?.m_drops;
			if (drops != null)
				foreach (var drop in drops)
					if (drop.m_item && (drop.m_item.name is "Stone" or "Flint" or "Obsidian" or "BlackMarble" or "Grausten"
						|| drop.m_item.name.EndsWith("Ore", StringComparison.OrdinalIgnoreCase))) return SmallResource.Stone;
			return SmallResource.None;
		}

		internal static ZDOID Aim(Player player)
		{
			if (!player || !Available) return ZDOID.None;
			var resource = Resource(player.GetHoverObject());
			if (!resource && GameCamera.instance)
			{
				var camera = GameCamera.instance.transform;
				if (Physics.Raycast(camera.position, camera.forward, out var hit, CompanionNetwork.WorkRange, solidMask, QueryTriggerInteraction.Ignore))
					resource = Resource(hit.collider.gameObject);
			}
			var view = resource ? resource.GetComponentInParent<ZNetView>() : null;
			return view && view.IsValid() ? view.GetZDO().m_uid : ZDOID.None;
		}

		private static Component Resource(ZDO data)
		{
			if (data == null) return null;
			var instance = GameAccess.Instance(data.m_uid);
			return Resource(instance ? instance : GameAccess.Prefab(data));
		}

		internal static bool IsResource(ZDO data) => Resource(data);

		internal static bool InWorkRange(ZDO data, Vector3 origin, float range)
		{
			if (data == null) return false;
			var instance = GameAccess.Instance(data.m_uid);
			if (instance) return InWorkRange(Resource(instance), origin, range);
			// A dedicated server may only have the ZDO. The simulating peer checks the live surface before working.
			var prefab = GameAccess.Prefab(data);
			var resource = Resource(prefab);
			if (!resource) return false;
			if ((data.GetPosition() - origin).sqrMagnitude <= range * range) return true;
			var prefabPoint = prefab.transform.position + prefab.transform.rotation * Quaternion.Inverse(data.GetRotation()) * (origin - data.GetPosition());
			foreach (var mesh in resource.GetComponentsInChildren<MeshFilter>(true))
				if (mesh.sharedMesh && (mesh.transform.TransformPoint(mesh.sharedMesh.bounds.ClosestPoint(mesh.transform.InverseTransformPoint(prefabPoint))) - prefabPoint).sqrMagnitude <= range * range)
					return true;
			return false;
		}

		private static bool InWorkRange(Component resource, Vector3 origin, float range)
		{
			if (!resource) return false;
			float limit = range * range;
			if ((resource.transform.position - origin).sqrMagnitude <= limit) return true;
			foreach (var collider in colliders.GetValue(resource, ResourceParts))
				if (collider && collider.enabled && !collider.isTrigger && collider.gameObject.activeInHierarchy
					&& collider.bounds.SqrDistance(origin) <= limit && TryStrikePoint(collider, origin, out var point)
					&& (point - origin).sqrMagnitude <= limit) return true;
			return false;
		}

		private static bool WorkerTool(ZDO worker, Component resource, int rank, out HitData.DamageTypes damage, out short tier)
		{
			damage = default; tier = 0;
			var obj = GameAccess.Instance(worker.m_uid);
			if (!obj) obj = GameAccess.Prefab(worker);
			var humanoid = obj ? obj.GetComponent<Humanoid>() : null;
			if (!resource) return false;
			var tool = humanoid ? humanoid.GetCurrentWeapon()?.m_shared : null;
			var small = resource is Destructible or WearNTear ? ClassifySmall(resource.gameObject) : SmallResource.None;
			bool tree = resource is TreeBase or TreeLog || small is SmallResource.WildSapling or SmallResource.PlantedSapling;
			if (Construct.IsPrefab(worker))
			{
				var body = obj ? obj.GetComponent<Construct>() : null;
				var kind = tree ? ModuleKind.Logging : ModuleKind.Excavation;
				if(!body || resource is WearNTear || resource.GetComponentInParent<Piece>() || !tree && !(resource is MineRock or MineRock5) && small != SmallResource.Stone) return false;
				int slot=body.ActiveSlot(kind);
				if(slot<0) return false;
				int moduleTier=worker.GetInt(ConstructModules.ItemTier+slot,1);
				string toolName=tree ? moduleTier switch {1=>"AxeBronze",2=>"AxeIron",3=>"AxeBlackMetal",4=>"AxeJotunBane",_=>"AxeBerzerkr"}
					: moduleTier==2 ? "PickaxeIron" : "PickaxeBlackMetal";
				var nativeTool=ObjectDB.instance?.GetItemPrefab(toolName)?.GetComponent<ItemDrop>()?.m_itemData.m_shared;
				if(nativeTool==null) return false;
				tier=(short)nativeTool.m_toolTier;
				float scale=body.Value(kind,slot);
				if(tree) damage.m_chop=nativeTool.m_damages.m_chop*scale;
				else damage.m_pickaxe=nativeTool.m_damages.m_pickaxe*scale;
				return (tree ? damage.m_chop : damage.m_pickaxe)>0 && tier>= (resource switch
				{TreeBase t=>t.m_minToolTier,TreeLog log=>log.m_minToolTier,MineRock5 rock=>rock.m_minToolTier,MineRock rock=>rock.m_minToolTier,Destructible prop=>prop.m_minToolTier,_=>int.MaxValue});
			}
			float typed = tool == null ? 0f : tree ? tool.m_damages.m_chop : tool.m_damages.m_pickaxe;
			tier = (short)Mathf.Clamp(typed > 0f ? Mathf.Max(tool.m_toolTier, WorkTier(rank)) : WorkTier(rank), 0, short.MaxValue);
			float strength = Mathf.Clamp(typed, 10f, 50f);
			switch (resource)
			{
				case TreeBase trunk:
					damage.m_chop = strength;
					return tier >= trunk.m_minToolTier;
				case TreeLog log:
					damage.m_chop = strength;
					return tier >= log.m_minToolTier;
				case MineRock5 ore:
					damage.m_pickaxe = strength;
					return tier >= ore.m_minToolTier;
				case MineRock vein:
					damage.m_pickaxe = strength;
					return tier >= vein.m_minToolTier;
				case Destructible prop when small != SmallResource.None:
					if (small == SmallResource.PlantedSapling) damage.m_damage = strength;
					else if (tree) damage.m_chop = strength;
					else damage.m_pickaxe = strength;
					return tier >= prop.m_minToolTier;
				case WearNTear when small == SmallResource.PlantedSapling:
					damage.m_damage = strength;
					return true;
				default: return false;
			}
		}

		internal static int WorkTier(int rank) => Mathf.Clamp(rank, 1, 4);

		internal static bool CanWork(ZDO worker, ZDO target, int rank)
			=> Available && WorkerTool(worker, Resource(target), rank, out _, out _);

		internal static bool HasAccess(Vector3 point, long actor)
		{
			if (!Available || actor == 0L) return false;
			foreach (var ward in wards())
				if (ward && enabled(ward) && inside(ward, point, 0f)
					&& GameAccess.Data(ward)?.GetLong(ZDOVars.s_creator, 0L) != actor && !permitted(ward, actor)) return false;
			return true;
		}

		internal static bool TryTarget(ZDO worker, ZDOID id, long actor, Vector3 player, int rank, out Component resource, float range = CompanionNetwork.WorkRange)
		{
			resource = Resource(GameAccess.Instance(id));
			return InWorkRange(resource, player, range)
				&& WorkerTool(worker, resource, rank, out _, out _) && HasAccess(resource.transform.position, actor);
		}

		internal static bool Update(MonsterAI ai, Character creature, ZDO worker, ZDOID id, long actor, Vector3 player, float dt, int rank, bool pulse,
			float range, out bool struck, int section = -1, bool workDetail = false)
		{
			struck = false;
			var resource = Resource(GameAccess.Instance(id));
			if (!InWorkRange(resource, player, range)) return false;
			var origin = creature.transform.position;
			var center = creature.GetCenterPoint();
			bool mine = resource is MineRock or MineRock5;
			bool spread = workDetail && mine && section < 0;
			float now = Time.time;
			var approach = approaches.GetOrCreateValue(worker);
			if (approach.Target != id || now < approach.LastProgress)
			{
				approach.Target = id;
				approach.Position = origin;
				approach.LastProgress = now;
				approach.Part = approach.Stalled = null;
				approach.BlockedUntil = 0f;
			}

			// A stationary deposit can contain dozens of sections. Track a live one
			// between strikes instead of raycasting the entire deposit every AI tick.
			var body = creature.GetCollider();
			float bodyRadius = body ? body.radius * Mathf.Max(Mathf.Abs(body.transform.lossyScale.x), Mathf.Abs(body.transform.lossyScale.z)) : 0f;
			float reach = StrikeRange + Mathf.Clamp(bodyRadius, 0f, 1.25f);
			var targetCollider = approach.Part;
			bool tracking = spread && Live(targetCollider);
			var point = approach.Point;
			if (spread && !tracking && !ReferenceEquals(targetCollider, null))
			{
				approach.LastProgress = now;
				approach.Position = origin;
			}
			if (!tracking || now >= approach.CheckAt || pulse && (point - center).sqrMagnitude <= reach * reach)
			{
				if (!FindSurface(resource, center, worker.m_uid, approach, section, spread, now, pulse ? reach * reach : -1f, out targetCollider, out point, out bool blocked))
				{
					approach.Part = null;
					if (!workDetail || !blocked) return false;
					// Allow the mesh to settle and an obstructed worker to reposition
					// before discarding the entire marked resource.
					if (approach.BlockedUntil == 0f) approach.BlockedUntil = now + 2f;
					if (now >= approach.BlockedUntil) return false;
					var side = Vector3.Cross(Vector3.up, resource.transform.position - origin).normalized;
					BehaviorPatches.MoveForMood(ai, dt, origin + side * ((worker.m_uid.ID & 1) == 0 ? 1.2f : -1.2f), 0.15f);
					return true;
				}
				approach.BlockedUntil = 0f;
				if (spread)
				{
					approach.Part = targetCollider;
					approach.Point = point;
					approach.CheckAt = now + .25f;
					var use = occupied.GetOrCreateValue(targetCollider);
					if (use.Until <= now || use.Worker == worker.m_uid)
					{
						use.Worker = worker.m_uid;
						use.Until = now + .75f;
					}
				}
			}
			float closest = (point - center).sqrMagnitude;
			Vector3 horizontal = point - origin;
			horizontal.y = 0f;
			if (closest > reach * reach)
			{
				if ((origin - approach.Position).sqrMagnitude > 0.36f)
				{
					approach.Position = origin;
					approach.LastProgress = now;
				}
				if (now - approach.LastProgress >= (spread ? 3f : 6f))
				{
					if (!spread) { approaches.Remove(worker); return false; }
					approach.Stalled = targetCollider;
					approach.SkipUntil = now + 4f;
					approach.Part = null;
					approach.LastProgress = now;
					return true;
				}
				var stand = point - horizontal.normalized * ApproachOffset;
				stand.y = origin.y + (point.y - center.y);
				BehaviorPatches.MoveForMood(ai, dt, stand, 0.15f, run: horizontal.sqrMagnitude > 16f);
				return true;
			}
			approach.Position = origin;
			approach.LastProgress = now;
			ai.StopMoving();
			if (!pulse) return true;
			if (!HasAccess(point, actor) || !WorkerTool(worker, resource, rank, out var damage, out short tier)) return false;
			if (horizontal.sqrMagnitude > 0.01f) creature.SetLookDir(horizontal.normalized, 0f);
			if (creature is Humanoid humanoid)
			{
				string animation = humanoid.GetCurrentWeapon()?.m_shared?.m_attack?.m_attackAnimation;
				if (!string.IsNullOrEmpty(animation)) creature.GetComponent<ZSyncAnimation>()?.SetTrigger(animation);
			}
			if (!Construct.IsPrefab(worker)) damage.Modify(AbilityProgression.WorkMultiplier(rank) * CreatureTraining.TaskMultiplier(worker) * Warden.Industry(actor));
			var hit = new HitData { m_damage = damage, m_toolTier = tier, m_point = point, m_hitCollider = targetCollider, m_dir = horizontal.normalized };
			hit.SetAttacker(resource is WearNTear ? GameAccess.FindPlayer(actor) : creature);
			var tree=resource is TreeBase or TreeLog ? ZDOMan.instance.GetZDO(id) : null;
			float before=tree?.IsOwner()==true ? tree.GetFloat(ZDOVars.s_health,-1f) : -1f;
			((IDestructible)resource).Damage(hit);
			if(before>0 && tree.GetFloat(ZDOVars.s_health,before)<before)
			{
				CreatureTraining.Harvest(creature, worker);
				if (ExperienceArchive.Enabled && !Construct.IsPrefab(worker))
					ExperienceArchive.Record(worker,Experience.Work,1,Loyalty.Now);
			}
			struck = true;
			CompanionNetwork.TrainTacticalDiscipline(worker);
			return true;
		}

		// Preserve collider indices shared by Follow Player's Work. Never accept a
		// nested resource with its own network identity as part of this deposit.
		private static Collider[] ResourceParts(Component resource)
		{
			var parts = resource.GetComponentsInChildren<Collider>(true);
			if (resource is not (MineRock or MineRock5)) return parts;
			var root = resource.GetComponentInParent<ZNetView>();
			for (int i = 0; i < parts.Length; ++i)
			{
				var part = parts[i];
				if (part.GetComponentInParent<ZNetView>() != root ||
					resource is MineRock5 && part.GetComponentInParent<MineRock5>() != resource ||
					resource is MineRock && part.GetComponentInParent<MineRock>() != resource) parts[i] = null;
			}
			return parts;
		}

		private static bool Live(Collider part) => part && part.enabled && !part.isTrigger && part.gameObject.activeInHierarchy;

		private static bool FindSurface(Component resource, Vector3 center, ZDOID worker, Approach approach, int section,
			bool spread, float now, float strikeRangeSquared, out Collider selected, out Vector3 point, out bool blocked)
		{
			selected = null;
			point = default;
			blocked = false;
			var parts = colliders.GetValue(resource, ResourceParts);
			if (section >= parts.Length) return false;
			bool mine = resource is MineRock or MineRock5;
			float best = float.PositiveInfinity;
			// Follow-player assistance stays on the exact section the player hit.
			// A Work Detail order owns the whole marked mine, never nearby deposits.
			for (int i = Math.Max(0, section); i < (section < 0 ? parts.Length : section + 1); ++i)
			{
				var part = parts[i];
				if (!Live(part) || spread && part == approach.Stalled && now < approach.SkipUntil) continue;
				if (part.bounds.SqrDistance(center) >= best) continue;
				if (!TryStrikePoint(part, center, out var candidate)) { blocked = true; continue; }
				float distance = (candidate - center).sqrMagnitude;
				if (distance >= best) continue;
				if (distance <= (mine ? 9f : strikeRangeSquared) && Physics.Linecast(center, candidate, out var front, solidMask, QueryTriggerInteraction.Ignore))
				{
					if (front.collider != part)
					{
						if (mine)
						{
							// The ray can meet an exposed face of the same deposit first.
							// The filtered array excludes adjacent and nested network objects.
							if (section >= 0 || Array.IndexOf(parts, front.collider) < 0
								|| spread && front.collider == approach.Stalled && now < approach.SkipUntil)
							{ blocked = true; continue; }
							part = front.collider;
						}
						else if (!front.collider.transform.IsChildOf(resource.transform))
						{ blocked = true; continue; }
					}
					candidate = front.point;
					distance = (candidate - center).sqrMagnitude;
				}
				bool busy = spread && occupied.TryGetValue(part, out var use) && use.Until > now && use.Worker != worker;
				float cost = AbilityProgression.WorkSectionCost(distance, busy);
				if (cost >= best) continue;
				best = cost;
				point = candidate;
				selected = part;
			}
			return selected;
		}

		private static bool TryStrikePoint(Collider collider, Vector3 center, out Vector3 point)
		{
			if (collider is BoxCollider or CapsuleCollider or SphereCollider || collider is MeshCollider { convex: true })
			{
				point = collider.ClosestPoint(center);
				return true;
			}
			var bounds = collider.bounds;
			// A tall mesh's center can be in its canopy. Aim through the trunk at the worker's height first.
			var aim = bounds.center;
			aim.y = Mathf.Clamp(center.y, bounds.min.y + 0.05f, bounds.max.y - 0.05f);
			var direction = aim - center;
			if (direction.sqrMagnitude > 0.0001f && collider.Raycast(new Ray(center, direction), out var hit, direction.magnitude + 0.15f))
			{
				point = hit.point;
				return true;
			}
			direction = bounds.center - center;
			if (direction.sqrMagnitude > 0.0001f && collider.Raycast(new Ray(center, direction), out hit, direction.magnitude + 0.15f))
			{
				point = hit.point;
				return true;
			}
			point = default;
			return false;
		}
	}
}
