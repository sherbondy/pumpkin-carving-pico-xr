# Carve-o-Lantern

<p align="center">
  <a href="Docs/media/walkthrough.mp4"><img src="Docs/media/teaser.gif" width="720"
    alt="Drawing marker regions, sawing a circle out along the line, gouging inside a region, a tool snapping back into its tray, seven kinds of pumpkin, a photo carved as a design, lighting the candle, saving to the Library, saved pumpkins in the Spooky Hollow patch and glowing hands reaching for the pumpkin"></a>
  <br>
  <sub>▶ <a href="Docs/media/walkthrough.mp4"><b>Watch the full walkthrough</b></a> (3 min, 1080p MP4)</sub>
</p>

A mixed-reality pumpkin-carving studio for **PICO OS 6** (PICO XR mode, Unity 6). Mark out your
design, then carve a photoreal pumpkin with tools that saw, scoop and drill like the real thing,
or transfer a classic stencil or one of your photos and auto-carve it. Light a flickering candle
inside and enjoy your jack-o'-lantern on your real kitchen table or out in the immersive
*Spooky Hollow*. Keep your favourites in the Library, and share them as a photo, a spinning GIF or
a 3D model.

## What's new in 1.2

Easier carving and clearer controls, from a hands-on review. Tools now work at their own depth
instead of demanding exact tip placement (the knife goes right through on contact and pulls out
without a mark; the gouge digs to its preset or follows your push in the new **Free** mode, and
never hides tunnels under the skin), the knife keeps to the region it went into, and a new
**Eraser** fixes marker slips. The panel sits beside the tools on your right, the icons say what
they do, a pointer dot shows what a controller aims at, and a small arrow above **Move** raises
or lowers the platform. Photo designs now find the photo's subject, **letters and words** stamp
as ink or cut (with stencil bridges), and the Library shows the real pumpkins and can delete one,
with undo. Full details, with before-and-after pictures, are in the
[release notes](RELEASE_NOTES.md).

<table>
  <tr>
    <td width="50%"><img src="Docs/media/1.2/03-glitch-before-after.jpg" alt="The same gouged hole from two angles: in 1.1 patches of skin over hidden tunnels, in 1.2 cleanly open"></td>
    <td width="50%"><img src="Docs/media/1.2/10-stamps.jpg" alt="The letter keypad, BOO as an ink guide, BOO cut with bridges, and lit"></td>
  </tr>
  <tr>
    <td><img src="Docs/media/1.2/04-panel.jpg" alt="The panel moved from the left to the right, beside the tool tray"></td>
    <td><img src="Docs/media/1.2/08-photo.jpg" alt="Photo cards keep the photo's proportions and its subject; Glow, Silhouette and Outline carved"></td>
  </tr>
</table>

## Previously, in 1.1

Carving now feels like carving: deliberate, hard to ruin and true to the angle you hold the tool.
There's also much more to make and keep. Full details are in the
[release notes](RELEASE_NOTES.md).

