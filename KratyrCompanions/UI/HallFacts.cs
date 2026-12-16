using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Kratyr.Companions
{
	// Presentation values only. Never retain a Character, inventory, handler or target in a page.
	internal sealed class HallFacts
	{
		internal readonly List<(int Tab,string Label,string Value)> Rows=new();
		private static string Plain(string text,int limit)
		{
			text=Regex.Replace(text??"","</?color[^>]*>","");
			return text.Length<=limit?text:text.Substring(0,limit);
		}
		internal void Add(int tab,string label,string value)
		{
			if(Rows.Count<150 && !string.IsNullOrWhiteSpace(value))
				Rows.Add((tab,Plain(label,72),Plain(value,190)));
		}
		internal string Pack()
		{
			using var buffer=new MemoryStream();
			using(var w=new BinaryWriter(new GZipStream(buffer,CompressionMode.Compress,true)))
			{
				w.Write((byte)1);w.Write((byte)Rows.Count);
				foreach(var row in Rows){w.Write((byte)row.Tab);w.Write(row.Label);w.Write(row.Value);}
			}
			string raw=Convert.ToBase64String(buffer.ToArray());
			return raw.Length<=HallSnapshot.MaxDetail?raw:"";
		}
		internal static HallFacts Restore(string raw)
		{
			if(string.IsNullOrEmpty(raw) || raw.Length>HallSnapshot.MaxDetail) return null;
			try
			{
				using var buffer=new MemoryStream(Convert.FromBase64String(raw));
				using var zip=new GZipStream(buffer,CompressionMode.Decompress);
				using var r=new BinaryReader(zip);
				if(r.ReadByte()!=1) return null;
				var facts=new HallFacts();
				int count=r.ReadByte();
				if(count>150) return null;
				for(int i=0;i<count;i++) facts.Add(r.ReadByte(),r.ReadString(),r.ReadString());
				return facts;
			}
			catch(Exception){ return null; }
		}
		internal void IncludeEarlier(HallFacts prior,long stamp)
		{
			if(prior==null || stamp<=0 || stamp>DateTime.MaxValue.Ticks) return;
			var current=new HashSet<(int,string)>(Rows.Select(r=>(r.Tab,r.Label)));
			foreach(var row in prior.Rows)
				if(row.Label=="Observed health" || !current.Contains((row.Tab,row.Label))) Add(row.Tab,"Earlier · "+row.Label,row.Value);
			Add(0,"Earlier fields · fading began",new DateTime(stamp,DateTimeKind.Utc).ToString("u"));
		}
		internal static HallFacts Read(ZDO data,Character body,long viewer)
		{
			var facts=new HallFacts();
			bool kit=Construct.IsPrefab(data);
			void Add(int tab,string label,string value)=>facts.Add(tab,label,value);
			try
			{
				if(body)
				{
					Add(1,"Observed health",$"{body.GetHealth():0.##} / {body.GetMaxHealth():0.##} HP");
					Add(1,"Walk / run speed",$"{body.m_walkSpeed:0.##} / {body.m_runSpeed:0.##} m/s");
					Add(1,"Armor",body.GetBodyArmor().ToString("0.##"));
					if(!kit) Add(0,"Sex",CreaturePageSex.Read(body));
					if (!kit && KratyrTamingIntegration.MountRows!=null)
					{
						try
						{
							var mount=KratyrTamingIntegration.MountRows(body,"history");
							if (mount?.Count>0)
							{
								var header=mount[0];
								Add(7,"Recorded profile",header[11]+" / "+header[8]);
								Add(7,"Equipment",header[3]+" / "+header[5]);
								Add(7,"Aptitude",header[9]);
								foreach (var row in mount)
									if (row.Length==5) Add(7,row[0],row[3]+"  (base "+row[1]+", innate "+row[2]+")  "+row[4]);
							}
						}
						catch (Exception) { Add(7,"Profile","Unavailable"); }
					}
					var modifiers=CreaturePageModifiers.Read(body);
					if(modifiers.StarLevel!=null) Add(0,"Star modifiers",string.Join(", ",modifiers.StarLevel));
					if(modifiers.Elite!=null) Add(0,"Elite traits",string.Join(", ",modifiers.Elite));
				}
				if(CreatureTraining.HasHistory(data) && CreatureTraining.Read(data) is CreatureTrainingRecord record)
				{
					Add(2,"Level · current XP",$"{record.Level} · {record.XP:N2} XP");
					Add(2,"Allocated / unspent TP",$"{record.RefundablePoints} / {record.Points}");
					Add(2,"Purchased stars",record.StarPurchases.ToString());
					Add(2,"Attributes","Natural + allocated = permanent");
					for(int i=0;i<record.Attributes.Length;i++)
					{
						var a=record.Attributes[i];
						Add(2,((CreatureAttribute)i).ToString(),$"{a.Natural} + {a.Allocated} = {a.Natural+a.Allocated} · {a.XP:N1} XP");
					}
					if(record.Traits!=null) for(int i=0;i<record.Traits.Length;i++)
					{
						var trait=CreatureTraits.Find(record.Traits[i]);
						int rank=record.TraitRank(i);
						string kind=kit?"Aspect":"Trait";
						string name=trait?.Name??"Unknown";
						string value=trait==null?"Unavailable":CreatureTraining.TraitText(trait,rank,CreatureTraining.BodyTraits(data));
						Add(kit?4:3,$"{kind} #{(ushort)record.Traits[i]} {name} ({rank})",value);
					}
				}
				if(kit)
				{
					Add(4,"Chassis",Construct.ShapeOf(data)?.ToString());
					foreach(var part in ConstructAssembly.Parts)
						if(!Construct.PartMissing(data,part) && GolemAugments.Decode(data.GetString(GolemAugments.KeyFor(part)),out var rolls))
							foreach(var roll in rolls) Add(4,part.ToString(),roll.Def.Id+" · Tier "+roll.Tier);
				}
				else
				{
					if(GameAccess.IsSummon(data)) Add(4,"Origin","Summoned");
					var raw=TemperamentStorage.Read(data);
					if(raw!=null && TemperamentRecord.Decode(raw,out var recordMood)==TemperamentDataStatus.Valid)
					{
						Add(3,"Temperament",recordMood.Primary+(recordMood.Secondary==PersonalityLabel.Unknown?"":" / "+recordMood.Secondary));
						Add(3,"Preference",recordMood.Preference.ToString());
						var p=recordMood.Personality;
						Add(3,"Aggression / courage / curiosity",$"{p.Aggression} / {p.Courage} / {p.Curiosity}");
						Add(3,"Sociability / energy / patience",$"{p.Sociability} / {p.Energy} / {p.Patience}");
						Add(3,"Volatility / independence / sensitivity",$"{p.Volatility} / {p.Independence} / {p.Sensitivity}");
					}
					if(ShadowCheckpoint.Read(ShadowTemperament.Bytes(data),out var axes,out _,out long stamp))
					{
						var mood=TemperamentRules.Project(axes,stamp,default);
						Add(3,"Last mood checkpoint",mood.General+" · "+mood.Primary);
						Add(3,"Happiness / fear / stress",$"{axes.Happiness} / {axes.Fear} / {axes.Stress}");
						Add(3,"Anger / excitement / fatigue",$"{axes.Anger} / {axes.Excitement} / {axes.Fatigue}");
						Add(3,"Boredom / loneliness / confidence",$"{axes.Boredom} / {axes.Loneliness} / {axes.Confidence}");
					}
				}
			}
			catch(Exception){ Add(0,"Coverage","Partial · provider data unavailable"); }
			if(body)
			{
				try
				{
					var book=new CreatureBookStats(body,data,body.GetComponent<Construct>(),false,viewer);
					void Section(BookSection s)
					{
						foreach(var row in s.Rows) Add(1,s.Title+" · "+row.Label,row.Value);
						foreach(var note in s.Notes) Add(1,s.Title,note);
						foreach(var child in s.Children) Section(child);
					}
					foreach(var attack in book.Attacks) Add(1,attack.Name,attack.Base+" + "+attack.Added+" → "+attack.Final);
					for(int i=0;i<CreatureBookStats.Types.Length;i++)
					{
						Add(1,CreatureBookStats.Types[i]+" resistance",book.Defense[i]?.text);
						if(book.HasOutgoing) Add(1,CreatureBookStats.Types[i]+" damage bonus",book.Outgoing[i]?.text);
					}
					foreach(var section in new[]{book.Summary,book.Final,book.Health,book.Damage,book.Bonuses,book.Training,book.Parts,book.Full}) Section(section);
				}
				catch(Exception){ Add(1,"Coverage","Partial · some stats unavailable"); }
			}
			return facts;
		}
	}
}
