# Release notes

## 1.1.0: Mark it, saw it, save it

*Changes since v1.0.0-rc (October 28). APK: `CarveOLantern-1.1.0.apk` (version code 2).*

<p align="center">
  <img src="Docs/media/tools.gif" width="520" alt="Drawing marker regions, sawing a circle out along the line, gouging inside a region, and a tool snapping back into its tray">
</p>

This update is mostly about carving feeling like real carving: deliberate, hard to ruin, and
true to the angle you hold the tool. It also adds a lot more to make and keep: kinds of
pumpkin, photo designs and a library of your pumpkins.

### Carving

1. **The pumpkin wall is now a real 3D volume.** Tools cut at the angle you hold them: a drill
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
7. **You can always see your hands.** In your room, your real hands now show in front of the
   pumpkin, tools and panel instead of disappearing behind them, cut out with PICO's own hand
   model and a soft edge. In Spooky Hollow they glow softly.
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
16. The headset's permission prompt now comes up first, without an explanation card in front of
    it or a "look at Continue" timer.
17. "Light it up" has a proper flame icon. Cut edges no longer show through a seated lid.
18. Spooks show by day too. The spider hangs from the Spooky Hollow lamppost (or your ceiling)
    and has its own **Spiders** switch on the World tab.
19. *Snap a photo* shows the side of the pumpkin you're looking at. The 360° GIF is smoother
    (72 frames at 25 fps), and its preview plays every frame.
20. Starting a new pumpkin clears the stencil or photo design picked for the old one, so
    Auto-Carve never carves something you can't see.
21. A photo that comes back late from the picker is still used.

### Please check on the headset

The new carving, tools, library and photo designs were tested end to end in the Unity Editor
and on the PICO Emulator (PICO OS 6), including the photo picker, the permission prompt and
every scripted scenario. The emulator can't simulate real fingers, so these need a pass on a
headset:

- **Hands:** how closely your real hands line up with their cut-outs, especially the palm and
  wrist edges, while moving fast.
- **Pinch:** whether clicks and grabs feel right with the headset's pinch detection.
- **Frame rate:** the volumetric carving does more GPU work per pixel than 1.0.
