using UnityEngine;

namespace NsgpWheel {
public sealed partial class Plugin {
    static readonly Color travelColor=new Color(1f,.79f,.19f);
    static readonly Color deadZoneColor=new Color(.24f,.61f,1f,.83f);
    GUIStyle meterLabel;

    static string Percent(float value) => Mathf.RoundToInt(value*100)+"%";

    static void FillMeter(Rect area,Color color) {
        if(area.width<=0 || area.height<=0) return;
        var previous=GUI.color;
        GUI.color=color;
        GUI.DrawTexture(area,Texture2D.whiteTexture);
        GUI.color=previous;
    }

    void DrawAxisMeter(float value,float dead,bool steering) {
        var row=GUILayoutUtility.GetRect(1,steering?28:100,GUILayout.ExpandWidth(true));
        if(Event.current.type!=EventType.Repaint) return;
        var bar=row;
        if(!steering) {
            bar.width=Mathf.Min(row.width,64);
            bar.center=row.center;
        }
        FillMeter(bar,new Color(.32f,.35f,.39f));
        bar=new Rect(bar.x+1,bar.y+1,bar.width-2,bar.height-2);
        FillMeter(bar,new Color(.075f,.09f,.12f));
        if(steering) {
            float half=bar.width/2;
            float offset=value*half;
            FillMeter(new Rect(bar.center.x+Mathf.Min(0,offset),bar.y,Mathf.Abs(offset),bar.height),travelColor);
            FillMeter(new Rect(bar.center.x-dead*half,bar.y,2*dead*half,bar.height),deadZoneColor);
            FillMeter(new Rect(bar.center.x-1,bar.y,2,bar.height),Color.white);
        } else {
            FillMeter(new Rect(bar.x,bar.yMax-value*bar.height,bar.width,value*bar.height),travelColor);
            FillMeter(new Rect(bar.x,bar.yMax-dead*bar.height,bar.width,dead*bar.height),deadZoneColor);
        }
        if(meterLabel==null) meterLabel=new GUIStyle(GUI.skin.label) {alignment=TextAnchor.MiddleCenter,fontStyle=FontStyle.Bold};
        var badge=new Rect(0,0,52,20);
        badge.center=steering?new Vector2(Mathf.Clamp(bar.center.x+value*bar.width/2,bar.x+26,bar.xMax-26),bar.center.y):bar.center;
        FillMeter(badge,new Color(.05f,.06f,.08f,.88f));
        GUI.Label(badge,Percent(value),meterLabel);
    }
}
}
