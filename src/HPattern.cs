using HarmonyLib;

namespace NsgpWheel {
public sealed partial class Plugin {
    static readonly AccessTools.FieldRef<Gearbox,float[]> Ratios=AccessTools.FieldRefAccess<Gearbox,float[]>("liveRatios");
    int rejectedGate, lastDriveDirection=1;
    internal bool gateShift;
    internal void ResetGate() {
        rejectedGate=0;
        lastDriveDirection=1;
    }
    int SelectedGate() {
        int gate=0;
        for(int index=0; index<Profile.Gates.Length; index++) {
            if(!Profile.Query(Hardware,Profile.Gates[index],"GatePosition")) continue;
            if(gate!=0) { gate=0; break; }
            gate=index==0 ? -1 : index;
        }
        return gate;
    }
    internal void ReadGate(Gearbox gearbox) {
        int gate=SelectedGate();
        if(gate!=rejectedGate) rejectedGate=0;
        Direction=0;
        if(gate==0 || gate==rejectedGate || gearbox.broken || gearbox.inGear==0) return;
        int requestedDirection=gate<0 ? -1 : 1;
        if(requestedDirection!=lastDriveDirection &&
           DrivingRules.SelectDirection(lastDriveDirection,requestedDirection,Car.vehicle.speed,Profile.Throttle(Hardware))!=requestedDirection) {
            rejectedGate=gate;
            return;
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

