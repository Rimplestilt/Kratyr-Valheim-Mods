using System;
using System.IO;

namespace Kratyr.Taming
{
	// The model and the seat are siblings under MountFit.Frame. Convert just
	// the contact position through the model transform. Keep both transforms in the same parent frame.
	internal static class LabRider
	{
		private static void Rotate(float[] v,float[] angles,bool inverse)
		{
			void Axis(int i,int j,int k)
			{
				if (angles[k]==0) return;
				double radians=angles[k]*(inverse?-1:1)*Math.PI/180;
				double c=Math.Cos(radians),s=Math.Sin(radians);
				float a=v[i],b=v[j];
				v[i]=(float)(c*a-s*b);
				v[j]=(float)(s*a+c*b);
			}
			// Unity Quaternion.Euler applies Z, X, Y in order.
			if (inverse) { Axis(2,0,1); Axis(1,2,0); Axis(0,1,2); }
			else { Axis(0,1,2); Axis(1,2,0); Axis(2,0,1); }
		}
		// R_newSeat = R_newGear * inverse(R_oldGear) * R_oldSeat.
		// Convert the transformed basis back to Unity ZXY Euler angles only at the file boundary.
		internal static float[] Facing(float[] oldGear,float[] oldSeat,float[] gear)
		{
			float[] Axis(int index)
			{
				var v=new float[3]; v[index]=1;
				Rotate(v,oldSeat,false); Rotate(v,oldGear,true); Rotate(v,gear,false);
				return v;
			}
			var x=Axis(0); var y=Axis(1); var z=Axis(2);
			double horizontal=Math.Sqrt(z[0]*z[0]+z[2]*z[2]);
			float Degrees(double radians)=>(float)(radians*180/Math.PI);
			return new[]{Degrees(Math.Atan2(-z[1],horizontal)),
				Degrees(horizontal<1e-6?Math.Atan2(-x[2],x[0]):Math.Atan2(z[0],z[2])),
				horizontal<1e-6?0f:Degrees(Math.Atan2(x[1],y[1]))};
		}
		internal static float[] Offset(MountPlacement p)
		{
			var v=new float[3];
			for(int i=0;i<3;i++) v[i]=p.Seat[i]-p.Saddle[i];
			Rotate(v,p.Rotation,true);
			for(int i=0;i<3;i++) v[i]/=p.Scale[i];
			return v;
		}
		internal static void Position(MountPlacement p,float[] offset)
		{
			var v=new float[3];
			for(int i=0;i<3;i++) v[i]=offset[i]*p.Scale[i];
			ToFrame(p,v);
			p.Seat=v;
		}
		// Sitting surfaces measured in the current seat meshes (+Y up, +Z forward).
		// Transform the contact, not the player's root, with the fitted model.
		internal static void SeatContact(MountPlacement p,float[] v,bool rearEdge=false)
		{
			bool carrier=p.Posture=="Vertical";
			v[0]=0;
			v[1]=(carrier ? .06f : .12f)*p.Scale[1];
			// The carrier cushion runs from -0.215 to +0.255 m in mesh space.
			v[2]=carrier ? (rearEdge ? -.215f : .02f)*p.Scale[2] : 0;
			ToFrame(p,v);
		}
		private static void ToFrame(MountPlacement p,float[] v)
		{
			Rotate(v,p.Rotation,false);
			for(int i=0;i<3;i++) v[i]+=p.Saddle[i];
		}
		internal static void Align(MountPlacement p,MountPlacement basis)
		{
			if (p.Posture is not ("Horizontal" or "Vertical") || basis!=null && basis.Posture!=p.Posture)
				throw new FormatException("Select the matching saddle or carrier style.");
			Position(p,basis!=null ? Offset(basis) : p.Posture=="Horizontal" ?
				new[]{0f,.135f,.405f} : new[]{0f,-.12f,.22f});
			if (basis!=null)
			{
				p.SeatRotation=Facing(basis.Rotation,basis.SeatRotation,p.Rotation);
				p.Pose=basis.Pose;
			}
			else p.SeatRotation=(float[])p.Rotation.Clone();
			p.Validate();
		}
	}

	internal sealed partial class MountLab
	{
		private string RiderPath(string style)=>Path.Combine(DirectoryRoot,style=="Vertical"?"CarrierRider.yaml":"SaddleRider.yaml");
		private void AlignRider(MountPlacement p)
		{
			var file=RiderPath(p.Posture);
			MountPlacement basis=null;
			if (File.Exists(file))
			{
				if (new FileInfo(file).Length>8192) throw new FormatException("Oversized rider preset.");
				basis=MountDocument.Decode(File.ReadAllText(file));
			}
			LabRider.Align(p,basis);
		}
		private void RememberRider()
		{
			Require(Rig!=null && !Draft.Baseline && !errors.ContainsKey(Index) && Rig.Fit?.Gear,"Choose a valid draft with gear first.");
			var p=MountDocument.Decode(Draft.Draft);
			Require(p.Posture is "Horizontal" or "Vertical");
			Plugin.WriteFile(RiderPath(p.Posture),Draft.Draft);
			notice=(p.Posture=="Vertical"?"Carrier":"Saddle")+" rider default saved for this world. Use Align rider on existing drafts.";
		}
		private LabDraft NewDraft(MountPlacement p,string id, UnityEngine.GameObject source)
		{
			var original=MountDocument.Encode(p);
			var d=new LabDraft{Original=original,Draft=original};
			if (p.Posture=="Custom") return d;
			try
			{
				// Never stage a fit for host application just because it was previewed.
				var file=Path.Combine(Library,"Placement-"+id+".yaml");
				var copy=MountDocument.Decode(original);
				if (PackReview.SafeName(id) && File.Exists(file))
				{
					if (new FileInfo(file).Length>8192) throw new FormatException("Oversized saved fit.");
					copy=MountDocument.Decode(File.ReadAllText(file));
					copy.CargoRows=p.CargoRows;
					if (id=="Abomination" && copy.MaxHeight==4.5f) copy.MaxHeight=p.MaxHeight;
				}
				else if (ParentFit(id) is string parent)
				{
					if (savedFits.Contains(parent)) copy=CopySaved(parent,p,source,true);
					else return d;
				}
				else if (id is "BMP_BjornFriendly" or "Abomination" or "Barka" or "Blob" or "BlobLava") return d;
				else AlignRider(copy);
				MountFit.ValidateReference(source,copy);
				d.Draft=MountDocument.Encode(copy);
				d.Suggested=d.Draft;
			}
			catch (Exception ex) { notice="Using original seat. "+ex.GetBaseException().Message; }
			return d;
		}
	}
}
