# New Star GP Wheel

Windows x64 BepInEx 5 plugin for DirectInput steering, pedals, shifters, and constant-force wheels. Player 1 can switch between keyboard/mouse, a gamepad, and a calibrated wheel by using the desired device. A controller button selects it even when that button has no assigned action. In single-player, deliberate calibrated steering or pedal travel can also reclaim wheel mode. A stationary pedal or small axis jitter does not switch devices.

## Play

Start the modding copy of New Star GP with Steam running. Press **F8** to open Wheel Setup. A gamepad can take over from keyboard/mouse without configuring a wheel.

1. Click **Detect** beside Steering and turn the wheel. Record left lock, center, and right lock. The yellow bar runs from −100% at left lock through 0% at center to 100% at right lock. Blue marks the dead zone around center.
2. Detect the accelerator and brake separately. For each pedal, record released and fully pressed. Recording the endpoints also handles inverted axes. With combined pedals, detect the same axis twice and record each pedal's own travel from rest. The side-by-side Brake (left) and Gas (right) bars rise with calibrated pedal travel. The blue band marks the dead zone from rest. Separate USB devices work in the same profile.
3. Open F8, select **Buttons**, click a control on the Xbox controller diagram, then press a wheel button or POV hat. Find the shift controls at the end of the right-hand list. H-pattern mode also shows the gear gates. A confirms and boosts, B goes back, Start pauses, and the D-pad navigates. Bind the wheel's shifter and direction controls separately. Press Escape to cancel a capture.
4. Open **Force Feedback** and choose your wheel from **FFB Device**. The supplied MOZA R9 profile uses 100% master gain. **Hold for low-force output test** applies up to 6% output while held. In a gentle turn, the wheel should pull toward straight ahead. Inversion defaults to off for new profiles. Existing profiles keep their saved polarity. A device without a force actuator can still steer and supply pedals.
5. Close the panel, release the pedals, and press a wheel or shifter button to take control. Closing F8 selects a calibrated wheel profile. If the driver briefly loses an input sample, wheel mode resumes when the device is available and the pedals are released. Pressing a gamepad button switches to that pad. A keyboard press or mouse click restores keyboard/mouse mode. Moving the pointer alone leaves wheel driving active.

In **F8 > Setup**, use **Equipment profile > + Add** to name and save your current setup. Selecting a name loads its saved settings immediately. **Save** updates the selected profile. The trash icon deletes the saved copy after confirmation and leaves the loaded settings in place.

Under **F8 > Buttons**, bind **Open mod menu** and an optional **Boost** shortcut. Boost also works through the Xbox A mapping. In the overlay, use the D-pad or left stick to move, A to select, B to close, and LB/RB to switch tabs. Left/right adjusts the focused slider. Hold B during manual binding to cancel; a short B press can itself be bound.

Wheel mode uses the game's Xbox prompts by default. Enable **In-game joystick buttons** in **F8 > Setup** to show physical button numbers. The Buttons tab always shows the physical bindings.

The chase camera stays behind the car while reversing by default. Enable **Automatic reverse camera** in F8 to restore the original swing. To look back manually, use the gamepad right stick or bind **Right Stick Down** in F8 and hold that wheel button.
 
**H-pattern shifters:** In F8, cycle **Shifter mode** to **HPattern**. From neutral, bind each of **Gear 1** through **Gear 6** and **Reverse** by engaging that gate. **Gear 7** is optional for shifters and cars with a seventh gear. A held gate selects its gear directly, including skip shifts. The race starts in first if the lever is between gates. After using a gate, returning the lever to center selects neutral. Overlapping and unavailable gates also select neutral. The lever controls forward gears even with automatic gears enabled in the game. The physical reverse gate engages at or below 5 km/h, even with throttle applied. At higher speeds it stays in neutral until the car slows. The in-race speedometer shows N in neutral and R in reverse.
 
Bind **X** once for Restart, Rewind, and Upgrades. **Y** controls Quit, the racing line, and Trophies. The pause menu shows the Xbox button followed by the assigned wheel button, for example **(X) B10 RESTART**. On upgrade, each Xbox control imports one existing assignment. A prefers Confirm over Boost. X and Y use their own game actions, and the camera buttons import into LB and RB.
 
**Direction** defaults to Sequential with the supplied paddle bindings. In Sequential mode, one downshift from first selects reverse and one upshift returns to first. In H-pattern mode the paddles step through all forward gears, even with the lever held in a different gate. From neutral, Shift up selects first and Shift down selects reverse. Moving the lever takes control back from the buttons. Button-initiated direction changes require speed below 1 km/h and released throttle. The accelerator drives in the selected direction and the brake has priority whenever pressed. Wheel-mode pedal braking applies 30% more brake torque at the same calibrated pedal input. In Sequential and Toggle modes, Shift up and Shift down work with automatic or manual gears. An empty shift slot uses the mapped Xbox RB for up or LB for down.

Fresh installs start with the supplied MOZA R9 and SRP pedal calibration, button assignments and force settings. If your hardware has different device IDs, detect it in F8. F8 saves your existing profile as the personal reset baseline in `BepInEx/config/local.nsgp.directinput.defaults`. Each binding�s Reset button restores that binding, including calibration for an axis. Reset is disabled when the binding already matches. In the Buttons tab select LT or RT, click Detect, and move the axis from its released position. LT can supply the brake and RT the accelerator. To bind LB or RB to an axis, select the bumper and move the axis from rest. Record its released and pressed positions to refine calibration. Crossing 50% of the calibrated output presses the bumper.

