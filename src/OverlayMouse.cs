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
    void ShowSetupCursor() {
        Cursor.lockState=CursorLockMode.None;
        Cursor.visible=true;
    }
    void SetMouseCapture(bool open) {
        if(open) {
            savedLock=Cursor.lockState;
            savedVisibility=Cursor.visible;
            ShowSetupCursor();
        } else {
            Cursor.lockState=savedLock;
            Cursor.visible=savedVisibility;
            lastOverlayMouseFrame=Time.frameCount;
            waitForMouseRelease=Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2);
            mouse=Input.mousePosition;
        }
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
