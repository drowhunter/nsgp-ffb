using System;
using System.Collections.Generic;

namespace NsgpWheel {
// The shipped Rewired Xbox 360 Default map groups these actions on the same control.
internal sealed class XboxButton {
    internal readonly string Name;
    internal readonly string[] Aliases;
    internal static string LabelFor(string name) => name=="View"?"Select":name=="Menu"?"Start":name=="LS"?"Left Stick Click":name=="RS"?"Right Stick Click":name;
    internal static readonly string[] StickAxes={"UI X","UI Y","RightStickX","RightStickY"};
    internal static readonly string[] StickLabels={"Left Stick X","Left Stick Y","Right Stick X","Right Stick Y"};
    internal static readonly string[] Directions={"Left Stick Right","Left Stick Left","Left Stick Up","Left Stick Down","Right Stick Right","Right Stick Left","Right Stick Up","Right Stick Down"};
    internal XboxButton(string name,params string[] aliases) { Name=name; Aliases=aliases; }
    internal static readonly XboxButton[] All={
        new XboxButton("A","Confirm","UIContinue","Boost","UISelect","ConfirmPit"),
        new XboxButton("B","Back","UIBack","LeavePit"),
        new XboxButton("X","Upgrades","Rewind","MultiAddPlayer"),
        new XboxButton("Y","Trophies","LineToggle","MultiRemovePlayer"),
        new XboxButton("LB","CameraBack","LeftShoulder"), new XboxButton("RB","CameraForward","RightShoulder"),
        new XboxButton("LT","Fuel -"), new XboxButton("RT","Fuel +"),
        new XboxButton("View","Respawn","Options"), new XboxButton("Menu","Pause"),
        new XboxButton("LS","DriverNames","LeftThumbPress"), new XboxButton("RS","ToggleDrama","RightThumbPress"),
        new XboxButton("D-pad Up","Up","DPadUp","ToggleTimes"), new XboxButton("D-pad Down","Down","DPadDown"),
        new XboxButton("D-pad Left","Left","DPadLeft"), new XboxButton("D-pad Right","Right","DPadRight"),
        new XboxButton(Directions[0],"LeftStickRight","UI X +"),new XboxButton(Directions[1],"LeftStickLeft","UI X -"),
        new XboxButton(Directions[2],"LeftStickUp","UI Y +"),new XboxButton(Directions[3],"LeftStickDown","UI Y -"),
        new XboxButton(Directions[4],"RightStickX +","RewindAxis +"),new XboxButton(Directions[5],"RightStickX -","RewindAxis -"),
        new XboxButton(Directions[6],"RightStickUp","RightStickY +"),new XboxButton(Directions[7],"Look back","RightStickDown","RightStickY -")
    };
    internal static readonly Dictionary<string,string> ByAction=new Dictionary<string,string>(StringComparer.Ordinal);
    static XboxButton() {
        foreach(var button in All) foreach(string alias in button.Aliases) ByAction.Add(alias,button.Name);
    }
    internal static string ForAction(string action,bool negative) {
        switch(action) {
            case "Fuel": return negative?"LT":"RT";
            case "Horizontal": case "UI X": return negative?"D-pad Left":"D-pad Right";
            case "Vertical": case "UI Y": return negative?"D-pad Down":"D-pad Up";
        }
        return !negative && ByAction.TryGetValue(action,out var button)?button:null;
    }
    internal static string PhysicalLabel(string value) {
        int split=value.LastIndexOf('/');
        if(split<1 || !int.TryParse(value.Substring(split+1),out int b) || b<0 || b>=144) return "Unbound";
        return b<128?"B"+(b+1):"Hat "+((b-128)/4+1)+" "+new[]{"Up","Right","Down","Left"}[(b-128)%4];
    }
}
}
