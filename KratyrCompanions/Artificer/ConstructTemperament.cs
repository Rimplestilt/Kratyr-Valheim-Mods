using System;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		internal const string DispositionKey="KC_Construct.DispositionV1";
		private static readonly int DispositionHash=DispositionKey.GetStableHashCode();
		private static readonly int DriveReady="KC_Construct.DriveReadyV1".GetStableHashCode();
		private double nextDriveCheck;

		internal static CoreDisposition Profile(ZDO data)
		{
			int stored=data.GetInt(DispositionHash);
			return stored>0 && stored<=(int)CoreDisposition.Enduring ? (CoreDisposition)stored : CoreDisposition.Unknown;
		}
		private static void EnsureProfile(ZDO data)
		{
			if(OriginRuntime.Enabled && data.IsOwner() && data.GetInt(DispositionHash)==0)
				data.Set(DispositionHash,(int)OriginRules.Disposition(data.m_uid.UserID,data.m_uid.ID));
		}
		internal static void CopyProfileToKit(ZDO data,ItemDrop.ItemData kit)
		{
			int raw=data.GetInt(DispositionHash);
			if(raw!=0) kit.m_customData[DispositionKey]=raw.ToString(CultureInfo.InvariantCulture);
		}
		internal static void RestoreKitProfile(ZDO data,ItemDrop.ItemData kit)
		{
			if(data.IsOwner() && data.GetInt(DispositionHash)==0 && kit.m_customData.TryGetValue(DispositionKey,out var text)
				&& int.TryParse(text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int raw) && raw!=0)
				data.Set(DispositionHash,raw);
		}
		internal static SpecificMood OperatingCondition(ZDO data)
		{
			if(!OriginRuntime.Enabled || !Valid(data) || Profile(data)==CoreDisposition.Unknown) return SpecificMood.Unknown;
			var health=Integrity(data);
			var mode=ModeFor(data);
			bool overdrive=mode==CompanionAbility.Overdrive;
			bool speed=mode==CompanionAbility.SpeedMode;
			return OriginRules.Operation(health.x,health.y,health.z,data.GetInt(MissingPartsKey)!=0,overdrive,
				overdrive && data.GetLong(FuelUntil)>Clock,overdrive && data.GetInt(LeftKey)<=0,
				data.GetLong(OilKey)>Loyalty.Now,speed && ConstructModules.Stat(data,ModuleKind.Efficiency)>0,speed);
		}
		internal string OperationalDetail()
		{
			var data=Data;
			var condition=OperatingCondition(data);
			var lines = new System.Text.StringBuilder();
			if (condition != SpecificMood.Unknown)
				lines.Append(PresentationText.Get(Profile(data).ToString())).Append(" \u00b7 ")
					.Append(PresentationText.Get(OriginRules.Label(condition))).Append('\n');

			var health = Integrity(data);
			lines.Append(PresentationText.Get("Integrity")).Append(": ");
			for (var part = ConstructPart.Chassis; part <= ConstructPart.Joints; part++)
			{
				if (part != ConstructPart.Chassis) lines.Append(" \u00b7 ");
				lines.Append(PresentationText.Get(ConstructAssembly.Label(part))).Append(' ');
				if (PartMissing(data, part)) lines.Append(PresentationText.Get("Missing"));
				else lines.Append(health[(int)part].ToString("0")).Append('%');
			}
			for (int slot = 0; slot < ConstructPockets.ModuleSlots; slot++)
			{
				var kind = ConstructModules.Kind(data, slot);
				if (kind == ModuleKind.Empty) continue;
				lines.Append('\n').Append(PresentationText.Get("Slot")).Append(' ').Append(slot + 1).Append(" \u00b7 ")
					.Append(ConstructModules.Name(kind)).Append(' ').Append(ConstructModules.Condition(data, slot).ToString("0")).Append('%');
			}
			string energy = EnergyStatus(data);
			if (energy != null) lines.Append('\n').Append(PresentationText.Get(energy));
			return lines.ToString();
		}

		private static string EnergyStatus(ZDO data)
		{
			long now=Clock;
			long ready=data.GetLong(ChargeReady);
			if (ready>now && ready-now<=5000) return "Primed · Recharge in progress";
			if (ModeFor(data)==CompanionAbility.Overdrive && data.GetLong(FuelUntil)>now) return "Energized · Overdrive fuel active";
			return null;
		}

		private void CheckDriveAfterRunning(ZDO data)
		{
			if(!OriginRuntime.Enabled || !CompanionNetwork.LoyaltyRules.DriveFaults || !BondSpeedPatches.MovementAvailable || data?.IsOwner()!=true
				|| !Valid(data) || CompanionFading.Blocking(data) || Body.IsDead() || Body.IsTeleporting() || Repairing(data) || LeadershipAbilities.Holding(data)
				|| CompanionNetwork.HasActiveAbilityOrder(data) || CompanionNetwork.StaffGroundActive(data)) return;
			long now=Loyalty.Now;
			var profile=Profile(data);
			float joints=Condition(ConstructPart.Joints);
			if(now<=0 || now<nextDriveCheck || joints<=0 || joints>OriginRules.JointThreshold(profile)
				|| CompanionDeadlines.CooldownRemaining(data,DriveReady,now,186)>0) return;
			nextDriveCheck=now+30;
			if(!OriginRules.Hesitates(profile,joints,UnityEngine.Random.value)) return;
			long end=now+4;
			data.Set(DriveReady,end+180);
			DriveHesitation.Begin(Body,data,end);
			if (PerformanceTrace.Sampling) PerformanceTrace.DriveHesitations++;
		}
	}

	internal static class DriveHesitation
	{
		private sealed class Lease
		{
			internal ZDO Data;
			internal long End, Revision;
			internal ushort Epoch;
		}
		private static ConditionalWeakTable<Character,Lease> active=new();
		private static int count;
		internal static void Reset() { if(count>0) active=new(); count=0; }
		internal static void Cancel(Character body)
		{
			if(count>0 && !ReferenceEquals(body,null) && active.Remove(body)) count--;
		}
		internal static void OnService(Character body,ZDO data,float joints)
		{
			if(count>0 && (joints<=0 || joints>OriginRules.JointThreshold(Construct.Profile(data)))) Cancel(body);
		}
		internal static void Begin(Character body,ZDO data,long end)
		{
			Cancel(body);
			active.Add(body,new Lease { Data=data,End=end,Epoch=data.OwnerRevision,Revision=data.GetLong(CompanionState.RevisionKey) });
			count++;
		}
		internal static void Apply(Character body,ref float speed)
		{
			if(count==0 || !active.TryGetValue(body,out var lease)) return;
			var data=lease.Data;
			long now=Loyalty.Now;
			if(!OriginRuntime.Enabled || !CompanionNetwork.LoyaltyRules.DriveFaults || !ReferenceEquals(GameAccess.Data(body),data) || !data.IsOwner()
				|| lease.Epoch!=data.OwnerRevision || lease.Revision!=data.GetLong(CompanionState.RevisionKey) || !Construct.Valid(data)
				|| !OriginRules.WithinDriveWindow(now,lease.End) || CompanionFading.Blocking(data) || body.IsDead() || body.IsTeleporting() || Construct.Repairing(data)
				|| LeadershipAbilities.Holding(data) || CompanionNetwork.HasActiveAbilityOrder(data) || CompanionNetwork.StaffGroundActive(data))
			{ Cancel(body); return; }
			speed*=.92f;
		}
	}
}
