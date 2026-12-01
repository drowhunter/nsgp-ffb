using System.Collections.Generic;
using Rewired;
using UnityEngine;

namespace NsgpWheel {
public sealed partial class Plugin {
    const int Up=1, Down=2, Left=4, Right=8, Accept=16, Back=32, PrevTab=64, NextTab=128;
    readonly List<int> menuControls=new List<int>();
    int navIndex, navOrdinal, navHeld, navDelta, navClosedFrame=-1, selectedSlider=-1;
    bool openingButtonHeld, navVisible, navActivate, scrollToFocus, closeOnRelease, holdTest;
    float nextMove, backStarted;
    string pendingBackBinding;
    Axis settlingAxis;
    Device capturedDevice;
    int capturedIndex, settlePolls;
    void ConsumeCapture(Device device=null,int button=-1) {
        settlingAxis=null;
        capturedDevice=device; capturedIndex=button; settlePolls=2;
        navActivate=false; navDelta=0; holdTest=false; closeOnRelease=false;
        pendingBackBinding=null;
    }
    bool CaptureSettling() {
        if(settlingAxis!=null) {
            if(settlingAxis.Read(Hardware,false)>.08f) return true;
            if(AutoBinding && (captureButton=="LB" || captureButton=="RB")) RecordAxisBaseline();
            settlingAxis=null;
        }
        if(capturedDevice!=null && capturedDevice.Connected && capturedDevice.Buttons[capturedIndex]!=0) return true;
        capturedDevice=null;
        if(settlePolls==0) return false;
        settlePolls--;
        return true;
    }
    internal bool MenuClosedThisFrame => Time.frameCount==navClosedFrame;

