using System.Collections.Generic;
using Rewired;
using UnityEngine;
using HarmonyLib;
using System.Collections;

namespace NsgpWheel {
public sealed partial class Plugin {
    readonly HashSet<ControllerMap> mutedMaps=new HashSet<ControllerMap>();
    readonly HashSet<int> wakePositive=new HashSet<int>(), wakeNegative=new HashSet<int>();
    int wakeFrame=-1;
    internal bool WakeButton(object action,bool negative) {
        if(wakeFrame!=Time.frameCount || Mode!=Mode.Gamepad) return false;
        int id=action is int number?number:ReInput.mapping.GetActionId((string)action);
        return (negative?wakeNegative:wakePositive).Contains(id);
    }
    void RecordWake(Joystick pad) {
        wakeFrame=Time.frameCount;
        SnapshotPadPress(pad,wakePositive,wakeNegative);
    }
    void SnapshotPadPress(Joystick pad,HashSet<int> positive,HashSet<int> negative) {
        positive.Clear(); negative.Clear();
        foreach(var map in ReInput.players.GetPlayer(0).controllers.maps.GetMaps(pad)) {
            if(!map.enabled) continue;
            foreach(var element in map.ElementMaps) {
                if(element.elementType==ControllerElementType.Button && pad.GetButtonDownById(element.elementIdentifierId))
                    (element.axisContribution==Pole.Negative?negative:positive).Add(element.actionId);
            }
        }
    }
    const float DuplicatePressWindow=.08f;
    float lastWheelPress=-10, pendingPadTime;
    Joystick pendingPad;
    readonly HashSet<int> pendingPositive=new HashSet<int>(), pendingNegative=new HashSet<int>();
    Device PadDevice(Joystick pad) {
        var byId=Hardware.Find(pad.deviceInstanceGuid.ToString("B"));
        if(byId!=null) return byId;
        Device match=null;
        foreach(var device in Hardware.Devices.Values) {
            if(!device.Connected || !(string.Equals(device.Name,pad.name,System.StringComparison.OrdinalIgnoreCase) ||
                string.Equals(device.Name,pad.hardwareIdentifier,System.StringComparison.OrdinalIgnoreCase))) continue;
            if(match!=null) return null;
            match=device;
        }
        return match;
    }
    Joystick ResolvePadPress(Joystick pad,Device wheelPress,out bool replay) {
        replay=false;
        float now=Time.unscaledTime;
        if(wheelPress!=null) { lastWheelPress=now; pendingPad=null; return null; }
        if(pad!=null) {
            var device=PadDevice(pad);
            if(Profile.Enabled.Value && device!=null && Profile.Owns(device.Id)) return null;
            if(Mode!=Mode.Wheel || (device!=null && device.Pressed()>=0)) { pendingPad=null; return pad; }
            // Rewired and DirectInput can report the same paddle on adjacent frames,
            // sometimes under different names or GUIDs. Give the raw edge time to arrive.
            if(now-lastWheelPress<=DuplicatePressWindow) return null;
            pendingPad=pad; pendingPadTime=now;
            SnapshotPadPress(pad,pendingPositive,pendingNegative);
        }
        if(pendingPad==null || now-pendingPadTime<DuplicatePressWindow) return null;
        var candidate=pendingPad; pendingPad=null;
        if(!ReInput.controllers.Joysticks.Contains(candidate) || OwnedByOther(candidate.id)) return null;
        replay=true; return candidate;
    }
    internal void RestoreMaps() {
        foreach(var map in mutedMaps) map.enabled=true;
        mutedMaps.Clear();
    }
    static readonly AccessTools.FieldRef<PlayerInputWrapper.Player,bool> Blocked=AccessTools.FieldRefAccess<PlayerInputWrapper.Player,bool>("blocked");
    internal void RouteMaps() {
        RestoreMaps();
        var player=PlayerInputWrapper.GetPlayer(0);
        if(player==null || Blocked(player) || Setup) return;
        foreach(var map in ReInput.players.GetPlayer(0).controllers.maps.GetAllMaps()) {
            bool mute=(Mode==Mode.Keyboard && map.controllerType==ControllerType.Joystick) ||
                      (Mode==Mode.Gamepad && (map.controllerType==ControllerType.Keyboard || map.controllerType==ControllerType.Mouse));
            if(mute && map.enabled) { mutedMaps.Add(map); map.enabled=false; }
        }
    }
}
// The title screen also starts a coroutine that reassigns any pressed joystick to P1.
// Leave title initialization intact and let the persistent listener own assignment.
[HarmonyPatch(typeof(ControllerDetector),"SaveDefaultP1Joystick")]
internal static class TemporaryAssignment {
    static bool Prefix() => !Plugin.P.Assigning;
}
[HarmonyPatch(typeof(CheckControllerAssignment),"CheckControllerSequence")]
internal static class TitleAssignments {
    static bool Prefix(ref IEnumerator __result) { __result=Empty(); return false; }
    static IEnumerator Empty() { yield break; }
}
[HarmonyPatch]
internal static class PlayerMapChange {
    static System.Reflection.MethodBase TargetMethod() => AccessTools.Method(AccessTools.Inner(typeof(PlayerInputWrapper),"RewiredPlayer"),"EnableMaps");
    static void Prefix(PlayerInputWrapper.Player __instance) {
        if(__instance.id==0) Plugin.P.RestoreMaps();
    }
    static void Postfix(PlayerInputWrapper.Player __instance,bool __0) {
        if(__instance.id==0 && __0) Plugin.P.RouteMaps();
    }
}
[HarmonyPatch(typeof(ControllerDetector),"RefreshLocalisation")]
internal static class WheelPrompts {
    static readonly Dictionary<string,string> icons=new Dictionary<string,string>{
        {"A","A"},{"A_DROP","A"},{"B","B"},{"X","X"},{"Y","Y"},{"L_TRIGGER","LT"},{"R_TRIGGER","RT"},
        {"L_SHOULDER","LB"},{"R_SHOULDER","RB"},{"REAL_BACK","View"},{"BACK","View"},{"START","Menu"},
        {"LSTICKPRESS","LS"},{"RSTICKPRESS","RS"},{"DPAD_U","D-pad Up"},{"DPAD_D","D-pad Down"},
        {"DPAD_L","D-pad Left"},{"DPAD_R","D-pad Right"}
    };
    static readonly System.Text.RegularExpressions.Regex token=new System.Text.RegularExpressions.Regex(@"\[SA_XBOX_([A-Z_]+)\]");
    static void Postfix(ControllerDetector __instance) {
        var p=Plugin.P;
        if(p.Mode!=Mode.Wheel || p.Setup) return;
        if(!p.Profile.InGameJoystickButtons.Value) {
            foreach(var icon in __instance.p1XBoxMap) Locale.Set("!"+icon.key,icon.value.LocOrNot(),"");
            Locale.ReparseTaggedTexts();
            return;
        }
        foreach(var icon in __instance.p1XBoxMap) {
            string label=token.Replace(icon.value,m=>{
                if(!icons.TryGetValue(m.Groups[1].Value,out var key)) return m.Value.LocOrNot();
                if(icon.key=="[P1_ACCELERATE]") return "(RT) Accelerator";
                if(icon.key=="[P1_BRAKE]") return "(LT) Brake";
                p.Profile.Buttons.TryGetValue(key,out var entry);
                return "("+(key=="Menu"?"Start":key=="View"?"Select":key)+") "+XboxButton.PhysicalLabel(entry?.Value??"");
            }).Replace("("," (").Trim();
            Locale.Set("!"+icon.key,label,"");
        }
        Locale.ReparseTaggedTexts();
    }
}
}
