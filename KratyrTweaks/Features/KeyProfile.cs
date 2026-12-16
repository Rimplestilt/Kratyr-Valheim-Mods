using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace KratyrTweaks.Features
{
	internal static class KeyProfile
	{
		internal static string FileName(string name)
		{
			name=name.Trim();
			if(name.Length<1 || name.Length>40 || !name.All(c=>char.IsLetterOrDigit(c) || c==' ' || c=='-' || c=='_'))
				throw new InvalidDataException("Use 1 to 40 letters, numbers, spaces, dashes or underscores.");
			return "keys-"+name+".keys";
		}
		internal static void Save(string path,Dictionary<string,string> values,bool replace)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
			try
			{
				using(var w=new BinaryWriter(File.Open(tmp,FileMode.CreateNew),Encoding.UTF8))
				{
					w.Write("Kratyr keys 1");w.Write(values.Count);
					foreach(var pair in values) {w.Write(pair.Key);w.Write(pair.Value);}
				}
				if(replace && File.Exists(path))File.Replace(tmp,path,null);
				else File.Move(tmp,path);
			}
			finally { if(File.Exists(tmp)) File.Delete(tmp); }
		}
		internal static Dictionary<string,string> Load(string path)
		{
			using var reader=new BinaryReader(File.OpenRead(path),Encoding.UTF8);
			if(reader.BaseStream.Length>4194304 || reader.ReadString()!="Kratyr keys 1")throw new InvalidDataException("Invalid profile.");
			int count=reader.ReadInt32();
			if(count<0 || count>20000)throw new InvalidDataException("Invalid binding count.");
			var result=new Dictionary<string,string>();
			for(int i=0;i<count;i++)result.Add(reader.ReadString(),reader.ReadString());
			if(reader.BaseStream.Position!=reader.BaseStream.Length)throw new InvalidDataException("Unexpected profile data.");
			return result;
		}
	}
}
