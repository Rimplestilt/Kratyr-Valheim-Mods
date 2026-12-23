using System;
using System.Security.Cryptography;

namespace Kratyr.Taming
{
    internal enum AirMode { Hover, Cruise, Boost, Climb, Descend, Glide }
    internal sealed class FlightStats
    {
        internal static readonly string[] Keys={"airSpeed","airBurst","airTurn","airControl","airClimb","flightEfficiency","drakeAttackEfficiency","seekerPower","seekerGlide"};
        internal static float[] Roll(string seed)
        {
            if (!Guid.TryParseExact(seed,"N",out var id)) return null;
            using var hash=SHA256.Create();
            var a=new float[Keys.Length];
            string prefix="KT.Flight.v1|"+id.ToString("N")+"|";
            for(int i=0;i<a.Length;i++) a[i]=RidingPolicy.Gaussian(hash,prefix+Keys[i]);
            return a;
        }
        internal readonly float Training,Price,Power,Glide,Attack,SpeedRoll,Speed,Boost,Turn,Acceleration,Response,Brake,Climb,Down,Efficiency,Extra,Seat;
        internal readonly float[] Raw,Applied;
        internal readonly bool Seeker;
        private readonly bool wraith, gjall;
        internal readonly float AttackFactor;
        private readonly float moving,cruising;
        internal FlightStats(string id,RidingPolicy rules,float[] raw,float speed,float efficiency,float duration,RiderProfile rider,
            float c,float a,float s,float e,float d,RidingGear.Grade? tier,RidingGear guard,float trait,float turnTrait=0,float modeSpeed=1f,float[] wings=null)
        {
            // KC V3 sends deltas independently of innate rolls and the V2 trait layout.
            float Factor(int i)=>1+(wings?[i]??0);
            moving=Factor(0);
            cruising=Factor(8);
            AttackFactor=Factor(7);
            Raw=raw;
            Seeker=id=="Seeker";
            wraith=RideFlight.Wraith(id);
            gjall=RideFlight.Gjall(id);
            Applied=new float[Keys.Length];
            for(int i=0;i<Keys.Length;i++)
            {
                float v=raw!=null ? raw[i] : i switch {0=>speed,5=>efficiency,6=>efficiency,7=>duration/5-1,_=>0};
                Applied[i]=rules.Innate ? v*(rules.AptitudeScales.TryGetValue(Keys[i],out float scale)?scale:1) : 0;
            }
            float p=rider.Mastery;
            Seat=tier==RidingGear.Grade.Wayfarer?.07f:tier==RidingGear.Grade.Mistbound?.18f:0;
            Training=1+.25f*p+.25f*c+.05f*s+Seat;
            Efficiency=Applied[5];
            Price=(1-Efficiency)/Training;
            Extra=(1+trait)*(1+(guard?.Drain??0));
            Power=Factor(1)*5*(1+Applied[7])*Training*(1+.30f*e);
            Glide=2*(1+.10f*c+.10f*p+.10f*e)*(1+Applied[8]);
            Attack=Applied[6];
            SpeedRoll=Applied[0];
            float pace=modeSpeed*(1+SpeedRoll)*(1+.03f*a+.03f*c+.02f*p)*(1-(guard?.Drag??0));
            Speed=pace*rider.Jog;
            Boost=gjall ? Speed : pace*rider.Run*1.30f;
            Acceleration=Factor(4)*(1+Applied[1])*(1+.10f*s+.08f*c+.04f*p)*rider.Accel;
            Turn=Factor(3)*(1+Applied[2])*(1+.12f*a+.06f*p+turnTrait);
            Response=Factor(5)*(1+Applied[3])*(1+.08f*d+.06f*c+.04f*p)*rider.Response;
            Brake=Factor(2)*(1+.5f*Applied[3])*(1+.08f*d+.06f*a);
            Climb=Factor(6)*(1+Applied[4])*(1+.08f*s+.06f*c);
            Down=(1+.5f*Applied[3])*(1+.08f*a+.06f*d);
        }
        internal static bool Capacity(float x)=>x>0 && x<10000000;
        internal static float Additional(float multiplier) => !Capacity(multiplier)?1:multiplier>=.75f?multiplier:
            .5f+.25f*(float)Math.Exp((multiplier-.75f)*4);
        internal float Rate(AirMode mode,float basis,float max,float discount,bool forced=false)
        {
            if(gjall || !Capacity(basis)||!Capacity(max)) return 0;
            // Drake gliding is normal cruise, including all movement discounts.
            // Seeker gliding retains its timed, lower-cost phase.
            if (!Seeker && mode==AirMode.Glide) { mode=AirMode.Cruise; forced=false; }
            float unit=.01f*basis*Price;
            // Wraiths spend half their former blended drain in motion and a quarter at rest.
            float rate=Seeker ? unit*(mode switch {AirMode.Boost=>12,AirMode.Climb=>8,AirMode.Cruise=>7,AirMode.Glide=>4,_=>5}) :
                mode switch {AirMode.Hover=>max/(1000*(float)Math.Sqrt(max/basis/Price)),AirMode.Boost=>2*unit,
                    AirMode.Climb=>1.35f*unit,AirMode.Descend=>.75f*unit,_=>unit};
            if (wraith) rate=(mode==AirMode.Hover ? .125f : .25f)*(rate+unit*(mode switch {AirMode.Boost=>12,AirMode.Climb=>8,AirMode.Cruise=>7,_=>5}));
            if (!forced && mode is not (AirMode.Hover or AirMode.Glide))
            {
                rate*=moving;
                if (mode is AirMode.Cruise or AirMode.Boost) rate*=cruising;
            }
            return rate*Additional(Extra*discount);
        }
    }
}
