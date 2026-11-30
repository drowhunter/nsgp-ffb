using HarmonyLib;

namespace NsgpWheel {
public sealed partial class Plugin {
    static readonly AccessTools.FieldRef<Gearbox,float[]> Ratios=AccessTools.FieldRefAccess<Gearbox,float[]>("liveRatios");
    const int OverlappingGates=int.MinValue;
    int lastGate, lastDriveDirection=1;
    int paddleGear;
    internal bool gateShift;
    internal void ResetGate() {
        lastGate=0;
        paddleGear=0;
        Direction=lastDriveDirection=1;
    }
    int SelectedGate() {
        int gate=0;
        for(int index=0; index<Profile.Gates.Length; index++) {
            if(!Profile.Query(Hardware,Profile.Gates[index],"GatePosition")) continue;
            if(gate!=0) return OverlappingGates;
            gate=index==0 ? -1 : index;
        }
        return gate;
    }
    void ShiftHPattern(Gearbox gearbox,bool up) {
        if(lastGate==OverlappingGates || gearbox.broken || gearbox.inGear==0 || gearbox.targetGear!=gearbox.inGear) return;
        int current=Direction<0?-1:Direction==0?0:gearbox.inGear;
        int requested=up?(current<=0?1:current+1):(current<=1?-1:current-1);
        var ratios=Ratios(gearbox);
        if(ratios==null || requested>=ratios.Length) return;
        int direction=requested<0?-1:1;
        float speed=gearbox.vehicle.speed, gas=Profile.Throttle(Hardware);
        if(direction!=lastDriveDirection && DrivingRules.SelectDirection(lastDriveDirection,direction,speed,gas)!=direction) {
            LogInfo("H-pattern direction change blocked: speed="+speed.ToString("F2")+" m/s gas="+gas.ToString("F2"));
            return;
        }
        paddleGear=requested;
        ReadGate(gearbox);
        LogInfo("H-pattern paddle gear="+requested+" target="+gearbox.targetGear+" direction="+Direction);
    }
    internal void ReadGate(Gearbox gearbox) {
        int gate=SelectedGate();
        // Keep the game's launch gear until the driver moves the lever into a gate.
        // Once a gate has been seen, releasing it selects neutral.
        if(gate!=lastGate) {
            paddleGear=0;
            lastGate=gate;
            Direction=0;
            LogInfo("H-pattern lever gate="+(gate==OverlappingGates?"overlap":gate.ToString()));
        }
        if(paddleGear!=0) gate=paddleGear;
        if(gate==0) return;
        Direction=0;
        if(gate==OverlappingGates || gearbox.broken || gearbox.inGear==0) return;
        int requestedDirection=gate<0 ? -1 : 1;
        if(requestedDirection!=lastDriveDirection) {
            float speed=gearbox.vehicle.speed;
            if(gate==-1 && paddleGear==0) {
                if(speed>5f/3.6f) return;
            } else if(DrivingRules.SelectDirection(lastDriveDirection,requestedDirection,speed,Profile.Throttle(Hardware))!=requestedDirection) return;
        }
        int ratio=gate<0 ? 1 : gate;
        var ratios=Ratios(gearbox);
        if(ratios==null || ratio>=ratios.Length) return;
        if(gearbox.targetGear!=ratio) {
            // Let the original gearbox handle clutch timing, wear and shift accounting.
            // One stock shift can target any valid ratio before the clutch re-engages.
            gateShift=true;
            try {
                bool started=ratio>gearbox.inGear ? gearbox.ChangeUp() : gearbox.ChangeDown();
                if(!started) return;
                gearbox.targetGear=ratio;
            } finally { gateShift=false; }
        }
        Direction=lastDriveDirection=requestedDirection;
    }
}

[HarmonyPatch(typeof(Gearbox), "ChangeUp")]
internal static class HPatternUpshift {
    static bool Prefix(Gearbox __instance) => AllowShift(__instance);
    internal static bool AllowShift(Gearbox gearbox) {
        var p=Plugin.P;
        return p.gateShift || p.Profile.Direction.Value!=Selection.HPattern ||
               !gearbox.vehicle || !p.Driving(gearbox.vehicle.control);
    }
}
[HarmonyPatch(typeof(Gearbox), "ChangeDown")]
internal static class HPatternDownshift {
    static bool Prefix(Gearbox __instance) => HPatternUpshift.AllowShift(__instance);
}
}

