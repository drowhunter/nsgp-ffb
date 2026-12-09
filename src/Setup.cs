using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NsgpWheel {
public sealed partial class Plugin {
    Rect panel=new Rect(40,35,580,500);
    GUIStyle panelStyle;
    Texture2D panelBackground;
    Vector2 scroll;
    bool showStickAxes, showFfbDevices;
    string captureButton;
    Axis captureAxis;
    readonly Dictionary<string,int[]> baseline=new Dictionary<string,int[]>();
    internal bool TestRunning;
    void OnGUI() {
        if(Setup) {
            float scale=Mathf.Max(1,Mathf.Min(Screen.width/1100f,Screen.height/800f));
            float screenWidth=Screen.width/scale, screenHeight=Screen.height/scale;
            panel.width=Mathf.Min(1000,screenWidth*.96f);
            panel.height=Mathf.Min(750,screenHeight*.95f);
            panel.center=new Vector2(screenWidth/2,screenHeight/2);
            var previousMatrix=GUI.matrix;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));
            GUI.depth=-100;
            if(panelStyle==null) {
                panelBackground=new Texture2D(1,1,TextureFormat.RGBA32,false);
                panelBackground.SetPixel(0,0,new Color(0.08f,0.09f,0.1f,0.9f));
                panelBackground.Apply();
                panelStyle=new GUIStyle(GUI.skin.window) { border=new RectOffset() };
                foreach(var state in new[]{panelStyle.normal,panelStyle.onNormal,panelStyle.active,panelStyle.onActive,
                    panelStyle.focused,panelStyle.onFocused,panelStyle.hover,panelStyle.onHover}) {
                    state.background=panelBackground; state.textColor=Color.white;
                }
            }
            panel=GUI.Window(872019,panel,DrawPanel,"New Star GP | Wheel setup " + ModVersion.Number,panelStyle);
            GUI.matrix=previousMatrix;
        }
    }
    void DrawPanel(int id) {
        GUILayout.BeginArea(new Rect(12,24,panel.width-24,panel.height-34));
        BeginMenuControls();
        bool capturing=captureButton!=null || captureAxis!=null || settlePolls>0;
        int nextTab=GUILayout.Toolbar(setupTab,setupTabs,GUILayout.Height(30));
        if(!capturing || Event.current.isMouse) ChangeMenuTab(nextTab);
        Profile.RegisterActions();
        if(setupTab==0) {
            scroll=GUILayout.BeginScrollView(scroll);
            DrawSetup();
        } else if(setupTab==1) {
            buttonsScroll=GUILayout.BeginScrollView(buttonsScroll);
            DrawButtons();
        } else {
            forceScroll=GUILayout.BeginScrollView(forceScroll);
            DrawForceSettings();
        }
        GUILayout.EndScrollView();
        if(setupTab==2) {
            // Reserve the same space on every IMGUI pass so help never moves the controls.
            var area=GUILayoutUtility.GetRect(1,GUI.skin.label.lineHeight*2+8,GUILayout.ExpandWidth(true));
            if(Event.current.type==EventType.Repaint) {
                string tip=navVisible && focusedForceTip!=null?focusedForceTip:GUI.tooltip;
                if(!string.IsNullOrEmpty(tip)) GUI.Label(area,tip,forceHelpStyle);
            }
        }
        GUILayout.BeginHorizontal();
        string status="Bind steering, accelerator and brake to drive.";
        if(Profile.Ready(Hardware)) {
            status="Ready to drive";
            if(Profile.Direction.Value==Selection.Sequential && Direction==0) {
                string button=Profile.BindingDisplay(ShiftKey(true));
                status=button=="Unbound"?"Neutral. Bind Shift up to engage first gear.":"Neutral. Release accelerator and press Shift up ("+button+") for first gear.";
            } else if(Profile.Direction.Value==Selection.HPattern) {
                int gear=SelectedGate();
                status=gear==OverlappingGates?"Multiple shifter gates active.":gear==0 && Direction!=0?"No gate selected. Starting gear or paddle direction active.":gear==0?"Shifter in neutral. Select a gear to drive.":"Shifter in "+(gear<0?"reverse":"gear "+gear);
            }
        }
        GUILayout.Label(AutoBinding?"Press S to skip or Esc to cancel":(captureButton!=null || captureAxis!=null)?"Hold B or press Esc to cancel":navVisible?"D-pad / stick: move   A: select   B: back   LB / RB: tabs":status);
        if(MenuButton("Close ("+SetupKey.Value+")",GUILayout.Width(120))) {
            if(navVisible) closeOnRelease=true; else SetSetup(false);
        }
        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }
    void DrawSetup() {
        Profile.Enabled.Value=MenuToggle(Profile.Enabled.Value," Enable wheel input");
        DrawProfiles();
        Profile.InGameJoystickButtons.Value=MenuToggle(Profile.InGameJoystickButtons.Value," In-game joystick buttons");
        Profile.AutoReverseCamera.Value=MenuToggle(Profile.AutoReverseCamera.Value," Automatic reverse camera");
        Profile.AntiAliasing.Value=MenuToggle(Profile.AntiAliasing.Value," Anti-aliasing (4x MSAA)");
        GUILayout.Label("Select Detect, move one axis, then record its positions using the buttons below.");
        AxisRow(Profile.Steer,"Wheel",true,true);
        GUILayout.BeginHorizontal();
        PedalColumn(Profile.Brake,"Brake");
        PedalColumn(Profile.Gas,"Gas");
        GUILayout.EndHorizontal();
        GUILayout.Label("For a combined pedal axis, bind it twice. Record rest and full travel for each pedal.");
        if(MenuButton("Shifter mode: "+Profile.Direction.Value))
            Profile.Direction.Value=(Selection)(((int)Profile.Direction.Value+1)%3);
        if(Profile.Direction.Value==Selection.HPattern) GUILayout.Label("On the Buttons tab, bind each gate from neutral. Between gates the car is in neutral.");
        if(MenuButton(showStickAxes?"Hide analog sticks":"Bind analog sticks")) showStickAxes=!showStickAxes;
        if(showStickAxes) for(int i=0;i<XboxButton.StickAxes.Length;i++)
            if(Profile.ExtraAxes.TryGetValue(XboxButton.StickAxes[i],out var axis)) AxisRow(axis,XboxButton.StickLabels[i],true);
    }
    string focusedForceTip;
    GUIStyle forceHelpStyle;
    void ForceTip(Rect area,string tip) {
        if(Event.current.type!=EventType.Repaint) return;
        GUI.Label(area,new GUIContent("",tip),GUIStyle.none);
        if(navVisible && navIndex==navOrdinal-1 && GUI.enabled) focusedForceTip=tip;
    }
    void ForceSlider(string label,BepInEx.Configuration.ConfigEntry<float> setting,string tip,float min=0,float max=1) {
        GUILayout.BeginHorizontal();
        GUILayout.Label(label,GUILayout.Width(175));
        GUILayout.Label(max==1?setting.Value.ToString("P0"):setting.Value.ToString("0.0")+" × load",GUILayout.Width(85));
        setting.Value=MenuSlider(setting.Value,min,max);
        GUILayout.EndHorizontal();
        ForceTip(GUILayoutUtility.GetLastRect(),tip);
    }
    void DrawForceSettings() {
        if(forceHelpStyle==null) forceHelpStyle=new GUIStyle(GUI.skin.label) {wordWrap=true};
        focusedForceTip=null;
        DrawFfbDevice();
        ForceSlider("Master strength",Profile.Gain,"Scales all driving forces together. Raise this if steering, bumps, and collisions all feel too weak.");
        ForceSlider("Self-aligning torque",Profile.Align,"Raise this for a stronger pull toward the direction of travel. The pull eases as the front tires lose grip.");
        ForceSlider("On-center feel",Profile.OnCenter,"Adds resistance to small steering inputs near straight ahead while moving. Raise it if the center feels loose.");
        ForceSlider("Lock resistance",Profile.Lock,"Resistance that keeps building the farther you turn the wheel while moving. Raise it for a heavier wheel in tight corners.");
        ForceSlider("Steering smoothing",Profile.Smoothing,"Higher values soften abrupt changes in steering force. Lower values make grip changes feel more immediate.");
        ForceSlider("Wheel damping",Profile.Damping,"Resists quick wheel movements. Raise it to steady rapid corrections or lower it for a freer wheel.");
        ForceSlider("Road texture",Profile.Surface,"Controls the fine vibration from rough surfaces and front-tire scrub.");
        ForceSlider("Tire impacts",Profile.Bump,"Sets how strong a bump feels when tire load rises sharply, such as when crossing a kerb.");
        ForceSlider("Tire impact threshold",Profile.BumpThreshold,"Sets how sharply tire load must rise to trigger a bump. Lower it to feel smaller bumps.",0.1f,3);
        ForceSlider("Collision impacts",Profile.Impact,"Sets the strength of the kick when the car hits a wall or another car.");
        Profile.Invert.Value=MenuToggle(Profile.Invert.Value," Invert force direction");
        ForceTip(GUILayoutUtility.GetLastRect(),"Reverses the direction of every force. Toggle this if the wheel pulls farther into a turn instead of unwinding.");
        bool test=MenuHold("Hold for low-force output test");
        ForceTip(GUILayoutUtility.GetLastRect(),"Hold to apply a small constant force to the selected wheel. Release to stop.");
        if(test && focused) { TestRunning=true; Hardware.Torque(Profile.Output.Value,Mathf.Min(0.06f,Profile.Gain.Value)*(Profile.Invert.Value?-1:1)); }
        else if(TestRunning) { TestRunning=false; StopForce(); }
    }
    string FfbDeviceName(Device device) {
        bool duplicate=Hardware.Devices.Values.Any(other=>other!=device && other.Force && other.Name==device.Name);
        return duplicate?device.Name+" ("+device.Id.Substring(1,8)+")":device.Name;
    }
    void DrawFfbDevice() {
        GUILayout.BeginHorizontal();
        GUILayout.Label("FFB Device");
        ResetBinding(Profile.Output);
        GUILayout.EndHorizontal();
        var selected=Hardware.Find(Profile.Output.Value);
        bool available=Hardware.Devices.Values.Any(device=>device.Connected && device.Force);
        string caption=selected!=null?FfbDeviceName(selected):"Choose a device";
        if(Profile.Output.Value!="" && (selected==null || !selected.Connected || !selected.Force))
            caption=(selected==null?"Saved device":caption)+" (unavailable)";
        else if(!available) caption="No FFB device connected";
        bool enabled=GUI.enabled;
        GUI.enabled=enabled && available;
        if(MenuButton(caption+(showFfbDevices?"  \u25B4":"  \u25BE"))) showFfbDevices=!showFfbDevices;
        ForceTip(GUILayoutUtility.GetLastRect(),"Select the device that receives force feedback.");
        GUI.enabled=enabled;
        if(!available) showFfbDevices=false;
        if(!showFfbDevices) return;
        GUILayout.BeginVertical(GUI.skin.box);
        foreach(var device in Hardware.Devices.Values) {
            if(!device.Connected || !device.Force) continue;
            if(MenuButton(FfbDeviceName(device))) {
                if(selected!=device) { StopForce(); Profile.Output.Value=device.Id; }
                showFfbDevices=false;
            }
        }
        GUILayout.EndVertical();
    }
    void ResetBinding(params BepInEx.Configuration.ConfigEntryBase[] entries) {
        bool enabled=GUI.enabled;
        GUI.enabled=enabled && System.Array.Exists(entries,e=>!object.Equals(e.BoxedValue,e.DefaultValue));
        if(MenuButton("Reset",GUILayout.Width(54))) {
            foreach(var entry in entries) entry.BoxedValue=entry.DefaultValue;
            captureAxis=null; captureButton=null;
        }
        GUI.enabled=enabled;
    }
    void PedalColumn(Axis axis,string label) {
        GUILayout.BeginVertical(GUI.skin.box,GUILayout.Width((panel.width-56)/2));
        AxisRow(axis,label,false,true);
        GUILayout.EndVertical();
    }
    void AxisRow(Axis a,string label,bool steer,bool meter=false) {
        var d=Hardware.Find(a.Device.Value);
        int i=a.Index.Value;
        GUILayout.BeginHorizontal();
        GUILayout.Label(label);
        if(meter) GUILayout.Label("Dead zone "+Percent(a.Dead.Value));
        ResetAndDetectAxis(a);
        GUILayout.EndHorizontal();
        string device=(d?.Name??(a.Device.Value==""?"Unbound":"Missing device"))+"  "+(i>=0 && i<8?AxisNames[i]:"");
        GUILayout.Label(meter?device:device+"  "+Percent(a.Read(Hardware)));
        if(meter) DrawAxisMeter(a.Read(Hardware,false),a.Dead.Value,steer);
        if(d==null || !d.Connected || i<0 || i>=8) return;
        GUILayout.BeginHorizontal();
        if(MenuButton(steer?(label.EndsWith(" Y")?"Record down":"Record left"):"Record released")) a.Start.Value=d.Values[i];
        if(steer && MenuButton("Record center")) a.Center.Value=d.Values[i];
        if(MenuButton(steer?(label.EndsWith(" Y")?"Record up":"Record right"):"Record pressed")) a.End.Value=d.Values[i];
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        GUILayout.Label(meter?"Dead zone":"Dead zone "+Percent(a.Dead.Value));
        a.Dead.Value=MenuSlider(a.Dead.Value,0,0.4f);
        GUILayout.EndHorizontal();
    }
    void ResetAndDetectAxis(Axis a) {
        ResetBinding(a.Settings);
        if((a==Profile.LT || a==Profile.RT || a==Profile.LB || a==Profile.RB) && a.Device.Value.Length>0 && MenuButton("Clear axis",GUILayout.Width(72))) {
            a.Device.Value=""; a.Index.Value=-1; captureAxis=null;
        }
        if(MenuButton(captureAxis==a?"Move axis…":"Detect",GUILayout.Width(105))) {
            captureAxis=a; captureButton=null; RecordAxisBaseline();
        }
    }
    void RecordAxisBaseline() {
        baseline.Clear();
        foreach(var dev in Hardware.Devices.Values.Where(x=>x.Connected))
            baseline[dev.Id]=(int[])dev.Values.Clone();
    }
    internal static readonly string[] AxisNames={"X","Y","Z","Rx","Ry","Rz","Slider 1","Slider 2"};
    void Capture() {
        if(Input.GetKeyDown(KeyCode.Escape)) { ConsumeCapture(); showFfbDevices=false; captureAxis=null; captureButton=null; return; }
        foreach(var d in Hardware.Devices.Values) {
            if(!d.Connected) continue;
            if(captureButton!=null) {
                int b=d.Pressed();
                if(b>=0) {
                    LogInfo("Bound "+captureButton+" to "+d.Name+" B"+(b+1));
                    Profile.Buttons[captureButton].Value=d.Id+"/"+b;
                    ConsumeCapture(d,b); AdvanceButtonBinding(); return;
                }
            }
            var axis=captureAxis;
            if(axis==null && (captureButton=="LB" || captureButton=="RB")) axis=Profile.ButtonAxis(captureButton);
            int[] start;
            if(axis==null || !baseline.TryGetValue(d.Id,out start)) continue;
            for(int i=0;i<8;i++) if((d.Axes & (1<<i))!=0 && Mathf.Abs(d.Values[i]-start[i])>6500) {
                if(axis==Profile.LT || axis==Profile.RT || axis==Profile.LB || axis==Profile.RB) {
                    axis.Start.Value=start[i];
                    axis.End.Value=d.Values[i]>start[i]?32767:-32767;
                }
                axis.Device.Value=d.Id; axis.Index.Value=i;
                if(axis==Profile.Steer && d.Force && Profile.Output.Value=="") Profile.Output.Value=d.Id;
                ConsumeCapture();
                if(AutoBinding) settlingAxis=axis;
                captureAxis=null; AdvanceButtonBinding(); return;
            }
        }
    }
}
}








