# Release notes

## 1.2.0: Easier carving, clearer controls

*Changes since 1.1.0, in answer to the November 18 hands-on review. Version 1.2.0, version code 3.*

<p align="center">
  <img src="Docs/media/1.2/hero.jpg" width="720" alt="BOO cut as stencil letters, its O centres held by bridges, glowing in a lit pumpkin">
</p>

The review asked to keep the magic and make carving easier. Tools now work at their own depth
instead of demanding exact tip placement, cuts stay where you meant them, carved holes no longer
hide patches that come and go as you move, and the controls sit together on your right with
icons that say what they do. Photo designs now find the photo's subject, letters can be
stamped as ink or cut, and the Library shows the real pumpkins and lets you delete one (with
undo).

### Reliable carving

1. **Tools work at their own depth (review 01).** Once a tool touches the pumpkin, your hand can
   move in or out while the tool keeps working where it should, and it's drawn there.
   - **Marker, Etcher and the new Eraser** draw on the skin through small lifts (up to 6 mm) and
     pushes. Lift higher and the line pauses with the tool waiting on the skin; come back and
     the same line carries on. Lift past 2.5 cm (or wander 3 cm away) and it lets go. Pushing in
     hard no longer makes an etched line vanish.
   - **Knife:** sinks right through the wall on contact (in a quarter of a second, faster than
     your hand) and stays through while you saw. Pulling out stops the cut and draws the blade
     straight back: no extra mark. Small grip wobbles are absorbed.
   - **Gouge:** Shallow, Medium and Deep dig to their depth by themselves. New **Free** follows
     how hard you push, never past Deep. The whole scoop stays above the depth line, an inner
     wall is always left to glow, and size never changes depth.
   - **Pick-up:** pinch a tool anywhere (a bigger reach than before): by the blade or the handle,
     it's ready to carve (no more "placing" mode when you take the blade), held just as you took
     it. Letting go of a working tool holds its angle and backs it straight out before it rejoins
     your hand.

   <img src="Docs/media/1.2/01-tools.jpg" width="720" alt="Two continuous lines drawn while the hand lifted and pushed, a deep gouge channel open to the skin, and a Free gouge line">

2. **The knife keeps to its region; an ink eraser (review 02).** The knife takes the marked
   region it went into and keeps to it: near the line the cut follows it, and if your hand drifts
   into the neighbouring region the cut slides along the line instead of crossing. The new
   **Eraser** tool takes marker ink off (only ink) to repair a region's outline; the rest of the
   drawing and the pumpkin stay as they are.

   <img src="Docs/media/1.2/02-knife-eraser.jpg" width="720" alt="A knife slit along the right edge of circle A, not entering circle B; a stray marker stroke before and after erasing">

3. **No more patches popping in and out of carved holes (review 03).** Reproduced first: the same
   finished hole orbited without further cutting. The patches were real geometry, not a shader
   flicker: the old gouge followed the tip's depth, so pushed past its preset it hollowed a
   tunnel under a thin roof of skin (printed with the photo), and the bits of roof you could see
   through the openings changed with your angle. The gouge now cuts its channel open back to the
   skin along the tool and keeps its whole scoop above the depth line, so there is nothing left
   to pop. Same script, same angle, before and after:

   <img src="Docs/media/1.2/03-glitch-before-after.jpg" width="720" alt="Before: blobs and photo-printed skin over hidden tunnels. After: the whole swept area cleanly open">

### Tools and controls

4. **The panel sits beside the tools (review 04).** It now stands on your right, just behind and
   above the tool tray, so one glance takes in both (displayed pumpkins moved to the left).
   Docked tools ride with the tray exactly, the Regrow wand's star moved to its far end (its tip
   is a small glowing bead), and highlight plates only show on the tray, never while you hold a
   tool.

   <img src="Docs/media/1.2/04-panel.jpg" width="720" alt="Before: panel on the left, tools on the right. After: panel on the right above the tray">

