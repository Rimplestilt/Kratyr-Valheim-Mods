using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class Chronicle
	{
		private sealed class Service : ServiceProgress
		{
			internal bool MaxSaved;
			internal int Key,Seconds,Metres,Lent,Kills,Elites,Bosses,Finals,Biomes;
			internal float Discovery;
			internal string Tag;
			internal float At=-1, SecondsCarry, MetresCarry, LastBond;
			internal long Lender;
			internal int Pending, PendingLoan;
			internal void Save(ZDO wallet)
			{
				var p=new ZPackage();
				p.Write(Tag); p.Write(Seconds); p.Write(Metres); p.Write(Borrowed); p.Write(Lent);
				p.Write(Flags); p.Write(Peak); p.Write(Growth);
				p.Write(Kills);p.Write(Elites);p.Write(Bosses);p.Write(Finals);p.Write(Biomes);
				wallet.Set(Key,p.GetArray());
			}
		}
		private sealed class Journal
		{
			internal ZDO Wallet;
			internal readonly Dictionary<ZDOID,Service> Entries=new();
			internal float RouteAt=-1, LoanAt=-1, BoatAt=-1, Route, Loan, Boat;
			internal Ship Ship;
			internal Vector3 ShipPosition;
			internal Service Entry(ZDO data,bool create=true)
			{
				var id=Identity(data);
				if(Entries.TryGetValue(id,out var item)) return item;
				string tag="KC.Travel.1."+World(data)+"."+id.UserID+"."+id.ID;
				int key=tag.GetStableHashCode();
				byte[] bytes=Wallet.GetByteArray(key);
				item=new Service{Key=key,Tag=tag};
				if(bytes==null || bytes.Length==0)
				{
					const string count="KC.Travel.Count";
					int n=Wallet.GetInt(count);
					if(!create || n>=128) return null;
					Wallet.Set(count,n+1);
					item.Save(Wallet);
				}
				else
				{
					try
					{
						var p=new ZPackage(bytes);
						if(p.ReadString()!=tag) return null;
						item.Seconds=p.ReadInt(); item.Metres=p.ReadInt(); item.Borrowed=p.ReadInt(); item.Lent=p.ReadInt();
						item.Flags=p.ReadInt(); item.Peak=p.ReadSingle(); item.Growth=p.ReadSingle();
						item.Kills=p.ReadInt();item.Elites=p.ReadInt();item.Bosses=p.ReadInt();item.Finals=p.ReadInt();item.Biomes=p.ReadInt();
					}
					catch(Exception){return null;}
				}
				Entries.Add(id,item);
				return item;
			}
		}
		private static readonly Dictionary<long,Journal> journeys=new();
		private static Journal JournalFor(long actor)
		{
			if(journeys.TryGetValue(actor,out var journal)) return journal;
			var wallet=SoulEssence.Wallet(actor,true);
			if(wallet==null || !wallet.IsOwner()) return null;
			return journeys[actor]=new Journal{Wallet=wallet};
		}
		// Only the seven canonical boss prefabs contribute to the fixed roster.
		private static readonly int[] bosses=Array.ConvertAll(new[]{"Eikthyr","gd_king","Bonemass","Dragon","GoblinKing","SeekerQueen","Fader"},s=>s.GetStableHashCode());
		internal static int BossBit(int prefab)
		{
			int index=Array.IndexOf(bosses,prefab);
			return index<0 ? 0 : 1<<index;
		}
		internal static int Biome(Vector3 p)
		{
			var b=Heightmap.FindBiome(p);
			return b is Heightmap.Biome.Meadows or Heightmap.Biome.BlackForest or Heightmap.Biome.Swamp or Heightmap.Biome.Mountain
				or Heightmap.Biome.Plains or Heightmap.Biome.Mistlands or Heightmap.Biome.AshLands or Heightmap.Biome.DeepNorth or Heightmap.Biome.Ocean ? (int)b : 0;
		}
		internal static void RecordKiller(ZDO data,long actor,int kind,bool elite)
		{
			if(data==null || actor==0) return;
			var journal=JournalFor(actor);
			var item=journal?.Entry(data);
			if(item==null) return;
			HostActivity(actor,"mask.combat",Biome(data.GetPosition()));
			if(item.Kills<10000)
			{
				HostActivity(actor,"peak.kills",++item.Kills);
				if(item.Kills==100)
				{
					HostActivity(actor,"combat.old_guard");
					if(kind==0) HostActivity(actor,"summoner.spectral_veterans");
					if(kind==1) HostActivity(actor,"beast.blood_pack");
					if(kind==3) HostActivity(actor,"art.stone_army");
				}
			}
			if(elite && item.Elites<750) HostActivity(actor,"peak.elites",++item.Elites);
			item.Save(journal.Wallet);
		}
		internal static void RecordBoss(ZDO data,long actor,int bit,bool final)
		{
			var journal=JournalFor(actor);
			var item=journal?.Entry(data);
			if(item==null) return;
			if(item.Once(64)) HostActivity(actor,"combat.warband");
			item.Bosses|=bit;
			if(final){item.Finals|=bit;HostActivity(actor,"mask.boss",bit);}
			HostActivity(actor,"peak.bosses",ChronicleActivity.Bits(item.Bosses));
			if(item.Bosses==127 && ChronicleActivity.Bits(item.Finals)>=3 && item.Once(128)) HostActivity(actor,"mythic.companion_gods");
			item.Save(journal.Wallet);
		}

		private static void Route(long actor,string key,float distance,ref float carry)
		{
			carry+=distance;
			if(carry<50) return;
			int meters=(int)carry;
			carry-=meters;
			HostActivity(actor,key,meters);
		}
		internal static void Journey(ZDO data,long actor,float now,float delta,float distance,float moved)
		{
			if(actor==0 || !(delta>0 && delta<=4) || !CompanionNetwork.IsHost) return;
			var state=Construct.IsPrefab(data)?Construct.State(data):CompanionState.Read(data,false);
			if(state.Controller!=actor || state.AwaitingSlot || state.Lost || CompanionFading.Blocking(data)) return;
			var journal=JournalFor(actor);
			if(journal==null) return;
			if(journal.RouteAt!=now)
			{
				journal.RouteAt=now;
				Route(actor,"journey.shared_distance",distance,ref journal.Route);
				var player=GameAccess.FindPlayer(actor);
				var ship=player ? player.GetStandingOnShip() ?? player.GetControlledShip() : null;
				if(ship)
				{
					var position=ship.transform.position;
					if(journal.Ship==ship && Math.Abs(now-journal.BoatAt-delta)<.01f)
					{
						float sailed=Vector3.Distance(position,journal.ShipPosition);
						if(sailed>=1 && sailed<=40) Route(actor,"journey.boat_distance",Math.Min(distance,sailed),ref journal.Boat);
					}
					journal.ShipPosition=position;
					journal.BoatAt=now;
				}
				journal.Ship=ship;
			}
			bool loan=state.Owner!=0 && state.Owner!=actor && state.Borrower==actor;
			if(loan && journal.LoanAt!=now)
			{
				journal.LoanAt=now;
				Route(actor,"loan.borrowed_travel",distance,ref journal.Loan);
			}
			var service=journal.Entry(data);
			if(service==null || service.At==now) return;
			long lender=loan?state.Owner:0;
			bool continuous=Math.Abs(now-service.At-delta)<.01f && service.Lender==lender;
			float bond=CompanionBond.Value(data,actor);
			service.At=now; service.Lender=lender;
			if(!continuous)
			{
				service.LastBond=bond;
				service.Observe(bond,bond,false);
				if(bond>=100 && !service.MaxSaved){service.MaxSaved=true;service.Save(journal.Wallet);}
				return;
			}
			service.SecondsCarry+=Math.Min(3f,delta);
			service.MetresCarry+=moved;
			int seconds=(int)service.SecondsCarry, meters=(int)service.MetresCarry;
			service.SecondsCarry-=seconds; service.MetresCarry-=meters;
			service.Seconds=Math.Min(2000000,service.Seconds+seconds);
			service.Metres=Math.Min(1000000,service.Metres+meters);
			service.Pending+=seconds;
			bool checkpoint=service.Pending>=60;
			if(service.Seconds>=3600 && service.Seconds-seconds<3600) Credit(actor,data,ChronicleFact.ServiceForms);
			if(service.Seconds>=60 && service.Seconds-seconds<60 && state.Owner==actor && Specializations.Classify(data)==CompanionKind.Enemy)
				Credit(actor,data,ChronicleFact.WardenForms);
			if(checkpoint)
			{
				if(service.Seconds>=72000 && service.Seconds-service.Pending<72000) HostActivity(actor,"service.veteran_company");
				HostActivity(actor,"peak.hours",service.Seconds);
				HostActivity(actor,"peak.travel",service.Metres);
				service.Pending=0;
			}
			service.Discovery+=moved;
			if(service.Discovery>=50)
			{
				service.Discovery=0;
				int bit=Biome(data.GetPosition());
				HostActivity(actor,"mask.journey",bit);
				if(bond>=100 && bit!=0 && (service.Biomes&bit)==0)
				{
					service.Biomes|=bit;
					HostActivity(actor,"peak.expedition",ChronicleActivity.Bits(service.Biomes));
					checkpoint=true;
				}
			}
			if(bond>=100 && service.Seconds>=72000 && service.Once(256))
			{
				HostActivity(actor,"care.bonded_veterans");
				checkpoint=true;
			}
			if(loan)
			{
				service.Borrowed+=seconds;
				service.PendingLoan+=seconds;
				var owner=JournalFor(lender);
				var lent=owner?.Entry(data);
				if(lent!=null)
				{
					lent.Lent+=seconds;
					if(lent.Lent>=600 && lent.Lent-seconds<600) HostActivity(lender,"deed.first_lend");
					if(lent.Lent>=3600 && lent.Lent-seconds<3600) HostActivity(lender,"loan.lent_unique");
				}
				if(service.Borrowed>=600 && service.Borrowed-seconds<600) HostActivity(actor,"deed.first_loan");
				if(service.Borrowed>=3600 && service.Borrowed-seconds<3600) HostActivity(actor,"general.borrowed_service");
				if(service.PendingLoan>=60)
				{
					HostActivity(actor,"loan.borrowed_hours",service.PendingLoan);
					HostActivity(actor,"peak.loan",service.Borrowed);
					service.PendingLoan=0;
					checkpoint=true;
				}
				if(lent!=null && (lent.PendingLoan+=seconds)>=60)
				{
					HostActivity(lender,"loan.lent_hours",lent.PendingLoan);
					lent.PendingLoan=0;
					checkpoint=true;
				}
				if(service.Observe(service.LastBond,bond,true))
				{
					HostActivity(actor,"loan.borrowed_bonded");
					if(lent!=null && lent.Once(ServiceProgress.LenderBond)) HostActivity(lender,"loan.lender_bonded");
					checkpoint=true;
				}
				if((service.Flags&ServiceProgress.Qualified)!=0 && service.Borrowed>=72000 && service.Once(ServiceProgress.LongBond))
				{
					HostActivity(actor,"mythic.loan_fellowship");
					if(lent!=null && lent.Lent>=72000 && lent.Once(ServiceProgress.LongLent)) HostActivity(lender,"mythic.lender_legacy");
					checkpoint=true;
				}
				if(checkpoint) lent?.Save(owner.Wallet);
			}
			else service.Observe(service.LastBond,bond,false);
			service.LastBond=bond;
			if(checkpoint || bond>=100 && !service.MaxSaved)
			{
				service.MaxSaved=bond>=100;
				service.Save(journal.Wallet);
				if(state.Owner==actor) HallUpdate(data,actor,state.Borrower!=0?HallStatus.Loaned:HallStatus.LastKnown,false);
			}
		}
		// Remember a maximum even if it was attained off-route or before lending.
		// An accepted simulation-owner witness may precede the next travel sample.
		private static void RememberMaximum(ZDO data,long actor,CompanionState state)
		{
			var journal=JournalFor(actor);
			var entry=journal?.Entry(data);
			if(entry==null || entry.Peak>=100) return;
			bool active=state.Borrower==actor && state.Controller==actor && state.Owner!=actor && state.Owner!=0
				&& entry.Lender==state.Owner && entry.At>=0 && Time.unscaledTime-entry.At<=3;
			if(entry.Observe(entry.LastBond,100,active))
			{
				HostActivity(actor,"loan.borrowed_bonded");
				var owner=JournalFor(state.Owner);
				var lent=owner?.Entry(data);
				if(lent!=null && lent.Once(ServiceProgress.LenderBond))
				{
					HostActivity(state.Owner,"loan.lender_bonded");
					lent.Save(owner.Wallet);
				}
			}
			entry.MaxSaved=true;
			entry.Save(journal.Wallet);
		}

		private static void EndLoan(ZDO data,long owner,long borrower,long next)
		{
			var journal=JournalFor(owner);
			var lent=journal?.Entry(data,next==borrower);
			if(lent==null) return;
			var other=JournalFor(borrower);
			var service=other?.Entry(data,false);
			if(service!=null){service.At=-1; service.Save(other.Wallet);}
			if(next==borrower && lent.Once(ServiceProgress.Transferred))
			{
				HostActivity(owner,"deed.transfer_ownership");
				var received=other?.Entry(data);
				if(received!=null){received.Once(ServiceProgress.Transferred);received.Save(other.Wallet);}
			}
			if(next==owner && lent.Lent>=3600)
			{
				HostActivity(owner,"deed.return_loan");
				if(lent.Lent>=18000 && lent.Once(ServiceProgress.Returned)) HostActivity(owner,"loan.returned_veterans");
			}
			lent.Save(journal.Wallet);
		}
	}
}
