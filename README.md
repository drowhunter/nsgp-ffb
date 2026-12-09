# New Star GP Wheel

## Description

A BepInEx 5 mod for the Windows x64 version of New Star GP. It adds DirectInput steering wheels, pedals, shifters and force feedback. Press **F1** in the game to set up your wheel (`Keys.Setup` in `local.nsgp.directinput.cfg` changes the key). Player 1 can switch between keyboard/mouse, a gamepad and the wheel at any time by using that device.

## Installation

1. Exit the game.
2. Run **NsgpWheel_0.6.2_Setup.exe**.
3. Confirm the Steam installation that setup finds, or browse to the folder containing `NSGP.exe`.

Setup installs BepInEx 5.4.23.2 x64 for you if the game doesn't have it yet. An existing BepInEx 5 installation is reused.

**Manual install:** with BepInEx 5 x64 already installed beside `NSGP.exe`, extract the **NsgpWheel** folder from `NsgpWheel_0.6.2.zip` into `BepInEx/plugins`.

If the wheel isn't detected, check `BepInEx/LogOutput.log`. Also check that no other application has exclusive control of the wheel.

## Uninstallation

With the game closed:

1. Delete `BepInEx/plugins/NsgpWheel`.
2. To also clear saved bindings and calibration, delete `BepInEx/config/local.nsgp.directinput.cfg` and `local.nsgp.directinput.defaults`.
3. If setup installed BepInEx and no other mods use it, you can also delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version` and the `BepInEx` folder from the game folder.

## Features

### Setup tab

![Setup tab](docs/images/setup-tab.png)

- **Steering and pedal calibration:** click **Detect**, move the axis, then record its end positions. Inverted axes and combined pedal axes work, and the wheel and pedals can be separate USB devices.
- **Equipment profiles:** save, switch and delete named setups for different hardware.
- **Shifter mode:** Sequential, Toggle or H-pattern. In H-pattern mode each gate selects its gear directly, and the lever between gates is neutral. Reverse engages at 5 km/h or slower.
- **Options:** show physical button numbers in game prompts, restore the game's automatic reverse camera, and turn on 4x anti-aliasing.
- **Analog sticks:** bind and calibrate the gamepad sticks to wheel axes.

### Buttons tab

![Buttons tab](docs/images/buttons-tab.png)

- **Controller mapping:** click a control on the Xbox controller diagram, then press a wheel button or POV hat. Bindings apply in menus and races.
- **Auto bind:** goes through the list and binds each control in turn. Press **S** to skip a control or **Esc** to stop.
- **Shift and gear bindings:** shift up/down paddles, gears 1–7 and reverse, an optional **Boost** shortcut, and a button to open the mod menu.
- **Reset:** returns a binding to your saved baseline.
- **Triggers and bumpers as axes:** LT and RT can be bound to pedal axes. LB and RB can be driven by an axis that crosses 50%.

### Force Feedback tab

![Force Feedback tab](docs/images/force-feedback-tab.png)

- **Self-aligning torque:** based on front tyre load and grip. Steering goes light past the grip limit and on low-grip surfaces, and gives a countersteer cue when the rear slides.
- **Adjustable effects:** master strength, on-center feel, lock resistance, smoothing, damping, road texture, tyre impacts and collision impacts.
- **Low-force output test:** hold the button to check the wheel's force direction, then use **Invert force direction** if needed.

### Driving

- **Automatic device switching:** a gamepad button, keyboard press, or deliberate wheel or pedal movement takes control.
- **Braking:** pedal braking applies 30% more brake torque. The brake always takes priority over the accelerator.
- **Reverse camera:** the chase camera stays behind the car while reversing. You can still look back with a bound button.
- **Pause menu prompts:** show the wheel button next to each Xbox prompt.
- **Supplied profile:** a ready-made MOZA R9 wheel and SRP pedals profile is included. Other hardware needs to be detected once in F1.
- **Controller navigation:** the F1 menu works with a controller. Use the D-pad to move, A to select, B to close and LB/RB to switch tabs.

## How to Build

Use PowerShell, a .NET SDK, CMake, Visual Studio with the x64 C++ toolchain and Windows SDK, and the BepInEx 5.4.23.2 Windows x64 ZIP. The build compiles against the Unity, Rewired and game assemblies in the supplied game copy.

```powershell
./build_release.ps1
./build_installer.ps1
./tests/rules.ps1
./build.ps1 -Deploy
./launch.ps1
```

Override the game directory and loader archive with `-Game` and `-Loader`. The default deployment target is the sibling `New Star GP/release` directory. `build_installer.ps1` also requires Inno Setup 6 with `ISCC.exe` on `PATH`. It writes `NsgpWheel_0.6.2.zip` and `NsgpWheel_0.6.2_Setup.exe` to `build`. Set the version in `src/ModVersion.cs`.