5. **Icons you can tell apart (review 05).** Clear ink is a fresh-surface glint, Tidy up a tray
   with three tools, Undo a hooked arrow, Remove a bin. Stencils get two rotate buttons
   (anticlockwise, clockwise), each a three-quarter circle with a solid arrowhead on its tangent,
   and the turntable's hold-to-turn buttons show only the near half of the oval with a solid
   arrowhead on that front sweep, pointing the way the front of the pumpkin moves. Curved arrows
   now only ever mean turning: paging through the Library uses straight ← and → arrows.

   <img src="Docs/media/1.2/05-icons.jpg" width="720" alt="Before and after: Carve tab, Stencils footer and turn buttons">

6. **You can see what you're pointing at (review 06).** On the menus a controller (or a hand's
   own aim ray) shows a small dot where it points, with a faint ray, and the button under it
   lights up (brighter face and rim) before you click. No dot for eye gaze or over the pumpkin.
   Switching between hands and controllers flashes a one-line reminder of how to click.

   <img src="Docs/media/1.2/06-pointer.jpg" width="720" alt="The pointer dot on the Stencils tab, which is lit up">

7. **Raise or lower the platform (review 07).** A small up/down arrow above **Move** (smaller than
   it) raises or lowers the platform without moving it sideways: on a table it stands on a turned
   wooden riser (up to 45 cm); on the floor the stump grows or shrinks.

   <img src="Docs/media/1.2/07-height.jpg" width="720" alt="The platform before and after dragging the arrow up 15 cm">

### Photo modes and creations

8. **Glow, Silhouette and Outline keep the subject (review 08).** The designs now start by finding
   the photo's subject: the colours running along the picture's border are background (a colour
   on only a short stretch of it is taken to be the subject touching the frame), each pixel is
   scored against them with a gentle centre prior, and the split is refined with colour models of
   both sides and neighbourhood smoothing. **Silhouette** cuts that subject cleanly; **Glow** shades
   it in four tones (even its darkest parts are shaved a little so the whole shape reads) and
   leaves the background as skin; **Outline** is the subject's contour as one continuous line plus
   its strongest inner edges. The photo cards keep the photo's proportions (no more stretching),
   the photo goes on at once while the designs follow (no frame stall reading it back).

   <img src="Docs/media/1.2/08-photo.jpg" width="720" alt="A penguin photo's four cards and its Glow, Silhouette and Outline carved">
   <img src="Docs/media/1.2/08-photo-set.jpg" width="720" alt="Eight reference photos with the subject found and the three designs">

9. **Spiders switch (review 09).** Plain text, no spider picture on the control; it starts on and
   is remembered.

   <img src="Docs/media/1.2/09-spiders.jpg" width="720" alt="Before: a spider icon on the switch. After: the word Spiders and its switch">

10. **Letters and words, as ink or cut (review 10).** Stamps gain **ABC**: type a word (up to
    8 letters and digits) on a keypad and press the stamp on. **Stamp ink** leaves the outline as
    marker ink (every piece becomes a region, to saw or scoop by hand); **Cut** cuts it straight
    through. Letters are stencil letters: every enclosed centre keeps bridges of skin, in the cut
    and in the ink guide, so the middles of B, O, A, D, P, R, 8... never drop out. Shapes can be
    stamped as ink too.

    <img src="Docs/media/1.2/10-stamps.jpg" width="720" alt="The keypad, BOO as an ink guide, BOO cut, and BOO lit">

11. **Real pumpkin previews; delete with undo (review 11).** The New buttons show each kind
    rendered from its real model, all at one scale on one baseline (Tall stands taller than
    Classic, Mini is small, Warty shows its bumps). Each saved pumpkin has a bin: it leaves the
    list, the displays and Spooky Hollow's patch at once, and **Undo delete** brings it back
    (until you delete another or restart). More than four saved pumpkins page with straight
    ← / → arrows and a page count (the old page button reused the curved turn arrow).

    <img src="Docs/media/1.2/11-library.jpg" width="720" alt="Before: recoloured icons. After: real pumpkins, bins on saved cards and Undo delete">

### Smaller checks from the review

- Witch's Moon and Grinning Skull: all eight stencils auto-carved and compared with their
  previews; the moon's shaved disc and the skull match (no change needed).
- Night: in your room it dims the passthrough and relights the scene (intended); in Spooky
  Hollow it switches between night and a brighter twilight.
