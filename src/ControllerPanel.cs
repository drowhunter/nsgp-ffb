using System.IO;
using System.Linq;
using UnityEngine;

namespace NsgpWheel {
public sealed partial class Plugin {
    static readonly string[] setupTabs={"Setup","Buttons","Force Feedback"};
    int setupTab;
    string selectedControl="A";
    static readonly string[] buttonOrder=XboxButton.All.Select(button=>button.Name)
        .Concat(new[]{"Open mod menu","Boost shortcut","Direction","Shift up","Shift down"}).ToArray();
    static readonly string[] gatedButtonOrder=buttonOrder.Concat(NsgpWheel.Profile.Gates).ToArray();
    string[] VisibleButtons => Profile.Direction.Value==Selection.HPattern?gatedButtonOrder:buttonOrder;
    int autoBindIndex=-1;
    bool AutoBinding => autoBindIndex>=0;
    bool scrollToBinding;
    Texture2D controllerArt;
    GUIStyle hotspotStyle;
    Vector2 buttonsScroll, bindingsScroll, forceScroll;

    void DrawButtons() {
        if(!Profile.Buttons.ContainsKey("A")) { GUILayout.Label("Waiting for controller input."); return; }
        if(!controllerArt) {
            using(var stream=typeof(Plugin).Assembly.GetManifestResourceStream("NsgpWheel.controller.png"))
            using(var reader=new BinaryReader(stream)) {
                controllerArt=new Texture2D(2,2);
                ImageConversion.LoadImage(controllerArt,reader.ReadBytes((int)stream.Length),true);
            }
            hotspotStyle=new GUIStyle(GUI.skin.label) {alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold,
                padding=new RectOffset(),clipping=TextClipping.Overflow};
        }
        GUILayout.Label("Select a control, then press a wheel button or hat direction.");
        float listWidth=Mathf.Clamp(panel.width*.33f,185,340);
        GUILayout.BeginHorizontal();
        GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
        float width=Mathf.Min(panel.width-listWidth-68,Mathf.Max(510,(panel.height-183)*2),900);
        Rect row=GUILayoutUtility.GetRect(1,width/2,GUILayout.ExpandWidth(true));
        var art=new Rect(row.center.x-width/2,row.y,width,width/2);
        bool enabled=GUI.enabled;
        GUI.enabled=enabled && !AutoBinding;
        GUI.DrawTexture(art,controllerArt);
        Face(art,"A",580,190); Face(art,"B",618,149); Face(art,"X",542,149); Face(art,"Y",580,108);
        Face(art,"LT",214,27,60); Face(art,"RT",586,27,60); Face(art,"LB",214,68,80); Face(art,"RB",586,68,80);
        Spot(art,"View","Select",367,137,56); Spot(art,"Menu","Start",433,137,56);
        Stick(art,"Left",222,148,"LS"); Stick(art,"Right",504,218,"RS");
        Directions(art,"D-pad",309,220,32,28);
        var order=VisibleButtons;
        if(System.Array.IndexOf(order,selectedControl)<0) selectedControl=order[0];
        string selectedLabel=XboxButton.LabelFor(selectedControl);
        GUILayout.BeginHorizontal(GUI.skin.box);
        GUILayout.Label(selectedLabel,GUILayout.MinWidth(100));
        var entry=Profile.Buttons[selectedControl];
        string binding=entry.Value;
        int slash=binding.LastIndexOf('/');
        string device=slash<1?"":(Hardware.Find(binding.Substring(0,slash))?.Name??"Missing device")+" / ";
        GUILayout.Label(captureButton==selectedControl?CapturePrompt:device+XboxButton.PhysicalLabel(binding));
        ResetBinding(entry);
        if(captureButton==selectedControl) {
            if(MenuButton("Cancel",GUILayout.Width(66))) captureButton=null;
        } else if(MenuButton("Bind",GUILayout.Width(66))) SelectControl(selectedControl);
        if(MenuButton("Clear",GUILayout.Width(66))) { entry.Value=""; captureButton=null; }
        GUILayout.EndHorizontal();
        var buttonAxis=Profile.ButtonAxis(selectedControl);
        if(buttonAxis!=null) AxisRow(buttonAxis,selectedLabel+" axis",false);
        GUILayout.EndVertical();
        GUILayout.BeginVertical(GUI.skin.box,GUILayout.Width(listWidth));
        GUI.enabled=enabled;
        GUILayout.Label("Current bindings");
        if(AutoBinding) {
            GUILayout.Label(CapturePrompt+" for "+selectedLabel+" ("+(autoBindIndex+1)+"/"+order.Length+")");
            GUILayout.BeginHorizontal();
            if(MenuButton("Skip (S)")) AdvanceButtonBinding();
            if(MenuButton("Cancel (Esc)")) StopAutoBinding();
            GUILayout.EndHorizontal();
        } else if(MenuButton("Auto bind")) {
            autoBindIndex=0;
            SelectControl(order[0]);
            scrollToBinding=true;
            ConsumeCapture();
        }
        bindingsScroll=GUILayout.BeginScrollView(bindingsScroll,GUILayout.Height(Mathf.Max(155,panel.height-223)));
        foreach(string key in order) {
            GUILayout.BeginHorizontal();
            GUI.enabled=enabled && !AutoBinding;
            if(MenuButton(XboxButton.LabelFor(key),GUILayout.Width(listWidth*.49f))) SelectControl(key);
            GUI.enabled=enabled;
            string value=Profile.Buttons[key].Value;
            int split=value.LastIndexOf('/');
            string source=split<0?"":(Hardware.Find(value.Substring(0,split))?.Name??"Missing device");
            string display=Profile.BindingDisplay(key);
            if(split<0 && (key=="Shift up" || key=="Shift down")) {
                string fallback=ShiftKey(key=="Shift up");
                display=fallback+" / "+Profile.BindingDisplay(fallback);
            }
            var axis=Profile.ButtonAxis(key);
            if(axis!=null && axis.Device.Value.Length>0 && axis.Index.Value>=0 && axis.Index.Value<8) {
                source+=(split<0?"":" / ")+(Hardware.Find(axis.Device.Value)?.Name??"Missing device");
            }
            GUILayout.Label(new GUIContent(display,source));
            GUILayout.EndHorizontal();
            if(AutoBinding && key==captureButton && Event.current.type==EventType.Repaint) {
                var rect=GUILayoutUtility.GetLastRect();
                if(scrollToBinding) { GUI.ScrollTo(rect); scrollToBinding=false; }
                var color=GUI.color;
                GUI.color=Color.yellow;
                GUI.DrawTexture(new Rect(rect.x,rect.y,3,rect.height),Texture2D.whiteTexture);
                GUI.color=color;
            }
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
    }
    void AdvanceButtonBinding() {
        captureButton=null;
        if(!AutoBinding) return;
        var order=VisibleButtons;
        autoBindIndex++;
        if(autoBindIndex>=order.Length) { autoBindIndex=-1; return; }
        SelectControl(order[autoBindIndex]);
        scrollToBinding=true;
    }
    void StopAutoBinding() {
        autoBindIndex=-1;
        captureButton=null;
        ConsumeCapture();
    }
    string CapturePrompt => captureButton=="LB" || captureButton=="RB"?"Press a button or move an axis":"Press a button";
    void SelectControl(string key) {
        LogInfo("Listening for "+key+" binding");
        selectedControl=key; captureAxis=null; captureButton=key;
        if(key=="LB" || key=="RB") RecordAxisBaseline();
    }
    void Face(Rect art,string key,int x,int y,int width=36) => Spot(art,key,key,x,y,width);
    void Stick(Rect art,string side,int x,int y,string click) {
        Directions(art,side+" Stick",x,y,36,32);
        Face(art,click,x,y);
    }
    void Directions(Rect art,string prefix,int x,int y,int dx,int dy) {
        Spot(art,prefix+" Up","▲",x,y-dy,31); Spot(art,prefix+" Down","▼",x,y+dy,31);
        Spot(art,prefix+" Left","◀",x-dx,y,31); Spot(art,prefix+" Right","▶",x+dx,y,31);
    }
    void Spot(Rect art,string key,string label,int x,int y,int width) {
        float scale=art.width/800;
        var hit=new Rect(art.x+(x-width/2f)*scale,art.y+(y-14)*scale,width*scale,28*scale);
        hotspotStyle.fontSize=Mathf.Clamp(Mathf.RoundToInt(16*scale),11,20);
        Color color=key==selectedControl?new Color(1,.83f,.36f):Color.white;
        if(key!=selectedControl && Profile.Buttons[key].Value.Length>0) color=new Color(.52f,.92f,.94f);
        hotspotStyle.normal.textColor=color;
        hotspotStyle.hover.textColor=Color.yellow;
        hotspotStyle.active.textColor=Color.yellow;
        if(GUI.Button(hit,label,hotspotStyle)) SelectControl(key);
    }
}
}
