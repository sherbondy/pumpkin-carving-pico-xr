# Carve-o-Lantern

<p align="center">
  <a href="Docs/media/walkthrough.mp4"><img src="Docs/media/teaser.gif" width="720"
    alt="Carving with the knife, auto-carving a stencil, lighting the candle, picking a flame colour on the panel, sharing a photo, stepping into Spooky Hollow and a figure appearing in the haunted manor's window"></a>
  <br>
  <sub>▶ <a href="Docs/media/walkthrough.mp4"><b>Watch the full walkthrough</b></a> (2 min, 1080p MP4)</sub>
</p>

A mixed-reality pumpkin-carving studio for **PICO OS 6** (PICO XR mode, Unity 6). Carve a
photoreal pumpkin with your fingertip or a controller, or transfer a classic stencil and
auto-carve it. Then light a flickering candle inside and enjoy your jack-o'-lantern on your real
kitchen table or out in the immersive *Spooky Hollow*. When it's done, share it as a photo, a
spinning GIF or a 3D model.

## What's new

<table>
  <tr>
    <td width="50%"><img src="Docs/media/share.gif" alt="Share tab: snapping a photo, filming a 360° GIF and the 3D model turning in the preview"></td>
    <td width="50%"><b>Share your pumpkin.</b> A new <i>Share</i> tab saves a well-framed
      <b>photo</b> (1600×1600), a <b>360° spin GIF</b> or a <b>3D model</b> (textured, watertight
      GLB) to the headset's Files app. The preview shows each one, and the model turns round to
      face you. Encoding and saving run on a worker thread, so the frame rate holds while it works.</td>
  </tr>
  <tr>
    <td><img src="Docs/media/export-photo.jpg" alt="The photo the Share tab saved: a lit jack-o'-lantern on a studio backdrop"><br><sub><b>A real export:</b> the photo saved during the walkthrough, lit at night.</sub></td>
    <td><img src="Docs/media/export-spin.gif" alt="The 360° GIF the Share tab saved"><br><sub>…and the 360° GIF, exactly as saved. The GLB is <a href="Docs/media/jack-o-lantern.glb"><code>jack-o-lantern.glb</code></a>; open it in any glTF viewer.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/haunted-manor.jpg" alt="Gothic haunted manor on the hill under the full moon"><br><sub><b>A haunted manor</b> now crowns the hill: one solid, grounded silhouette with a tower, spire and glowing windows.</sub></td>
    <td><img src="Docs/media/window-apparition.jpg" alt="A vampire silhouette with red eyes in a lit gothic window"><br><sub>Every half minute or so a light sputters on in a window, and a witch or a vampire slides into view.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/owl.jpg" alt="Owl with glowing eyes perched on a branch"><br><sub><b>The owl</b> perches on a real branch, talons round the bark, and glances about.</sub></td>
    <td><img src="Docs/media/flame-hover.jpg" alt="Light tab with the Witchy flame button glowing purple under the gaze"><br><sub><b>Softer, rounded hover glows</b>, and each flame button glows in its own colour. Separate <i>Music</i> and <i>Sounds</i> toggles.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/permissions.jpg" alt="Permission card explaining hand tracking, eye tracking and spatial data"><br><sub><b>Permissions, explained first.</b> The app comes up over passthrough and says what each sensor is for before the headset asks.</sub></td>
    <td><img src="Docs/media/panel-chinese.jpg" alt="The carving panel in Simplified Chinese"><br><sub><b>简体中文.</b> The whole UI in Simplified Chinese, following the system language or the World tab's toggle.</sub></td>
  </tr>
</table>

Also new under the hood:
- **Smoother hand carving.** Strokes glide across the ribs and grooves instead of breaking up.
- **No accidental carving.** Lifting the finger or bouncing back won't carve; a new stroke needs a
  clear pull-back and a short pause. Carving is direct-touch only; eyes and pinch drive the UI.
