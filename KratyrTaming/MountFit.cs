using System;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class MountFit
	{
		internal Transform Frame, Seat, Interaction;
		private Transform bone, body;
		private GameObject gearModel, bagsModel;
		private MountPlacement placement;
		private readonly Vector3 referenceRootScale;
		internal readonly string Path;

		internal static Transform Resolve(Transform root, string path)
		{
			if (!path.StartsWith("@", StringComparison.Ordinal))
				return root.Find(path);
			string name = path.Substring(1);
			Transform result = null;
			foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
				foreach (var b in skin.bones)
					if (b && b.name == name)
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
		{
			body = c.transform;
			Path = p.Bone;
			var prefab = ZNetScene.instance.GetPrefab(c.GetComponent<ZNetView>().GetZDO().GetPrefab());
			var reference = Resolve(prefab.transform, p.Bone);
			bone = Resolve(body, p.Bone);
			// A summon can wrap the original rig in an extra model transform.
			// Accept only a unique matching skinned bone on both copies.
			if ((!bone || !reference) && p.Bone.Contains("/") && MountIdentity.Managed(c.GetComponent<ZNetView>().GetZDO()))
			{
				string alias="@"+p.Bone.Substring(p.Bone.LastIndexOf('/')+1);
				reference=Resolve(prefab.transform,alias);
				bone=Resolve(body,alias);
			}
			if (!bone || !reference)
				throw new FormatException("Missing or ambiguous bone: " + p.Bone);
			// Convert metre offsets along the creature axes into the unmodified bone's local space.
			// Parenting this fixed inverse bind under the live bone applies its complete animated matrix.
			var matrix = reference.worldToLocalMatrix * Matrix4x4.TRS(reference.position, prefab.transform.rotation, Vector3.one);
			if (!BindAxes(matrix, out var x, out var y, out var z))
				throw new FormatException("Singular, reflected or sheared reference bone: " + p.Bone);
			referenceRootScale = prefab.transform.lossyScale;
			if (!(referenceRootScale.x > 0 && referenceRootScale.y > 0 && referenceRootScale.z > 0))
				throw new FormatException("Invalid reference scale.");
			Frame = Child(bone, preview ? "KT Preview Frame" : "KT Mount Frame");
			Frame.localRotation = Quaternion.LookRotation(z, y);
			Frame.localScale = new Vector3(x.magnitude, y.magnitude, z.magnitude);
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
			Seat.localPosition = MountPlacement.Vec(p.Seat);
			Seat.localRotation = Quaternion.Euler(MountPlacement.Vec(p.SeatRotation));
			Interaction.localPosition = RootOffset(p.Interaction);
			if (gearModel)
				PlaceGear();
			if (bagsModel && p.Posture == "Vertical")
				bagsModel.transform.localPosition = MountPlacement.Vec(p.Cargo);
		}
		private Vector3 RootOffset(float[] v) => new Vector3(v[0] / referenceRootScale.x, v[1] / referenceRootScale.y, v[2] / referenceRootScale.z);
		internal Vector3 CargoPosition => Frame.TransformPoint(MountPlacement.Vec(placement.Cargo));
		internal Vector3 ExitOrigin => body.TransformPoint(RootOffset(placement.Exit));
		internal Vector3 InteractionSize => RootOffset(placement.Bounds);
		internal void Show(string gear, bool bags)
		{
			DestroyModel(ref gearModel);
			DestroyModel(ref bagsModel);
			gearModel = MountEquipment.Model(Frame, gear);
			PlaceGear();
			if (bags)
			{
				// Horizontal bags already contain the rearward offset. Inherit the saddle's
				// full visual transform. The physical cargo anchor and rider seat stay separate.
				bool upright = placement.Posture == "Vertical";
				bagsModel = MountEquipment.Model(upright ? Frame : gearModel.transform, MountEquipment.Bags, upright);
				if (upright) bagsModel.transform.localPosition = MountPlacement.Vec(placement.Cargo);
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
		internal float Capacity(Character c) => c.GetCollider() is CapsuleCollider capsule
			? CarryFactor(capsule.bounds.size.y,placement.MinHeight) : 0f;
		internal bool Safe(Character c)
		{
			var collider = c.GetCollider();
			if (!HasBone || !collider)
				return false;
			float h = collider.bounds.size.y;
			var world = Frame.localToWorldMatrix;
			var x = world.MultiplyVector(Vector3.right);
			var y = world.MultiplyVector(Vector3.up);
			var z = world.MultiplyVector(Vector3.forward);
			return CarryFactor(h,placement.MinHeight)>0f && Orthogonal(x, y, z) &&
				Vector3.Distance(collider.bounds.ClosestPoint(Seat.position), Seat.position) <= Mathf.Max(1.5f*Mathf.Max(1f,Mathf.Abs(body.lossyScale.y/referenceRootScale.y)), h * .65f);
		}
		private static class Masks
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
		private bool AboveSeat(Player rider,float radius,float height,out Vector3 point)
		{
			point=Seat.position+Vector3.up*.08f;
			// Find the smallest lift that clears the mount itself, never a ceiling.
			var mount=body.GetComponent<Character>().GetCollider();
			float limit=mount ? Mathf.Max(point.y,mount.bounds.max.y+.25f) : point.y;
			for(int i=0;i<32;i++,point.y+=.15f)
			{
				if (point.y>limit) break;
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
			if (AboveSeat(rider,actualRadius,Mathf.Max(actualRadius*2,capsule.bounds.size.y),out point)) return true;
			float radius = Mathf.Max(placement.Clearance,actualRadius);
			float height = Mathf.Max(radius * 2, capsule.bounds.size.y);
			int floor = Masks.Floor;
			int obstacles = Masks.Obstacles;
			Vector3 offset = RootOffset(placement.Exit);
			for (int i = 0; i < 4; i++)
			{
				Vector3 guess = body.TransformPoint(Quaternion.Euler(0, i * 90, 0) * offset);
				if (!Physics.Raycast(guess + Vector3.up * 2.5f, Vector3.down, out var hit, 5f, floor, QueryTriggerInteraction.Ignore) || hit.normal.y < .65f)
					continue;
				var feet = hit.point + Vector3.up * .08f;
				if (Physics.CheckCapsule(feet + Vector3.up * radius, feet + Vector3.up * (height - radius), radius, obstacles, QueryTriggerInteraction.Ignore))
					continue;
				point = feet;
				return true;
			}
			return false;
		}
	}
}
