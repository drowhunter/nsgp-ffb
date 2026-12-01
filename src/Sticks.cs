using System;
using UnityEngine;

namespace NsgpWheel {
public sealed partial class Plugin {
    readonly float[] stickAxes=new float[4];
    readonly bool[] stickHeld=new bool[12], stickPrevious=new bool[12];
    readonly int[] stickLongFrame=new int[12];
    readonly float[] stickPressedAt=new float[12];

    void SampleSticks() {
        for(int i=0;i<stickAxes.Length;i++) {
            float axis=Profile.ExtraAxes.TryGetValue(XboxButton.StickAxes[i],out var binding)?binding.Read(Hardware):0;
            stickAxes[i]=axis;
            for(int side=0;side<2;side++) {
                int d=i*2+side;
                SampleButton(d,(side==0?axis:-axis)>0.5f);
            }
        }
        SampleButton(8,Profile.ButtonAxisValue(Hardware,"LT")>0.5f);
        SampleButton(9,Profile.ButtonAxisValue(Hardware,"RT")>0.5f);
    }
    void SampleButton(int d,bool held) {
        stickPrevious[d]=stickHeld[d];
        stickHeld[d]=held;
        stickLongFrame[d]=-1;
        if(!stickPrevious[d]) stickPressedAt[d]=Time.unscaledTime;
        if(stickHeld[d] && Time.unscaledTime-stickPressedAt[d]>=0.5f) {
            stickLongFrame[d]=Time.frameCount;
            stickPressedAt[d]=float.PositiveInfinity;
        }
    }
    internal float StickAxis(int i) {
        float digital=(Btn(XboxButton.Directions[i*2])?1:0)-(Btn(XboxButton.Directions[i*2+1])?1:0);
        return digital==0?stickAxes[i]:digital;
    }
    internal bool StickButton(int direction,string query) {
        if(Profile.Query(Hardware,XboxButton.Directions[direction],query)) return true;
        return SampledButton(direction,query);
    }
    internal bool PadButton(string name,string query) {
        if(name=="LT" || name=="RT") return SampledButton(name=="LT"?8:9,query);
        if(name=="LB" && Profile.LB.Index.Value>=0) return SampledButton(10,query);
        if(name=="RB" && Profile.RB.Index.Value>=0) return SampledButton(11,query);
        return Profile.Query(Hardware,name,query);
    }
    bool SampledButton(int direction,string query) {
        if(query=="GetButtonLongPressDown") return stickLongFrame[direction]==Time.frameCount;
        if(query.EndsWith("Up",StringComparison.Ordinal)) return stickPrevious[direction] && !stickHeld[direction];
        if(query.EndsWith("Down",StringComparison.Ordinal)) return !stickPrevious[direction] && stickHeld[direction];
        return stickHeld[direction];
    }
    internal static int StickIndex(string action) {
        switch(action) {
            case "UI X": case "Horizontal": return 0;
            case "UI Y": case "Vertical": return 1;
            case "RightStickX": case "RewindAxis": return 2;
            case "RightStickY": return 3;
            default: return -1;
        }
    }
}
}
