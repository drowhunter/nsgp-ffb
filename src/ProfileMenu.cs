using System;
using UnityEngine;

namespace NsgpWheel {
public sealed partial class Plugin {
    EquipmentProfiles equipment;
    bool listProfiles, namingProfile, confirmDelete, focusName;
    string newProfileName="", profileMessage="";
    void ProfileOperation(Action action,string success) {
        try {
            action();
            listProfiles=namingProfile=confirmDelete=false;
            profileMessage=success;
        } catch(Exception ex) { profileMessage=ex.Message; LogWarning("Equipment profiles: "+ex.Message); }
    }
    void OpenProfilesPanel() {
        listProfiles=namingProfile=confirmDelete=false; profileMessage="";
        ProfileOperation(equipment.Refresh,"");
    }
    void DrawProfiles() {
        string selected=equipment.Selected;
        bool hasSelected=Array.Exists(equipment.Names,n=>string.Equals(n,selected,StringComparison.OrdinalIgnoreCase));
        GUILayout.BeginHorizontal();
        GUILayout.Label("Equipment profile",GUILayout.Width(125));
        if(MenuButton((hasSelected?selected:"Select profile")+"  ▾")) {
            bool show=!listProfiles;
            ProfileOperation(equipment.Refresh,"");
            listProfiles=show;
        }
        bool enabled=GUI.enabled;
        GUI.enabled=enabled && hasSelected;
        if(MenuButton("Save",GUILayout.Width(62))) ProfileOperation(()=>equipment.Save(selected,false),"Saved "+selected);
        GUI.enabled=enabled;
        if(MenuButton("+ Add",GUILayout.Width(68))) {
            namingProfile=true; confirmDelete=listProfiles=false; newProfileName=""; focusName=true; profileMessage="";
        }
        GUI.enabled=enabled && hasSelected;
        bool trash=MenuButton("",GUILayout.Width(38));
        Rect box=GUILayoutUtility.GetLastRect();
        if(Event.current.type==EventType.Repaint) {
            float x=box.center.x-6,y=box.center.y-6;
            var color=GUI.color; GUI.color=GUI.enabled?Color.white:Color.gray;
            foreach(var r in trashParts) GUI.DrawTexture(new Rect(x+r.x,y+r.y,r.width,r.height),Texture2D.whiteTexture);
            GUI.color=color;
            GUI.Label(box,new GUIContent("","Delete selected profile"));
        }
        if(trash) { confirmDelete=true; namingProfile=listProfiles=false; profileMessage=""; }
        GUI.enabled=enabled;
        GUILayout.EndHorizontal();
        if(listProfiles) {
            if(equipment.Names.Length==0) GUILayout.Label("No saved profiles. Choose + Add to save your current settings.");
            foreach(string name in equipment.Names) if(MenuButton(name)) {
                ProfileOperation(()=>{
                    StopForce(); TestRunning=false;
                    equipment.Load(name);
                    captureAxis=null; captureButton=null; showFfbDevices=false; holdTest=false;
                    Armed=false; haveWheelBaseline=false; ResetGate(); Direction=1;
                    navHeld=MenuInput(); ControllerDetector.forceRefreshLocalisation=true;
                },"Loaded "+name);
            }
        }
        if(namingProfile) {
            GUILayout.BeginHorizontal();
            GUI.SetNextControlName("equipment-name");
            newProfileName=GUILayout.TextField(newProfileName,60);
            if(focusName && Event.current.type==EventType.Repaint) { GUI.FocusControl("equipment-name"); focusName=false; }
            if(MenuButton("Create",GUILayout.Width(80))) {
                string name=newProfileName.Trim();
                ProfileOperation(()=>equipment.Save(name,true),"Created "+name);
            }
            if(MenuButton("Cancel",GUILayout.Width(80))) namingProfile=false;
            GUILayout.EndHorizontal();
        }
        if(confirmDelete) {
            GUILayout.BeginHorizontal();
            GUILayout.Label("Delete saved profile “"+selected+"”?");
            if(MenuButton("Delete",GUILayout.Width(80))) ProfileOperation(equipment.DeleteSelected,"Deleted "+selected);
            if(MenuButton("Cancel",GUILayout.Width(80))) confirmDelete=false;
            GUILayout.EndHorizontal();
        }
        if(profileMessage.Length!=0) GUILayout.Label(profileMessage);
    }
    static readonly Rect[] trashParts={new Rect(3,0,6,2),new Rect(0,2,12,2),new Rect(1,5,2,8),new Rect(9,5,2,8),new Rect(3,12,6,2)};
}
}
