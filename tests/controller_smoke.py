"""Desktop smoke test. Requires Steam, Python vgamepad and ViGEmBus. Run with the mod copy closed."""
import ctypes as c
import os
from ctypes import wintypes as w
from pathlib import Path
import subprocess
import time
import sys
import re
from contextlib import contextmanager, nullcontext
import vgamepad as vg

root = Path(__file__).resolve().parents[1]
game = root.parent / "New Star GP/release"
log = game / "BepInEx/LogOutput.log"
user = c.windll.user32
user.GetForegroundWindow.restype = w.HWND
user.GetWindowThreadProcessId.argtypes = [w.HWND, c.POINTER(w.DWORD)]
user.ShowWindow.argtypes = [w.HWND, c.c_int]
user.SetForegroundWindow.argtypes = [w.HWND]
user.PostMessageW.argtypes = [w.HWND,w.UINT,w.WPARAM,w.LPARAM]
callback_type = c.WINFUNCTYPE(w.BOOL, w.HWND, w.LPARAM)
user.EnumWindows.argtypes = [callback_type,w.LPARAM]

def window(pid):
    found = []
    @callback_type
    def visit(hwnd, unused):
        owner = w.DWORD()
        user.GetWindowThreadProcessId(hwnd, c.byref(owner))
        cls = c.create_unicode_buffer(128)
        user.GetClassNameW(w.HWND(hwnd), cls, len(cls))
        if owner.value == pid and cls.value == "UnityWndClass":
            rect=w.RECT()
            user.GetClientRect(w.HWND(hwnd),c.byref(rect))
            found.append((int(user.IsWindowVisible(w.HWND(hwnd))!=0),rect.right*rect.bottom,hwnd))
        return True
    user.EnumWindows(visit, 0)
    return max(found)[2] if found else None

def await_state(check, message, limit=12):
    until = time.monotonic()+limit
    while time.monotonic()<until:
        if proc.poll() is not None:
            raise RuntimeError(f"Game exited ({proc.returncode}) while waiting for {message}")
        if check():
            return
        time.sleep(0.1)
    raise RuntimeError("Timed out waiting for "+message)

def content():
    return log.read_text(errors="replace") if log.exists() else ""

def activate():
    global hwnd
    hwnd=window(proc.pid)
    if not hwnd:
        return False
    foreground=user.GetForegroundWindow()
    if foreground==hwnd:
        return True
    thread=user.GetWindowThreadProcessId(foreground,None)
    own=c.windll.kernel32.GetCurrentThreadId()
    linked=thread and user.AttachThreadInput(own,thread,True)
    try:
        user.ShowWindow(hwnd,9)
        user.BringWindowToTop(w.HWND(hwnd))
        user.SetForegroundWindow(hwnd)
    finally:
        if linked:
            user.AttachThreadInput(own,thread,False)
    return user.GetForegroundWindow()==hwnd

def focused():
    if user.GetForegroundWindow()!=hwnd:
        raise RuntimeError("Test game lost focus. Input test stopped.")