<table>
  <tr>
    <td width="50%"><img src="Docs/media/tools.gif" alt="Drawing marker regions, sawing a circle out along the line, gouging inside a region, and the knife snapping back into its tray"></td>
    <td width="50%"><b>Mark it, then saw it.</b> Draw your design with the new <b>Marker</b>:
      closed shapes become dotted regions. The <b>knife</b> is stabbed in and sawn along the line,
      the <b>gouge</b> and <b>etcher</b> stay inside it, and every tool cuts at the angle you
      hold it, because the wall is now a real 3D volume. Tools wait on a <b>tray</b>: let go of
      one over it and it snaps back into its slot.</td>
  </tr>
  <tr>
    <td><img src="Docs/media/collection.gif" alt="Seven kinds of pumpkin, a photo turned into a carved design, saving to the Library and saved pumpkins in the Spooky Hollow patch"></td>
    <td><b>More to make and keep.</b> <b>Seven kinds</b> of pumpkin. <b>Photo designs</b>: a
      picture from the gallery to trace, or carved as a Glow, Silhouette or Outline design. A
      <b>Library</b> of your pumpkins: open them again, show up to three beside the station, and
      find them glowing in the Spooky Hollow patch.</td>
  </tr>
  <tr>
    <td><img src="Docs/media/hollow-hands.jpg" alt="Two softly glowing hands reaching for the pumpkin in Spooky Hollow"><br><sub><b>Your hands stay in sight.</b> In your room your real hands show in front of the pumpkin, tools and panel; in Spooky Hollow they glow.</sub></td>
    <td><img src="Docs/media/marker-regions.jpg" alt="A marker circle and star drawn on the pumpkin, the star outlined with marching dots"><br><sub><b>Regions.</b> Close a shape and it's outlined with marching dots, ready to saw or scoop.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/photo-designs.jpg" alt="The Stencils tab offering Photo, Glow, Silhouette and Outline designs of a cat in a window"><br><sub><b>Photo designs</b>, each previewed lit.</sub></td>
    <td><img src="Docs/media/photo-carved.jpg" alt="A cat in a window carved as a glowing design"><br><sub>…and the Glow design, auto-carved.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/kinds-ghost.jpg" alt="A white Ghost pumpkin on the turntable beside the Library tab's seven kinds"><br><sub><b>Seven kinds:</b> Classic, Tall, Cinderella, Ghost, Blue, Warty and Mini.</sub></td>
    <td><img src="Docs/media/display-shelf.jpg" alt="Saved pumpkins on display behind the carving station"><br><sub>Saved pumpkins <b>on display</b> beside the station.</sub></td>
  </tr>
  <tr>
    <td><img src="Docs/media/tool-held.jpg" alt="The knife picked up off its tray beside the carved pumpkin"><br><sub><b>The tool tray.</b> Grab a handle to carve, a head to place; let go over the tray to put a tool back.</sub></td>
    <td><img src="Docs/media/spider.jpg" alt="A spider hanging on its thread from the lamppost in Spooky Hollow"><br><sub>The spider hangs from the lamppost (or your ceiling), with its own <i>Spiders</i> switch.</sub></td>
  </tr>
</table>

Also: the headset's own pinch detection (fewer accidental clicks), only the tray turns the
pumpkin (hold-to-turn buttons at its front), either hand can place the station, the runtime's
permission prompt comes first, far less text on the panels, and fixes for the lid, the spooks,
photos, the GIF and the light icon.

### And in 1.0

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
    <td><img src="Docs/media/panel-chinese.jpg" alt="The carving panel in Simplified Chinese"><br><sub><b>简体中文.</b> The whole UI in Simplified Chinese, following the system language or the World tab's toggle.</sub></td>
    <td><img src="Docs/media/hollow-moon.jpg" alt="Full moon behind a bare tree"><br><sub>Look up for the moon, bats and floating candles.</sub></td>
  </tr>
</table>