- **A steady 90 FPS in Spooky Hollow** on a PICO 4 Ultra (it was 21–34 FPS looking at the
  pumpkin; see [Performance](#performance)).
- **Moonlight that stays put.** The Hollow's lights no longer swim with head movement.

## Gallery

<table>
  <tr>
    <td width="50%"><img src="Docs/media/hero-lantern.jpg" alt="Lit jack-o'-lantern at night"><br><sub><b>Light it up.</b> A lid is cut, a candle drops in and the room turns to night.</sub></td>
    <td width="50%"><img src="Docs/media/carve-knife.jpg" alt="Knife cutting a circle out of the pumpkin"><br><sub><b>Carve by hand.</b> Close a shape with the knife and it pops out as a real chunk.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/stencil-panel.jpg" alt="Stencils tab of the carving panel"><br><sub><b>Eight classic stencils</b> on a floating carving kit you poke, pinch or point at.</sub></td>
    <td><img src="Docs/media/auto-carve.jpg" alt="Auto-carving a transferred stencil"><br><sub><b>Auto-Carve</b> follows the pounced dots, or trace them yourself.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/flame-colours.jpg" alt="Purple witchy flame glowing through the carved face"><br><sub><b>Five flame colours</b>, from classic amber to witchy violet.</sub></td>
    <td><img src="Docs/media/share-model.jpg" alt="Share tab with the exported 3D model turning in the preview"><br><sub><b>Share</b> as a photo, a 360° GIF or a GLB model, previewed on the panel.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/portal.jpg" alt="Ember ring revealing Spooky Hollow around the pumpkin"><br><sub><b>Step through the portal.</b> An ember ring swaps your room for Spooky Hollow.</sub></td>
    <td><img src="Docs/media/spooky-hollow.jpg" alt="Jack-o'-lantern on a tree stump in a foggy graveyard"><br><sub><b>Spooky Hollow</b>: fog, fireflies, a pumpkin patch and drifting ghosts.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/hollow-moon.jpg" alt="Full moon behind a bare tree"><br><sub>Look up for the moon, bats and floating candles.</sub></td>
    <td><img src="Docs/media/share-photo.jpg" alt="Share tab after snapping a photo, the lantern beside it"><br><sub>The photo appears in the preview with a flash, beside the lantern it came from.</sub></td>
  </tr>
</table>

**In passthrough on the PICO Emulator (PICO OS 6).** The station finds the kitchen island by
itself, and at night the relight darkens the room around the glowing lantern:

<table>
  <tr>
    <td width="50%"><img src="Docs/media/mr-kitchen-day.jpg" alt="Pumpkin on the kitchen island in passthrough"></td>
    <td width="50%"><img src="Docs/media/mr-kitchen-night.jpg" alt="Lit jack-o'-lantern on the kitchen island with the room relit for night"></td>
  </tr>
</table>

<sub>The walkthrough and gallery are rendered in the Unity Editor, which stands in a simple
simulated room for passthrough (see [Recording the walkthrough](#recording-the-walkthrough)).
The photo, GIF and GLB are what the Share tab saved during that recording. The kitchen frames
are screen captures from the PICO Emulator.</sub>

- Package: `com.pumpkincarving.carveolantern` · version 1.0.0 (code 1)
- Unity 6000.2.6f2 · URP 17.2 · PICO Unity SDK 6.1.1 (`com.bytedance.pico.xr`) · XR Hands 1.9 · Input System
- Android, IL2CPP ARM64, Vulkan, multiview, min SDK 29

## Experience

| Panel tab | What it does |
| --- | --- |
| **Carve** | Six tools: Knife (cuts all the way through, so closed shapes pop out as chunks), Gouge, Etcher (scrapes the skin), Drill, Stamps (cookie-cutter shapes), and Regrow (undoes carving where you paint). Sizes S/M/L, turntable spin, Undo, New pumpkin. The tools are only in your hands while this tab is open, so reaching past the pumpkin on the other tabs can't nick it. |
| **Stencils** | Eight classic patterns: Classic Jack, Fright Night, Boo!, Witch's Moon, Bat Swarm, Black Cat, Grinning Skull, Spider's Web. Picking one pounces a dotted guide onto the side of the pumpkin facing you. Trace the guide with the Knife on the Carve tab, or press **Auto-Carve**. |
| **Light** | **Light it up!** carves a zig-zag lid, drops in a candle and turns the room to night. Five flame colours (Classic, Ghostly, Witchy, Blood, Spirit), each glowing in its own colour on hover. Night, Music and Sounds toggles (Sounds mutes carving, clicks and the hollow's wind and crickets but not the music; both are remembered). |
| **World** | **Your Room** (passthrough) or **Spooky Hollow** (fully immersive, revealed by an ember ring that spreads out from the pumpkin). Halloween decorations on/off, **Place on a surface**, Night, and the language toggle (English / 中文). |
| **Share** | **Snap a photo** (1600×1600 JPEG), a **360° spin GIF** (48 frames, 400×400) or a **3D model** (GLB, about 100k triangles and 2–2.5 MB: a watertight shell with the carving as real holes and dents, textured from a 1024×512 colour atlas painted from the pumpkin's skin and carve mask; a lit jack-o'-lantern also gets a glow texture as emission). The Share tab previews the model spinning under its own studio lights. Photos and GIFs face the carving; in your room they're shot against a little studio backdrop, in Spooky Hollow against the hollow. Files go to `Pictures/Carve-o-Lantern` and `Download/Carve-o-Lantern`, which the headset's Files app shows. |

**Inputs**

- **Hands, direct (carving):** touch the pumpkin with your index fingertip to carve. Bring a
  fingertip close to the skin and the tool jumps into your hand. Carving is touch-only: the
  fingertip goes through a One-Euro filter, contact is judged against the envelope over the
  lobe crests (so a stroke glides across the grooves instead of breaking up), and the cut is
  drawn as a smooth curve a few frames behind the finger. Samples taken while the finger pulls
  out are dropped, and a new stroke needs the fingertip to pull back 1.2 cm (or move 3 cm
  away) and a 0.35 s pause, so a lift or a bounce never nicks the skin.
- **Hands, eye-hand (indirect):** look at a button and pinch. The pinch comes from the runtime's
  hand-interaction pinch value, as in the PICO Interaction Pack, with a fingertip-distance
  check as backup. Without eye tracking, the hand's aim ray is used instead. A pinch on the
  pumpkin or the turntable rim grabs the turntable: drag to spin it.
- **Controllers:** carve by touching with the controller's tip; point and pull the trigger to
  press buttons or spin the turntable.
- **Placement:** pinch the glowing **Place on a surface** button floating above and behind
  the pumpkin (or *World → Place on a real surface*). The station then follows your aim across
  detected surfaces within 2.5 m of you. Farther spots, and surfaces less than 30 cm below
  your eyes, show a red ring and are refused. Tables take it directly. On the floor a
  tree-stump pedestal raises it to carving height. Pinch to drop it, which creates a spatial
  anchor. At startup the app picks the closest suitable table in front of you automatically.
- **PICO Emulator:** set the emulator's Interaction Mode to eye-hand. The mouse is your eyes
  and a click is a pinch, so click the panel. The simulated hand has no real fingers, so it
  carves along its ray instead (click and drag on the pumpkin). Controller mode works too.
- **Night relight (passthrough):** a premultiplied night overlay dims the camera feed. The real
  surfaces under and around the pumpkin get candle light, the projected jack-o'-lantern face,
  and soft shadows. Candles, ghosts and bats float around the room.

**Launch.** There's no Unity splash screen: the app switches passthrough on in its first frame
and shows a small title card over your room while it looks for a table.

**Permissions.** Unity's automatic prompt at launch is off (`unityplayer.SkipPermissionsDialog`),
and eye tracking, plane detection and anchors don't start until the user has answered. If hand
tracking, eye tracking or spatial data hasn't been granted yet, a card over passthrough says what
each one is for. **Continue** (a fingertip, a controller, or just looking at it for a moment,
since hands may not be allowed yet) brings up the headset's own prompts. Declined features fall
back: no planes means the station starts on the floor, no eye tracking means the hand ray.

**Languages.** English and Simplified Chinese (简体中文). The app follows the headset's system
language (any Chinese locale picks Simplified Chinese), and *World → 中文 / English* switches
and remembers the choice. The launcher label is 南瓜灯工坊 on Chinese systems. Force a
language for testing with `-e lang zh` (or `-lang zh` in the Editor).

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
- `FontBuilder.BuildCjkBatch`: re-bakes the Simplified Chinese glyph subset (see below)

**Chinese text.** UI strings live in `Runtime/UI/Loc.cs`, keyed by their English text. The
Chinese glyphs come from a static TextMeshPro subset (`Fonts/NotoSansSC SDF.asset`, Noto Sans
CJK SC, OFL) that is a fallback of both UI fonts and holds only the characters the strings use.
After adding or changing Chinese strings, put `NotoSansCJK-Regular.ttc` in `FontSources/`
(git-ignored; copy it from any Android device's `/system/fonts` or the Noto CJK release) and
rebuild. Release builds re-bake the subset automatically when the source is present, and fail
with the missing characters listed when it isn't.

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

Scenarios: `tour` (everything), `ui`, `carve`, `stencils`, `lit` (stencil, auto-carve and
light-up only), `hollow`, `planes` (draws the detected plane outlines over passthrough to
validate the spatial frame), `probe` (logs every input channel twice a second for 15 minutes
while you use the app normally; `adb logcat | grep Probe`), `zfight` and `lathes` (Editor
close-ups of the turntable on its support and of the lathe-built props, for rendering
regressions), `checks` (Editor regressions for the Carve-tab-only tools, the Place handle,
out-of-reach drops and the Chinese UI; add `-permissionCard` to photograph the permission
card), `touch` (a simulated fingertip carves across the lobes, lifts off while sliding and
bounces: expect one unbroken cut, no tail and no extra stroke), `share` (photo, GIF and GLB
exports into `Exports/`), `exportperf` (headset: each export a few times by day, lit at night
and in the Hollow, logging in-app frame times and missed frames as `[Perf] END export …`), `castle` (the haunted house and the owl from several angles, and the
window apparition), `perf` (headset: GPU time in Spooky Hollow from fixed views while
switching suspects off one at a time), and `film` (Editor only, see below).

### Recording the walkthrough

The `film` scenario plays a scripted tour with smooth camera moves. The game clock is locked to
30 fps, so every frame is written to disk however long it takes to render. It also saves
2560×1440 stills at the marquee moments, marks where each segment starts (with its caption) in
`marks.tsv`, and keeps the Share tab's real photo, GIF and GLB. `-permissionCard` adds the launch
permission card as a still. `Docs/make-media.sh` then builds everything in `Docs/media`: the
walkthrough (title card, permission card, captioned film with NEW badges, end card), the teaser
and Share GIFs, the stills, and the exported files (needs ffmpeg and ImageMagick 7):

```sh
$U -batchmode -projectPath . -buildTarget Android \
   -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run \
   -autopilot film -autopilotCapture /tmp/carve-film -autopilotQuit -permissionCard -logFile film.log
Docs/make-media.sh /tmp/carve-film
```

## Performance

Targets the headset's refresh rate (90 Hz; the system drops it to 72 Hz on low battery).

- **Baked noise.** The Hollow's ground, the night sky's clouds and the pumpkin skin used to
  evaluate procedural noise per pixel (the ground alone cost 15–20 ms of GPU time). They're now
  baked into textures on the GPU when built (`ProceduralBake`, `Shaders/Bake.shader`).
- **Foveated rendering** while in Spooky Hollow (eye-tracked where available).
- On a PICO 4 Ultra, Spooky Hollow went from 25–43 ms of GPU time per frame (21–34 FPS) when
  looking at the pumpkin or the stump to about 9.7 ms (90 FPS); the room scene is about 7.8 ms.
- **Exports stay off the main thread.** The main thread only queues GPU work: pixels come back
  through `AsyncGPUReadback` straight into native memory, and JPEG/GIF encoding, the model build
  and file writes run on a worker. Automatic garbage collection is held while an export runs
  (a collection would stop every thread) and catches up incrementally afterwards.
- **Pipeline warm-up.** Vulkan builds a pipeline the first time a shader variant is drawn into a
  new kind of target, which stalls that frame (the first photo, the first night, the first visit
  to the Hollow). `PipelineWarmup` warms a recording of the app's graphics states on job threads
  at launch. To refresh the recording after shader or rendering changes, run the export
  autopilot with tracing on a headset and copy the result into Resources:

  ```sh
  adb shell am start -n com.pumpkincarving.carveolantern/com.unity3d.player.UnityPlayerActivity \
      -e autopilot exportperf -e traceStates 1
  # wait for "[Pipelines] Trace: ... saved=True" in logcat, then:
  adb pull /sdcard/Android/data/com.pumpkincarving.carveolantern/files/PipelineStates.graphicsstate \
      Assets/PumpkinCarving/Resources/PipelineStates.bytes
  ```

## Architecture

All of the content is in `Assets/PumpkinCarving` and generated procedurally at runtime: pumpkin
meshes, textures, tools, UI, audio and the Hollow. There are no imported art assets apart from
OFL fonts (two Latin fonts and a Noto Sans CJK SC subset).

- `Runtime/Pumpkin`: analytic pumpkin shape. Carving lives in a 2048×1024 mask (cut / depth /
  stencil guide) rendered with parallax-occlusion through the wall thickness. Islands that are
  cut free are detected from a GPU readback and become physics chunks.
- `Runtime/Platform`: `IXRPlatform` keeps all PICO SDK calls in `PicoPlatform` (hands, eye
  gaze, controllers, VST, plane detection, spatial anchors). `PicoEventGuard` works around an SDK
  6.1.1 crash where a log-level event arrives on a Java thread.
- `Runtime/Environment`: lighting moods, MR receivers on detected planes, night overlay,
  decorations, Spooky Hollow.
- `Runtime/Export`: the Share tab's photographer (an off-screen camera and studio), GIF encoder
  (median-cut palette, ordered dither, LZW), model builder (marching squares over the carve
  mask) and the writer that saves into the shared Pictures / Download folders via MediaStore.
- `Runtime/Interaction`, `UI`, `Audio`, `Testing`.

## Known limitations

- **Partly verified on hardware.** Direct and eye-hand carving have been tried on a PICO
  headset. Everything else was developed in the Unity Editor and the PICO Emulator (PICO OS 6),
  which simulates eye-hand input but not real finger tracking, real eye gaze, VST colour
  effects or real plane/anchor data.
- The night relight uses an overlay layer. The VST colour-adjustment API is tried first and
  isn't supported on the emulator.
- Anchors that jump implausibly are released, and the station stays world-locked.
- Frame rate in the emulator depends on host load. The same kitchen scene has run at anywhere
  from 3 to 60 FPS, even with the app closed, so judge performance on a headset.
