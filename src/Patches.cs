using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace NsgpWheel {
[HarmonyPatch(typeof(MouseControllerHide),"Update")]
internal static class MouseMode {
    static bool Prefix(MouseControllerHide __instance) {
        if(Plugin.P.OverlayOwnsMouse) { __instance.canvas.enabled=false; return false; }
        if(!ReInput.isReady || !ControllerDetector.finishedAssigningControllers) return true;
        var p=Plugin.P; p.Tick();
        TWK.MouseControllerHide=(p.Setup || p.Mode==Mode.Keyboard)?0:1;
        __instance.canvas.enabled=(TWK.MouseControllerHide==0 || __instance.debugVisibility) && TWK.HasKeyboard==1 && TWK.RunningOnMobile==0;
        return false;
    }
}

[HarmonyPatch]
internal static class WheelButtons {
    static IEnumerable<MethodBase> TargetMethods() {
        foreach(string n in new[]{"GetButton","GetButtonDown","GetButtonUp","GetButtonLongPressDown","GetNegativeButton","GetNegativeButtonDown","GetNegativeButtonUp"})
            foreach(Type arg in new[]{typeof(string),typeof(int)}) {
                var m=AccessTools.Method(typeof(Player),n,new[]{arg}); if(m!=null) yield return m;
            }
    }
    internal static string Action(object arg) {
        if(arg is string s) return s;
        return ReInput.mapping.GetAction((int)arg)?.name ?? "";
    }
    static bool Prefix(Player __instance,object __0,MethodBase __originalMethod,ref bool __result) {
        var p=Plugin.P;
        if(__instance.id!=0) return true;
        if(p.MenuClosedThisFrame) { __result=false; return false; }
        if(!p.Setup && !__originalMethod.Name.Contains("Negative") && Action(__0)=="Boost" && p.Profile.Query(p.Hardware,"Boost shortcut",__originalMethod.Name)) {
            __result=true; return false;
        }
        if(!p.Setup && p.Mode!=Mode.Wheel) {
            if((__originalMethod.Name!="GetButton" && __originalMethod.Name!="GetButtonDown" && __originalMethod.Name!="GetNegativeButton" && __originalMethod.Name!="GetNegativeButtonDown") || !p.WakeButton(__0,__originalMethod.Name.Contains("Negative"))) return true;
            __result=true; return false;
        }
        string action=Action(__0);
        bool negative=__originalMethod.Name.Contains("Negative");
        if(action=="UsedController" && !negative && !p.Setup) {
            __result=Array.Exists(XboxButton.All,b=>p.PadButton(b.Name,__originalMethod.Name));
            return false;
        }
        int axis=Plugin.StickIndex(action);
        string name=XboxButton.ForAction(action,negative);
        int direction=axis>=0?axis*2+(negative?1:0):Array.IndexOf(XboxButton.Directions,name);
        if(direction>=0 && !p.Setup && p.StickButton(direction,__originalMethod.Name)) { __result=true; return false; }
        __result=!p.Setup && name!=null && p.PadButton(name,__originalMethod.Name);
        return false;
    }
}
[HarmonyPatch]
internal static class WheelAxes {
    static IEnumerable<MethodBase> TargetMethods() {
        foreach(string n in new[]{"GetAxis","GetAxisRaw"})
            foreach(Type arg in new[]{typeof(string),typeof(int)})
                yield return AccessTools.Method(typeof(Player),n,new[]{arg});
    }
    static bool Prefix(Player __instance,object __0,ref float __result) {
        var p=Plugin.P;
        if(__instance.id==0 && p.MenuClosedThisFrame) { __result=0; return false; }
        if(__instance.id!=0 || (!p.Setup && p.Mode!=Mode.Wheel)) return true;
        __result=0;
        if(p.Setup) return false;
        string action=WheelButtons.Action(__0);
        int stick=Plugin.StickIndex(action);
        if(stick>=0) {
            __result=p.StickAxis(stick);
            if(__result!=0 || stick>=2) return false;
        }
        if(action=="Fuel") {
            __result=p.Profile.ButtonAxisValue(p.Hardware,"RT")-p.Profile.ButtonAxisValue(p.Hardware,"LT");
            return false;
        }
        string positive=XboxButton.ForAction(action,false), negative=XboxButton.ForAction(action,true);
        if(positive!=null || negative!=null) {
            __result=(positive!=null && p.Btn(positive)?1:0)-(negative!=null && p.Btn(negative)?1:0);
            return false;
        }
        switch(action) {
            case "Steer": __result=p.Profile.Steer.Read(p.Hardware); break;
            case "Accelerate":
                float brake=p.Profile.Braking(p.Hardware);
                __result=brake>0?-brake:(p.Armed?p.Profile.Throttle(p.Hardware):0);
                break;
            case "Brake": __result=p.Profile.Braking(p.Hardware); break;
            case "UI X": case "Horizontal": __result=(p.Btn("Right")?1:0)-(p.Btn("Left")?1:0); break;
            case "UI Y": case "Vertical": __result=(p.Btn("Up")?1:0)-(p.Btn("Down")?1:0); break;
        }
        return false;
    }
}

[HarmonyPatch(typeof(CarControl),"GetAcceleration")]
internal static class WheelAccelerator {
    static bool Prefix(CarControl __instance,ref float __result) {
        var p=Plugin.P;
        if(p.Mode!=Mode.Wheel || !p.OwnCar(__instance)) return true;
        __result=p.Armed && !p.Setup?p.Profile.Throttle(p.Hardware):0;
        return false;
    }
}
[HarmonyPatch(typeof(Steering),"Apply")]
internal static class WheelSteering {
    static bool Prefix(Steering __instance,ref float __result) {
        var p=Plugin.P;
        if(!__instance.vehicle || !p.Driving(__instance.vehicle.control)) return true;
        __result=p.Profile.Steer.Read(p.Hardware);
        return false;
    }
}

[HarmonyPatch(typeof(CarControl),"ForceFixedUpdate")]
internal static class Pedals {
    static void Prefix(CarControl __instance) {
        var p=Plugin.P;
        p.Observe(__instance);
        if(p.Driving(__instance) && p.Profile.Direction.Value==Selection.HPattern && p.Racing) p.ReadGate(__instance.vehicle.gearbox);
    }

    // Branch from the stock pedal decision to its existing traction/engine/clutch multiply.
    // Resolve the two stack-empty boundaries from field operands in the shipped method.
    static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator) {
        var code=instructions.ToList();
        int brake=code.FindIndex(i=>i.LoadsField(AccessTools.Field(typeof(CarControl),"forceBrake")))-1;
        int traction=code.FindIndex(i=>i.LoadsField(AccessTools.Field(typeof(Vehicle),"traction")))-3;
        if(brake<0 || traction<=brake || code[brake].opcode!=OpCodes.Ldarg_0 ||
           code[traction].opcode!=OpCodes.Ldarg_0 || code[traction+1].opcode!=OpCodes.Ldarg_0 ||
           !code[traction+2].LoadsField(AccessTools.Field(typeof(CarControl),"vehicle")))
            throw new InvalidOperationException("Unsupported CarControl pedal IL layout");
        var maximum=AccessTools.Method(typeof(Mathf),"Max",new[]{typeof(float),typeof(float)});
        int creep=-1;
        var motorField=AccessTools.Field(typeof(CarControl),"motor");
        for(int i=1;i<brake;i++) {
            if(code[i].Calls(maximum) && code[i-1].LoadsField(motorField)) { creep=i; break; }
        }
        if(creep<0 || creep>=brake) throw new InvalidOperationException("Unsupported minimum throttle IL layout");
        // The stock braking and coasting branches request a downshift even in manual.
        var down=AccessTools.Method(typeof(Gearbox),"ChangeDown");
        var automaticDown=AccessTools.Method(typeof(Pedals),nameof(AutomaticDownshift));
        for(int i=brake;i<traction;i++) if(code[i].Calls(down)) {
            code[i].opcode=OpCodes.Call;
            code[i].operand=automaticDown;
        }
        var target=generator.DefineLabel(); code[traction].labels.Add(target);
        var first=new CodeInstruction(OpCodes.Ldarg_0); first.labels.AddRange(code[brake].labels); code[brake].labels.Clear();
        code.InsertRange(brake,new[]{first, new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Pedals),nameof(Apply))),new CodeInstruction(OpCodes.Brtrue,target)});
        code[creep]=new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[creep]);
        code.Insert(creep+1,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(Pedals),nameof(MinimumThrottle))));
        return code;
    }
    internal static bool AutomaticDownshift(Gearbox gearbox) {
        if(TWK.ManualGearsActive!=0 && gearbox.vehicle && gearbox.vehicle.control && !gearbox.vehicle.control.selfDrive) return false;
        return gearbox.ChangeDown();
    }
    static float MinimumThrottle(float minimum,float demand,CarControl c) => Plugin.P.Driving(c)?demand:Mathf.Max(minimum,demand);
    static readonly AccessTools.FieldRef<CarControl,bool> WasBraking=AccessTools.FieldRefAccess<CarControl,bool>("wasBraking");
    const float PedalBrakeMultiplier=1.30f;
    static bool Apply(CarControl c) {
        var p=Plugin.P;
        if(!p.Driving(c)) return false;
        float brake=c.forceBrake?1:p.Profile.Braking(p.Hardware);
        float gas=p.Armed?p.Profile.Throttle(p.Hardware):0;
        if(brake==0 && p.Direction==1 && !c.forceBrake) {
            return false;
        }
        var v=c.vehicle;
        float drive=DrivingRules.Propulsion(p.Direction,gas,brake);
        if(v.fuelTank.contents<=0) drive*=0.3f;
        if(v.modulator) drive*=v.modulator.GetPowerFraction(v.speed);
        c.motor=drive; c.accelerationIntent=brake>0?-brake:drive;
        WasBraking(c)=brake>0; v.engine.throttle=drive==0?-1:Mathf.Abs(drive);
        float cornerSpeed=v.speed;
        var track=Waypoint.track;
        if(brake>0 && track!=null && track.curves!=null && track.curves.Length>0 && c.handling && v.trackCounter) {
            int length=track.curves.Length;
            int index=((int)v.trackCounter.racePosition.y%length+length)%length;
            cornerSpeed=c.handling.GetSpeedForCurve(Mathf.Abs(track.curves[index]),v.fuelTank.contents);
        }
        v.brakes.Apply(c.forceBrake?1:brake*PedalBrakeMultiplier,v.speed,cornerSpeed);
        if(TWK.ManualGearsActive==0 && v.gearbox.inputRpm<v.engine.changeDownRPM) v.gearbox.ChangeDown();
        return true;
    }
}