1.0 also brought a steady 90 FPS in Spooky Hollow on a PICO 4 Ultra (see
[Performance](#performance)), moonlight that stays put, and direct-touch-only carving.

## Gallery

<table>
  <tr>
    <td width="50%"><img src="Docs/media/hero-lantern.jpg" alt="Lit jack-o'-lantern at night"><br><sub><b>Light it up.</b> A lid is cut, a candle drops in and the room turns to night.</sub></td>
    <td width="50%"><img src="Docs/media/carve-knife.jpg" alt="A circle sawn out of the pumpkin along a marker line"><br><sub><b>Carve by hand.</b> Saw round a marker line and the piece pops out as a real chunk.</sub></td>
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
    <td><img src="Docs/media/hollow-patch.jpg" alt="Saved pumpkins lit as lanterns in the Spooky Hollow patch"><br><sub>Your saved pumpkins take the patch's lantern spots.</sub></td>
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

- Package: `com.pumpkincarving.carveolantern` · version 1.2.0 (code 3)
- Unity 6000.2.6f2 · URP 17.2 · PICO Unity SDK 6.1.1 (`com.bytedance.pico.xr`) · XR Hands 1.9 · Input System
- Android, IL2CPP ARM64, Vulkan, multiview, min SDK 29

## Experience

| Panel tab | What it does |
| --- | --- |
| **Carve** | Eight tools: Marker, Eraser, Knife, Gouge, Etcher, Drill, Stamps and Regrow. Sizes S/M/L (the tool's working end grows with the size; never its depth), Gouge depth (Shallow, Medium, Deep or **Free**), and for Stamps a shape (star, moon, bat, heart, ghost, spider) or **letters** typed on a keypad, applied as **Stamp ink** or **Cut**. Clear ink. **Fingertip** switches between floating tools and tools on your fingertip; **Tidy up** puts the floating tools back on their tray. |
| **Stencils** | Eight classic patterns. Picking one pounces a dotted guide onto the side of the pumpkin facing you; two buttons turn it anticlockwise or clockwise in 45° steps. **Auto-Carve** carves it. **Photo** (and, where the headset has a camera app, the camera button) puts a picture on the pumpkin: the photo itself to trace with the marker, or three designs made from its subject to carve (see below). |
| **Light** | **Light it up!** carves a zig-zag lid, drops in a candle and turns the room to night. Five flame colours. Night, Music and Sounds switches. |
| **World** | **Your Room** (passthrough) or **Spooky Hollow** (immersive). Spooks, Spiders (starts on, remembered) and Night switches, **Place on a real surface**, and the language button (English / 中文). |
| **Share** | **Snap a photo** (1600×1600 JPEG) of the side you're looking at, a **360° spin GIF** (72 frames at 25 fps, 400×400; the preview plays every frame) or a **3D model** (GLB). Files go to `Pictures/Carve-o-Lantern` and `Download/Carve-o-Lantern`. |
| **Library** | **New** pumpkin of seven kinds (Classic, Tall, Cinderella, white Ghost, Blue, Warty, Mini), each button showing the real pumpkin at a shared scale; **Save**; and your saved pumpkins: tap one to carve it again (carving, marker ink, lid and candle come back as they were), the eye shows it on display beside the station, and the bin deletes it (from the list, the displays and Spooky Hollow) with **Undo delete** to bring it back; ← / → page through more than four. |

The panel stands on your right, just behind and above the tool tray, so one glance takes in
the panel and the tools.

**Carving**

All carving happens in a 3D volume of the pumpkin's wall (768 × 384 × 20 signed-distance voxels
in shell space), so every tool cuts at the angle you hold it: a drill pushed in at 45° leaves an
angled tunnel, a slanted knife a slanted slit, and the walls of every cut render as they are.
Pieces that a cut frees (in 3D, so slanted cuts count) pop out as chunks.

Tools don't need the tip held at an exact depth. Once a tool touches the pumpkin it works at its
own depth while your hand moves in or out, and it's drawn where it works, not where your hand
wandered. Letting go stops the cut, holds the tool's angle and draws it straight out before it
rejoins your hand, so pulling away never adds a mark.

- **Marker, Etcher, Eraser** (pencils): draw on the skin through small lifts and pushes. A
  larger lift pauses the line with the tool waiting where it was; come back and the same line
  carries on; lift farther (or wander off sideways) and it lets go. Any shape you close off with
  the marker becomes a region with a marching dotted outline. The etcher only takes the skin.
  The **Eraser** takes marker ink off (only ink: no carving, no stencil dots), for repairing a
  region's outline.
- **Knife:** sinks right through the wall on contact, faster than your hand, and stays through
  while you saw along. It keeps to the marked region it went into: near that region's line the cut
  is drawn onto it (with a little hand-made wobble), and if your hand strays into a neighbouring
  region the cut slides along the line instead of crossing it. Small grip wobbles are absorbed.
- **Gouge:** Shallow, Medium and Deep dig to their depth by themselves; **Free** follows how
  hard you push, never deeper than Deep. The whole scoop stays above that depth (an inner wall
  is always left to glow), and the channel is cut open back to the skin along the tool, so
  nothing is hollowed out unseen under a roof of skin. A stroke that starts inside a marked
  region stays inside it (one that starts outside stays outside).
- **Drill / Stamps:** bore or press in along the tool's own axis and twist; the cutter's outline
  turns with your hand (hold the heart upside down for an upside-down heart). **Stamp ink**
  leaves the shape's outline (or a word's) as marker ink to carve by hand; **Cut** cuts it.
  Letters are stencil letters: every enclosed centre (A, B, D, O, P, R, 0, 4, 6, 8, 9...) keeps
  bridges of skin to the pumpkin, in the cut and in the ink guide alike, so centres never drop out.
- **Regrow** puts flesh back. **Undo** steps back through carving and ink.

**Floating tools** (the default). The tools rest on a tray beside the turntable, on your right,
and ride with it exactly when it moves. Pinch a tool anywhere (a generous reach), by the blade or
the handle, and it's ready to carve, held just as you took it (it never jumps or turns in your
hand). Let go and it stays floating where you left it; let go with its tip at the
pumpkin and it parks there, pointing in, and the marked region it's parked in glows (picked up
again, it keeps to that region). A tool button on the Carve tab brings that tool to float in
front of you; a pinch on a tool from afar brings it to your hand. Let go of a tool over the tray
(or just beside it) and it snaps back into its slot; **Tidy up** sends them all back. With
**Fingertip** on, the selected tool rides on your index fingertip instead (Carve tab only).

