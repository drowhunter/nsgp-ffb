using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Rewired;
using UnityEngine;

namespace NsgpWheel {
internal enum Mode { Keyboard, Gamepad, Wheel }

[BepInPlugin("local.nsgp.directinput","New Star GP Wheel",ModVersion.Number)]
public sealed partial class Plugin : BaseUnityPlugin {
    internal static Plugin P;
    // F6-F11 belong to OFXR-Bridge and other OpenXR tools, which take those keys first.
    internal static ConfigEntry<KeyCode> SetupKey;
    internal readonly Hardware Hardware=new Hardware();
    internal Profile Profile;
    internal Mode Mode;
    internal bool Setup, Armed, Assigning;
    bool reportedReady;
    internal int Direction=1;
    internal CarControl Car;
    internal float LastSample=-100, Output, ImpactPulse;
    Harmony harmony;
    int originalAntiAliasing;
    void ApplyAntiAliasing(object sender,EventArgs args) {
        QualitySettings.antiAliasing=Profile.AntiAliasing.Value?4:originalAntiAliasing;
    }
    int polled=-1;
    bool watching, chosen, focused=true;
    Vector3 mouse, wheelBaseline;
    bool haveWheelBaseline, pedalsReleased;
    float ignoreWheelMotionUntil;
    bool WheelMotion(out bool releasedBeforeMove) {
        releasedBeforeMove=false;
        if(!Profile.Ready(Hardware)) { haveWheelBaseline=false; return false; }
        var axes=new Vector3(Profile.Steer.Read(Hardware),Profile.Throttle(Hardware),Profile.Braking(Hardware));
        if(!haveWheelBaseline || Mode==Mode.Wheel) {
            wheelBaseline=axes; haveWheelBaseline=true;
            pedalsReleased=axes.y==0 && axes.z==0;
            return false;
        }
        // A settling wheel may move after a keyboard switch. A new pedal press is deliberate,
        // including one immediately after dismissing a tutorial or menu with the keyboard.
        if(Time.unscaledTime<ignoreWheelMotionUntil) wheelBaseline.x=axes.x;
        if(axes.y==0 && axes.z==0) pedalsReleased=true;
        // Use travel from the last baseline so slow intentional movement is recognized too.
        if(Mathf.Abs(axes.x-wheelBaseline.x)<0.15f && axes.y-wheelBaseline.y<0.12f && axes.z-wheelBaseline.z<0.12f) {
            wheelBaseline.y=Mathf.Min(wheelBaseline.y,axes.y); wheelBaseline.z=Mathf.Min(wheelBaseline.z,axes.z);
            return false;
        }
        releasedBeforeMove=pedalsReleased;
        wheelBaseline=axes; pedalsReleased=false;
        return true;
    }
    internal static void LogInfo(string s) { P.Logger.LogInfo(s); }
    internal static void LogWarning(string s) { P.Logger.LogWarning(s); }
    void Awake() {
        P=this;
        SetupKey=Config.Bind("Keys","Setup",KeyCode.F1,"Opens and closes the wheel setup panel. F6-F11 are often taken by OpenXR tools such as OFXR-Bridge.");
        Profile=new Profile(Config); equipment=new EquipmentProfiles(Config);
        Profile.Direction.SettingChanged+=ShifterModeChanged;
        Hardware.Start(Path.GetDirectoryName(InfoLocation()));
        harmony=new Harmony("local.nsgp.directinput");
        try { harmony.PatchAll(typeof(Plugin).Assembly); }
        catch { harmony.UnpatchSelf(); Hardware.Dispose(); enabled=false; throw; }
        originalAntiAliasing=QualitySettings.antiAliasing;
        Profile.AntiAliasing.SettingChanged+=ApplyAntiAliasing;
        if(Profile.AntiAliasing.Value) QualitySettings.antiAliasing=4;
        mouse=Input.mousePosition;
        Logger.LogInfo("Wheel plugin loaded; "+SetupKey.Value+" opens setup.");
    }
    string InfoLocation() => GetType().Assembly.Location;
    void Update() {
        if(!watching && ReInput.isReady) { AddRewired(AfterRewired); watching=true; }
        if(!watching) Tick();

        if(!Driving(Car) || !Racing || Time.realtimeSinceStartup-LastSample>0.12f) {
            if(!TestRunning) StopForce();
        }
    }
    void LateUpdate() { Tick(); if(Setup && focused) ShowSetupCursor(); }
    static T RewiredCall<T>(string name) where T:Delegate => (T)Delegate.CreateDelegate(typeof(T),AccessTools.Method(typeof(ReInput),name));
    static readonly Action<Action> AddRewired=RewiredCall<Action<Action>>("add_LateUpdateEvent"), RemoveRewired=RewiredCall<Action<Action>>("remove_LateUpdateEvent");
    static readonly Func<UpdateLoopType> CurrentLoop=RewiredCall<Func<UpdateLoopType>>("get_currentUpdateLoop");
    void AfterRewired() { if(CurrentLoop()==UpdateLoopType.Update) Tick(); }
    internal void Tick() {
        if(polled==Time.frameCount) return;
        polled=Time.frameCount; Hardware.Update();
        if(!focused) return;
        SampleButton(10,Profile.ButtonAxisValue(Hardware,"LB")>0.5f);
        SampleButton(11,Profile.ButtonAxisValue(Hardware,"RB")>0.5f);
        if(SetupKey.Value!=KeyCode.None && Input.GetKeyDown(SetupKey.Value)) { SetSetup(!Setup); return; }
        if(Setup) { NavigateMenu(); mouse=Input.mousePosition; return; }
        if(Btn("Open mod menu",true)) { SetSetup(true); return; }
        if(!ReInput.isReady || !ControllerDetector.finishedAssigningControllers) return;
        if(!reportedReady) { LogInfo("Player 1 listener ready"); reportedReady=true; }
        if(!chosen) Mode=TWK.MouseControllerHide==1 ? Mode.Gamepad : Mode.Keyboard;
        Profile.RegisterActions();
        SampleSticks();
        RefreshWheelAvailability();
        Device pressed=null;
        foreach(var d in Hardware.Devices.Values) if(d.Pressed()>=0 && Profile.Owns(d.Id)) { pressed=d; break; }
        if(pressed==null && SampledButton(10,"GetButtonDown") && Profile.LB.Read(Hardware)>.5f) pressed=Hardware.Find(Profile.LB.Device.Value);
        if(pressed==null && SampledButton(11,"GetButtonDown") && Profile.RB.Read(Hardware)>.5f) pressed=Hardware.Find(Profile.RB.Device.Value);
        Joystick pad=null;
        foreach(var j in ReInput.controllers.Joysticks) {
            if(j.GetAnyButtonDown() && !OwnedByOther(j.id)) { pad=j; break; }
        }
        bool wheelMoved=WheelMotion(out bool releasedBeforeMove);
        Vector3 pos=Input.mousePosition;
        bool moved=(pos-mouse).sqrMagnitude>=16;
        if(moved) mouse=pos;

        if((pad!=null || pressed!=null || wheelMoved) && ExplicitCapture()) return;
        bool replay=false;
        if(Profile.Ready(Hardware)) pad=ResolvePadPress(pad,pressed,out replay);
        if(pressed!=null && Profile.Ready(Hardware) && !WheelOwnedElsewhere(pressed)) Switch(Mode.Wheel,"button on "+pressed.Name);
        else if(pad!=null && !(Profile.Enabled.Value && Profile.Owns(pad.deviceInstanceGuid.ToString("B")))) {
            bool assigned=ReInput.controllers.IsJoystickAssignedToPlayer(pad.id,0);
            bool waking=!chosen || Mode!=Mode.Gamepad || !assigned;
            if(!assigned) {
                if(TWK.InMultiplayerMode!=0 && TWK.P1KeyboardInput!=0)
                    ReInput.players.GetPlayer(0).controllers.AddController(pad,true);
                else {
                    Assigning=true;
                    try { ControllerDetector.AssignJoystickToPlayer(0,pad.id); }
                    finally { Assigning=false; }
                }
            }
            Switch(Mode.Gamepad,"button on "+pad.name);
            if(waking) {
                RecordWake(pad);
                if(replay) { wakePositive.UnionWith(pendingPositive); wakeNegative.UnionWith(pendingNegative); }
            }
        } else if(wheelMoved && TWK.InMultiplayerMode==0) {
            Switch(Mode.Wheel,"wheel or pedal moved");
            Armed=releasedBeforeMove;
        } else {
            string why=(moved && Mode!=Mode.Wheel)?"mouse moved":Input.GetMouseButtonDown(0)?"left click":Input.GetMouseButtonDown(1)?"right click":
                ReInput.controllers.Keyboard.GetAnyButtonDown()?KeyboardTrigger():null;
            if(why!=null) Switch(Mode.Keyboard,why);
        }
        if(Mode==Mode.Wheel && Profile.Ready(Hardware)) {
            if(Driving(Car) && Racing) Shifts();
        }
        TracePedalDelivery();
        if(chosen) TWK.MouseControllerHide=Mode==Mode.Keyboard ? 0 : 1;
    }
    float nextPedalTrace;
    string lastPedalState;
    void TracePedalDelivery() {
        if(!Car || !Racing || Time.unscaledTime<nextPedalTrace) return;
        nextPedalTrace=Time.unscaledTime+0.5f;
        float gas=Profile.Throttle(Hardware), brake=Profile.Braking(Hardware);
        if(Mathf.Max(gas,brake)<0.1f) return;
        string state=Mode!=Mode.Wheel?Mode.ToString():!Armed?"waiting for pedal release":
            !Driving(Car)?"game controls car":brake>0?"braking":Direction==0?"neutral":"accelerating";
        if(state==lastPedalState) return;
        lastPedalState=state;
        LogInfo("Pedal input "+state+" shifter="+Profile.Direction.Value+" gas="+gas.ToString("F2")+" brake="+brake.ToString("F2")+
            " direction="+Direction+" motor="+Car.motor.ToString("F1")+" speed="+Car.vehicle.speed.ToString("F1"));
    }
    internal void RefreshWheelAvailability() {
        if(Mode!=Mode.Wheel) return;
        if(!Profile.Enabled.Value) { Switch(Mode.Keyboard,"wheel profile disabled"); return; }
        if(!Profile.Ready(Hardware)) {
            Armed=false;
            StopForce();
            return;
        }
        if(!Armed && Profile.Throttle(Hardware)==0 && Profile.Braking(Hardware)==0) Armed=true;
    }
    bool WheelOwnedElsewhere(Device d) {
        foreach(var j in ReInput.controllers.Joysticks)
            if(string.Equals(j.deviceInstanceGuid.ToString("B"),d.Id,StringComparison.OrdinalIgnoreCase)) return OwnedByOther(j.id);
        return false;
    }
    bool OwnedByOther(int id) {
        if(TWK.InMultiplayerMode==0) return false;
        for(int i=1;i<4;i++) if(ReInput.controllers.IsJoystickAssignedToPlayer(id,i)) return true;
        return false;
    }
    static bool ExplicitCapture() {
        var selector=UnityEngine.Object.FindObjectOfType<ControllerSelect>();
        if(selector && selector.isActiveAndEnabled) return true;
        var remap=UnityEngine.Object.FindObjectOfType<KeyboardRemap>();
        return remap && remap.keypressPrompt && remap.keypressPrompt.activeInHierarchy;
    }
    // Keys that belong to the mods (this setup panel, the VR menu). Rewired can report a key down a frame
    // after Unity does, so count one that is held or was just released too.
    // F2-F4 are NSGPVR's recenter, menu and race view keys.
    static readonly KeyCode[] VrHotkeys={KeyCode.F2,KeyCode.F3,KeyCode.F4};
    static bool Held(KeyCode k) => k!=KeyCode.None && (Input.GetKey(k) || Input.GetKeyDown(k) || Input.GetKeyUp(k));
    static string KeyboardTrigger() {
        if(Held(SetupKey.Value)) return null;
        foreach(var k in VrHotkeys) if(Held(k)) return null;
        foreach(KeyCode k in Enum.GetValues(typeof(KeyCode))) {
            if(k>=KeyCode.Mouse0 && k<=KeyCode.Mouse6) continue;
            if(k>=KeyCode.JoystickButton0) break;
            if(Input.GetKeyDown(k)) return "key "+k;
        }
        return "key";
    }
    // One method (not overloads): NSGPVR patches Switch by name.
    void Switch(Mode next,string why=null) {
        if(chosen && Mode==next) return;
        if(next!=Mode.Wheel) { ignoreWheelMotionUntil=Time.unscaledTime+0.4f; }
        pendingPad=null; ResetGate(); chosen=true; Mode=next; Armed=false; StopForce();
        RouteMaps();
        foreach(var d in Hardware.Devices.Values) d.ClearHeldExceptEdges();
        TWK.MouseControllerHide=next==Mode.Keyboard ? 0 : 1;
        ControllerDetector.forceRefreshLocalisation=true;
        Logger.LogInfo("Player 1 input: "+next+(why!=null?" ("+why+")":""));
    }
    internal bool OwnCar(CarControl c) => c && c.vehicle && c.vehicle.racingContext && c.player!=null && c.player.id==0 && !c.selfDrive;
    internal bool Driving(CarControl c) => focused && Mode==Mode.Wheel && !Setup && OwnCar(c) && c.enabled && c.vehicle.allowDriving && !c.scriptedMove && !c.pitting;
    internal bool Racing => Time.timeScale>0 && TWK.RacePaused==0 && TWK.RewindBackingUp==0 && TWK.RewindActive==0 && TWK.RaceState=="Racing";
    internal bool Btn(string n,bool edge=false) => n=="LB" || n=="RB"?PadButton(n,edge?"GetButtonDown":"GetButton"):Profile.Button(Hardware,n,edge);
    internal void Observe(CarControl c) {
        if(!OwnCar(c) || Car==c) return;
        Car=c; ResetGate(); Direction=1; StopForce();
    }
    void ShifterModeChanged(object sender,EventArgs args) {
        int previous=Direction;
        ResetGate();
        if(Profile.Direction.Value!=Selection.HPattern && previous<0) Direction=-1;
    }
    static readonly AccessTools.FieldRef<CarControl,float> NudgedUp=AccessTools.FieldRefAccess<CarControl,float>("nudgedUpTimer"),
        NudgedDown=AccessTools.FieldRefAccess<CarControl,float>("nudgedDownTimer");
    internal string ShiftKey(bool up) {
        string key=up?"Shift up":"Shift down";
        return Profile.Buttons[key].Value.Length>0?key:up?"RB":"LB";
    }
    void Shifts() {
        var g=Car.vehicle.gearbox;
        bool up=Btn(ShiftKey(true),true), down=Btn(ShiftKey(false),true);
        float speed=Car.vehicle.speed, gas=Profile.Throttle(Hardware);
        if(Profile.Direction.Value==Selection.HPattern) {
            ReadGate(g);
            if(up!=down) ShiftHPattern(g,up);
            return;
        }
        if(Profile.Direction.Value==Selection.Toggle && Btn("Direction",true)) {
            Direction=DrivingRules.SelectDirection(Direction,Direction<0?1:-1,speed,gas);
            return;
        }
        if(up==down) return;
        if(Profile.Direction.Value==Selection.Sequential &&
           (Direction<=0 || (down && g.inGear==1 && g.targetGear==1))) {
            Direction=DrivingRules.SelectDirection(Direction,up?1:-1,speed,gas);
        } else if(Direction==1) {
            if(up && g.ChangeUp()) NudgedUp(Car)=1f;
            if(down && g.ChangeDown()) NudgedDown(Car)=1f;
        }
    }
    internal void StopForce() { Hardware.Stop(); Output=0; ImpactPulse=0; bumpPulse=0; smoothSteering=0; steerRate=0; wheelLoads.Clear(); LastSample=-100; }
    void OnApplicationFocus(bool focus) {
        pendingPad=null; focused=focus; haveWheelBaseline=false; Armed=false; TestRunning=false;
        if(!focus) StopForce();
        else { mouse=Input.mousePosition; foreach(var d in Hardware.Devices.Values) d.Connected=false; }
    }
    void OnDestroy() {
        Profile.AntiAliasing.SettingChanged-=ApplyAntiAliasing;
        if(Profile.AntiAliasing.Value && QualitySettings.antiAliasing==4) QualitySettings.antiAliasing=originalAntiAliasing;
        Profile.Direction.SettingChanged-=ShifterModeChanged;
        if(watching) RemoveRewired(AfterRewired);
        if(Setup) SetMouseCapture(false);
        if(controllerArt) Destroy(controllerArt);
        if(panelBackground) Destroy(panelBackground);
        RestoreMaps(); harmony?.UnpatchSelf(); Hardware.Dispose(); P=null;
    }
    internal void SetSetup(bool open) {
        if(Setup==open) return;
        pendingPad=null; SetMouseCapture(open);
        if(open) OpenProfilesPanel();
        ResetMenuNavigation(open);
        Setup=open; showFfbDevices=false;
        if(!open && Profile.Ready(Hardware) && ReInput.isReady && ControllerDetector.finishedAssigningControllers) Switch(Mode.Wheel,"setup closed");
        if(ReInput.isReady) RouteMaps();
        if(ControllerDetector.finishedAssigningControllers) ControllerDetector.forceRefreshLocalisation=true; Armed=false; captureButton=null; captureAxis=null; TestRunning=false;
        StopForce();
    }
}
}











