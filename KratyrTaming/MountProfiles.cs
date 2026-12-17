using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Kratyr.Taming
{
	public sealed class MountPlacement
	{
		public string Posture { get; set; } = "Horizontal";
		public string Bone
		{
			get; set;
		}
		public string Pose { get; set; } = "attach_chair";
		public float[] Saddle { get; set; } = { 0, .2f, 0 };
		public float[] Rotation { get; set; } = { 0, 0, 0 };
		public float[] Scale { get; set; } = { 1, 1, 1 };
		public float[] Seat { get; set; } = { 0, .37f, 0 };
		public float[] SeatRotation { get; set; } = { 0, 0, 0 };
		public float[] Interaction { get; set; } = { .45f, .8f, 0 };
		public float[] Bounds { get; set; } = { .65f, .5f, .75f };
		public float[] Exit { get; set; } = { 1.4f, 0, 0 };
		public float[] Cargo { get; set; } = { 0, .1f, -.4f };
		public int CargoRows { get; set; } = 2;
		public float Clearance { get; set; } = .36f;
		public float MinHeight { get; set; } = .55f;
		public float MaxHeight { get; set; } = 4.5f;

		internal float[][] Vectors => new[] { Saddle, Rotation, Scale, Seat, SeatRotation, Interaction, Bounds, Exit, Cargo };
		internal static Vector3 Vec(float[] a) => new Vector3(a[0], a[1], a[2]);
		internal static void Range(float v, float lo, float hi)
		{
			if (!(v >= lo && v <= hi))
				throw new FormatException("Placement value outside its permitted range.");
		}

		internal void Validate()
		{
			if (Posture != "Horizontal" && Posture != "Vertical" && Posture != "Custom")
				throw new FormatException("Invalid mount posture.");
			if (Pose != "attach_chair" && Pose != "native")
				throw new FormatException("Unknown rider pose.");
			if (string.IsNullOrWhiteSpace(Bone) || Bone.Length > 180 || Bone.Any(char.IsControl) || Bone.Contains("..") ||
				Bone.StartsWith("/") || Bone.EndsWith("/") || Bone.Contains("//") || Bone == "@")
				throw new FormatException("Invalid attachment path.");
			for (int i = 0; i < Vectors.Length; i++)
			{
				var value = Vectors[i];
				if (value == null || value.Length != 3)
					throw new FormatException("Expected three placement coordinates.");
				foreach (float v in value)
					Range(v, Low(i), High(i));
			}
			Range(CargoRows, 0, 5);
			Range(Clearance, .25f, .8f);
			Range(MinHeight, .3f, 10);
			Range(MaxHeight, MinHeight + .05f, 12);
			if (Exit[0] * Exit[0] + Exit[2] * Exit[2] < .25f)
				throw new FormatException("Exit must be at least half a metre from the centre.");
		}
		internal static float Low(int i) => i == 1 || i == 4 ? -180 : i == 2 || i == 6 ? .05f : -8;
		internal static float High(int i) => i == 1 || i == 4 ? 180 : i == 2 || i == 6 ? 4 : 8;
	}

	public sealed class MountDocument
	{
		public RidingPolicy Riding { get; set; } = new();
		// Host lists exact approved prefab names. Do not duplicate hundreds of placements on the wire.
		[YamlMember(DefaultValuesHandling=DefaultValuesHandling.OmitNull)]
		public string[] InheritedFits {get;set;}
		internal void ExpandFits(Func<string,MountPlacement,bool> compatible)
		{
			if (!Enabled || InheritedFits==null) return;
			foreach (var id in InheritedFits)
				{
				if (Species.ContainsKey(id)) continue;
				// Older hosts listed the Brute as an inherited Greydwarf.
				if (id=="Greydwarf_Elite")
				{
					var brute=Standalone.SavedFit(id);
					if (compatible(id,brute)) Species.Add(id,brute);
					continue;
				}
				var parent=Standalone.FitParent(id);
				if (parent!=null && Species.TryGetValue(parent,out var fit) &&
					fit.Posture is "Horizontal" or "Vertical" && compatible(id,fit)) Species.Add(id,fit);
			}
		}
		public Dictionary<string, RideStats> Handling { get; set; }
		public Dictionary<string,string> SummonSources { get; set; } = new();
		public int SchemaVersion
		{
			get; set;
		}
		public bool Enabled
		{
			get; set;
		}
		public bool IndividualOverrides
		{
			get; set;
		}
		public Dictionary<string, MountPlacement> Species
		{
			get; set;
		}
		private static readonly IDeserializer reader = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).WithDuplicateKeyChecking().Build();
		private static readonly ISerializer writer = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance).DisableAliases().Build();
		internal static MountDocument Parse(string yaml)
		{
			if (string.IsNullOrWhiteSpace(yaml) || yaml.Length > 196608 || System.Text.Encoding.UTF8.GetByteCount(yaml) > 262144)
				throw new FormatException("Mounts.yaml exceeds the mount policy size limit or is empty.");
			var d = reader.Deserialize<MountDocument>(yaml);
			if (d?.SchemaVersion != 1 || d.Species == null || d.Species.Count > 256)
				throw new FormatException("Invalid mount profile schema.");
			if (d.InheritedFits!=null && (d.InheritedFits.Length>1024 || d.InheritedFits.Any(id=>
				string.IsNullOrEmpty(id) || id.Length>100 || (id!="Greydwarf_Elite" && Standalone.FitParent(id)==null))))
				throw new FormatException("Invalid inherited mount list.");
			if (d.Riding == null || !d.Riding.Valid()) throw new FormatException("Invalid riding policy.");
			if (d.SummonSources==null || d.SummonSources.Count>256 ||
				d.SummonSources.Any(pair=>string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length>100 ||
					string.IsNullOrWhiteSpace(pair.Value) || pair.Value.Length>100)) throw new FormatException("Invalid summon source.");
			if (d.Handling != null)
			{
				if (d.Handling.Count > 256) throw new FormatException("Too many riding overrides.");
				foreach (var pair in d.Handling)
					if (string.IsNullOrWhiteSpace(pair.Key) || pair.Key.Length > 100 || pair.Value == null || !pair.Value.Valid())
						throw new FormatException("Invalid riding stats for " + pair.Key);
			}
			foreach (var p in d.Species)
			{
				if (p.Key.Length > 100 || !p.Key.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '-') || p.Key.Length == 0 || p.Value == null)
					throw new FormatException("Invalid mount species.");
				p.Value.Validate();
			}
			return d;
		}
		internal static MountPlacement Resolve(MountPlacement basic, string individual, bool enabled)
		{
			if (!enabled || string.IsNullOrEmpty(individual))
				return basic;
			var p = Decode(individual);
			if (p.Posture != basic.Posture)
				throw new FormatException("Individual posture must match its species.");
			return p;
		}
		internal static string Encode(object value) => writer.Serialize(value);
		internal static LabSession ReadLab(string text)
		{
			var session=reader.Deserialize<LabSession>(text);
			foreach(var d in session.Drafts.Values)
			{
				d.Addon??="";
				if (string.IsNullOrEmpty(d.Trim)) d.Trim=null;
				d.Original=Encode(Decode(d.Original));
				d.Draft=Encode(Decode(d.Draft));
				d.Suggested=string.IsNullOrEmpty(d.Suggested)?null:Encode(Decode(d.Suggested));
				if (!string.IsNullOrEmpty(d.Staged)) d.Staged=Encode(Decode(d.Staged));
				else d.Staged=null;
			}
			return session;
		}
		internal static MountPlacement Decode(string text)
		{
			if (string.IsNullOrEmpty(text) || text.Length > 4096)
				throw new FormatException("Invalid placement size.");
			var p = reader.Deserialize<MountPlacement>(text) ?? throw new FormatException("Empty placement.");
			p.Validate();
			return p;
		}
		internal static string Defaults()
		{
			using var r = new StreamReader(typeof(MountDocument).Assembly.GetManifestResourceStream("KratyrTaming.Mounts.yaml"));
			return r.ReadToEnd();
		}
	}
}