def check_controller_tab():
    from PIL import ImageGrab
    focused()
    rect=w.RECT()
    user.GetClientRect(w.HWND(hwnd),c.byref(rect))
    origin=w.POINT(0,0)
    user.ClientToScreen(w.HWND(hwnd),c.byref(origin))
    scale=max(1,min(rect.right/1100,rect.bottom/800))
    panel_height=min(750*scale,rect.bottom*.95)
    def click(x,y):
        focused()
        point=w.POINT(round(origin.x+x),round(origin.y+y))
        user.WindowFromPoint.argtypes=[w.POINT]
        user.WindowFromPoint.restype=w.HWND
        if user.WindowFromPoint(point)!=hwnd: raise RuntimeError("Test click is outside the game")
        user.SetCursorPos(point.x,point.y)
        user.mouse_event(2,0,0,0,0)
        time.sleep(.12)
        user.mouse_event(4,0,0,0,0)
    if "--axis-ui" in sys.argv:
        # Capture the calibrated travel before the dead zone with opposite steering/pedal inputs.
        for side in (-1,1):
            pad.left_joystick(x_value=side*16384,y_value=0)
            pad.left_trigger(value=190 if side>0 else 0)
            pad.right_trigger(value=190 if side<0 else 0)
            pad.update()
            time.sleep(.5)
            image=ImageGrab.grab((origin.x,origin.y,origin.x+rect.right,origin.y+rect.bottom),all_screens=True)
            image.save(root/f"build/axis-setup-{side}.png")
            # Both the wheel and the active pedal should fill on the commanded side.
            from PIL import Image, ImageChops
            delta=ImageChops.difference(image.convert("RGB"),Image.new("RGB",image.size,(255,201,48)))
            channels=[channel.point(lambda v:255 if v<12 else 0) for channel in delta.split()]
            yellow=ImageChops.multiply(ImageChops.multiply(channels[0],channels[1]),channels[2])
            bounds=yellow.getbbox()
            if bounds is None or bounds[3]-bounds[1]<100*scale:
                raise RuntimeError("Expected both wheel and pedal travel in the setup meters")
            if side<0 and bounds[2]>rect.right*.53 or side>0 and bounds[0]<rect.right*.47:
                raise RuntimeError("Wheel or pedal meter filled on the wrong side")
        pad.reset()
        pad.update()
        time.sleep(.25)
    if "--menu-pad" in sys.argv:
        tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_DPAD_DOWN)
        tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_A)
        await_state(lambda:"PASS joystick toggle" in content(),"controller focus and confirm")
        tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_A)
        tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_RIGHT_SHOULDER)
    else:
        click(rect.right*.50,(rect.bottom-panel_height)/2+39*scale)
    await_state(lambda:"PASS controller diagram loaded" in content(),"Buttons tab")
    time.sleep(.3)
    capture=ImageGrab.grab((origin.x,origin.y,origin.x+rect.right,origin.y+rect.bottom),all_screens=True)
    capture.save(root/f"build/controller-{rect.right}x{rect.bottom}.png")
    # Locate the diagram by its opaque shell fill. The shell spans x=77..723 and y=49..385.
    mask=capture.convert("RGB")
    pixels=mask.load()
    points=[(x,y) for y in range(0,rect.bottom,2) for x in range(0,rect.right,2) if pixels[x,y]==(32,44,50)]
    if not points: raise RuntimeError("Controller silhouette missing in screenshot")
    left,top=min(x for x,y in points),min(y for x,y in points)
    right=max(x for x,y in points)
    unit=(right-left)/642
    click(left+(542-79)*unit,top+(149-51)*unit)
    await_state(lambda:"PASS controller X capture" in content(),"X hotspot")
    focused()
    if "--large" in sys.argv:
        # Cancel sits immediately to the left of Clear at the right end of the detail row.
        list_width=min(340,max(185,min(1000,rect.right/scale*.96)*.33))
        panel_right=(rect.right+min(1000*scale,rect.right*.96))/2
        click(panel_right-(list_width+128)*scale,top+(400-51)*unit+16*scale)
    else:
        user.keybd_event(0x1b,0,0,0)
        time.sleep(.12)
        user.keybd_event(0x1b,0,2,0)
    await_state(lambda:"PASS X capture cancelled" in content(),"cancel without replacing binding")
    click(left+(542-79)*unit,top+(149-51)*unit)
    time.sleep(.12)
    pad.press_button(vg.XUSB_BUTTON.XUSB_GAMEPAD_LEFT_THUMB)
    pad.update()
    time.sleep(.12)
    pad.release_button(vg.XUSB_BUTTON.XUSB_GAMEPAD_LEFT_THUMB)
    pad.update()
    await_state(lambda:"PASS controller X bound" in content(),"X binding")
    if "--axis-ui" in sys.argv:
        import configparser
        def bind_axis(slot, art_x, travel):
            click(left+(art_x-79)*unit,top+(68-51)*unit)
            time.sleep(.25)
            pad.right_joystick(x_value=travel,y_value=0)
            pad.update()
            def saved():
                cfg=configparser.ConfigParser(interpolation=None,strict=False)
                cfg.read(game/"BepInEx/config/local.nsgp.directinput.cfg",encoding="utf-8-sig")
                return (cfg.get(slot+" axis","Device",fallback="")==device and
                        int(cfg.get(slot+" axis","End",fallback="0"))*travel>0)
            await_state(saved,slot+" axis binding")
            pad.right_joystick(x_value=0,y_value=0)
            pad.update()
            time.sleep(.3)
        bind_axis("LB",214,-32767)
        bind_axis("RB",586,32767)
        pad.right_joystick(x_value=30000,y_value=0)
        pad.update()
        await_state(lambda:"PASS force tab" in content(),"axis-operated right bumper")
        pad.right_joystick(x_value=0,y_value=0)
        pad.update()
        time.sleep(.25)
        pad.right_joystick(x_value=-30000,y_value=0)
        pad.update()
        time.sleep(.3)
        pad.reset()
        pad.update()
        time.sleep(.2)
        before=len(content())
        click(left+(542-79)*unit,top+(149-51)*unit)
        await_state(lambda:"Listening for X binding" in content()[before:],"axis-operated left bumper")
    if "--auto-bind" in sys.argv:
        panel_width=min(1000,rect.right/scale*.96)
        list_width=min(340,max(185,panel_width*.33))
        center=(rect.right+panel_width*scale)/2-(14+list_width/2)*scale
        header_y=(rect.bottom-panel_height)/2+131*scale
        def key(code):
            focused()
            user.keybd_event(code,0,0,0)
            try:
                time.sleep(.12)
            finally:
                user.keybd_event(code,0,2,0)
        def advance(action, target):
            start=len(content())
            action()
            await_state(lambda:f"Listening for {target} binding" in content()[start:],target)
        advance(lambda:click(center,header_y),"A")
        advance(lambda:tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_B),"B")
        advance(lambda:key(ord("S")),"X")
        key(0x1b)
        time.sleep(.2)
        advance(lambda:click(center,header_y),"A")
        advance(lambda:click(center-list_width*.22*scale,header_y+24*scale),"B")
        click(center+list_width*.22*scale,header_y+24*scale)
        time.sleep(.2)
        advance(lambda:click(center,header_y),"A")
        # Walk the visible H-pattern list to its final gate, keeping existing assignments.
        slots=["B","X","Y","LB","RB","LT","RT","View","Menu","LS","RS",
               "D-pad Up","D-pad Down","D-pad Left","D-pad Right"]
        slots += [side+" Stick "+direction for side in ("Left","Right")
                  for direction in ("Right","Left","Up","Down")]
        slots += ["Open mod menu","Boost shortcut","Direction","Shift up","Shift down","Reverse"]
        slots += [f"Gear {i}" for i in range(1,8)]
        for slot in slots:
            advance(lambda:key(ord("S")),slot)
            time.sleep(.15)
        start=len(content())
        tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_LEFT_SHOULDER)
        await_state(lambda:"Bound Gear 7 to " in content()[start:],"final H-pattern binding")
        cfg=(game/"BepInEx/config/local.nsgp.directinput.cfg").read_text(encoding="utf-8-sig")
        for slot,index in (("A",1),("X",8),("Gear 6",16),("Gear 7",4)):
            if not re.search(r"^"+slot+" = "+re.escape(device)+"/"+str(index)+r"\s*$",cfg,re.MULTILINE):
                raise RuntimeError("Unexpected assignment after automatic binding for "+slot)
        advance(lambda:click(center,header_y),"A")
        key(0x1b)
        print("Passed automatic binding through Gear 7, skip preservation, cancel, and restart")
    if "--menu-pad" in sys.argv:
        # Capture tab-next, back, and menu-toggle as A. Keep each held across GUI repaints.
        for physical, index in ((vg.XUSB_BUTTON.XUSB_GAMEPAD_RIGHT_SHOULDER,5),
                                (vg.XUSB_BUTTON.XUSB_GAMEPAD_B,1),
                                (vg.XUSB_BUTTON.XUSB_GAMEPAD_BACK,6)):
            before=len(content())
            click(left+(580-79)*unit,top+(190-51)*unit)
            await_state(lambda:"Listening for A binding" in content()[before:],"A capture before button "+str(index))
            pad.press_button(physical)
            pad.update()
            time.sleep(.35)
            pad.release_button(physical)
            pad.update()
            time.sleep(.35)
            text=(game/"BepInEx/config/local.nsgp.directinput.cfg").read_text(encoding="utf-8-sig")
            if not re.search(r"^A = "+re.escape(device)+"/"+str(index)+r"\s*$",text,re.MULTILINE):
                raise RuntimeError("A binding changed after capture of button "+str(index))
            if "PASS force tab" in content() or "PASS setup closed" in content():
                raise RuntimeError("Capture closed the overlay or changed tabs")
    click(rect.right*.76,(rect.bottom-panel_height)/2+39*scale)
    await_state(lambda:"PASS force tab" in content(),"Force Feedback tab")
    if "--ffb-help" in sys.argv:
        # Master strength is the first slider under the device selector.
        top=(rect.bottom-panel_height)/2
        user.SetCursorPos(round(origin.x+rect.right*.58),round(origin.y+top+120*scale))

    time.sleep(.2)
    ImageGrab.grab((origin.x,origin.y,origin.x+rect.right,origin.y+rect.bottom),all_screens=True).save(root/f"build/force-{rect.right}x{rect.bottom}.png")

    if "--ffb-help" in sys.argv:
        tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_DPAD_DOWN)
        tap_pad(vg.XUSB_BUTTON.XUSB_GAMEPAD_DPAD_DOWN)
        ImageGrab.grab((origin.x,origin.y,origin.x+rect.right,origin.y+rect.bottom),all_screens=True).save(root/"build/force-controller-help.png")

