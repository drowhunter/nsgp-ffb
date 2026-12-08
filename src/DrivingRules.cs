using System;

namespace NsgpWheel {
// Unitless pedal demands and Unity speed in metres per second.
internal static class DrivingRules {
    internal static float Pedal(int sample,int rest,int full,float dead) {
        if(full==rest) return 0;
        float value=(sample-rest)/(float)(full-rest);
        // Ignore small positive offsets on released load-cell or analog pedals.
        if(value<=0.005f) return 0;
        return Math.Max(0,Math.Min(1,(value-dead)/(1-dead)));
    }
    internal static int SelectDirection(int current,int requested,float speed,float accelerator) {
        return Math.Abs(speed)<1f/3.6f && accelerator==0 ? Math.Max(-1,Math.Min(1,requested)) : current;
    }
    internal static float Propulsion(int direction,float accelerator,float brake) {
        return brake>0 ? 0 : direction*accelerator;
    }
    internal static float RollingAlignment(float speed) {
        float rolling=Math.Max(0,speed-0.2f);
        return rolling/(rolling+7f);
    }
    internal static float BumpKick(float loadRise,float threshold) {
        return Math.Min(1,Math.Max(0,loadRise-threshold)/1.5f);
    }
    internal static float CollisionKick(float normalSpeed,float side) {
        float magnitude=Math.Min(1,Math.Max(0,normalSpeed-0.8f)/9f);
        return side<0?-magnitude:magnitude;
    }
    // Slip is expressed in multiples of the tire's current friction-curve peak.
    internal static float Trail(float slip) {
        float excess=Math.Max(0,Math.Abs(slip)-0.85f);
        return 1/(1+4*excess*excess);
    }
    internal static float FrontTorque(float slip,float angleError,float load,float surfaceGrip) {
        float bite=Math.Min(1,Math.Abs(slip));
        float direction=angleError/(0.09f+Math.Abs(angleError));
        float weight=(float)Math.Sqrt(Math.Max(0,Math.Min(5,load)));
        return direction*weight*surfaceGrip*(0.25f+0.75f*bite)*Trail(slip);
    }
    internal static float CenterTorque(float wheel,float gripLoad,float frontSlip,float rearSlip) {
        // A continuous slope through zero, fading gently as normal cornering torque takes over.
        float angle=Math.Abs(wheel);
        float taper=1/(1+angle*angle/0.06f);
        float rearGrip=1/(1+3*Math.Max(0,rearSlip-Math.Max(0.6f,frontSlip)));
        return 0.22f*(wheel/(0.055f+angle))*taper*gripLoad*Trail(frontSlip)*rearGrip;
    }
    // Resistance that keeps rising toward full lock. Front-tire slip lightens it by at most 30%.
    internal static float LockSpring(float wheel,float gripLoad,float frontSlip) {
        float w=Math.Max(-1,Math.Min(1,wheel));
        return w*(0.7f+0.3f*w*w)*gripLoad*(0.7f+0.3f*Trail(frontSlip));
    }
    // Linear up to the knee, then eases toward full device force instead of clipping flat.
    internal static float SoftLimit(float signal) {
        const float knee=0.7f;
        float magnitude=Math.Abs(signal);
        if(magnitude<=knee) return signal;
        float eased=knee+(1-knee)*(float)Math.Tanh((magnitude-knee)/(1-knee));
        return signal<0?-eased:eased;
    }
    internal static float RearCorrection(float rearSlip,float frontSlip,float travelAngle) {
        float excess=Math.Min(1,Math.Max(0,rearSlip-Math.Max(0.6f,frontSlip)));
        return -excess*travelAngle/(0.18f+Math.Abs(travelAngle));
    }
}
}