**Photo designs.** A picture from the headset's gallery (system Photo Picker, no storage
permission needed) or its camera app goes on the pumpkin straight away; its designs follow a
moment later (made on a worker thread). They start from the photo's **subject**: the colours
that run along the picture's border are learnt as background (a colour on just one short
stretch of it is taken for the subject touching the frame), every pixel is scored against them
with a gentle centre prior, and the split is refined with colour models of both sides and
neighbourhood smoothing (a light GrabCut). Then **Photo** (the picture printed on the skin, to
trace), **Glow** (the subject in four tones: light parts shaved thinnest so they glow brightest,
even its darkest parts shaved a little so the shape reads; the background left as skin),
**Silhouette** (the subject, smoothed, cut right through) and **Outline** (the subject's contour
as one continuous line, plus its strongest inner edges found with Canny). Each card previews the
design lit, at the photo's own proportions; **Auto-Carve** carves it top to bottom.

**Library.** Saved under the app's files (`library/<id>`: thumbnail, gzipped carve volume,
marker ink, carve summary). The pumpkin on the turntable is saved when you start another, open a
saved one or leave the app. Displayed pumpkins stand on your left and behind the station,
carving towards you and lit if they were; in Spooky Hollow your pumpkins take the patch's
lantern spots nearest the clearing. A deleted pumpkin can be brought back until you delete
another or restart the app.

**Inputs**

- **Hands:** pinch is the headset's own classification (the runtime's aim state, as PICO OS's UI
  uses it): a pinch only starts while the runtime shows the hand's ray, and it releases the moment
  the fingers part, so buttons click on release like the system UI and curled or turned hands
  don't click. Look (or point) at a button and pinch. Pinching near a floating tool picks it up
  instead.
- **Seeing your hands:** passthrough is the backdrop everything virtual is drawn over, so the app
  draws each tracked hand with the PICO SDK's own hand model (posed from the hand joints and
  scaled to your hand, plus a stretch of forearm) as a soft see-through cut-out: wherever your
  hand is nearer than the pumpkin, a tool or the panel, you see your real hand, feathered over
  the last few millimetres and shifted by the system's passthrough offset so it lines up with
  the camera image. In Spooky Hollow (no passthrough) the hand glows softly (without the
  forearm). Hands are never drawn into exports.
- **Turning the pumpkin:** only the tray turns it. Hold one of the two arrow buttons at the front
  of the tray (always on your side; they start slow and speed up): each shows the near half of
  the turntable with its arrow pointing the way the front of the pumpkin moves. Or pinch the
  tray's rim and drag. A pinch on the pumpkin itself does nothing.
- **Controllers:** grip picks up a floating tool; point and pull the trigger for buttons. On the
  menus a small dot (with a faint ray back to the controller) marks where you're pointing, and
  the button under it lights up before you click. (No dot for eye gaze; nothing over the
  pumpkin.) Switching between hands and controllers shows a one-line reminder of how to click.
- **Placement:** pinch **Move** above the pumpkin (or *World → Place on a real surface*), then
  pinch a table or the floor. Whichever hand pinched last aims, so either hand works.
- **Height:** drag the small up/down arrow just above **Move** to raise or lower the platform
  without moving it sideways (on a table it stands on a wooden riser, up to 45 cm; on the floor
  the stump grows or shrinks).
- **PICO Emulator:** eye-hand mode, the mouse is your eyes and a click is a pinch. Click a tool on
  the rack to carve with it along the cursor (drag on the pumpkin); there's no sawing needed.

**Launch and permissions.** The PICO runtime asks for hand tracking, eye tracking and spatial
data itself as soon as the XR session starts (before any app code runs), so the app doesn't put an
explanation card in front of it: it waits for the headset's prompt (and asks itself only if the
runtime didn't), then starts the features. Declined features fall back.

**Languages.** English and Simplified Chinese (简体中文), following the system language or the
World tab's button; force one with `-e lang zh`.

Editor shortcuts: `1–8` tools, `Z` undo, `T` cycle stencil, `C` auto-carve, `L` candle,
`N` night, `I` immersive, `P` placement. Mouse acts as gaze + pinch.

## Build

All builds are scripted (batch mode works without opening the Editor UI):