def tap_pad(button):
    focused()
    pad.press_button(button)
    pad.update()
    time.sleep(.15)
    pad.release_button(button)
    pad.update()
    time.sleep(.15)

def tap_shift():
    focused()
    user.keybd_event(0xA0,0,0,0)
    try:
        time.sleep(0.12)
    finally:
        user.keybd_event(0xA0,0,2,0)

def device_ids():
    out=subprocess.check_output([sys.executable,str(root/"tools/probe.py")],text=True)
    return set(re.findall(r"^\{[\w-]+\}",out,re.MULTILINE))

@contextmanager
def wheel_profile(device,bench,pedal_device=None):
    pedal_axis=0 if pedal_device and pedal_device!=device else 2
    pedal_device=pedal_device or device
    cfg=game/"BepInEx/config/local.nsgp.directinput.cfg"
    saved=cfg.read_bytes()
    defaults=cfg.with_suffix(".defaults")
    saved_defaults=defaults.read_bytes() if defaults.exists() else None
    backup=root/"build/wheel-smoke-original.cfg"
    with backup.open("xb") as f:
        f.write(saved)
    meter=game/"BepInEx/plugins/WheelBench.dll"
    installed=False
    try:
        if bench:
            binary=(root/"build/tests/WheelBench.dll").read_bytes()
            with meter.open("xb") as f:
                installed=True
                f.write(binary)
        # Only this disposable controller may supply the smoke test. Force stays disabled.
        cfg.write_text(f"[Steering]\nDevice = {device}\nAxis = 0\n"
                       f"[Accelerator]\nDevice = {pedal_device}\nAxis = {pedal_axis}\nStart = 0\nEnd = 32767\n"
                       f"[Brake]\nDevice = {pedal_device}\nAxis = {pedal_axis}\nStart = 0\nEnd = -32767\n"
                       f"[Buttons]\nOpen mod menu = {device}/6\nBoost = {device}/9\nLook back = {device}/3\nDirection = {device}/0\nShift up = {device}/1\nShift down = {device}/2\nReverse = {device}/10\n"
                       + "".join(f"Gear {g} = {device}/{g+10}\n" for g in range(1,8)) + "[Force]\nStrength = 0\n",encoding="utf-8")
        if "--tutorial" in sys.argv:
            cfg.write_text(cfg.read_text().replace(f"Boost = {device}/9","Boost = ").replace(f"Gear 1 = {device}/11",f"Gear 1 = {device}/9").replace(f"Reverse = {device}/10",f"Reverse = {device}/0")+("\n[Wheel]\nDirection selection = Sequential\n" if "--sequential" in sys.argv else "\n[Wheel]\nDirection selection = HPattern\n"))
        if "--triggers" in sys.argv:
            cfg.write_text(cfg.read_text().replace("[Accelerator]", "[RT axis]").replace("[Brake]", "[LT axis]"))
        if "--auto-bind" in sys.argv:
            with cfg.open("a") as f:
                f.write("\n[Wheel]\nDirection selection = HPattern\n")
        defaults.write_bytes(cfg.read_bytes())
        yield
    finally:
        if installed:
            meter.unlink()
        if saved_defaults is None:
            defaults.unlink(missing_ok=True)
        else:
            defaults.write_bytes(saved_defaults)
        cfg.write_bytes(saved)
        backup.unlink()