Settings persist in BepInEx under `config/local.nsgp.directinput.cfg`. The optional BepInEx ConfigurationManager exposes gain, damping, surface texture, impact strength, and other settings. The F8 panel has a 90% opaque background. Xbox bindings apply across menus and races. Bind each stick direction to a button or open **Bind analog sticks** to calibrate its X and Y axes. Right Stick X also controls rewind scrubbing. Select and Start use their classic names. If a USB identity changes, rebind the missing axis or button. The dropdown adds a short device ID when two force-feedback devices have the same name.

On the **Buttons** tab, choose **Auto bind** above the right-hand list to bind each visible control in order. Press a wheel button or hat direction to assign it. Click **Skip** or press **S** to keep the existing assignment. Click **Cancel** or press **Esc** to stop and keep the assignments already made. Click **Cancel** or press **Escape** while listening to keep the old binding.

Under **Force Feedback**, master strength scales all forces. Self-aligning torque follows front wheel load, slip relative to peak grip, and wheel heading relative to local travel. Steering lightens beyond peak grip and on lower-grip surfaces. Rear slip beyond front slip adds a countersteer cue. **On-center feel** adjusts the resistance to small corrections while rolling, including inside the steering input dead zone. Set it to zero to use the original 1.6.0 curve. Steering smoothing filters the continuous torque, and damping resists quick wheel movements while rolling. Road texture controls continuous vibration. Tire impacts respond to sudden increases in wheel load. Raise the tire impact threshold to ignore smaller bumps. Collision impacts set the strength of wall and car hits.

## Install or remove

Exit the game and run **NsgpWheel_0.4.0_Setup.exe**. Confirm the detected Steam installation or browse to the folder containing NSGP.exe. Setup follows the configured Doorstop preloader path for existing BepInEx 5 installations. On a clean install it sets up the bundled BepInEx 5.4.23.2 x64 loader offline.

The plugin-only ZIP contains a **NsgpWheel** folder. With BepInEx 5 x64 installed beside `NSGP.exe`, extract this folder into `BepInEx/plugins`. The README installs alongside the managed and native DLLs in the NsgpWheel folder. Exit the game before updating. To remove the mod, remove that folder with the game closed. Remove its configuration file to clear stored bindings.

The game log under `BepInEx/LogOutput.log` reports plugin loading, controller enumeration, axis masks, constant-force capability, mode transitions, and driver acquisition errors. A foreground-acquisition error can occur during an alt-tab. For a persistent error, check the wheel driver's device panel and whether another application owns the wheel.

## Build and run in this workspace

Use PowerShell, a .NET SDK, CMake, Visual Studio with the x64 C++ toolchain and Windows SDK, and the BepInEx 5.4.23.2 Windows x64 ZIP. The build reads Unity, Rewired, and gameplay references from the supplied game copy and compiles against the actual shipped assembly. The decompiled solution is a source reference.

```powershell
./build_release.ps1
./build_installer.ps1
./tests/rules.ps1
./build.ps1 -Deploy
./launch.ps1
```

Override the game directory and loader archive with `-Game` and `-Loader`. The default deployment target is the sibling `New Star GP/release` directory. Deployment checks existing loader files for conflicts and includes the game's Steam development app ID for launching the copy directly. The complete local install tree is in `build/package`. The plugin-only archive is `build/NsgpWheel_0.4.0.zip`.

Both release scripts accept the same game and loader overrides. The installer script also requires Inno Setup 6 with ISCC.exe on PATH and produces both the release ZIP and the installer EXE in build. Set the version in src/ModVersion.cs.

## Verification

- `python tools/probe.py` uses the compiled bridge to report device identities and constant-force capabilities without starting a force effect.
- `./tests/rules.ps1` exercises calibration, braking in both directions, neutral, direction interlocks, and the tyre-force curve.
- `python tests/controller_smoke.py` runs two single-press keyboard-to-gamepad handoffs in the actual game. It requires Steam, Python vgamepad, ViGEmBus, and a foreground game window.
- `./build.ps1 -BuildTests -Deploy` followed by `python tests/controller_smoke.py --bench` runs the wheel-profile test with a virtual input-only device. It temporarily loads a Unity fixture, checks first-press delivery and pedal behavior, and restores the profile when the game closes. A backup remains in `build/wheel-smoke-original.cfg` if the test process is interrupted.

The target game assembly SHA-256 is `8B15BF00144DA99D0E30B57C057490D6448AD07F8A9464EA3AA20F711D2A3A74` (Unity 2022.3.39). Physical-wheel acceptance covers restoring direction, grip loss, driving over a kerb, a complete lap and pit stop, plus torque release during pause, rewind, alt-tab, and unplug/reconnect. Virtual-controller tests exercise input routing and cannot measure steering torque.


On the development machine the bridge enumerated a 3Dconnexion Universal Receiver and an Xbox 360 controller. Both reported input-only capability. The running game passed two keyboard-to-gamepad handoffs and two keyboard-to-DirectInput-profile handoffs with a temporary virtual Xbox controller. The Unity fixture checked the activating button, raw steering, full and partial brake torque, reverse throttle, both direction-selection modes, neutral, and AI exclusion. Its second wheel handoff ran with game time paused. Physical force output and full-lap driving remain unverified.

Version 1.2.0 also passed a zero-magnitude constant-force check on a CAMMUS C5. The bridge read the wheel successfully 60 consecutive times after releasing the effect. The in-game fixture verified action discovery, a bound Rewind press, wheel recovery after a missed read, and the F8 background and close behavior.