[HarmonyPatch(typeof(RacingContext),"Contextualise")]
internal static class WheelGearDisplay {
    static void Postfix(RacingContext __instance,string key,ref object __result) {
        var p=Plugin.P;
        if(key=="Gear" && p.Mode==Mode.Wheel && p.Direction<=0 && p.Racing &&
           p.OwnCar(p.Car) && p.Car.vehicle.racingContext==__instance)
            __result=p.Direction<0?"R":"N";
    }
}

// Automatic-gear layouts normally hide this stock speedometer element.
[HarmonyPatch(typeof(SetSKUDotVis),"Pump")]
internal static class WheelGearVisibility {
    static bool Prefix(SetSKUDotVis __instance) {
        var p=Plugin.P;
        if(p.Mode!=Mode.Wheel || !p.Racing || !p.OwnCar(p.Car) || __instance.name!="GEAR INDICATOR") return true;
        var canvas=p.Car.vehicle.racingContext.hudCanvas;
        if(!canvas || !__instance.transform.IsChildOf(canvas.transform)) return true;
        if(!__instance.gameObject.activeSelf) __instance.gameObject.SetActive(true);
        return false;
    }
}

[HarmonyPatch(typeof(Gearbox),"BeginRace")]
internal static class RaceStart {
    static void Postfix(Gearbox __instance) {
        var p=Plugin.P;
        if(__instance.vehicle && p.OwnCar(__instance.vehicle.control)) {
            p.ResetGate(); p.Direction=1; p.StopForce();
        }
    }
}
[HarmonyPatch(typeof(Vehicle),"ForceFixedUpdate")]
internal static class TyreFeedback {
    static void Postfix(Vehicle __instance) {
        var p=Plugin.P;
        if(!p.Driving(__instance.control) || !p.Racing || !p.Profile.Ready(p.Hardware)) return;
        p.Sample(__instance);
    }
}
[HarmonyPatch(typeof(Vehicle),"OnCollisionEnter")]
internal static class ImpactFeedback {
    static void Prefix(Vehicle __instance,Collision __0) {
        var p=Plugin.P;
        if(!p.Driving(__instance.control) || !p.Racing || __0.contactCount==0) return;
        float impulseSpeed=__0.impulse.magnitude/Mathf.Max(1,__instance.rigid.mass);
        for(int i=0;i<__0.contactCount;i++) {
            var hit=__0.GetContact(i);
            if(Mathf.Abs(Vector3.Dot(hit.normal,__instance.transform.up))>0.8f) continue;
            float normalSpeed=Mathf.Abs(Vector3.Dot(__0.relativeVelocity,hit.normal));
            float side=Vector3.Dot(hit.normal,__instance.transform.right);
            if(Mathf.Abs(side)<0.12f) side=__instance.transform.InverseTransformPoint(hit.point).x;
            float kick=DrivingRules.CollisionKick(Mathf.Max(normalSpeed,impulseSpeed),side);
            if(Mathf.Abs(kick)>Mathf.Abs(p.ImpactPulse)) p.ImpactPulse=kick;
        }
    }
}