if __name__=="__main__":
    running = subprocess.run(["tasklist","/FI","IMAGENAME eq NSGP.exe","/NH"],capture_output=True,text=True)
    if "nsgp.exe" in running.stdout.lower():
        raise SystemExit("Close the existing NSGP instance before running this test")
    previous_mtime=log.stat().st_mtime_ns if log.exists() else 0
    bench="--bench" in sys.argv or "--tutorial" in sys.argv
    wheel_test=bench or "--as-wheel" in sys.argv
    original=device_ids() if wheel_test else set()
    pad=vg.VX360Gamepad()
    profile=nullcontext()
    if wheel_test:
        time.sleep(1)
        added=device_ids()-original
        if len(added)!=1:
            raise RuntimeError("Could not uniquely identify the temporary test controller")
        device=added.pop()
        pedal_device=device
        if "--tutorial" in sys.argv:
            pedals=vg.VDS4Gamepad()
            pedals.left_joystick_float(x_value_float=0,y_value_float=0)
            pedals.update()
            time.sleep(1)
            distinct=device_ids()-original-{device}
            if len(distinct)!=1: raise RuntimeError("Could not identify the test pedals")
            pedal_device=distinct.pop()
        profile=wheel_profile(device,bench,pedal_device)
    expected="Wheel" if wheel_test else "Gamepad"
    with profile:
        proc=subprocess.Popen([str(game/"NSGP.exe"),"-screen-fullscreen","0","-screen-width","1600" if "--large" in sys.argv else "960","-screen-height","900" if "--large" in sys.argv else "540"],
                              cwd=game, env={**os.environ,"SteamAppId":"2217580","SteamGameId":"2217580","NSGP_PEDAL_BENCH":"1" if "--tutorial" in sys.argv else "0"})
        hwnd=None
        try:
            await_state(lambda:window(proc.pid),"game window",30)
            hwnd=window(proc.pid)
            user.ShowWindow(hwnd,5)
            user.SetForegroundWindow(hwnd)
            await_state(lambda:log.exists() and log.stat().st_mtime_ns>previous_mtime and "Player 1 listener ready" in content(),"input initialization",60)
            hwnd=window(proc.pid)
            user.ShowWindow(hwnd,5)
            user.SetForegroundWindow(hwnd)
            await_state(activate,"foreground game",6)
            if "--tutorial" in sys.argv:
                await_state(lambda:"PEDAL RACE ready" in content(),"tutorial player car",90)
                # Start with the H-pattern lever between gates.
                tap_shift()
                pedals.left_joystick_float(x_value_float=0.92,y_value_float=0)
                pedals.update()
                await_state(lambda:"PEDAL RACE accelerated" in content(),"forward motion",16)
                pedals.left_joystick_float(x_value_float=-1,y_value_float=0)
                pedals.update()
                await_state(lambda:"PEDAL RACE braked" in content(),"braking on track",12)
                await_state(lambda:"PEDAL RACE stopped" in content(),"stopping before reverse",12)
                reverse_button=vg.XUSB_BUTTON.XUSB_GAMEPAD_X if "--sequential" in sys.argv or "--paddle" in sys.argv else vg.XUSB_BUTTON.XUSB_GAMEPAD_A
                pad.press_button(reverse_button)
                pad.update()
                await_state(lambda:"PEDAL RACE reverse selected" in content(),"reverse selection",4)
                pedals.left_joystick_float(x_value_float=0.8,y_value_float=0)
                pedals.update()
                await_state(lambda:"PEDAL RACE reversed" in content(),"backward motion",12)
                await_state(lambda:"PEDAL HUD shows R" in content(),"stock reverse gear label",6)
                if "--sequential" not in sys.argv and "--paddle" not in sys.argv:
                    pedals.left_joystick_float(x_value_float=-1,y_value_float=0)
                    pedals.update()
                    pad.release_button(reverse_button)
                    pad.update()
                    await_state(lambda:"PEDAL HUD shows N" in content(),"stock neutral gear label",6)
                    pad.press_button(vg.XUSB_BUTTON.XUSB_GAMEPAD_RIGHT_THUMB)
                    pad.update()
                    await_state(lambda:"PEDAL HUD shows 1" in content(),"stock first gear label",12)
                print("Passed acceleration, braking and reverse travel in the tutorial race")
                sys.exit(0)
            for attempt in range(0 if "--capture-only" in sys.argv else 2):
                offset=len(content())
                tap_shift()
                await_state(lambda:content().rfind("Player 1 input: Keyboard") > content().rfind("Player 1 input: "+expected),"keyboard activation")
                offset=len(content())
                focused()
                pad.press_button(vg.XUSB_BUTTON.XUSB_GAMEPAD_RIGHT_THUMB)
                pad.update()
                time.sleep(0.18)
                pad.release_button(vg.XUSB_BUTTON.XUSB_GAMEPAD_RIGHT_THUMB)
                pad.update()
                await_state(lambda:"Player 1 input: "+expected in content()[offset:],"one-press gamepad activation")
                if bench:
                    await_state(lambda:"PASS first bound press" in content()[offset:] or "FAIL " in content()[offset:],"Unity driving fixture")
                    if "FAIL " in content()[offset:]:
                        raise RuntimeError(content()[offset:].split("FAIL ",1)[1][:900])
            if bench:
                if "--shift-mode" in sys.argv:
                    start=len(content())
                    for button in (vg.XUSB_BUTTON.XUSB_GAMEPAD_B,vg.XUSB_BUTTON.XUSB_GAMEPAD_X)*4:
                        tap_pad(button)
                    if "Player 1 input: Gamepad" in content()[start:]:
                        raise RuntimeError("Paddle caused a gamepad takeover")
                    print("Passed manual fourth-gear coast and paddle input ownership")
                for state in ("open","closed"):
                    focused()
                    if "--menu-pad" in sys.argv:
                        pad.press_button(vg.XUSB_BUTTON.XUSB_GAMEPAD_BACK)
                        pad.update()
                        try:
                            await_state(lambda:("PASS setup "+state) in content(),"held menu toggle "+state)
                        finally:
                            pad.release_button(vg.XUSB_BUTTON.XUSB_GAMEPAD_BACK)
                            pad.update()
                    else:
                        user.keybd_event(0x77,0,0,0)
                        try:
                            time.sleep(0.15)
                        finally:
                            user.keybd_event(0x77,0,2,0)
                    await_state(lambda:("PASS setup "+state) in content(),"F8 "+state)
                    time.sleep(0.15)
                    if state=="open": check_controller_tab()
                if "--capture-only" in sys.argv:
                    print("Passed capture isolation, persistent A rebinding and two-way menu toggle")
                    sys.exit(0)
                tap_shift()
                await_state(lambda:content().rfind("Player 1 input: Keyboard")>content().rfind("Player 1 input: Wheel"),"explicit keyboard takeover")
                time.sleep(0.6)
                offset=len(content())
                pad.left_joystick(x_value=15000,y_value=0)
                pad.update()
                await_state(lambda:"Player 1 input: Wheel" in content()[offset:],"wheel axis recovery without a button")
                pad.reset()
                pad.update()
            if bench and "FAIL " in content():
                raise RuntimeError(content().split("FAIL ",1)[1][:900])
            print(f"Passed two keyboard-to-{expected} round trips in the running game.")
        finally:
            if hwnd:
                user.PostMessageW(hwnd,0x10,0,0)
            try:
                proc.wait(timeout=6)
            except subprocess.TimeoutExpired:
                proc.terminate()
                proc.wait()