    int MenuInput() {
        int keys=0;
        if(Btn("D-pad Up") || Btn("Left Stick Up")) keys|=Up;
        if(Btn("D-pad Down") || Btn("Left Stick Down")) keys|=Down;
        if(Btn("D-pad Left") || Btn("Left Stick Left")) keys|=Left;
        if(Btn("D-pad Right") || Btn("Left Stick Right")) keys|=Right;
        if(Profile.ExtraAxes.TryGetValue("UI X",out var x)) keys|=AxisDirections(x.Read(Hardware),Left,Right);
        if(Profile.ExtraAxes.TryGetValue("UI Y",out var y)) keys|=AxisDirections(y.Read(Hardware),Down,Up);
        if(Btn("A")) keys|=Accept;
        if(Btn("B")) keys|=Back;
        if(Btn("LB")) keys|=PrevTab;
        if(Btn("RB")) keys|=NextTab;
        if(ReInput.isReady) foreach(var joy in ReInput.controllers.Joysticks) {
            if(OwnedByOther(joy.id)) continue;
            var pad=joy.GetTemplate<IGamepadTemplate>();
            if(pad==null) continue;
            var stick=pad.leftStick.value;
            keys|=AxisDirections(stick.x,Left,Right)|AxisDirections(stick.y,Down,Up);
            if(pad.dPad.up.value) keys|=Up;
            if(pad.dPad.down.value) keys|=Down;
            if(pad.dPad.left.value) keys|=Left;
            if(pad.dPad.right.value) keys|=Right;
            if(pad.a.value) keys|=Accept;
            if(pad.b.value) keys|=Back;
            if(pad.leftBumper.value) keys|=PrevTab;
            if(pad.rightBumper.value) keys|=NextTab;
        }
        return keys;
    }
    static int AxisDirections(float value,int negative,int positive) => value<-.55f?negative:value>.55f?positive:0;
    void ResetMenuNavigation(bool open) {
        autoBindIndex=-1; navVisible=false; navActivate=false; navDelta=0; holdTest=false; closeOnRelease=false; pendingBackBinding=null;
        openingButtonHeld=open && Btn("Open mod menu"); settlingAxis=null; capturedDevice=null; settlePolls=0;
        navIndex=0; selectedSlider=-1; menuControls.Clear();
        if(open) navHeld=MenuInput(); else navClosedFrame=Time.frameCount;
    }
    void ChangeMenuTab(int tab) {
        if(tab==setupTab) return;
        autoBindIndex=-1; setupTab=tab; captureAxis=null; captureButton=null; showFfbDevices=false;
        navIndex=0; selectedSlider=-1; navActivate=false; holdTest=false; navDelta=0; scrollToFocus=true;
        if(TestRunning) { TestRunning=false; StopForce(); }
    }
    void NavigateMenu() {
        int held=MenuInput(), pressed=held & ~navHeld;
        navHeld=held;
        if((held & Accept)==0) holdTest=false;
        if(openingButtonHeld) {
            if(Btn("Open mod menu")) return;
            openingButtonHeld=false;
        }
        if(AutoBinding) {
            if(Input.GetKeyDown(KeyCode.Escape)) { StopAutoBinding(); return; }
            if(Input.GetKeyDown(KeyCode.S)) { AdvanceButtonBinding(); return; }
            if(!CaptureSettling()) Capture();
            return;
        }
        if(CaptureSettling()) return;
        if(captureButton!=null || captureAxis!=null) {
            navActivate=false; navDelta=0; closeOnRelease=false; holdTest=false;
            if((pressed & Back)!=0) {
                backStarted=Time.unscaledTime; pendingBackBinding="";
                foreach(var d in Hardware.Devices.Values) {
                    int b=d.Pressed();
                    if(b>=0) { pendingBackBinding=d.Id+"/"+b; break; }
                }
            }
            if(pendingBackBinding!=null) {
                if((held & Back)!=0) {
                    if(Time.unscaledTime-backStarted<.55f) return;
                } else if(captureButton!=null && pendingBackBinding.Length!=0) Profile.Buttons[captureButton].Value=pendingBackBinding;
                ConsumeCapture(); captureAxis=null; captureButton=null; return;
            }
            Capture(); return;
        }
        pendingBackBinding=null;
        if(Btn("Open mod menu",true)) { SetSetup(false); return; }
        if(closeOnRelease) {
            if((held & (Back|Accept))==0) SetSetup(false);
            return;
        }
        if((pressed & Back)!=0) { closeOnRelease=true; return; }
        if((pressed & (PrevTab|NextTab))!=0) {
            navVisible=true; ChangeMenuTab((setupTab+((pressed & NextTab)!=0?1:2))%3); return;
        }
        int dir=held & 15;
        if(dir!=0 && ((pressed & dir)!=0 || Time.unscaledTime>=nextMove)) {
            nextMove=Time.unscaledTime+((pressed & dir)!=0?.38f:.14f);
            int sign=(dir & (Up|Left))!=0?-1:1;
            if(navVisible && selectedSlider==navIndex && (dir & (Left|Right))!=0) navDelta=sign;
            else if(menuControls.Count>0) {
                int index=menuControls.IndexOf(navIndex);
                navIndex=menuControls[!navVisible || index<0?0:(index+sign+menuControls.Count)%menuControls.Count];
            }
            navVisible=true; scrollToFocus=true; holdTest=false;
        }
        if((pressed & Accept)!=0 && menuControls.Count>0) {
            navVisible=true;
            if(!menuControls.Contains(navIndex)) navIndex=menuControls[0];
            navActivate=true;
        }
    }
    void BeginMenuControls() {
        navOrdinal=0;
        if(Event.current.type==EventType.Repaint) { menuControls.Clear(); selectedSlider=-1; }
        if(Event.current.type==EventType.MouseDown) { navVisible=false; holdTest=false; }
    }
    bool FocusMenuControl(bool slider=false) {
        int index=navOrdinal++;
        if(!GUI.enabled) return false;
        bool selected=navVisible && index==navIndex;
        if(Event.current.type==EventType.Repaint) {
            menuControls.Add(index);
            if(selected && slider) selectedSlider=index;
        }
        return selected;
    }
    void MarkMenuFocus(bool selected) {
        if(!selected || Event.current.type!=EventType.Repaint) return;
        var rect=GUILayoutUtility.GetLastRect();
        if(scrollToFocus) { GUI.ScrollTo(rect); scrollToFocus=false; }
        var color=GUI.color; GUI.color=new Color(1,.8f,.25f);
        GUI.DrawTexture(new Rect(rect.x,rect.y,3,rect.height),Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(rect.x,rect.yMax-2,rect.width,2),Texture2D.whiteTexture);
        GUI.color=color;
    }
    bool ActivateMenu(bool selected) {
        if(captureButton!=null || captureAxis!=null || settlePolls>0 || !selected || !navActivate || Event.current.type!=EventType.Layout) return false;
        navActivate=false; return true;
    }
    bool MenuButton(string label,params GUILayoutOption[] options) {
        bool selected=FocusMenuControl();
        bool click=GUILayout.Button(label,options);
        MarkMenuFocus(selected); return click || ActivateMenu(selected);
    }
    bool MenuToggle(bool value,string label) {
        bool selected=FocusMenuControl();
        bool result=GUILayout.Toggle(value,label);
        MarkMenuFocus(selected); return ActivateMenu(selected)?!value:result;
    }
    float MenuSlider(float value,float min,float max) {
        bool selected=FocusMenuControl(true);
        float result=GUILayout.HorizontalSlider(value,min,max);
        MarkMenuFocus(selected);
        if(selected && Event.current.type==EventType.Layout) {
            ActivateMenu(selected);
            result=Mathf.Clamp(result+navDelta*(max-min)*.01f,min,max); navDelta=0;
        }
        return result;
    }
    bool MenuHold(string label) {
        bool selected=FocusMenuControl();
        bool active=GUILayout.RepeatButton(label);
        if(ActivateMenu(selected)) holdTest=true;
        MarkMenuFocus(selected); return active || (selected && holdTest && (navHeld & Accept)!=0);
    }
}
}