public sealed partial class Plugin {
    struct WheelState { internal float load, slip; }
    struct ContactSample {
        internal float torque, weight, gripLoad, frontSlip, rearWeight, rearSlip, road, scrub;
    }
    readonly Dictionary<WheelCollider,WheelState> wheelLoads=new Dictionary<WheelCollider,WheelState>();
    float previousSteer, phase, smoothSteering, steerRate, bumpPulse;
    // Driving forces peaked near a third of device force at full strength.
    const float OutputBoost=2;

    internal void Sample(Vehicle v) {
        float now=Time.realtimeSinceStartup;
        bool initial=now-LastSample>0.12f;
        float dt=Mathf.Clamp(Time.deltaTime,0.001f,0.05f);
        float steer=Profile.Steer.Read(Hardware);
        float rate=initial?0:Mathf.Clamp((steer-previousSteer)/dt,-4,4);
        previousSteer=steer; LastSample=now;
        steerRate=Mathf.Lerp(steerRate,rate,1-Mathf.Exp(-dt/0.07f));
        if(initial) wheelLoads.Clear();
        var sample=new ContactSample();
        foreach(var axle in v.control.axleInfos) {
            Contact(v,axle.leftWheel,1,axle.steering,dt,ref sample);
            Contact(v,axle.rightWheel,-1,axle.steering,dt,ref sample);
        }
        float frontSlip=sample.frontSlip/Mathf.Max(0.001f,sample.weight);
        float rearSlip=sample.rearSlip/Mathf.Max(0.001f,sample.rearWeight);
        var travel=v.transform.InverseTransformDirection(v.rigid.velocity);
        float travelAngle=Mathf.Atan2(travel.x,Mathf.Max(2,Mathf.Abs(travel.z)));
        float contact=Mathf.Clamp01(sample.weight*0.5f);
        float counter=DrivingRules.RearCorrection(rearSlip,frontSlip,travelAngle)*contact;
        float damping=0.22f*steerRate*contact*DrivingRules.Trail(frontSlip)*Profile.Damping.Value;
        float rawSteer=Profile.Steer.Read(Hardware,false);
        float gripLoad=Mathf.Min(1.5f,sample.gripLoad*0.5f);
        float center=DrivingRules.CenterTorque(rawSteer,gripLoad,frontSlip,rearSlip);
        float lockSpring=DrivingRules.LockSpring(rawSteer,gripLoad,frontSlip)*Profile.Lock.Value;
        float demand=(0.42f*sample.torque+0.23f*counter+center*Profile.OnCenter.Value)*Profile.Align.Value+lockSpring+damping;
        float tau=Mathf.Lerp(0.018f,0.10f,Profile.Smoothing.Value);
        smoothSteering=Mathf.Lerp(smoothSteering,demand,1-Mathf.Exp(-dt/tau));
        // Texture follows distance. Limit frequency below this simulation tick's Nyquist frequency.
        phase=Mathf.Repeat(phase+Mathf.Min(v.speed*1.2f,0.36f/dt)*dt,1);
        float road=(0.12f*sample.road*Mathf.Sin(phase*Mathf.PI*2)+0.05f*sample.scrub)*Profile.Surface.Value;
        float signal=(smoothSteering+road)*DrivingRules.RollingAlignment(v.speed)
            +bumpPulse*Profile.Bump.Value+ImpactPulse*Profile.Impact.Value;
        bumpPulse*=Mathf.Exp(-dt/0.065f);
        ImpactPulse*=Mathf.Exp(-dt/0.11f);
        Output=DrivingRules.SoftLimit(OutputBoost*signal)*Profile.Gain.Value*(Profile.Invert.Value?-1:1);
        if(Profile.Gain.Value>0 && !float.IsNaN(Output) && !float.IsInfinity(Output)) Hardware.Torque(Profile.Output.Value,Output);
        else StopForce();
    }
    void Contact(Vehicle v,WheelCollider w,float side,bool steering,float dt,ref ContactSample sample) {
        if(!w) return;
        if(!w.GetGroundHit(out var hit)) { wheelLoads[w]=default(WheelState); return; }
        float load=Mathf.Clamp(hit.force/Mathf.Max(1,v.rigid.mass*Physics.gravity.magnitude*0.25f),0,12);
        float slip=Mathf.Min(5,Mathf.Abs(hit.sidewaysSlip)/Mathf.Max(0.01f,w.sidewaysFriction.extremumSlip));
        if(!wheelLoads.TryGetValue(w,out var state)) state=new WheelState {load=load,slip=slip};
        float bump=DrivingRules.BumpKick(load-state.load,Profile.BumpThreshold.Value)*side*(steering?1:0.55f);
        if(Mathf.Abs(bump)>Mathf.Abs(bumpPulse)) bumpPulse=bump;
        float blend=1-Mathf.Exp(-dt/0.045f);
        state.load=Mathf.Lerp(state.load,load,blend);
        state.slip=Mathf.Lerp(state.slip,slip,blend);
        wheelLoads[w]=state;
        if(!steering) {
            sample.rearWeight+=state.load; sample.rearSlip+=state.slip*state.load;
            return;
        }
        float grip=1,roughness=0;
        if(NSGP.Environment.inst && NSGP.Environment.inst.colliderSurfaceTable.TryGetValue(hit.collider,out var surface) && surface!=null) {
            grip=Mathf.Clamp(Mathf.Lerp(surface.grip,surface.wetgrip,surface.moistureLevel),0,1.25f);
            roughness=Mathf.Clamp01(surface.jiggleAmount*surface.jiggleOdds);
        }
        // Wheel heading relative to its local direction of travel includes chassis yaw at this tire.
        var velocity=v.transform.InverseTransformDirection(v.rigid.GetPointVelocity(hit.point));
        float heading=w.steerAngle*Mathf.Deg2Rad-Mathf.Atan2(velocity.x*Mathf.Sign(velocity.z),Mathf.Max(1,Mathf.Abs(velocity.z)));
        sample.torque+=DrivingRules.FrontTorque(state.slip,heading,state.load,grip);
        sample.gripLoad+=Mathf.Sqrt(Mathf.Clamp(state.load,0,5))*grip;
        sample.weight+=state.load; sample.frontSlip+=state.slip*state.load;
        float detail=Mathf.Min(2,state.load)*DrivingRules.Trail(state.slip)*grip;
        sample.road+=detail*roughness;
        sample.scrub+=side*detail*Mathf.Clamp(slip-state.slip,-1,1)*Mathf.Clamp01(state.slip);
    }
}
}
