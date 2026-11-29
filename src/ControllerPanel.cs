using System.IO;
using UnityEngine;

namespace NsgpWheel {
public sealed partial class Plugin {
    static readonly string[] setupTabs={"Setup","Buttons","Force Feedback"};
    int setupTab;
    string selectedControl="A";
    bool showShifter;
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
        GUI.DrawTexture(art,controllerArt);
        Face(art,"A",580,190); Face(art,"B",618,149); Face(art,"X",542,149); Face(art,"Y",580,108);
        Face(art,"LT",214,27,60); Face(art,"RT",586,27,60); Face(art,"LB",214,68,80); Face(art,"RB",586,68,80);
        Spot(art,"View","Select",367,137,56); Spot(art,"Menu","Start",433,137,56);
        Stick(art,"Left",222,148,"LS"); Stick(art,"Right",504,218,"RS");
        Directions(art,"D-pad",309,220,32,28);
        var selected=System.Array.Find(XboxButton.All,b=>b.Name==selectedControl);
        GUILayout.BeginHorizontal(GUI.skin.box);
        GUILayout.Label(selected.Label,GUILayout.MinWidth(100));
        var entry=Profile.Buttons[selectedControl];
        string binding=entry.Value;
        int slash=binding.LastIndexOf('/');
        string device=slash<1?"":(Hardware.Find(binding.Substring(0,slash))?.Name??"Missing device")+" / ";
        GUILayout.Label(captureButton==selectedControl?"Press a button…":device+XboxButton.PhysicalLabel(binding));
        ResetBinding(entry);
        if(captureButton==selectedControl) {
            if(MenuButton("Cancel",GUILayout.Width(66))) captureButton=null;
        } else if(MenuButton("Bind",GUILayout.Width(66))) SelectControl(selectedControl);
        if(MenuButton("Clear",GUILayout.Width(66))) { entry.Value=""; captureButton=null; }
        GUILayout.EndHorizontal();
        var trigger=Profile.Trigger(selectedControl);
        if(trigger!=null) AxisRow(trigger,selected.Label+" axis",false);
        GUILayout.EndVertical();
        GUILayout.BeginVertical(GUI.skin.box,GUILayout.Width(listWidth));
        GUILayout.Label("Current bindings");
        bindingsScroll=GUILayout.BeginScrollView(bindingsScroll,GUILayout.Height(Mathf.Max(155,panel.height-223)));
        foreach(var control in XboxButton.All) {
            GUILayout.BeginHorizontal();
            if(MenuButton(control.Label,GUILayout.Width(listWidth*.49f))) SelectControl(control.Name);
            string value=Profile.Buttons[control.Name].Value;
            int split=value.LastIndexOf('/');
            string source=split<0?"":(Hardware.Find(value.Substring(0,split))?.Name??"Missing device");
            string display=XboxButton.PhysicalLabel(value);
            var axis=Profile.Trigger(control.Name);
            if(axis!=null && axis.Device.Value.Length>0 && axis.Index.Value>=0 && axis.Index.Value<8) {
                string axisLabel=axisNames[axis.Index.Value];
                display=split<0?axisLabel:display+" + "+axisLabel;
                source+=(split<0?"":" / ")+(Hardware.Find(axis.Device.Value)?.Name??"Missing device");
            }
            GUILayout.Label(new GUIContent(display,source));
            GUILayout.EndHorizontal();
        }
        GUILayout.EndScrollView();
        GUILayout.EndVertical();
        GUILayout.EndHorizontal();
        ButtonRow("Open mod menu","Open mod menu");
        ButtonRow("Boost shortcut","Boost");
        if(MenuButton(showShifter?"Hide shifter bindings":"Shifter bindings")) showShifter=!showShifter;
        if(showShifter) {
            foreach(string key in new[]{"Direction","Shift up","Shift down"}) ButtonRow(key,key);
            if(Profile.Direction.Value==Selection.HPattern) foreach(string key in Profile.Gates) ButtonRow(key,key);
        }
    }
    void SelectControl(string key) { LogInfo("Listening for "+key+" binding"); selectedControl=key; captureAxis=null; captureButton=key; }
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
