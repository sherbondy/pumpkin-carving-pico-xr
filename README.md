# Carve-o-Lantern

A mixed-reality pumpkin-carving studio for **PICO OS 6** (PICO XR mode, Unity 6). Carve a
photoreal pumpkin with your fingertip, eyes + pinch, or controllers. You can also transfer a
classic stencil and auto-carve it, then light a flickering candle inside and enjoy your
jack-o'-lantern on your real kitchen table or out in the immersive *Spooky Hollow*.

- Package: `com.pumpkincarving.carveolantern` · version 1.0.0 (code 1)
- Unity 6000.2.6f2 · URP 17.2 · PICO Unity SDK 6.1.1 (`com.bytedance.pico.xr`) · XR Hands 1.9 · Input System
- Android, IL2CPP ARM64, Vulkan, multiview, min SDK 29

## Experience

| Panel tab | What it does |
| --- | --- |
| **Carve** | Six tools: Knife (cuts all the way through, so closed shapes pop out as chunks), Gouge, Etcher (scrapes the skin), Drill, Stamps (cookie-cutter shapes), and Regrow (undoes carving where you paint). Sizes S/M/L, turntable spin, Undo, New pumpkin. |
| **Stencils** | Eight classic patterns: Classic Jack, Fright Night, Boo!, Witch's Moon, Bat Swarm, Black Cat, Grinning Skull, Spider's Web. Picking one pounces a dotted guide onto the side of the pumpkin facing you. Trace the guide with the Knife, or press **Auto-Carve**. |
| **Light** | **Light it up!** carves a zig-zag lid, drops in a candle and turns the room to night. Five flame colours (Classic, Ghostly, Witchy, Blood, Spirit). Music toggle. |
| **World** | **Your Room** (passthrough) or **Spooky Hollow** (fully immersive, revealed by an ember ring that spreads out from the pumpkin). Halloween decorations on/off, **Place on a surface**, and Night. |

**Inputs**

- **Hands:** touch the pumpkin with your index fingertip to carve. Or look at a spot (eye
  tracking, with head gaze as fallback), pinch, and move your hand to drag the tool across the
  surface. Pinch the turntable rim and drag to spin it. Poke the panel buttons.
- **Controllers:** point and pull the trigger to carve, press buttons, or spin the turntable.
- **Placement:** *World → Place on a surface* makes the station follow your aim across detected
  surfaces. Tables take it directly. On the floor a tree-stump pedestal raises it to carving
  height. Select to drop it, which creates a spatial anchor. At startup the app picks the
  closest suitable table in front of you automatically.
- **Night relight (passthrough):** a premultiplied night overlay dims the camera feed. The real
  surfaces under and around the pumpkin get candle light, the projected jack-o'-lantern face,
  and soft shadows. Candles, ghosts and bats float around the room.

Editor shortcuts: `1–6` tools, `Z` undo, `T` cycle stencil, `C` auto-carve, `L` candle,
`N` night, `I` immersive, `P` placement. Mouse acts as gaze + pinch.

## Build

All builds are scripted (batch mode works without opening the Editor UI):

```sh
U=/Applications/Unity/Hub/Editor/6000.2.6f2/Unity.app/Contents/MacOS/Unity
$U -batchmode -projectPath . -buildTarget Android \
   -executeMethod PumpkinCarving.EditorTools.BuildScript.BuildRelease -logFile build.log
# → Builds/CarveOLantern-1.0.0.apk      (BuildDevelopment → Builds/CarveOLantern-1.0.0-dev.apk)
```

Each build re-applies the project configuration (`ProjectConfigurator`), rebuilds the asset
registry, and regenerates the scene if it's missing.

**Release signing.** If `Keystore/keystore.properties` exists, the release build is signed with
it. Otherwise Unity's debug key is used. The folder is git-ignored. **Back up the keystore and
its password**: updates to an installed app must be signed with the same key.

```properties
storeFile=Keystore/carveolantern-release.keystore
storePassword=…
keyAlias=carveolantern
keyPassword=…
```

Install on a headset: `adb install -r -g Builds/CarveOLantern-1.0.0.apk`.

Other editor tools (menu **Pumpkin Carving**, or `-executeMethod`):

- `ProjectConfigurator.SetupAllBatch`: player, XR, URP and PICO feature settings
- `SceneBuilder`: generates `Assets/PumpkinCarving/Scenes/PumpkinCarving.unity`
- `RenderStudio.RenderAllBatch`: look-dev stills in `Screenshots/studio/`
- `RenderStudio.RenderAppIconBatch`: renders and assigns `Branding/AppIcon.png`

## Testing

**Editor play mode (simulated room).** `EditorPlatform` provides a procedural living room in
place of passthrough, plus a simulated table plane.

```sh
$U -batchmode -projectPath . -buildTarget Android \
   -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run \
   -autopilot tour -autopilotCapture "$PWD/Screenshots/play" -autopilotQuit -logFile play.log
```

**Device / PICO Emulator.** The same autopilot runs from an intent extra and logs
`[AutoPilot] STEP <name>` lines for screenshot capture:

```sh
adb shell am start -n com.pumpkincarving.carveolantern/com.unity3d.player.UnityPlayerActivity -e autopilot tour
```

Scenarios: `tour` (everything), `ui`, `carve`, `stencils`, `hollow`, `planes` (draws the
detected plane outlines over passthrough to validate the spatial frame).

## Architecture

All of the content is in `Assets/PumpkinCarving` and generated procedurally at runtime: pumpkin
meshes, textures, tools, UI, audio and the Hollow. There are no imported art assets apart from
two OFL fonts.

- `Runtime/Pumpkin`: analytic pumpkin shape. Carving lives in a 2048×1024 mask (cut / depth /
  stencil guide) rendered with parallax-occlusion through the wall thickness. Islands that are
  cut free are detected from a GPU readback and become physics chunks.
- `Runtime/Platform`: `IXRPlatform` keeps all PICO SDK calls in `PicoPlatform` (hands, eye
  gaze, controllers, VST, plane detection, spatial anchors). `PicoEventGuard` works around an SDK
  6.1.1 crash where a log-level event arrives on a Java thread.
- `Runtime/Environment`: lighting moods, MR receivers on detected planes, night overlay,
  decorations, Spooky Hollow.
- `Runtime/Interaction`, `UI`, `Audio`, `Testing`.

## Known limitations

- **Not yet verified on hardware.** Development used the Unity Editor and the PICO Emulator
  (PICO OS 6). The emulator can't exercise hand tracking, real eye gaze, VST colour effects or
  real plane/anchor data, so test these on device first.
- The night relight uses an overlay layer. The VST colour-adjustment API is tried first and
  isn't supported on the emulator.
- Anchors that jump implausibly are released, and the station stays world-locked.
- Frame rate in the emulator depends on the environment and the host. The kitchen environment
  ran at about 3 FPS even with the app closed, while the bedroom ran at 60.