- Tools: picked up however you grab them (no forced grip), by the blade or the handle.

### How it was tested

- **Unity Editor**: the new `review` scenario (every fix above, with a still for each; the
  pictures here come from it), `glitch` (before and after, same script), `photo` with real
  photos, `stencils`, and an `icons` close-up pass.
- **PICO Emulator** (PICO OS 6, development build): the whole `review` scenario passed on Vulkan
  (R8 compute carving), at 55–60 FPS with 7 ms GPU frames (emulator FPS depends on the host).
- **PICO headset** PB3120MGL8170061B (PICO OS 6.4, release build, installed over 1.1.0 with the
  saved pumpkins kept): the `review` scenario passed with all checks (one unbroken line per
  pencil stroke through lifts and pushes, regions found, BOO stamped, the platform raised 15 cm,
  a pumpkin deleted and restored) and no app exceptions, at 85–90 of 90 FPS with GPU frames of
  about 9.6 ms (at most 10.4 ms). The only error logged comes from inside the PICO SDK's plane
  query at startup (`PXR_MixedReality.QueryPlaneAnchorAsync`) and doesn't affect placement.

  <img src="Docs/media/1.2/headset.jpg" width="720" alt="In-app captures from the headset: the panel beside the tray, the raised platform, the Library, the Free gouge button, the stamp row and the keypad (passthrough isn't captured, so the room is black)">

