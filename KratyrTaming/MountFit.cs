using System;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class MountFit
	{
		internal Transform Frame, Seat, Interaction;
		private Transform bone, body;
		private GameObject gearModel, accessoryModel;
		private MountPlacement placement;
		private Vector3 seatScale;
		private readonly float[] seatContact=new float[3], smallSeatContact=new float[3];
		private int shownVariant;
		private string shownGear, shownPosture, shownAccessory;
		private bool carrierRelative;
		private readonly Vector3 referenceRootScale;
		internal readonly string Path;
		private readonly bool neck, summonedBear;
		private readonly float adultHeight;

		internal static Transform Resolve(Transform root, string path)
		{
			if (path=="$body") return root;
			if (!path.StartsWith("@", StringComparison.Ordinal))
				return root.Find(path);
			string name = path.Substring(1);
			Transform result = null;
			foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
				foreach (var b in skin.bones)
					if (b && (b.name==name || name=="GreatWhiteShark_FrontDorsalFin_1" &&
						b.name.EndsWith("_FrontDorsalFin_1",StringComparison.OrdinalIgnoreCase)))
					{
						if (result && result != b)
							return null;
						result = b;
					}
			return result;
		}

		internal static bool Orthogonal(Vector3 x, Vector3 y, Vector3 z)
		{
			if (!(x.magnitude > .00001f && y.magnitude > .00001f && z.magnitude > .00001f))
				return false;
			x = x.normalized;
			y = y.normalized;
			z = z.normalized;
			return Mathf.Abs(Vector3.Dot(x, y)) < .003f && Mathf.Abs(Vector3.Dot(y, z)) < .003f &&
				Mathf.Abs(Vector3.Dot(x, z)) < .003f && Vector3.Dot(Vector3.Cross(x, y), z) > .995f;
		}

		internal static bool BindAxes(Matrix4x4 matrix, out Vector3 x, out Vector3 y, out Vector3 z)
		{
			x = matrix.MultiplyVector(Vector3.right);
			y = matrix.MultiplyVector(Vector3.up);
			z = matrix.MultiplyVector(Vector3.forward);
			return Orthogonal(x, y, z);
		}
		internal static void ValidateReference(GameObject prefab, MountPlacement p)
		{
			var capsule = prefab ? prefab.GetComponent<CapsuleCollider>() : null;
			var b = prefab ? Resolve(prefab.transform, p.Bone) : null;
			if (!capsule || !b)
				throw new FormatException("Missing reference capsule or attachment bone.");
			var root = prefab.transform;
			var inverse = b.worldToLocalMatrix * Matrix4x4.TRS(b.position, root.rotation, Vector3.one);
			if (!BindAxes(inverse, out _, out _, out _))
				throw new FormatException("Unsupported reference bone matrix.");
			var seat = root.InverseTransformPoint(b.position + root.rotation * MountPlacement.Vec(p.Seat)) - capsule.center;
			var axis = capsule.direction == 0 ? Vector3.right : capsule.direction == 1 ? Vector3.up : Vector3.forward;
			float half = Mathf.Max(0, capsule.height * .5f - capsule.radius);
			var nearest = axis * Mathf.Clamp(Vector3.Dot(seat, axis), -half, half);
			if ((seat - nearest).magnitude > capsule.radius + Mathf.Max(1.5f, capsule.height * .65f))
				throw new FormatException("Seat is outside the reference creature's reachable body.");
		}

		internal MountFit(Character c, MountPlacement p, bool preview = false)
			: this(c.transform,ZNetScene.instance.GetPrefab(c.GetComponent<ZNetView>().GetZDO().GetPrefab()),p,preview,c) { }

		internal Transform Gear => gearModel ? gearModel.transform : null;
		internal Transform Accessory => accessoryModel ? accessoryModel.transform : null;
		// Bjorn's offsets are metres on the ordinary adult. Compare the same
		// spine segment on both prefabs, never the animated or star-scaled instance.
		internal static float BearRatio(float summon,float normal) =>
			normal>1e-5f && summon/normal is >.01f and <100f ? summon/normal : 1f;

		private static float BearScale(GameObject prefab)
		{
			if (prefab.name!="BMP_BjornFriendly" || !ZNetScene.instance ||
				MountIdentity.Counterpart(prefab.name,prefab.name,MountRuntime.Policy)!="Bjorn") return 1f;
			var regular=ZNetScene.instance.GetPrefab("Bjorn");
			if (!regular) return 1f;
			static float Spine(GameObject obj)
			{
				var b=Resolve(obj.transform,"Visual/Armature/Root/CoG/Hip/Spine_01/Spine_02") ?? Resolve(obj.transform,"@Spine_02");
				return b && b.parent && b.parent.name=="Spine_01" ? Vector3.Distance(b.position,b.parent.position) : 0f;
			}
			return BearRatio(Spine(prefab),Spine(regular));
		}

		// A fit authored directly on a construct already uses its own metres. Only inherited
		// animal profiles need the baked size restored after inverting the construct bone.
		internal static float InheritedScale(float chassisScale,bool ownProfile) =>
			!ownProfile && chassisScale > .01f && chassisScale < 100f ? chassisScale : 1f;

		internal readonly float BaseFitScale;
		internal MountFit(Transform model, GameObject prefab, MountPlacement p, bool preview, Character c=null)
		{
			body = model;
			Path = p.Bone;
			summonedBear=prefab.name=="BMP_BjornFriendly";
			neck = prefab.name=="Neck" || prefab.name=="BMP_NeckFriendly";
			if (neck && prefab.TryGetComponent<CapsuleCollider>(out var original))
				adultHeight=(original.direction==1 ? Math.Max(original.height,2*original.radius) : 2*original.radius)*Math.Abs(prefab.transform.lossyScale.y);
			// The summon inherits offsets in regular Drake metres. Use that same
			// bind pose so the live root scales the seat and interaction offsets once.
			var rig = prefab;
			if (prefab.name == MountIdentity.DrakeSummon && ZNetScene.instance &&
				MountIdentity.Counterpart(prefab.name,prefab.name,MountRuntime.Policy) == "Hatchling")
			{
				var regular = ZNetScene.instance.GetPrefab("Hatchling");
				if (regular && Resolve(regular.transform, p.Bone)) rig = regular;
			}
			var reference = Resolve(rig.transform, p.Bone);
			bone = Resolve(body, p.Bone);
			// A summon can wrap the original rig in an extra model transform.
			// Accept only a unique matching skinned bone on both copies.
			if ((!bone || !reference) && p.Bone.Contains("/") && c && MountIdentity.Managed(c.GetComponent<ZNetView>().GetZDO()))
			{
				string alias="@"+p.Bone.Substring(p.Bone.LastIndexOf('/')+1);
				reference=Resolve(rig.transform,alias);
				bone=Resolve(body,alias);
			}
			if (!bone || !reference)
				throw new FormatException("Missing or ambiguous bone: " + p.Bone);
			// Convert metre offsets along the creature axes into the unmodified bone's local space.
			// Parenting this fixed inverse bind under the live bone applies its complete animated matrix.
			var matrix = reference.worldToLocalMatrix * Matrix4x4.TRS(reference.position, rig.transform.rotation, Vector3.one);
			if (!BindAxes(matrix, out var x, out var y, out var z))
				throw new FormatException("Singular, reflected or sheared reference bone: " + p.Bone);
			referenceRootScale = rig.transform.lossyScale;
			if (!(referenceRootScale.x > 0 && referenceRootScale.y > 0 && referenceRootScale.z > 0))
				throw new FormatException("Invalid reference scale.");
			Frame = Child(bone, preview ? "KT Preview Frame" : "KT Mount Frame");
			Frame.localRotation = Quaternion.LookRotation(z, y);
			float chassisScale=InheritedScale(MountAccess.ChassisScale?.Invoke(prefab.name) ?? 1f,
				MountRuntime.Policy?.Species.ContainsKey(prefab.name)==true);
			BaseFitScale=BearScale(prefab)*chassisScale;
			referenceRootScale/=chassisScale;
			Frame.localScale = new Vector3(x.magnitude, y.magnitude, z.magnitude)*BaseFitScale;
			Seat = Child(Frame, "KT Rider");
			Interaction = Child(body, "KT Interaction");
			Apply(p);
		}
		private static Transform Child(Transform parent, string name)
		{
			var t = new GameObject(name).transform;
			t.SetParent(parent, false);
			return t;
		}
		internal void Apply(MountPlacement p)
		{
			placement = p;
			LabRider.SeatContact(p,seatContact);
			LabRider.SeatContact(p,smallSeatContact,rearEdge:true);
			SyncSeatScale(true);
			Seat.localRotation = Quaternion.Euler(MountPlacement.Vec(p.SeatRotation));
			Interaction.localPosition = RootOffset(p.Interaction);
			if (gearModel && shownPosture != p.Posture)
			{
				Show(shownGear, shownAccessory, shownVariant);
				return;
			}
			if (gearModel)
				PlaceGear();
			if (accessoryModel && !carrierRelative && p.Posture == "Vertical")
				accessoryModel.transform.localPosition = MountPlacement.Vec(p.Cargo);
		}
		// The cushion grows with the creature. The distance from the animated
		// player's root to their seated hips stays in metres.
		internal static float SeatAxis(float contact,float seat,float scale) =>
			scale==1f ? seat : contact+(seat-contact)/scale;

		// A shrinking carrier moves the backrest toward the rider. Keep their
		// clearance from that edge without changing the physical cushion or landing checks.
		internal static float RiderAxis(float contact,float rear,float seat,float scale) =>
			SeatAxis(scale<1f ? rear : contact,seat,scale);

		internal float VisualSize=>seatScale.y;

		internal void SyncSeatScale(bool force=false)
		{
			if (!Frame || !Seat) return;
			var scale=Frame.lossyScale;
			if (!force && (scale-seatScale).sqrMagnitude<1e-8f) return;
			if (!(scale.x>1e-5f && scale.y>1e-5f && scale.z>1e-5f)) return;
			seatScale=scale;
			var contact=seatContact;
			var seat=placement.Seat;
			Seat.localPosition=new Vector3(RiderAxis(contact[0],smallSeatContact[0],seat[0],scale.x),
				RiderAxis(contact[1],smallSeatContact[1],seat[1],scale.y),
				RiderAxis(contact[2],smallSeatContact[2],seat[2],scale.z));
		}

		private Vector3 RootOffset(float[] v) => new Vector3(v[0] / referenceRootScale.x, v[1] / referenceRootScale.y, v[2] / referenceRootScale.z);
		internal Vector3 CargoPosition => Frame.TransformPoint(MountPlacement.Vec(placement.Cargo));
		internal Vector3 ExitOrigin => body.TransformPoint(RootOffset(placement.Exit));
		internal Vector3 InteractionSize => RootOffset(placement.Bounds);
		internal static bool UsesCarrierPair(string gear, string posture) =>
			RidingGear.Geometry(gear) == MountEquipment.Carrier && posture == "Vertical";

		internal void Show(string gear, string accessory, int variant=0)
		{
			bool newSeat = !gearModel || shownGear != gear;
			if (!newSeat && shownVariant!=variant && TackArt.Dyeable(gear))
				TackArt.ColorSeat(gearModel,variant);
			shownVariant=variant;
			if (!newSeat && shownAccessory == accessory && shownPosture == placement.Posture) return;
			DestroyModel(ref accessoryModel);
			carrierRelative = false;
			if (newSeat)
			{
				DestroyModel(ref gearModel);
				gearModel = MountEquipment.Model(Frame, gear);
				if (TackArt.Dyeable(gear)) TackArt.ColorSeat(gearModel,variant);
			}
			shownGear = gear;
			shownAccessory = accessory;
			shownPosture = placement.Posture;
			PlaceGear();
			if (RidingGear.IsGuard(accessory))
			{
				accessoryModel=TackArt.GuardPair(gearModel.transform,accessory,UsesCarrierPair(gear,placement.Posture));
				carrierRelative=true;
			}
			else if (RidingItems.Bags(accessory))
			{
				if (UsesCarrierPair(gear, placement.Posture))
				{
					accessoryModel = TackArt.CarrierPair(gearModel.transform);
					if (accessoryModel)
					{
						carrierRelative = true;
						return;
					}
				}
				// Horizontal bags already contain the rearward offset. Inherit the saddle's
				// full visual transform. The physical cargo anchor and rider seat stay separate.
				bool upright = placement.Posture == "Vertical";
				accessoryModel = MountEquipment.Model(upright ? Frame : gearModel.transform, accessory, upright);
				if (upright) accessoryModel.transform.localPosition = MountPlacement.Vec(placement.Cargo);
			}
		}
		private void PlaceGear()
		{
			gearModel.transform.localPosition = MountPlacement.Vec(placement.Saddle);
			gearModel.transform.localRotation = Quaternion.Euler(MountPlacement.Vec(placement.Rotation));
			gearModel.transform.localScale = MountPlacement.Vec(placement.Scale);
		}
		private static void DestroyModel(ref GameObject g)
		{
			if (g)
			{
				g.SetActive(false);
				UnityEngine.Object.Destroy(g);
			}
			g = null;
		}
		internal void Dispose()
		{
			carrierRelative = false;
			shownGear = shownPosture = shownAccessory = null;
			if (Frame)
			{
				Frame.gameObject.SetActive(false);
				UnityEngine.Object.Destroy(Frame.gameObject);
			}
			if (Interaction)
				UnityEngine.Object.Destroy(Interaction.gameObject);
		}
		internal bool HasBone => bone && bone.gameObject.activeInHierarchy && Frame && Seat;
		// Size affects carrying a rider, never attaching tack to a valid rig.
		internal static float CarryFactor(float height,float minimum) =>
			!(height>=minimum) || float.IsInfinity(height) ? 0f :
			Math.Min(1f,.35f+1.3f*(height/minimum-1f));
		internal float Capacity(Character c)
		{
			if (c.GetCollider() is not CapsuleCollider capsule) return 0;
			if (neck && adultHeight>0 && MountRuntime.Policy?.Riding.BalanceVersion==3)
			{
				float height=(capsule.direction==1 ? Math.Max(capsule.height,2*capsule.radius) : 2*capsule.radius)*Math.Abs(capsule.transform.lossyScale.y);
				return RidingV3.NeckLoad(height/adultHeight);
			}
			return CarryFactor(capsule.bounds.size.y,placement.MinHeight);
		}
		// The prefab bind stays strict. A live summoned bear can stretch the
		// spine during animation. Reject reflected, collapsed or badly skewed frames.
		internal static bool LiveAxes(Vector3 x,Vector3 y,Vector3 z,bool bear)
		{
			if (Orthogonal(x,y,z)) return true;
			if (!bear || !(x.magnitude>1e-5f && y.magnitude>1e-5f && z.magnitude>1e-5f)) return false;
			return Vector3.Dot(Vector3.Cross(x.normalized,y.normalized),z.normalized)>.98f;
		}

		internal static float ReachLimit(float height,float rootScale,float visualScale,bool bear)
		{
			// Star-scaled visuals can grow independently of the physics capsule.
			float size=bear ? Math.Max(rootScale,visualScale) : rootScale;
			return Math.Max(1.5f*Math.Max(1f,size),height*.65f);
		}

		internal bool Safe(Character c) => SeatProblem(c)==null;
		internal string SeatProblem(Character c)
		{
			var collider=c.GetCollider();
			if (!HasBone || !collider) return "The saddle attachment is unavailable.";
			if (!(Capacity(c)>0f)) return MountRuntime.Small;
			var world=Frame.localToWorldMatrix;
			var x=world.MultiplyVector(Vector3.right);
			var y=world.MultiplyVector(Vector3.up);
			var z=world.MultiplyVector(Vector3.forward);
			if (!LiveAxes(x,y,z,summonedBear)) return "The saddle bone is distorted. Wait for the creature to stand still.";
			var bounds=collider.bounds;
			float limit=ReachLimit(bounds.size.y,Math.Abs(body.lossyScale.y/referenceRootScale.y),y.magnitude,summonedBear);
			var seat=Seat.position;
			float gap=Vector3.Distance(bounds.ClosestPoint(seat),seat);
			if (gap<=limit && !float.IsInfinity(limit)) return null;
			return $"Seat too far from the body ({gap:0.00} m, limit {limit:0.00} m).";
		}
		internal static class Masks
		{
			internal static readonly int Solid = LayerMask.GetMask("terrain", "piece", "Default", "static_solid", "vehicle");
			internal static readonly int Floor = LayerMask.GetMask("terrain", "piece", "Default", "static_solid", "Default_small");
			internal static readonly int Obstacles = Floor | LayerMask.GetMask("character", "character_net", "vehicle");
		}
		internal bool ClearSeat(Player rider)
		{
			var capsule = rider.GetCollider();
			if (!capsule || !Seat)
				return false;
			float radius = Mathf.Max(.2f, Mathf.Max(capsule.bounds.extents.x, capsule.bounds.extents.z));
			float height = Mathf.Max(2 * radius, capsule.bounds.size.y * .8f);
			int solid = Masks.Solid;
			return !Physics.CheckCapsule(Seat.position + Vector3.up * radius, Seat.position + Vector3.up * (height - radius), radius, solid, QueryTriggerInteraction.Ignore);
		}
		private static readonly Collider[] exitHits=new Collider[32];
		internal Vector3 Cushion=>Frame.TransformPoint(new Vector3(seatContact[0],seatContact[1],seatContact[2]));
		internal bool Landing(Player rider,out Vector3 point)
		{
			point=default;
			if(!Frame || !Seat || !body || !rider.GetCollider()) return false;
			var bounds=rider.GetCollider().bounds;
			float radius=Mathf.Max(.2f,bounds.extents.x,bounds.extents.z);
			var mount=body.GetComponent<Character>().GetCollider();
			var origin=Cushion+Vector3.up*.06f;
			// The underside of a standing capsule cannot overlap the mount
			// when Valheim restores collision after AttachStop.
			if(mount && mount.enabled)
			{
				var b=mount.bounds;
				var ray=new Ray(new Vector3(origin.x,b.max.y+.2f,origin.z),Vector3.down);
				if(mount.Raycast(ray,out var hit,b.size.y+.4f)) origin.y=Mathf.Max(origin.y,hit.point.y+.06f);
			}
			if(Physics.Linecast(Cushion,origin,Masks.Solid,QueryTriggerInteraction.Ignore)) return false;
			return ClearAbove(rider,radius,Mathf.Max(2*radius,bounds.size.y),origin,origin.y+.6f,out point);
		}

		private bool AboveSeat(Player rider,float radius,float height,out Vector3 point)
		{
			// Seat is the seated animation origin. Stand over the saddle contact
			// instead, edging toward the crown if a rounded flank would slide us off.
			var mount=body.GetComponent<Character>().GetCollider();
			var contact=Cushion;
			if(mount && mount.enabled)
			{
				var bounds=mount.bounds;
				for(int i=0;i<=4;i++)
				{
					var origin=Vector3.Lerp(contact,bounds.center,i*.25f);
					origin.y=bounds.max.y+.3f;
					if(!mount.Raycast(new Ray(origin,Vector3.down),out var hit,bounds.size.y+.5f) || hit.normal.y<.96f) continue;
					// Never move through a wall or overhead beam to reach a standing spot.
					var start=contact+Vector3.up*radius;
					var end=hit.point+Vector3.up*(radius+.06f);
					if(Physics.Linecast(start,end,Masks.Solid,QueryTriggerInteraction.Ignore)) continue;
					if(ClearAbove(rider,radius,height,hit.point+Vector3.up*.06f,hit.point.y+.36f,out point)) return true;
				}
			}
			return ClearAbove(rider,radius,height,contact+Vector3.up*.08f,
				mount?Mathf.Max(contact.y+.1f,mount.bounds.max.y+.3f):contact.y+.1f,out point);
		}
		private bool ClearAbove(Player rider,float radius,float height,Vector3 origin,float limit,out Vector3 point)
		{
			point=origin;
			for(int i=0;i<32 && point.y<=limit;i++,point.y+=.15f)
			{
				int count=Physics.OverlapCapsuleNonAlloc(point+Vector3.up*radius,point+Vector3.up*(height-radius),
					radius,exitHits,Masks.Obstacles,QueryTriggerInteraction.Ignore);
				if (count==exitHits.Length) return false;
				bool inside=false;
				for(int j=0;j<count;j++)
				{
					var t=exitHits[j].transform;
					if (t.IsChildOf(rider.transform)) continue;
					if (!t.IsChildOf(body)) return false;
					inside=true;
				}
				if (!inside) return true;
			}
			return false;
		}
		internal bool Exit(Player rider, out Vector3 point)
		{
			point = default;
			if (!rider || !body || !Seat)
				return false;
			var capsule = rider.GetCollider();
			if (!capsule) return false;
			float actualRadius=Mathf.Max(.2f,Mathf.Max(capsule.bounds.extents.x,capsule.bounds.extents.z));
			var swimmer=body.GetComponent<Character>();
            // Prefer the seat even in water, where a bank often blocks every side exit.
            if (AboveSeat(rider,actualRadius,Mathf.Max(actualRadius*2,capsule.bounds.size.y),out point)) return true;
			float radius = Mathf.Max(placement.Clearance,actualRadius);
			float height = Mathf.Max(radius * 2, capsule.bounds.size.y);
			int floor = Masks.Floor;
			int obstacles = Masks.Obstacles;
			Vector3 offset = RootOffset(placement.Exit);
            WaterVolume water=null;
            bool wet=swimmer && (swimmer.IsSwimming() || swimmer.InWater());
            if(wet)
            {
                for(int i=0;i<4;i++)
                {
                    var spot=body.TransformPoint(Quaternion.Euler(0,i*90,0)*offset);
                    float surface=Floating.GetWaterLevel(spot,ref water);
                    if(Mathf.Abs(surface-body.position.y)>4 || Seat.position.y<surface-1) continue;
                    spot.y=surface;
                    if(Physics.CheckCapsule(spot-Vector3.up*.7f,spot+Vector3.up*(height-radius),radius,obstacles,QueryTriggerInteraction.Ignore) ||
                        Physics.Linecast(Seat.position,spot+Vector3.up*.3f,Masks.Solid,QueryTriggerInteraction.Ignore)) continue;
                    point=spot;
                    return true;
                }
                // Try nearby dry footing as well, including between the four side exits.
            }
			for (int i = 0; i < (wet ? 20 : 4); i++)
            {
                Vector3 guess = i<4 ? body.TransformPoint(Quaternion.Euler(0,i*90,0)*offset) :
                    body.position+Quaternion.Euler(0,(i-4)*45+22.5f,0)*Vector3.forward*(i<12 ? 1.6f : 2.6f);
				if (!Physics.Raycast(guess + Vector3.up * 2.5f, Vector3.down, out var hit, 5f, floor, QueryTriggerInteraction.Ignore) || hit.normal.y < .65f)
					continue;
				var feet = hit.point + Vector3.up * .08f;
                if (wet && (feet.y<Floating.GetWaterLevel(feet,ref water)-.25f ||
                    Physics.Linecast(Seat.position,feet+Vector3.up*radius,Masks.Solid,QueryTriggerInteraction.Ignore))) continue;
				if (Physics.CheckCapsule(feet + Vector3.up * radius, feet + Vector3.up * (height - radius), radius, obstacles, QueryTriggerInteraction.Ignore))
					continue;
				point = feet;
				return true;
			}
			return false;
		}
	}
}
