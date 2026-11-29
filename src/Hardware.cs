using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;

namespace NsgpWheel {
internal static class Native {
    const string Lib = "NsgpDirectInput";
    [DllImport("kernel32", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern IntPtr LoadLibraryW(string path);
    [DllImport("user32")] internal static extern IntPtr GetActiveWindow();
    [DllImport(Lib)] internal static extern int init(IntPtr hwnd);
    [DllImport(Lib)] internal static extern int scan();
    [DllImport(Lib)] internal static extern int takeDeviceChange();
    [DllImport(Lib)] internal static extern IntPtr id(int i);
    [DllImport(Lib)] internal static extern IntPtr name(int i);
    [DllImport(Lib)] internal static extern int axes(int i);
    [DllImport(Lib)] internal static extern int capable(int i);
    [DllImport(Lib)] internal static extern int poll(int i, [Out] int[] axes, [Out] byte[] buttons);
    [DllImport(Lib)] internal static extern int status(int i);
    [DllImport(Lib)] internal static extern int force(int i, int magnitude);
    [DllImport(Lib)] internal static extern void stop(int i);
    [DllImport(Lib)] internal static extern void closeHardware();
}

internal sealed class Device {
    internal string Id, Name;
    internal int Index, Axes, LastError;
    internal bool Connected, Force, ForceRejected;
    internal readonly int[] Values = new int[8];
    internal readonly byte[] Buttons = new byte[144], Previous = new byte[144];
    readonly float[] holdStart=new float[144];
    internal readonly int[] LongPressFrame=new int[144];
    readonly bool[] ignored = new bool[144];
    internal bool Down(int b) => Held(b) && Previous[b] == 0;
    internal bool Held(int b) => Connected && b >= 0 && b < Buttons.Length && Buttons[b] != 0 && !ignored[b];
    internal void Read() {
        bool previous = Connected;
        Array.Copy(Buttons, Previous, Buttons.Length);
        Connected = Native.poll(Index, Values, Buttons) != 0;
        if (!Connected) Array.Clear(Buttons, 0, Buttons.Length);
        for (int i=0; i<Buttons.Length; ++i) {
            if (!previous) ignored[i] = Buttons[i] != 0;
            if (Buttons[i] == 0) ignored[i] = false;
            if(Down(i)) holdStart[i]=Time.unscaledTime;
            if(Held(i) && Time.unscaledTime-holdStart[i]>=0.5f) {
                LongPressFrame[i]=Time.frameCount; holdStart[i]=float.PositiveInfinity;
            }
        }
    }
    internal int Pressed() {
        for (int i=0; i<Buttons.Length; ++i) if (Down(i)) return i;
        return -1;
    }
    internal void ClearHeldExceptEdges() {
        for (int i=0; i<Buttons.Length; ++i) if (Buttons[i]!=0 && !Down(i)) ignored[i]=true;
    }
}

internal sealed class Hardware {
    internal readonly Dictionary<string,Device> Devices = new Dictionary<string,Device>(StringComparer.OrdinalIgnoreCase);
    bool loaded, ready, firstScan=true;
    float retryForce;
    Device effect;
    internal void Start(string folder) {
        loaded = Native.LoadLibraryW(Path.Combine(folder,"NsgpDirectInput.dll")) != IntPtr.Zero;
        if (!loaded) Plugin.LogWarning("DirectInput DLL load failed: "+Marshal.GetLastWin32Error());
    }
    internal Device Find(string id) { Device d; return Devices.TryGetValue(id ?? "",out d) ? d : null; }
    internal void Update() {
        if (!loaded) return;
        if (!ready) {
            int result = Native.init(Native.GetActiveWindow());
            if (result == 0) return;
            ready = true;
            if (result == 2) Plugin.LogWarning("Controller change notifications unavailable; restart the game after changing devices");
        }
        if (firstScan || Native.takeDeviceChange() != 0) {
            var missing = new HashSet<string>(Devices.Keys, StringComparer.OrdinalIgnoreCase);
            int count = Native.scan();
            if(firstScan) { Plugin.LogInfo("DirectInput ready: "+count+" controller(s)"); firstScan=false; }
            for(int i=0;i<count;i++) {
                string id = Marshal.PtrToStringUni(Native.id(i));
                missing.Remove(id);
                var d = Find(id);
                if (d == null) {
                    d = new Device { Id=id, Name=Marshal.PtrToStringUni(Native.name(i)), Axes=Native.axes(i), Force=Native.capable(i)!=0 };
                    Devices.Add(id,d);
                    Plugin.LogInfo("DirectInput "+d.Name+" "+id+" axes="+d.Axes+" constantForce="+d.Force);
                }
                d.Index=i;
            }
            foreach(string id in missing) {
                if (effect == Devices[id]) effect=null;
                Devices.Remove(id);
                Plugin.LogInfo("Disconnected "+id);
            }
        }
        foreach(var d in Devices.Values) {
            d.Read();
            int error = d.Connected ? 0 : Native.status(d.Index);
            if (error != 0 && error != d.LastError) Plugin.LogWarning(d.Name+" input HRESULT 0x"+error.ToString("X8"));
            d.LastError=error;
        }
    }
    internal void Torque(string id, float value) {
        Device d=Find(id);
        if (effect != d) Stop();
        if (d==null || !d.Connected || !d.Force || d.ForceRejected || Time.unscaledTime < retryForce) return;
        int hr=Native.force(d.Index,Mathf.RoundToInt(Mathf.Clamp(value,-1,1)*10000));
        if (hr<0) {
            if (retryForce==0) Plugin.LogWarning(d.Name+" force HRESULT 0x"+hr.ToString("X8")+"; input remains available");
            if(hr==unchecked((int)0x80070057) || hr==unchecked((int)0x80004001)) d.ForceRejected=true;
            retryForce=Time.unscaledTime+3; effect=null;
        } else { effect=d; retryForce=0; }
    }
    internal void Stop() { if(effect!=null) Native.stop(effect.Index); effect=null; }
    internal void Dispose() { Stop(); if(ready) Native.closeHardware(); }
}
}