```sh
U=/Applications/Unity/Hub/Editor/6000.2.6f2/Unity.app/Contents/MacOS/Unity
$U -batchmode -projectPath . -buildTarget Android \
   -executeMethod PumpkinCarving.EditorTools.BuildScript.BuildRelease -logFile build.log
# → Builds/CarveOLantern-1.2.0.apk      (BuildDevelopment → Builds/CarveOLantern-1.2.0-dev.apk)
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

Install on a headset: `adb install -r -g Builds/CarveOLantern-1.2.0.apk`.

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

Scenarios: `review` (the 1.2 fixes one after another, with a still each: pencils through lifts
and pushes, the gouge pushed far past Deep, the knife kept to its region and pulled out cleanly,
the eraser, the panel beside the tools, the new icons, the pointer dot, the height arrow, the
Spiders switch, BOO stamped as ink and cut, kind thumbnails and deleting with undo), `glitch`
(a photo, a marker outline, the gouge pushed deep, a sawn circle, then an orbit of close-ups
without further cutting: nothing inside an opening should appear or vanish between angles; add
`-autopilotPhoto <file>` in the Editor to use a real picture), `tools` (marker regions, sawing knife at a slant, region-bound gouge, angled drill,
upside-down stamp, floating tools: grabbing, parking, region glow, letting go over the tray),
`hands` (hand visuals in the room and in the Hollow; without tracked hands, such as on the
emulator in controller mode or in the Editor, a posed pair reaches for the pumpkin; on a device,
check with `adb exec-out screencap` during its waits), `library` (every pumpkin
kind, saving, displays, loading back, the Hollow's patch), `photo` (the photo strip and each photo
design carved), `tour` (everything), `ui`, `carve`, `stencils`, `lit` (stencil, auto-carve and
light-up only), `hollow`, `planes` (draws the detected plane outlines over passthrough to
validate the spatial frame), `probe` (logs every input channel twice a second for 15 minutes
while you use the app normally; `adb logcat | grep Probe`), `zfight` and `lathes` (Editor
close-ups of the turntable on its support and of the lathe-built props, for rendering
regressions), `checks` (Editor regressions for the Carve-tab-only tools, the Place handle,
out-of-reach drops and the Chinese UI), `touch` (a simulated fingertip carves across the lobes, lifts off while sliding and
bounces: expect one unbroken cut, no tail and no extra stroke), `share` (photo, GIF and GLB
exports into `Exports/`), `exportperf` (headset: each export a few times by day, lit at night
and in the Hollow, logging in-app frame times and missed frames as `[Perf] END export …`), `castle` (the haunted house and the owl from several angles, and the
window apparition), `perf` (headset: GPU time in Spooky Hollow from fixed views while
switching suspects off one at a time), and `film` (Editor only, see below).

### Recording the walkthrough

The `film` scenario plays a scripted tour with smooth camera moves. The game clock is locked to
30 fps, so every frame is written to disk however long it takes to render. It also saves
2560×1440 stills at the marquee moments, marks where each segment starts (with its caption) in
`marks.tsv`, and keeps the Share tab's real photo, GIF and GLB. `Docs/make-media.sh` then builds
everything in `Docs/media`: the walkthrough (title card, captioned film with NEW badges, end
card), the teaser, tools, collection and Share GIFs, the stills, and the exported files (needs
ffmpeg and ImageMagick 7):

```sh
$U -batchmode -projectPath . -buildTarget Android \
   -executeMethod PumpkinCarving.EditorTools.PlayModeRunner.Run \
   -autopilot film -autopilotCapture /tmp/carve-film -autopilotQuit -logFile film.log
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

- `Runtime/Pumpkin`: analytic pumpkin shape and varieties. Carving lives in a 3D signed-distance
  volume of the wall (`CarveVolume`, compute shader `Resources/CarveVolume.compute`; R8 storage
  where the GPU can read-modify-write it, checked at startup, else float with an R8 copy for
  rendering). The shell shader ray-marches it; a per-column summary drives shadows, the light
  projection and exports. Marker ink and stencil guides are a separate 2D marks texture. Pieces
  cut free are found in 3D on a worker thread and become physics chunks.
- `Runtime/Interaction`: the carving controller (per-tool behaviour), marked regions
  (`RegionMap`), the floating tools and their rack, auto-carve.
- `Runtime/Library`, `Runtime/Photo`: saved pumpkins and displays; the photo picker bridge
  (`Plugins/Android/PhotoPickerActivity.java`) and photo designs.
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
- Hand cut-outs follow tracking, so their soft edge can trail a fast-moving hand slightly. The
  PICO Emulator has no real fingers to check them against.
- The night relight uses an overlay layer. The VST colour-adjustment API is tried first and
  isn't supported on the emulator.
- Anchors that jump implausibly are released, and the station stays world-locked.
- Frame rate in the emulator depends on host load. The same kitchen scene has run at anywhere
  from 3 to 60 FPS, even with the app closed, so judge performance on a headset.
