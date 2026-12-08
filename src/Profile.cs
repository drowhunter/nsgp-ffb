using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using UnityEngine;
using Rewired;

namespace NsgpWheel {
internal sealed class Axis {
    internal readonly ConfigEntry<string> Device;
    internal readonly ConfigEntry<int> Index, Start, Center, End;
    internal readonly ConfigEntry<float> Dead;
    readonly bool steering;
    internal readonly ConfigEntryBase[] Settings;
    internal Axis(PersonalSettings cfg,string name,bool steer) {
        steering=steer;
        Device=cfg.Bind(name,"Device","","DirectInput instance GUID.");
        Index=cfg.Bind(name,"Axis",-1,"X, Y, Z, Rx, Ry, Rz, Slider 1 or Slider 2 (0-7).");
        Start=cfg.Bind(name,"Start",-32767,"Left lock or released pedal sample.");
        Center=cfg.Bind(name,"Center",0,"Steering center sample.");
        End=cfg.Bind(name,"End",32767,"Right lock or fully pressed pedal sample.");
        Dead=cfg.Bind(name,"DeadZone",0.025f,new ConfigDescription("Normalized dead zone.",new AcceptableValueRange<float>(0,0.4f)));
        Settings=new ConfigEntryBase[]{Device,Index,Start,Center,End,Dead};
    }
    internal bool Valid(Hardware hw) {
        var d=hw.Find(Device.Value); int i=Index.Value;
        if(d==null || !d.Connected || i<0 || i>=8 || (d.Axes & (1<<i))==0) return false;
        if(Math.Abs(End.Value-Start.Value)<1000) return false;
        return !steering || ((Center.Value-Start.Value)*(long)(End.Value-Center.Value)>0 &&
            Math.Min(Math.Abs(Center.Value-Start.Value),Math.Abs(End.Value-Center.Value))>500);
    }
    internal float Read(Hardware hw,bool applyDeadZone=true) {
        if(!Valid(hw)) return 0;
        int raw=hw.Find(Device.Value).Values[Index.Value];
        float x;
        if (steering) {
            bool right=(raw-Center.Value)*(long)(End.Value-Center.Value)>=0;
            x=(right?1:-1)*Mathf.InverseLerp(0,1,(raw-Center.Value)/(float)((right?End.Value:Start.Value)-Center.Value));
        } else return applyDeadZone?DrivingRules.Pedal(raw,Start.Value,End.Value,Dead.Value):Mathf.InverseLerp(Start.Value,End.Value,raw);
        return applyDeadZone?Mathf.Sign(x)*Mathf.InverseLerp(Dead.Value,1,Mathf.Abs(x)):x;
    }
}
internal enum Selection { Toggle, Sequential, HPattern }
internal sealed class Profile {
    internal static readonly string[] Gates={"Reverse","Gear 1","Gear 2","Gear 3","Gear 4","Gear 5","Gear 6","Gear 7"};
    internal readonly Axis Steer, Gas, Brake, LT, RT, LB, RB;
    internal readonly ConfigEntry<string> Output;
    internal readonly ConfigEntry<bool> Enabled, Invert, AutoReverseCamera, InGameJoystickButtons;
    internal readonly ConfigEntry<bool> AntiAliasing;
    internal readonly ConfigEntry<float> Gain,Damping,Surface,Impact,Align,OnCenter,Lock,Smoothing,Bump,BumpThreshold;
    internal readonly ConfigEntry<Selection> Direction;
    internal readonly Dictionary<string,ConfigEntry<string>> Buttons = new Dictionary<string,ConfigEntry<string>>();
    readonly ConfigFile config;
    readonly PersonalSettings settings;
    readonly Dictionary<string,string[]> actionKeys=new Dictionary<string,string[]>();
    internal readonly Dictionary<string,Axis> ExtraAxes=new Dictionary<string,Axis>();
    internal void RegisterActions() {
        if(actionKeys.Count!=0 || !ReInput.isReady) return;
        bool autosave=config.SaveOnConfigSet;
        config.SaveOnConfigSet=false;
        try {
            foreach(var action in ReInput.mapping.Actions) {
                string name=action.name;
                if(name=="Steer" || name=="Accelerate" || name=="Brake") continue;
                bool axis=action.type==InputActionType.Axis;
                string[] keys=axis ? new[]{name+" +",name+" -"} : new[]{name};
                actionKeys.Add(name,keys);
                foreach(string key in keys)
                    if(!Buttons.ContainsKey(key)) Buttons.Add(key,settings.Bind("Game actions",key,"","Optional direct binding for "+name+"."));
                if(axis) ExtraAxes.Add(name,new Axis(settings,"Game axis "+name,true));
            }
            var migrated=config.Bind("Xbox controller","Migrated",false,"Imported the original wheel button assignments.");
            var sticksMigrated=config.Bind("Xbox controller","Stick bindings migrated",false,"Imported existing stick button bindings.");
            foreach(var button in XboxButton.All) {
                var entry=settings.Bind("Xbox controller",button.Name,"","Physical wheel button or hat direction.");
                Buttons.Add(button.Name,entry);
                if((!migrated.Value || (!sticksMigrated.Value && Array.IndexOf(XboxButton.Directions,button.Name)>=0)) && entry.Value.Length==0) foreach(string alias in button.Aliases) {
                    if(Buttons.TryGetValue(alias,out var legacy) && legacy.Value.Length>0) { entry.Value=legacy.Value; break; }
                }
            }
            if(!sticksMigrated.Value && ExtraAxes.TryGetValue("RewindAxis",out var rewind) && rewind.Index.Value>=0) {
                var right=ExtraAxes["RightStickX"];
                if(right.Index.Value<0) {
                    right.Device.Value=rewind.Device.Value; right.Index.Value=rewind.Index.Value;
                    right.Start.Value=rewind.Start.Value; right.Center.Value=rewind.Center.Value;
                    right.End.Value=rewind.End.Value; right.Dead.Value=rewind.Dead.Value;
                }
            }
            migrated.Value=true; sticksMigrated.Value=true;
        } finally { config.SaveOnConfigSet=autosave; }
        if(autosave) config.Save();
    }
    internal string ActionKey(string name,bool negative) {
        if(!actionKeys.TryGetValue(name,out var keys) || (negative && keys.Length==1)) return null;
        string key=keys[negative?1:0];
        return Buttons[key].Value.Length==0 ? null : key;
    }
    internal Profile(ConfigFile active) {
        config=active;
        var cfg=settings=new PersonalSettings(active);
        LB=new Axis(cfg,"LB axis",false); RB=new Axis(cfg,"RB axis",false);
        LT=new Axis(cfg,"LT axis",false); RT=new Axis(cfg,"RT axis",false);
        Steer=new Axis(cfg,"Steering",true); Gas=new Axis(cfg,"Accelerator",false); Brake=new Axis(cfg,"Brake",false);
        Output=cfg.Bind("Wheel","Force device","","DirectInput instance GUID.");
        InGameJoystickButtons=cfg.Bind("Display","In-game joystick buttons",false,"Show physical joystick button numbers in wheel-mode game prompts.");
        AutoReverseCamera=cfg.Bind("Camera","Automatic reverse camera",false,"Use the original chase-camera swing while backing up.");
        AntiAliasing=cfg.Bind("Graphics","Anti-aliasing",false,"Enable 4x multisample anti-aliasing.");
        Enabled=cfg.Bind("Wheel","Enabled",true,"Enable calibrated wheel driving.");
        Direction=cfg.Bind("Wheel","Direction selection",Selection.Toggle,"Toggle, sequential R-1, or maintained H-pattern gates.");
        Gain=Setting(cfg,"Strength",0.2f); Damping=Setting(cfg,"Damping",0.12f);
        Surface=Setting(cfg,"Surface",0.2f); Impact=Setting(cfg,"Impact",0.3f);
        OnCenter=Setting(cfg,"On-center feel",0.45f); Lock=Setting(cfg,"Lock resistance",0.35f);
        Align=Setting(cfg,"Self aligning torque",0.75f); Smoothing=Setting(cfg,"Steering smoothing",0.35f);
        Bump=Setting(cfg,"Tire impacts",0.65f);
        BumpThreshold=cfg.Bind("Force","Tire impact threshold",0.6f,new ConfigDescription("Minimum rise in tire load, in multiples of static wheel load.",new AcceptableValueRange<float>(0.1f,3f)));
        Invert=cfg.Bind("Force","Invert",false,"Reverse the output polarity.");
        foreach(string name in new[]{"Open mod menu","Boost shortcut","Shift up","Shift down","Direction","Boost","Pause","Up","Down","Left","Right","Confirm","Back","Look back"})
            Buttons.Add(name,cfg.Bind("Buttons",name,"","Device GUID and zero-based button or hat direction."));
        foreach(string gate in Gates) Buttons.Add(gate,cfg.Bind("Buttons",gate,"","Maintained H-pattern gear position."));
    }
    static ConfigEntry<float> Setting(PersonalSettings c,string k,float v) => c.Bind("Force",k,v,new ConfigDescription(k,new AcceptableValueRange<float>(0,1)));
    internal bool Ready(Hardware hw) => Enabled.Value && Steer.Valid(hw) && (Gas.Valid(hw) || RT.Valid(hw)) && (Brake.Valid(hw) || LT.Valid(hw));
    internal bool Owns(string id) {
        if (string.Equals(LB.Device.Value,id,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(RB.Device.Value,id,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(LT.Device.Value,id,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(RT.Device.Value,id,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Steer.Device.Value,id,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Output.Value,id,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Gas.Device.Value,id,StringComparison.OrdinalIgnoreCase) ||
            string.Equals(Brake.Device.Value,id,StringComparison.OrdinalIgnoreCase)) return true;
        foreach(var b in Buttons) if(!XboxButton.ByAction.ContainsKey(b.Key) && b.Value.Value.StartsWith(id+"/",StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
    internal Axis ButtonAxis(string name) => name=="LT"?LT:name=="RT"?RT:name=="LB"?LB:name=="RB"?RB:null;
    internal string BindingDisplay(string key) {
        string button=Buttons.TryGetValue(key,out var entry)?entry.Value:"";
        var axis=ButtonAxis(key);
        if(axis==null || axis.Device.Value.Length==0 || axis.Index.Value<0 || axis.Index.Value>=Plugin.AxisNames.Length)
            return XboxButton.PhysicalLabel(button);
        string name=Plugin.AxisNames[axis.Index.Value];
        return button.Length==0?name:XboxButton.PhysicalLabel(button)+" + "+name;
    }
    internal float ButtonAxisValue(Hardware hw,string key) => Mathf.Max(ButtonAxis(key).Read(hw),Button(hw,key,false)?1:0);
    internal float Throttle(Hardware hw) => Mathf.Max(Gas.Read(hw),ButtonAxisValue(hw,"RT"));
    internal float Braking(Hardware hw) => Mathf.Max(Brake.Read(hw),ButtonAxisValue(hw,"LT"));
    internal bool Button(Hardware hw,string key,bool edge) {
        return Query(hw,key,edge?"GetButtonDown":"GetButton");
    }
    internal bool Query(Hardware hw,string key,string query) {
        ConfigEntry<string> entry;
        if (!Buttons.TryGetValue(key,out entry)) return false;
        string s=entry.Value;
        int split=s.LastIndexOf('/'), b;
        if(split<1 || !int.TryParse(s.Substring(split+1),NumberStyles.None,CultureInfo.InvariantCulture,out b)) return false;
        var d=hw.Find(s.Substring(0,split));
        if(d==null || !d.Connected || b<0 || b>=d.Buttons.Length) return false;
        if(query=="GatePosition") return d.Buttons[b]!=0;
        if(query=="GetButtonLongPressDown") return d.LongPressFrame[b]==Time.frameCount && d.Held(b);
        if(query.EndsWith("Up",StringComparison.Ordinal)) return d.Previous[b]!=0 && d.Buttons[b]==0;
        return query.EndsWith("Down",StringComparison.Ordinal)?d.Down(b):d.Held(b);
    }
}
}