Known limits: photo subjects that fill the whole frame or share the background's colours (a
zebra on grass, an owl's face) come out partial; tested with the review recording's turtle
crop (the original stock file wasn't available) and macOS's sample animal photos.

### Install

- **`CarveOLantern-1.2.0.apk`**: the release build, signed with the same release key as 1.1.0,
  so it installs straight over it (your saved pumpkins stay).
- **`CarveOLantern-1.2.0-dev.apk`**: a development build (debug key, Unity development logging).

```bash
adb install -r CarveOLantern-1.2.0.apk
```

PICO OS 6, Android, IL2CPP ARM64, Vulkan. Built with Unity 6000.2.6f2 and the PICO Unity SDK 6.1.1.

### For developers

- New autopilot scenarios: `review` (each of these fixes with a still) and `glitch` (a finished
  hole orbited without cutting). `-autopilotPhoto <file>` feeds a real picture to the Editor's
  photo picker.
- `PhotoConvert` (Runtime/Photo) is free of Unity types, so it can be tried outside the Editor.

## 1.1.0: Mark it, saw it, save it

*Changes since v1.0.0-rc (October 28). Version 1.1.0, version code 2.*

<p align="center">
  <img src="https://github.com/sherbondy/pumpkin-carving-pico-xr/blob/main/Docs/media/tools.gif?raw=true" width="520" alt="Drawing marker regions, sawing a circle out along the line, gouging inside a region, and a tool snapping back into its tray">
</p>

This update makes carving feel like real carving: deliberate, hard to ruin, and true to the
angle you hold the tool. You can now see your own hands while you work. There's also much more
to make and keep: seven kinds of pumpkin, designs made from your photos, and a library of your
pumpkins that you can display and find again in Spooky Hollow.

### Carving

1. **The pumpkin wall is a real 3D volume.** Tools cut at the angle you hold them: a drill
   pushed in at 45° leaves an angled tunnel, a slanted knife leaves a slanted slit, and pieces
   freed by slanted cuts still pop out.
2. **New Marker.** Draw your design on the skin first. Any shape you close off becomes a region
   with a marching dotted outline that updates as you draw. A line that ends close to where it
   started closes itself, so hand-drawn loops don't need to meet exactly.
3. **The knife saws.** Stab it in, then move it in and out (and back and forth) to make
   progress, so it can't race ahead of you. Near a marker line the cut is drawn onto the line,
   with a little hand-made wobble.
4. **The gouge and etcher stay inside the lines.** A stroke that starts inside a marked region
   stays inside it, and they dig in gradually however hard you push.
5. **Stamps turn with your hand** (an upside-down heart works), and tool models match the size
   you pick (S/M/L).

### Tools and hands

6. **Floating tools on a tray.** Tools rest on a tray beside the turntable. Pinch a handle to
   carve, or pinch the head to place a tool. Park one on the pumpkin and the region it's in
   glows; pick it up again and it works in a precise, scaled-down mode. **Let go of a tool over
   the tray and it snaps back into its slot.** Prefer the old way? Turn on **Fingertip** in the
   Carve tab.
7. **You can always see your hands.** In your room, your real hands show in front of the
   pumpkin, tools and panel instead of disappearing behind them. The cut-out uses PICO's own hand
   model, posed from hand tracking and scaled to your hand, with a soft edge. It's shifted the
   way the system shifts passthrough, so it lines up with the camera image of your hands. In
   Spooky Hollow, your hands glow softly.
8. **Pinching uses the headset's own detection.** Fewer accidental clicks, and buttons click
   when your fingers part, like the system UI.
9. **Only the tray turns the pumpkin.** Pinching the pumpkin no longer spins it. Two
   hold-to-turn buttons sit at the front of the tray, always on your side.
10. **Place the station with either hand.** Whichever hand pinched last aims, so you can move
    the station with your left hand too.

### More to make and keep

11. **Seven kinds of pumpkin:** Classic, Tall, Cinderella, white Ghost, Blue, Warty and Mini.
12. **Photo designs.** Pick a picture from the gallery (or take one, where the headset has a
    camera app) and choose: the photo itself to trace with the marker, or a **Glow**,
    **Silhouette** or **Outline** design to auto-carve.
13. **Library.** Save a pumpkin and open it again later. The carving, ink, lid and candle come
    back as you left them. Show up to three on display beside the station, and find them as
    lanterns in the Spooky Hollow pumpkin patch. Your pumpkin is saved when you start another
    or leave the app.
14. **Stencils rotate** in 45° steps before you carve them.

### Fixes and polish

15. Much less text on the panels. Tabs are text-only, and on/off settings are clear switches.
16. The headset's permission prompt comes up first, without an explanation card in front of it
    or a "look at Continue" timer.
17. "Light it up" has a proper flame icon. Cut edges no longer show through a seated lid.
18. Spooks show by day too. The spider hangs from the Spooky Hollow lamppost (or your ceiling)
    and has its own **Spiders** switch on the World tab.
19. *Snap a photo* shows the side of the pumpkin you're looking at. The 360° GIF is smoother
    (72 frames at 25 fps), and its preview plays every frame.
20. Starting a new pumpkin clears the stencil or photo design picked for the old one, so
    Auto-Carve never carves something you can't see.
21. A photo that comes back late from the picker is still used.

### Install

- **`CarveOLantern-1.1.0.apk`**: the release build. It's signed with the same release key as
  v1.0.0-rc, so it installs straight over it.
- **`CarveOLantern-1.1.0-dev.apk`**: a development build (debug key, Unity development
  logging). It can't be installed over the release build without uninstalling first, which
  deletes your saved pumpkins.

```bash
adb install -r CarveOLantern-1.1.0.apk
```

PICO OS 6, Android, IL2CPP ARM64, Vulkan. Built with Unity 6000.2.6f2 and the PICO Unity SDK 6.1.1.

### Please check on the headset

Everything was tested end to end in the Unity Editor, and the carving, tools, library, photo
picker, permission prompt and every scripted scenario also ran on the PICO Emulator (PICO OS 6).
The emulator can't simulate real fingers, so these still need a pass on a headset:

- **Hands:** the PICO hand-model cut-outs are new in this build. Check how closely they follow
  your real hands, especially around the palm and wrist and while moving fast.
- **Pinch:** whether clicks and grabs feel right with the headset's pinch detection.
- **Frame rate:** the volumetric carving does more GPU work per pixel than 1.0.

### For developers

- New autopilot scenarios: `tools` (marker regions, sawing, the region-bound gouge, the angled
  drill, the tray), `library`, `photo` and `hands` (posed hands when none are tracked). Run them
  with `adb shell am start -n com.pumpkincarving.carveolantern/com.unity3d.player.UnityPlayerActivity -e autopilot <name> -e capture 1`.
- The README walkthrough, teaser and GIFs come from the Editor `film` scenario and
  `Docs/make-media.sh`.
