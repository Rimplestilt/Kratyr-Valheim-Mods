using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	// Keep the actual capsule, rig, seat and combat hitbox untouched. Only convert
	// distances used for ground contacts and directions used for slope evaluation.
	internal static class RideFooting
	{
		private static Transform root;
		private static CapsuleCollider capsule;
		internal static void Begin(Character mount)
		{
			root=mount.transform;
			capsule=mount.GetCollider() as CapsuleCollider;
		}
		internal static void Reset() { root=null; capsule=null; }
		internal static void Install(Harmony h)
		{
			h.PatchAll(typeof(Tilt));
			h.PatchAll(typeof(Contact));
		}

		internal static float RadiusScale(int axis,float x,float y,float z)
			=> axis==0 ? Math.Max(y,z) : axis==2 ? Math.Max(x,y) : Math.Max(x,z);

		private static float Radius(CapsuleCollider c)
		{
			float radius=c.radius;
			if (!ReferenceEquals(c,capsule) || !RideHandling.OwnsRide()) return radius;
			var s=c.transform.lossyScale;
			float factor=RadiusScale(c.direction,s.x,s.y,s.z);
			return factor>1.001f ? radius*factor : radius;
		}

		private static Vector3 Center(CapsuleCollider c)
		{
			var center=c.center;
			if (!ReferenceEquals(c,capsule) || !RideHandling.OwnsRide()) return center;
			float scale=c.transform.lossyScale.y;
			if (scale>1.001f) center.y*=scale;
			return center;
		}

		// ApplySlide reads the Y component as a cosine. InverseTransformVector
		// includes inverse scale, so a 2x wolf would see even level ground as 60 degrees.
		private static Vector3 LocalNormal(Transform t,Vector3 normal)
			=> ReferenceEquals(t,root) && t.lossyScale.y>1.001f && RideHandling.OwnsRide()
				? t.InverseTransformDirection(normal) : t.InverseTransformVector(normal);

		[HarmonyPatch(typeof(Character),"UpdateGroundTilt",typeof(float))]
		private static class Tilt
		{
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) => Rewrite(instructions,true);
		}

		[HarmonyPatch(typeof(Character),"OnCollisionStay",typeof(Collision))]
		private static class Contact
		{
			private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions) => Rewrite(instructions,false);
		}

		internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions,bool tilt)
		{
			const BindingFlags flags=BindingFlags.Static|BindingFlags.NonPublic;
			bool groundNormal=false;
			foreach (var op in instructions)
			{
				if (op.operand is MethodInfo method)
				{
					string replacement=null;
					if (method.DeclaringType==typeof(CapsuleCollider) && method.Name=="get_radius") replacement=nameof(Radius);
					if (!tilt && method.DeclaringType==typeof(CapsuleCollider) && method.Name=="get_center") replacement=nameof(Center);
					// The second inverse transform is flight velocity and must stay unchanged.
					if (tilt && !groundNormal && method.DeclaringType==typeof(Transform) && method.Name=="InverseTransformVector" &&
						method.GetParameters().Length==1)
					{
						groundNormal=true;
						replacement=nameof(LocalNormal);
					}
					if (replacement!=null)
					{
						op.opcode=OpCodes.Call;
						op.operand=typeof(RideFooting).GetMethod(replacement,flags);
					}
				}
				yield return op;
			}
		}
	}
}
