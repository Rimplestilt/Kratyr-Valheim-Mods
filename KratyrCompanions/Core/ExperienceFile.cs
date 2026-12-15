using System;
using System.Collections.Generic;
using System.IO;

namespace Kratyr.Companions
{
	internal static class ExperienceFile
	{
		internal const int Limit=8192;
		internal static void Read(string path,Dictionary<long,byte[]> snapshots)
		{
			using var input=new BinaryReader(File.OpenRead(path));
			int version=input.ReadInt32(), count=input.ReadInt32();
			if(version!=1 || count<0 || count>Limit || input.BaseStream.Length>Limit*58L+8) throw new InvalidDataException();
			for(int i=0;i<count;i++)
			{
				long key=input.ReadInt64(); int size=input.ReadByte();
				var bytes=input.ReadBytes(size);
				if(key==0 || size!=bytes.Length || !ExperienceRing.TryRead(bytes,out var ring) || ring.Count==0 || snapshots.ContainsKey(key)) throw new InvalidDataException();
				snapshots.Add(key,bytes);
			}
			if(input.BaseStream.Position!=input.BaseStream.Length) throw new InvalidDataException();
		}
		internal static void Reclaim(Dictionary<long,byte[]> image, HashSet<long> candidates, IEnumerable<long> liveReferences)
		{
			var unused=new HashSet<long>(candidates);
			foreach(long token in liveReferences) unused.Remove(token);
			foreach(long token in unused) image.Remove(token);
		}
		internal static void Write(string path,Dictionary<long,byte[]> snapshots)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string temp=path+".tmp";
			using(var output=new BinaryWriter(File.Create(temp)))
			{
				output.Write(1); output.Write(snapshots.Count);
				foreach(var pair in snapshots) { output.Write(pair.Key); output.Write((byte)pair.Value.Length); output.Write(pair.Value); }
				((FileStream)output.BaseStream).Flush(true);
			}
			if(File.Exists(path)) File.Replace(temp,path,null); else File.Move(temp,path);
		}
	}
}
