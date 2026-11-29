"""Enumerate DirectInput devices using the packaged bridge without starting a force effect."""
import ctypes as c
from ctypes import wintypes as w
from pathlib import Path

dll = Path(__file__).resolve().parents[1] / "build/package/BepInEx/plugins/NsgpWheel/NsgpDirectInput.dll"
bridge = c.WinDLL(str(dll))
user = c.windll.user32
user.CreateWindowExW.restype = w.HWND
user.CreateWindowExW.argtypes = [w.DWORD, w.LPCWSTR, w.LPCWSTR, w.DWORD, c.c_int, c.c_int,
                                 c.c_int, c.c_int, w.HWND, w.HMENU, w.HINSTANCE, c.c_void_p]
user.DestroyWindow.argtypes = [w.HWND]
hwnd = user.CreateWindowExW(0, "STATIC", "NSGP device probe", 0, 0, 0, 16, 16, None, None, None, None)
bridge.init.argtypes = [w.HWND]
bridge.name.restype = bridge.id.restype = c.c_wchar_p
try:
    if not hwnd or not bridge.init(hwnd):
        raise RuntimeError("DirectInput initialization failed")
    count = bridge.scan()
    print(f"{count} DirectInput game controllers")
    for index in range(count):
        print(bridge.id(index), bridge.name(index), f"axis mask={bridge.axes(index):02x}",
              f"constant force={bool(bridge.capable(index))}")
finally:
    bridge.closeHardware()
    user.DestroyWindow(hwnd)

