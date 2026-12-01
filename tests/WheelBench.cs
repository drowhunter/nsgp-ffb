using System;
using System.Reflection;
using System.Collections;
using BepInEx;
using Rewired;
using UnityEngine;

// Built separately and installed only for the --bench desktop test.
[BepInPlugin("local.nsgp.test.wheelbench","NSGP test fixture","1.0.0")]
[BepInDependency("local.nsgp.directinput")]
public sealed class WheelBench : BaseUnityPlugin {
    const BindingFlags Fields=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
    static object Read(object obj,string name) => obj.GetType().GetField(name,Fields).GetValue(obj);
    static void Set(object obj,string name,object value) => obj.GetType().GetField(name,Fields).SetValue(obj,value);
    static void Equal(float actual,float expected,string name) {
        if(Math.Abs(actual-expected)>0.02f || float.IsNaN(actual)) throw new Exception(name+" expected "+expected+", got "+actual);
    }
    bool inWheel, verifiedFirst, waitingForPausedTakeover;
    float savedScale;
    static readonly bool cameraOnly=Array.IndexOf(System.Environment.GetCommandLineArgs(),"--nsgp-camera-bench")>=0;
    sealed class FixturePlayer : PlayerInputWrapper.Player {
        internal bool LookBack;
        public override float GetAxis(string key) => key=="RightStickY" && LookBack ? -1 : 0;
        public override bool GetButton(string key) => false;
        public override bool GetButtonDown(string key) => false;
        public override bool GetLongPressDown(string key) => false;
        public override void SetVibration(int index,float level,float duration) {}
        public override void StopVibration() {}
        public override void Block(bool block) {}
        public override void BlockKeyboard(bool block) {}
    }
    bool sawDiagram, sawX, boundX, cancelledX, sawForce;
    bool cameraDone, checkedPanel, completedPanel;
    static readonly bool pedalRace=System.Environment.GetEnvironmentVariable("NSGP_PEDAL_BENCH")=="1";
    bool startedTutorial, readyForPedals, accelerated, braked;
    bool stopped, selectedReverse, reversed;
    float nextPedalReport;
    void TutorialPedals(object p) {
        if(!startedTutorial) {
            var pump=UnityEngine.Object.FindObjectOfType<FlowPump>();
            if(!pump || !(Read(pump,"currentFlow") is F_Title) || !ControllerDetector.finishedAssigningControllers) return;
            // Title's Start skips the tutorial when a career save already exists.
            PlayerFile.Load();
            ReadySteady.Reset("R_");
            Waypoint.track=null;
            Waypoint.pit=null;
            FlowPump.DebugBegin(new F_TutorialSegue().Scene("Tutorial_Circuit",false,false,false));
            startedTutorial=true;
        }
        var tut=UnityEngine.Object.FindObjectOfType<RaceType_Tutorial>();
        if(!tut) return;
        var hint=GameObject.FindGameObjectWithTag("TutorialHint");
        if(hint && hint.transform.GetChild(0).gameObject.activeSelf && Time.timeScale==0)
            hint.transform.GetChild(0).gameObject.SetActive(false);
        var car=(CarControl)Read(p,"Car");
        if(!car || !car.vehicle.allowDriving) return;
        if(!readyForPedals) { readyForPedals=true; Logger.LogInfo("PEDAL RACE ready"); }
        var v=car.vehicle;
        if(Time.unscaledTime>=nextPedalReport) {
            nextPedalReport=Time.unscaledTime+1;
            Logger.LogInfo("PEDAL TRACE "+Read(p,"Mode")+" armed="+Read(p,"Armed")+" direction="+Read(p,"Direction")+" state="+TWK.RaceState+" gear="+v.gearbox.inGear+" accel="+car.player.GetAxis("Accelerate")+" intent="+car.accelerationIntent+" motor="+car.motor+" brake="+v.wheels[0].wheel.brakeTorque+" speed="+v.speed);
        }
        if(!accelerated && car.accelerationIntent>0.4f && car.motor>0 && v.speed>6) {
            accelerated=true; Logger.LogInfo("PEDAL RACE accelerated speed="+v.speed);
        }
        if(accelerated && !braked && v.wheels[0].wheel.brakeTorque>0 && car.accelerationIntent<0 && v.speed<3) {
            braked=true; Logger.LogInfo("PEDAL RACE braked speed="+v.speed);
        }
        if(braked && !stopped && v.speed<0.2f) {
            stopped=true; Logger.LogInfo("PEDAL RACE stopped");
        }
        if(stopped && !selectedReverse && (int)Read(p,"Direction")==-1) {
            selectedReverse=true; Logger.LogInfo("PEDAL RACE reverse selected");
        }
        if(selectedReverse && !reversed && car.motor<0 && Vector3.Dot(v.rigid.velocity,v.transform.forward)<-1f) {
            reversed=true;
            Logger.LogInfo("PEDAL RACE reversed");
        }
        if(reversed && hudStep<3) {
            string expected=new[]{"R","N","1"}[hudStep];
            foreach(var label in v.racingContext.hudCanvas.GetComponentsInChildren<TMPro.TMP_Text>()) {
                if(label.name.StartsWith("Gear_Number_") && label.GetParsedText()==expected) {
                    Logger.LogInfo("PEDAL HUD shows "+expected);
                    hudStep++;
                    break;
                }
            }
        }
    }
    int hudStep;
    void LateUpdate() {
        var p=typeof(NsgpWheel.Plugin).GetField("P",Fields).GetValue(null);
        if(p==null) return;
        if(pedalRace) { TutorialPedals(p); return; }
        if(cameraOnly) {
            if(cameraDone) return;
            cameraDone=true;
            var root=new GameObject("Camera regression"); root.SetActive(false);
            var chassis=new GameObject("Camera regression body");
            try {
                var vehicle=root.AddComponent<Vehicle>(); var car=root.AddComponent<CarControl>();
                car.vehicle=vehicle; vehicle.control=car; car.player=new FixturePlayer(); vehicle.wheels=new Tyre[4];
                for(int i=0;i<4;i++) vehicle.wheels[i]=Child(root,"Tyre").AddComponent<Tyre>();
                vehicle.racingContext=root.AddComponent<RacingContext>();
                var mode=Read(p,"Mode");
                Set(p,"Mode",Enum.Parse(mode.GetType(),"Wheel"));
                CheckCamera(p,Read(p,"Profile"),null,car,chassis.AddComponent<Rigidbody>());
                Logger.LogInfo("PASS reverse chase, manual look-back and release, original camera option, rolling backwards and forward travel");
            } catch(Exception e) { Logger.LogError("FAIL camera: "+e); }
            finally { Destroy(chassis); Destroy(root); Application.Quit(); }
            return;
        }
        if((bool)Read(p,"Setup")) {
            var enabled=(BepInEx.Configuration.ConfigEntry<bool>)Read(Read(p,"Profile"),"Enabled");
            if(!enabled.Value && (bool)Read(p,"navVisible")) Logger.LogInfo("PASS joystick toggle");
            if((int)Read(p,"setupTab")==1 && (Texture2D)Read(p,"controllerArt")) {
                if(!sawDiagram) { sawDiagram=true; Logger.LogInfo("PASS controller diagram loaded"); }
                if(!sawX && (string)Read(p,"captureButton")=="X") { sawX=true; Logger.LogInfo("PASS controller X capture"); }
                if(sawX && !boundX && Read(p,"captureButton")==null) {
                    var buttons=(IDictionary)Read(Read(p,"Profile"),"Buttons");
                    if(!cancelledX && ((BepInEx.Configuration.ConfigEntry<string>)buttons["X"]).Value=="") {
                        cancelledX=true; Logger.LogInfo("PASS X capture cancelled");
                    }
                    if(((BepInEx.Configuration.ConfigEntry<string>)buttons["X"]).Value.EndsWith("/8")) {
                        boundX=true; Logger.LogInfo("PASS controller X bound");
                    }
                }
            }
            if(!sawForce && (int)Read(p,"setupTab")==2) {
                sawForce=true; Logger.LogInfo("PASS force tab");
            }
            var texture=(Texture2D)Read(p,"panelBackground");
            if(texture && !checkedPanel) {
                Equal(texture.GetPixel(0,0).a,0.9f,"panel alpha");
                if(!Cursor.visible || Cursor.lockState!=CursorLockMode.None) throw new Exception("F8 cursor hidden or locked");
                var gamePointer=UnityEngine.Object.FindObjectOfType<MouseClickPosition>();
                if(!gamePointer) throw new Exception("Game pointer unavailable for isolation check");
                var click=typeof(MouseClickPosition).GetField("lastClickPos",Fields);
                var previous=click.GetValue(null);
                var marker=new Vector3(-1024,-2048,0);
                try {
                    click.SetValue(null,marker);
                    typeof(MouseClickPosition).GetMethod("RegisterClick",Fields).Invoke(gamePointer,new object[]{0,true});
                    if((Vector3)click.GetValue(null)!=marker) throw new Exception("Game received an overlay click");
                } finally { click.SetValue(null,previous); }
                checkedPanel=true; Logger.LogInfo("PASS setup open with 90% background");
            }
        } else if(checkedPanel) {
            if(Read(p,"Mode").ToString()=="Wheel") {
                completedPanel=true; inWheel=true; // Closing setup activates the calibrated profile without a button edge.
                Logger.LogInfo("PASS setup closed with wheel active");
                checkedPanel=false;
                return;
            }
            checkedPanel=false;
        }
        bool wheel=Read(p,"Mode").ToString()=="Wheel";
        if(completedPanel) return;
        if(waitingForPausedTakeover && !wheel) Time.timeScale=0;
        if(wheel && !inWheel) {
            try {
                // The physical button which selected wheel mode is also bound to Boost.
                if(!ReInput.players.GetPlayer(0).GetButtonDown("Boost")) throw new Exception("First button edge was lost");
                if(verifiedFirst && Time.timeScale!=0) throw new Exception("Paused takeover lost time-scale pause");
                CheckEquipmentProfiles(p);
                CheckWheelRecovery(p);
                CheckPedals(p);
                if(!verifiedFirst) {
                    savedScale=Time.timeScale; Time.timeScale=0; verifiedFirst=true; waitingForPausedTakeover=true;
                } else { waitingForPausedTakeover=false; Time.timeScale=savedScale; }
                Logger.LogInfo("PASS first bound press, linear steering, brake hold, reverse, neutral, AI exclusion");
            } catch(Exception e) { Logger.LogError("FAIL "+e); }
        }
        if(wheel && inWheel && ReInput.players.GetPlayer(0).GetButtonDown("Boost"))
            Logger.LogError("FAIL duplicate activating edge");
        inWheel=wheel;
    }
    static void CheckEquipmentProfiles(object plugin) {
        // Use a separate config directory so the fixture cannot touch the driver's profiles.
        var folder=System.IO.Directory.CreateDirectory(System.IO.Path.Combine(System.IO.Path.GetTempPath(),Guid.NewGuid().ToString("N")));
        try {
            var fresh=new BepInEx.Configuration.ConfigFile(System.IO.Path.Combine(folder.FullName,"fresh.cfg"),false);
            var profileType=Read(plugin,"Profile").GetType();
            var freshProfile=Activator.CreateInstance(profileType,Fields,null,new object[]{fresh},null);
            profileType.GetMethod("RegisterActions",Fields).Invoke(freshProfile,null);
            if(fresh["Force","Invert"].GetSerializedValue()!="false" ||
               fresh["Wheel","Direction selection"].GetSerializedValue()!="Sequential" ||
               fresh["Brake","Axis"].GetSerializedValue()!="4" ||
               fresh["Accelerator","Axis"].GetSerializedValue()!="3" ||
               fresh["Xbox controller","A"].GetSerializedValue()!="{C5B3FBB0-815B-11F1-8004-444553540000}/32")
                throw new Exception("Fresh config did not load the supplied Steam defaults");
            var path=System.IO.Path.Combine(folder.FullName,"active.cfg");
            var cfg=new BepInEx.Configuration.ConfigFile(path,false);
            var axis=cfg.Bind("Steering","Device","wheel A","");
            var gain=cfg.Bind("Force","Strength",0.23f,"");
            var type=Read(plugin,"equipment").GetType();
            Func<BepInEx.Configuration.ConfigFile,object> open=c=>Activator.CreateInstance(type,Fields,null,new object[]{c},null);
            var store=open(cfg);
            var save=type.GetMethod("Save",Fields);
            var load=type.GetMethod("Load",Fields);
            save.Invoke(store,new object[]{"Rig A",true});
            axis.Value="wheel B"; gain.Value=.76f;
            save.Invoke(store,new object[]{"Rig B",true});
            gain.Value=.86f; save.Invoke(store,new object[]{"Rig B",false});
            try { save.Invoke(store,new object[]{"rig a",true}); throw new Exception("Duplicate rig accepted"); }
            catch(TargetInvocationException ex) { if(!(ex.InnerException is System.IO.IOException)) throw; }
            load.Invoke(store,new object[]{"Rig A"});
            if(axis.Value!="wheel A") throw new Exception("Profile device mismatch");
            Equal(gain.Value,.23f,"profile force");
            var reopened=new BepInEx.Configuration.ConfigFile(path,false);
            var reopenedAxis=reopened.Bind("Steering","Device","","");
            var reopenedGain=reopened.Bind("Force","Strength",0f,"");
            store=open(reopened);
            if((string)type.GetProperty("Selected",Fields).GetValue(store,null)!="Rig A") throw new Exception("Profile selection lost");
            load.Invoke(store,new object[]{"Rig B"});
            Equal(reopenedGain.Value,.86f,"saved force after restart");
            type.GetMethod("DeleteSelected",Fields).Invoke(store,null);
            var names=(string[])type.GetProperty("Names",Fields).GetValue(store,null);
            if(names.Length!=1 || names[0]!="Rig A" || reopenedAxis.Value!="wheel B") throw new Exception("Profile deletion altered the working setup");
        } finally { folder.Delete(true); }
    }
    static void CheckWheelRecovery(object p) {
        var profile=Read(p,"Profile");
        var hw=Read(p,"Hardware");
        var axis=Read(profile,"Steer");
        var key=(BepInEx.Configuration.ConfigEntry<string>)Read(axis,"Device");
        object d=((IDictionary)Read(hw,"Devices"))[key.Value];
        var availability=p.GetType().GetMethod("RefreshWheelAvailability",Fields);
        var armed=Read(p,"Armed");
        try {
            Set(d,"Connected",false);
            availability.Invoke(p,null);
            if(Read(p,"Mode").ToString()!="Wheel" || (bool)Read(p,"Armed"))
                throw new Exception("Transient acquisition failure lost wheel ownership");
            Set(d,"Connected",true);
            availability.Invoke(p,null);
            if(!(bool)Read(p,"Armed")) throw new Exception("Released pedals failed to recover");
            var actions=(IDictionary)Read(profile,"actionKeys");
            foreach(var action in ReInput.mapping.Actions)
                if(action.name!="Steer" && action.name!="Accelerate" && action.name!="Brake" && !actions.Contains(action.name))
                    throw new Exception("Missing wheel binding for "+action.name);
            var bindings=(IDictionary)Read(profile,"Buttons");
            var stickRight=(BepInEx.Configuration.ConfigEntry<string>)bindings["Right Stick Right"];
            var stickDown=(BepInEx.Configuration.ConfigEntry<string>)bindings["Right Stick Down"];
            if(stickDown.Value!=key.Value+"/3") throw new Exception("Look back binding failed to migrate to Right Stick Down");
            string oldRight=stickRight.Value;
            try {
                stickRight.Value=key.Value+"/9";
                var player=ReInput.players.GetPlayer(0);
                Equal(player.GetAxis("RightStickX"),1,"right stick button");
                Equal(player.GetAxis("RewindAxis"),1,"shared rewind axis");
            } finally { stickRight.Value=oldRight; }
            var shortcut=(BepInEx.Configuration.ConfigEntry<string>)bindings["Boost shortcut"];
            var confirm=(BepInEx.Configuration.ConfigEntry<string>)bindings["A"];
            string oldShortcut=shortcut.Value, oldConfirm=confirm.Value;
            try {
                confirm.Value=""; shortcut.Value=key.Value+"/9";
                var player=ReInput.players.GetPlayer(0);
                if(!player.GetButton("Boost") || player.GetButtonDown("UIContinue"))
                    throw new Exception("Dedicated boost must not confirm");
            } finally { shortcut.Value=oldShortcut; confirm.Value=oldConfirm; }
            CheckPauseLabels(p,bindings,key.Value);
        } finally { Set(d,"Connected",true); Set(p,"Armed",armed); }
    }
    static void CheckPauseLabels(object p,IDictionary bindings,string guid) {
        var x=(BepInEx.Configuration.ConfigEntry<string>)bindings["X"];
        var y=(BepInEx.Configuration.ConfigEntry<string>)bindings["Y"];
        var numbered=(BepInEx.Configuration.ConfigEntry<bool>)Read(Read(p,"Profile"),"InGameJoystickButtons");
        if(numbered.Value) throw new Exception("Numbered prompts must default off");
        string oldX=x.Value, oldY=y.Value;
        var detector=UnityEngine.Object.FindObjectOfType<ControllerDetector>();
        var refresh=typeof(ControllerDetector).GetMethod("RefreshLocalisation",Fields);
        try {
            x.Value=guid+"/9"; y.Value=guid+"/4";
            refresh.Invoke(detector,null);
            string stockRestart=Locale.Get("[RESTART_RACE]"), stockQuit=Locale.Get("[RETURN_TO_MENU]");
            if(!stockRestart.Contains("[SA_XBOX_X]".LocOrNot()) || !stockQuit.Contains("[SA_XBOX_Y]".LocOrNot()))
                throw new Exception("Missing original Xbox prompts: "+stockRestart+" / "+stockQuit);
            numbered.Value=true;
            refresh.Invoke(detector,null);
            if(!Locale.Get("[RESTART_RACE]").Contains("(X) B10") || !Locale.Get("[RETURN_TO_MENU]").Contains("(Y) B5"))
                throw new Exception("Xbox pause labels: "+Locale.Get("[RESTART_RACE]")+" / "+Locale.Get("[RETURN_TO_MENU]"));
            var player=ReInput.players.GetPlayer(0);
            foreach(string action in new[]{"Upgrades","Rewind","MultiAddPlayer","UIContinue","Boost"})
                if(!player.GetButtonDown(action)) throw new Exception("Missing shared Xbox edge for "+action);
            x.Value=""; y.Value=guid+"/9";
            refresh.Invoke(detector,null);
            if(!Locale.Get("[RESTART_RACE]").Contains("(X) Unbound") || player.GetButtonDown("Rewind") ||
                !player.GetButtonDown("Trophies") || !player.GetButtonDown("LineToggle"))
                throw new Exception("Clearing and rebinding Xbox controls");
            numbered.Value=false;
            refresh.Invoke(detector,null);
            if(Locale.Get("[RESTART_RACE]")!=stockRestart || Locale.Get("[RETURN_TO_MENU]")!=stockQuit || !player.GetButtonDown("Trophies"))
                throw new Exception("Restoring Xbox prompts after rebinding");
        } finally { numbered.Value=false; x.Value=oldX; y.Value=oldY; refresh.Invoke(detector,null); }
    }
    static void CheckShifts(object p,object profile,object device,CarControl car,int[] axes) {
        var selection=Read(profile,"Direction");
        var prop=selection.GetType().GetProperty("Value");
        var original=prop.GetValue(selection,null);
        var originalCar=Read(p,"Car");
        var buttons=(byte[])Read(device,"Buttons");
        var previous=(byte[])Read(device,"Previous");
        var restore=(byte[])buttons.Clone();
        var restorePrevious=(byte[])previous.Clone();
        var shifts=p.GetType().GetMethod("Shifts",Fields);
        try {
            Set(p,"Car",car); Set(p,"Direction",1);
            car.vehicle.gearbox.inGear=car.vehicle.gearbox.targetGear=1;
            Array.Clear(buttons,0,buttons.Length); Array.Clear(previous,0,previous.Length);
            prop.SetValue(selection,Enum.Parse(original.GetType(),"Toggle"),null);
            axes[2]=0; buttons[0]=128; car.vehicle.speed=3;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),1,"moving toggle");
            car.vehicle.speed=0; previous[0]=128;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),1,"no queued toggle");
            previous[0]=0;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),-1,"stopped toggle");
            prop.SetValue(selection,Enum.Parse(original.GetType(),"Sequential"),null);
            buttons[0]=0; buttons[1]=128;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),1,"one upshift from reverse to first");
            buttons[1]=0; buttons[2]=128;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),-1,"one downshift from first to reverse");
            var box=car.vehicle.gearbox; box.vehicle=car.vehicle;
            Set(box,"liveRatios",new float[7]);
            Set(p,"Direction",1); box.clutch=1; buttons[1]=128; buttons[2]=0;
            shifts.Invoke(p,null); Equal(box.targetGear,2,"forward paddle upshift");
            box.inGear=2; box.clutch=1; buttons[1]=0; buttons[2]=128;
            shifts.Invoke(p,null); Equal(box.targetGear,1,"forward paddle downshift");
            var autoDown=p.GetType().Assembly.GetType("NsgpWheel.Pedals").GetMethod("AutomaticDownshift",Fields);
            int wasManual=TWK.ManualGearsActive;
            try {
                TWK.ManualGearsActive=1;
                box.inGear=box.targetGear=3; box.clutch=1; buttons[1]=128; buttons[2]=0;
                shifts.Invoke(p,null); Equal(box.targetGear,4,"third to fourth by paddle");
                box.inGear=4; box.clutch=1;
                for(int tick=0;tick<120;tick++)
                    if((bool)autoDown.Invoke(null,new object[]{box})) throw new Exception("Manual coast initiated a downshift");
                Equal(box.targetGear,4,"manual fourth retained");
                buttons[1]=0; buttons[2]=128;
                shifts.Invoke(p,null); Equal(box.targetGear,3,"explicit downshift still works");
                box.inGear=3; box.clutch=1; TWK.ManualGearsActive=0;
                if(!(bool)autoDown.Invoke(null,new object[]{box})) throw new Exception("Automatic coast downshift blocked");
            } finally { TWK.ManualGearsActive=wasManual; }
            var slots=(IDictionary)Read(profile,"Buttons");
            var down=(BepInEx.Configuration.ConfigEntry<string>)slots["Shift down"];
            var lb=(BepInEx.Configuration.ConfigEntry<string>)slots["LB"];
            string savedDown=down.Value, savedLb=lb.Value;
            try {
                if(!Equals(down.DefaultValue,savedDown)) throw new Exception("Shift default differs from personal profile");
                lb.Value=savedDown; down.Value=""; box.inGear=box.targetGear=2; box.clutch=1;
                shifts.Invoke(p,null); Equal(box.targetGear,1,"LB fallback downshift");
            } finally { down.Value=(string)down.DefaultValue; lb.Value=savedLb; }
            box.inGear=1; box.clutch=1;
            prop.SetValue(selection,Enum.Parse(original.GetType(),"HPattern"),null);
            Array.Clear(buttons,0,buttons.Length);
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),1,"race starts in drive with no gate selected");
            // A maintained first gear can predate wheel activation. Suppress its button edge as during takeover.
            buttons[11]=previous[11]=128;
            device.GetType().GetMethod("ClearHeldExceptEdges",Fields).Invoke(device,null);
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),1,"first gear already held during wheel takeover");
            buttons[2]=128;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),-1,"downshift from held first selects reverse");
            buttons[2]=0;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),-1,"held first preserves paddle reverse");
            buttons[1]=128;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),1,"upshift restores held first");
            buttons[1]=0;
            ((bool[])Read(device,"ignored"))[11]=false;
            buttons[11]=previous[11]=0;
            foreach(int gear in new[]{6,2,5,3,1,4}) {
                box.clutch=1;
                buttons[10+gear]=128;
                shifts.Invoke(p,null); Equal(box.targetGear,gear,"direct H gate");
                box.inGear=gear; box.clutch=1;
                if(gear==6) {
                    buttons[2]=128;
                    shifts.Invoke(p,null); Equal(box.targetGear,5,"downshift while sixth gate held");
                    buttons[2]=0; box.inGear=5; box.clutch=1;
                    shifts.Invoke(p,null); Equal(box.targetGear,5,"held sixth does not undo downshift");
                    buttons[2]=128;
                    shifts.Invoke(p,null); Equal(box.targetGear,4,"second downshift while sixth held");
                    buttons[2]=0; box.inGear=4; box.clutch=1;
                    buttons[1]=128;
                    shifts.Invoke(p,null); Equal(box.targetGear,5,"paddle upshift while sixth held");
                    buttons[1]=0; box.inGear=5; box.clutch=1;
                }
                if(box.ChangeDown() || box.ChangeUp()) throw new Exception("Automatic shift displaced gate");
                buttons[10+gear]=0;
                shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),0,"between gates");
            }
            prop.SetValue(selection,Enum.Parse(original.GetType(),"Sequential"),null);
            Equal((int)Read(p,"Direction"),1,"leaving neutral H-pattern for sequential drive");
            prop.SetValue(selection,Enum.Parse(original.GetType(),"HPattern"),null);
            buttons[17]=128; box.clutch=1;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),0,"seventh unavailable on six-speed");
            Set(box,"liveRatios",new float[8]);
            shifts.Invoke(p,null); Equal(box.targetGear,7,"seventh on seven-speed");
            box.inGear=7; box.clutch=1; buttons[17]=0;
            buttons[11]=buttons[12]=128;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),0,"overlapping gates");
            buttons[11]=buttons[12]=0; buttons[16]=128; Set(box,"liveRatios",new float[5]);
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),0,"unavailable sixth gear");
            buttons[16]=0; buttons[10]=128; car.vehicle.speed=4;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),0,"reverse lockout");
            axes[2]=12000; car.vehicle.speed=1; shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),-1,"DS-8X reverse at walking speed with throttle");
            axes[2]=0; car.vehicle.speed=0;
            buttons[10]=0; shifts.Invoke(p,null); buttons[10]=128;
            shifts.Invoke(p,null); Equal((int)Read(p,"Direction"),-1,"reverse gate");
            p.GetType().GetMethod("ResetGate",Fields).Invoke(p,null);
        } finally {
            Array.Copy(restore,buttons,buttons.Length);
            Array.Copy(restorePrevious,previous,previous.Length);
            prop.SetValue(selection,original,null); Set(p,"Car",originalCar);
        }
    }
    static GameObject Child(GameObject parent,string name) {
        var go=new GameObject(name); go.transform.SetParent(parent.transform,false); return go;
    }
    void CheckCamera(object p,object profile,object device,CarControl car,Rigidbody body) {
        var vehicle=car.vehicle; var root=vehicle.gameObject;
        var camera=Child(root,"Fixture follow camera").AddComponent<FollowCam>();
        camera.racingContext=vehicle.racingContext; camera.racingContext.vehicle=vehicle;
        camera.racingContext.pitMinigame=root.AddComponent<PitMinigame>();
        vehicle.slipstream=root.AddComponent<Slipstream>(); vehicle.rigid=body;
        car.helmet=Child(root,"Helmet");
        camera.targetProxy=Child(root,"Camera target").transform;
        Set(camera,"cam",Child(camera.gameObject,"Camera").AddComponent<Camera>());
        Set(camera,"player",car.player);
        Set(camera,"chosenConfig",new IntTweak()); Set(camera,"predictiveCamera",new IntTweak());
        Set(camera,"configs",new[]{new CamConfig {trailDistance=8,lookAt=Vector3.forward*2,fov=60,occludedCam=-1}});
        var update=typeof(FollowCam).GetMethod("DoUpdate",Fields);
        Action<float> check=expected=>{
            Set(camera,"trailCameraPosition",Vector3.forward*12);
            update.Invoke(camera,null);
            Equal(camera.transform.position.z,expected,"chase camera Z");
        };
        var option=(BepInEx.Configuration.ConfigEntry<bool>)Read(profile,"AutoReverseCamera");
        var buttons=device==null ? new byte[4] : (byte[])Read(device,"Buttons");
        var fixture=car.player as FixturePlayer;
        var held=buttons[3]; var automatic=option.Value;
        string state=TWK.RaceState; float scale=Time.timeScale;
        var owner=Read(p,"Car"); var direction=Read(p,"Direction");
        try {
            TWK.RaceState="Racing"; Time.timeScale=1; Set(p,"Car",car); Set(p,"Direction",-1);
            option.Value=false; check(-8);
            buttons[3]=128; if(fixture!=null) fixture.LookBack=true; check(10);
            buttons[3]=0; if(fixture!=null) fixture.LookBack=false; check(-8);
            option.Value=true; check(8);
            option.Value=false; Set(p,"Direction",1); body.velocity=Vector3.back*2; check(-8);
            body.velocity=Vector3.forward*2; check(8);
        } finally {
            buttons[3]=held; option.Value=automatic; Set(p,"Car",owner); Set(p,"Direction",direction);
            Time.timeScale=scale; TWK.RaceState=state;
        }
    }
    void CheckPedals(object p) {
        var root=new GameObject("Temporary NSGP wheel test vehicle");
        root.SetActive(false);
        var chassis=new GameObject("Test wheel colliders");
        chassis.transform.position=new Vector3(0,1000,0);
        var body=chassis.AddComponent<Rigidbody>();
        body.useGravity=false;
        object device=null;
        var hw=Read(p,"Hardware");
        var profile=Read(p,"Profile");
        var steering=Read(profile,"Steer");
        var entry=Read(steering,"Device");
        var guid=(string)entry.GetType().GetProperty("Value").GetValue(entry,null);
        device=((IDictionary)Read(hw,"Devices"))[guid];
        int[] axes=(int[])Read(device,"Values");
        int[] original=(int[])axes.Clone();
        object oldDirection=Read(p,"Direction"), oldArmed=Read(p,"Armed");
        try {
            var v=root.AddComponent<Vehicle>();
            var c=root.AddComponent<CarControl>();
            v.control=c; c.vehicle=v; v.allowDriving=true;
            v.racingContext=root.AddComponent<RacingContext>();
            c.player=PlayerInputWrapper.GetPlayer(0);
            v.brakes=root.AddComponent<Brakes>(); v.brakes.vehicle=v;
            v.brakes.brakeTorque=1000; v.brakes.handicap=1;
            typeof(Brakes).GetField("sfx",Fields).SetValue(v.brakes,Activator.CreateInstance(typeof(NoiseHandle),true));
            v.fuelTank=root.AddComponent<FuelTank>(); v.fuelTank.contents=10;
            v.engine=root.AddComponent<Engine>(); v.gearbox=root.AddComponent<Gearbox>();
            v.steering=root.AddComponent<Steering>(); v.steering.vehicle=v;
            v.wheels=new Tyre[4];

            for(int i=0;i<v.wheels.Length;i++) {
                var go=new GameObject("Test tyre");
                go.transform.SetParent(root.transform,false);
                var hub=new GameObject("Wheel collider");
                hub.transform.SetParent(chassis.transform,false);
                hub.transform.localPosition=new Vector3((i%2)*2-1,0,(i/2)*2-1);
                var t=go.AddComponent<Tyre>(); t.wheel=hub.AddComponent<WheelCollider>(); v.wheels[i]=t;
            }
            var apply=(Func<CarControl,bool>)Delegate.CreateDelegate(typeof(Func<CarControl,bool>),
                p.GetType().Assembly.GetType("NsgpWheel.Pedals").GetMethod("Apply",Fields));
            Set(p,"Armed",true);
            axes[0]=32767;
            Equal(v.steering.Apply(0),1,"raw steering");
            axes[2]=-32767;
            for(int i=0;i<500;i++) {
                if(!apply(c)) throw new Exception("Wheel brake branch was skipped");
                Equal(c.motor,0,"stopped drive demand");
            }
            Equal(v.wheels[0].wheel.brakeTorque,650,"full pedal brake");
            axes[2]=-16384; apply(c);
            float half=v.wheels[0].wheel.brakeTorque;
            if(half<286 || half>344.5f) throw new Exception("Half pedal produced "+half+" brake torque");
            c.forceBrake=true;
            apply(c);
            Equal(v.wheels[0].wheel.brakeTorque,500,"game-forced braking");
            c.forceBrake=false;
            axes[2]=32767; Set(p,"Direction",-1); apply(c);
            Equal(c.motor,-1,"reverse throttle");
            Equal(v.wheels[0].wheel.brakeTorque,0,"released brake");
            axes[2]=-32767; apply(c); Equal(c.motor,0,"reverse braking");
            Equal(v.wheels[0].wheel.brakeTorque,650,"reverse pedal brake");
            Set(p,"Direction",0); axes[2]=32767; apply(c); Equal(c.motor,0,"neutral");
            CheckCamera(p,profile,device,c,body);
            CheckShifts(p,profile,device,c,axes);
            c.selfDrive=true;
            if(apply(c)) throw new Exception("AI driving was intercepted");
        } finally {
            Array.Copy(original,axes,axes.Length);
            Set(p,"Armed",oldArmed); Set(p,"Direction",oldDirection);
            Destroy(chassis); Destroy(root);
        }
    }
}











