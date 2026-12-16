using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class PhysicsRecord
	{
		private static Queue<string> lines;
		internal static bool On { get; private set; }
		internal static void Stop() { On=false; lines=null; }
		internal static string Command(string arg,string root)
		{
			if (arg=="export")
			{
				if (lines==null) return "No trace.";
				Directory.CreateDirectory(root);
				string path=Path.Combine(root,"physics-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmssfff")+".csv");
				File.WriteAllLines(path,lines);
				return path;
			}
			On=arg=="on";
			if (On) lines=new Queue<string>(2048);
			return "Physics trace "+arg;
		}
		private static void Add(string line)
		{
			if (lines.Count>=2048) lines.Dequeue();
			lines.Enqueue(line);
		}
		internal static void Sample(Character c,string id,ZDO d,ImpactStats stats,Trajectory path,Vector3 pos,Vector3 velocity,bool ground,long seq)
		{
			Add(FormattableString.Invariant($"contact,{Time.fixedTime},{id},{seq},{d.GetOwner()},{ground},{pos.x},{pos.y},{pos.z},{c.transform.position.y},{velocity.x},{velocity.y},{velocity.z},{path.Peak},{stats.Size},{stats.Bag},{stats.Weight},{d.GetInt(CargoMass.Revision)},{d.GetString(GroundMount.Gear)},{d.GetString(GroundMount.Bags)}"));
		}
		internal static void Observe()
		{
			foreach (var m in MountRuntime.Controllers.Values)
			{
				if (!m.Body || !m.Occupied || m.Data.IsOwner() || !m.Body.TryGetComponent<Rigidbody>(out var rb)) continue;
				var p=rb.position;
				var t=m.Body.transform.position;
				var v=rb.linearVelocity;
				Add(FormattableString.Invariant($"observer,{Time.time},{m.Species},{m.Data.GetOwner()},{p.x},{p.y},{p.z},{t.x},{t.y},{t.z},{v.x},{v.y},{v.z}"));
			}
		}
		internal static void Writer(string phase,Character c,Vector3 before)
		{
			var after=c.GetVelocity();
			Add(FormattableString.Invariant($"{phase},{Time.fixedTime},{before.x},{before.z},{after.x},{after.z}"));
		}
		internal static void Motion(Vector3 before,Vector3 after,float distance)=>Add(FormattableString.Invariant($"motion,{Time.fixedTime},{before.x},{before.z},{after.x},{after.z},{distance}"));
		internal static void Hit(string id,long seq,float drop,float hp)=>Add(FormattableString.Invariant($"impact,{Time.fixedTime},{id},{seq},{drop},{hp}"));
	}
}
