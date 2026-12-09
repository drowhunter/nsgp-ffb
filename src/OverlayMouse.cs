using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using Rewired.Demos;

namespace NsgpWheel {
public sealed partial class Plugin {
    CursorLockMode savedLock;
    bool savedVisibility, waitForMouseRelease;
    int lastOverlayMouseFrame=-1;

    internal bool OverlayOwnsMouse {
        get {
            if(Setup) return true;
            if(waitForMouseRelease) {
                lastOverlayMouseFrame=Time.frameCount;
                waitForMouseRelease=Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            }
            return lastOverlayMouseFrame==Time.frameCount;
        }
    }
    // The game draws its own pointer and leaves the Windows cursor blank, so making the cursor
    // visible alone shows nothing. Install a real arrow as the hardware cursor while the setup panel is open.
    Texture2D setupCursor;
    void ShowSetupCursor() {
        Cursor.lockState=CursorLockMode.None;
        Cursor.visible=true;
    }
    void SetMouseCapture(bool open) {
        if(open) {
            savedLock=Cursor.lockState;
            savedVisibility=Cursor.visible;
            if(!setupCursor) setupCursor=ArrowCursor.Create();
            Cursor.SetCursor(setupCursor,Vector2.zero,CursorMode.Auto);
            ShowSetupCursor();
        } else {
            Cursor.SetCursor(null,Vector2.zero,CursorMode.Auto);
            if(setupCursor) { Destroy(setupCursor); setupCursor=null; }
            Cursor.lockState=savedLock;
            Cursor.visible=savedVisibility;
            lastOverlayMouseFrame=Time.frameCount;
            waitForMouseRelease=Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            mouse=Input.mousePosition;
        }
    }
}

// A classic arrow pointer, white with a black outline, supersampled; tip at the top-left pixel.
internal static class ArrowCursor {
    internal static Texture2D Create() {
        const int W=32, H=32, S=4;
        const float scale=1.5f, outline=1.1f*scale;
        var poly=new[] {
            new Vector2(0,0), new Vector2(0,17), new Vector2(4,13.2f), new Vector2(7.2f,20),
            new Vector2(9.6f,19), new Vector2(6.6f,12.4f), new Vector2(12,12.4f)
        };
        for(int i=0;i<poly.Length;i++) poly[i]=poly[i]*scale+new Vector2(0.5f,0.5f);
        var tex=new Texture2D(W,H,TextureFormat.RGBA32,false) { filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp, name="NsgpWheelCursor" };
        var px=new Color[W*H];
        for(int y=0;y<H;y++)
            for(int x=0;x<W;x++) {
                float a=0, white=0;
                for(int sy=0;sy<S;sy++)
                    for(int sx=0;sx<S;sx++) {
                        var p=new Vector2(x+(sx+0.5f)/S,y+(sy+0.5f)/S);
                        bool inside=Inside(poly,p);
                        float d=EdgeDistance(poly,p);
                        if(inside && d>outline) { a++; white++; }
                        else if(inside || d<=outline*0.6f) a++;
                    }
                a/=S*S; white/=S*S;
                float lum=a>0?white/a:0;
                px[(H-1-y)*W+x]=new Color(lum,lum,lum,a);
            }
        tex.SetPixels(px);
        tex.Apply(false,false);
        return tex;
    }
    static bool Inside(Vector2[] poly,Vector2 p) {
        bool c=false;
        for(int i=0,j=poly.Length-1;i<poly.Length;j=i++)
            if((poly[i].y>p.y)!=(poly[j].y>p.y) &&
               p.x<(poly[j].x-poly[i].x)*(p.y-poly[i].y)/(poly[j].y-poly[i].y)+poly[i].x) c=!c;
        return c;
    }
    static float EdgeDistance(Vector2[] poly,Vector2 p) {
        float best=float.MaxValue;
        for(int i=0,j=poly.Length-1;i<poly.Length;j=i++) {
            Vector2 a=poly[j], ab=poly[i]-a;
            float t=Mathf.Clamp01(Vector2.Dot(p-a,ab)/ab.sqrMagnitude);
            best=Mathf.Min(best,Vector2.Distance(p,a+ab*t));
        }
        return best;
    }
}

// Unity's IMGUI receives its events independently of the game's EventSystem.
[HarmonyPatch]
internal static class GameMenuMouse {
    static IEnumerable<MethodBase> TargetMethods() {
        yield return AccessTools.Method(typeof(EventSystem),"Update");
        yield return AccessTools.Method(typeof(UIPointer),"OnScreenPositionChanged");
        yield return AccessTools.Method(typeof(MouseClickPosition),"Update");
        yield return AccessTools.Method(typeof(MouseClickPosition),"RegisterClick");
        yield return AccessTools.Method(typeof(HoverTrigger),"Update");
    }
    static bool Prefix() => !Plugin.P.OverlayOwnsMouse;
}
}
