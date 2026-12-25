**English** · [Русский](README.ru.md)

# Instant Actions for Blender

A Logi Options+ plugin plus a Blender add-on that put Blender actions on the Logitech **Actions Ring** — on any
Logitech device that supports it in Logi Options+: modes, views, shading, transform and snapping, mesh editing,
animation and render, plus scenes, collections, cameras, workspaces, recent and favorite files, saved views, dials and
your own Python scripts. Presets for the Actions Ring, the MX Creative Keypad and the MX Creative Dialpad.

Supports **Blender 3.6 LTS and newer** (tested with 3.6.23 and 5.3.1). Requires **Windows** or **macOS**, **Logi Options+**
with Logi Plugin Service 6.4+ and the **.NET 10 SDK** (only to build the Logi plugin).

> **macOS has not been tested.** The plugin and the add-on contain macOS support (Blender.app detection, the active
> application, `~/Library/Application Support/InstantActionsBlender` for the discovery files), but it has only been
> built and tested on Windows. On macOS the default shortcuts are sent with `Ctrl` as in Blender's keymap; some of them
> are taken by macOS (`Ctrl+arrows`, `Ctrl+Space`), and numpad views need a numpad or Blender's *Emulate Numpad*.
> With the add-on installed, actions run through Blender's Python API and do not depend on these keys.

> Status: in development.

**Hybrid mode.** The Logi plugin works on its own: standard actions send Blender's default keyboard shortcuts
(differences between Blender 3.6, 4.0, 4.1+ and 5.0+ included; Blender must be the active window, and like any key
press the shortcut goes to the editor under the mouse cursor). With the Instant Actions add-on the same buttons run
through Blender's Python API (also while Blender is in the background, including actions that have no shortcut) and
gain live state, MX Master 4 haptics, dynamic folders, your scripts and any operator by idname.

## How it works

```
Mouse → Actions Ring (Options+) → Logi Plugin Service
                                     └─ "Instant Actions for Blender" (LogiPlugin/, C#)
                                           │ TCP 127.0.0.1, per-session token
                                           ▼
                                Instant Actions add-on (BlenderAddon/instant_actions/, Python)
                                           └─ runs the action on Blender's main thread
```

1. The **add-on** listens on `127.0.0.1` (port chosen by the OS, every request needs a random token) and writes a
   discovery file `%LOCALAPPDATA%\InstantActionsBlender\instances\<pid>.json`. Requests are read on a background
   thread and executed on Blender's main thread through `bpy.app.timers` (bpy is not thread-safe).
   Blender from the Microsoft Store is an MSIX package: Windows stores its file under
   `%LOCALAPPDATA%\Packages\BlenderFoundation.Blender_…\LocalCache\Local\InstantActionsBlender\instances`, and the
   Logi plugin looks there too.
2. The **Logi plugin** finds running Blenders through these files and sends a press on the ring to the Blender in the
   foreground (or the last one used). Without the add-on it sends the default shortcut of the running Blender version
   (read from `blender.exe`).

Menus, pies and modal tools (Add menu, Shading pie, Move, Extrude, Knife…) are started with their shortcut while
Blender is in front, so they open at the mouse cursor; otherwise they run through the add-on.

### System load
* Blender: one background thread waits for connections; the main-thread pump is a timer that only looks at an empty
  queue when nothing is asked. No handlers on depsgraph or redraw.
* Logi plugin: while Blender is not running it lists the `instances` folders every 3 s and makes no network calls.
  While it runs, a small `status` request ~3× per second while Blender is in front and ~1× per second otherwise.

## Installation

### 1. Blender add-on
**Blender 4.2+ (extension):** build the package with Blender's own tool and install it with
Edit → Preferences → Get Extensions → ⌄ → **Install from Disk…**

```powershell
blender --command extension build --source-dir BlenderAddon\instant_actions --output-dir Build
```

**Blender 3.6 – 4.1 (legacy add-on):** zip the folder itself and install it with Edit → Preferences → Add-ons →
**Install…**, then enable "Instant Actions".

```powershell
Compress-Archive -Path BlenderAddon\instant_actions -DestinationPath Build\instant_actions-legacy.zip
```

The add-on preferences show the connection state, the scripts folder and a "Restart Connection" button.

### 2. Logi plugin
For development (the Debug build is linked to Logi Plugin Service through a `.link` file):

```powershell
cd LogiPlugin\src
dotnet build -c Debug
```

Package for another PC:

```powershell
cd LogiPlugin\src
dotnet build -c Release
logiplugintool pack ..\bin\Release ..\InstantActionsBlender.lplug4
logiplugintool install ..\InstantActionsBlender.lplug4
```

(`logiplugintool`: `dotnet tool install --global LogiPluginTool`.)

### 3. Set up the ring
1. Options+ → your mouse → **Actions Ring**.
2. Pick the **Instant Actions For Blender** preset at the top (it is offered for Blender). The default ring is made for
   modeling: Object/Edit, Shading Pie, Frame Selected, Save and four nested folders with 8 actions each:
   *Select* (vertex/edge/face select, Select All, Invert, Select Linked, Hide, Reveal), *Modeling* (Extrude, Inset,
   Bevel, Loop Cut, Knife, Merge, Dissolve, Fill), *Object* (Move, Rotate, Scale, Duplicate, Join, Apply menu,
   Snap pie, Delete) and *View* (Front, Right, Top, Perspective/Ortho, Camera, Frame All, Local View, X-Ray).
   All of them work without the add-on. Each folder has its own symbol in a neutral grey that reads on the light and
   the dark ring.
3. **All Actions → Installed Plugins → Instant Actions for Blender** → drag actions onto the ring.

Options+ applies a preset only when it creates the profile. If you already have a Blender ring, the new layout appears
after you delete that profile in Options+ (your own changes to it are lost).

### MX Creative Keypad and Dialpad
* **Keypad** — five pages of 9 buttons: *Modeling* (Object/Edit, vertex/edge/face, Extrude, Inset, Bevel, Loop Cut,
  Knife), *Mesh* (Merge, Dissolve, Fill, Separate, Recalculate Normals, selection), *Object* (Move, Rotate, Scale,
  Duplicate, Delete, Join, Set Parent, Apply menu, Snap pie), *View* and *Project* (Recent Files, Favorites,
  Saved Views folders, Add to Favorites, Save, Shading Pie, Render Status, Python Errors, Undo).
* **Dialpad** — Object/Edit, Shading Pie, Frame Selected and Save on the buttons; the dials on pages of two:
  *View* (Orbit, Zoom), *Edit* (Undo/Redo, Select Mode), *Tools* (Transform Tool, Proportional Size) and
  *Look* (Viewport Shading, View Angle).

### Dials
*Blender Dial* actions for dials and rollers: Undo/Redo, Frame, Keyframes, Zoom, Orbit, Orbit Up/Down, Roll, Transform
Tool, Select Mode, Viewport Shading and View Angle (these work with the default shortcuts too), plus Proportional Size,
Viewport Lens and Saved Views, which need the add-on. The current value is shown next to the dial where Blender
reports one.

### Lists on the ring
Options+ offers plugin folders only for devices with buttons (the Keypad), not for the Actions Ring. For the ring the
*Blender List* actions show the same lists as numbered buttons — *Recent File 1–8*, *Favorite 1–8*, *View 1–8* and
*Save View*, *Camera 1–8*, *Workspace 1–8* — with the real names. Put them into a folder of the ring to get a list.

## Standard actions
The plugin follows the Options+ language: English, German, Spanish, French, Portuguese, Russian, Korean, Simplified
Chinese and Japanese. Blender terms follow Blender's own translations.

About 230 actions in 11 groups, for example: **File** (Save, Save As, Save Incremental, Open, Open Recent, New, Import/Export FBX,
glTF and OBJ, Append), **Edit** (Undo, Redo, Undo History, Repeat Last, Adjust Last Operation, Search, Quick Favorites,
Rename), **Modes** (Object/Edit, Mode Pie, Object/Edit/Sculpt/Weight Paint/Texture Paint, vertex/edge/face select),
**Objects** (select all/none/invert, Select Box tool, Duplicate, Duplicate Linked, Delete, hide/reveal, Join, parenting,
Move to Collection, Apply and Add menus, Shade Smooth/Flat, Origin to Geometry, add Cube/Camera/Light),
**Transform & Snapping** (Move, Rotate, Scale, clear transforms, Move/Rotate/Scale/Transform tools, Toolbar popup,
snapping, Proportional Editing, pivot and orientation pies), **View** (Front/Back/Right/Left/Top/Bottom, Perspective/Ortho,
camera, Frame Selected/All, Local View, View Pie, Walk/Fly, Maximize/Fullscreen Area, Toolbar, Sidebar, Gizmos, Overlays,
X-Ray), **Shading** (pie, Wireframe toggle, Wireframe/Solid/Material/Rendered), **Mesh Editing** (Extrude, Inset, Bevel,
Loop Cut, Knife, Fill, Merge, Separate, Split, Rip, Dissolve, Recalculate Normals, Select Linked, Subdivide),
**Animation** (Play/Pause, Play Reverse, start/end, frame and keyframe steps, Insert Keyframe, Keyframe Menu,
Delete Keyframe, Auto Keying), **Render** (Render Image/Animation, View Render, Cancel, Viewport Render, EEVEE/Cycles/Workbench)
and **Windows** (workspaces, Preferences, 3D Viewport/Node Editor/Outliner/Properties/Python Console/Text Editor/Dope Sheet,
System Console, Screenshot, Reload Scripts).

The default shortcuts come from the default keymaps of Blender 3.6 – 5.3; the plugin picks them by the version of the
running Blender (for example Insert Keyframe is `I` with a menu before 4.1, `I` directly and `K` for the menu from 4.1,
and the next/previous keyframe arrows swapped in 5.0). Each action has its own icon ([Tabler Icons](https://tabler.io/icons), MIT);
Options+ colours the icons for its light or dark theme, the plugin only adds state colours.

Also: selection (Select Grouped/Linked/More/Less, parent/child), Make Links, Link to Collection, Mirror, Subdivision
levels 1–3, Transfer Mode, Affect Only Origins, 3D cursor snapping, proportional falloff pie, mesh menus (Edge, Face,
Vertex, Split, Normals, Extrude, Select Similar, UV Unwrap), Vertex Slide, Edge Crease, Shrink/Fatten, To Sphere, Shear,
Bend, Triangulate, Tris to Quads, Offset Edge Loops, Vertex Bevel, Merge by Distance, seams and sharp edges, Flip Normals,
Bridge Edge Loops, numpad orbit/roll/pan and zoom, zoom/clipping/render regions, Quad View, Keying Set menu, preview
range, start/end frame, markers, Play Rendered Animation, more editors, Batch Rename, Revert and Quit.

Actions that have no default shortcut in any Blender version are listed in separate "(Blender add-on)" groups.
Pressing an action that cannot run (no add-on and no shortcut, or not available in the current mode) shows a Windows
notification. Where the same key does something else in another mode (`Ctrl+B` is Bevel in Edit Mode), the add-on
runs the action first.

With the add-on:
* **Live state on the buttons** — mode, selection mode, active tool, snapping, proportional editing, perspective/ortho,
  camera and local view, toolbar/sidebar/gizmos/overlays/X-Ray, shading type, render engine, Auto Keying (red) and
  playback (Play turns into Pause).
* **Haptics (MX Master 4)** — render finished, render cancelled, bake finished, file saved, an action from the ring could
  not run. Waveforms can be changed in Logi Options+. (Blender's Python API has no access to the Info log, so "error in
  the Info log" is not available as an event.)
* **Folders** — **Scenes** (switch), **Collections** (show/hide in the viewport), **Cameras** (make active and look
  through), **Workspaces** (switch), **Recent Files** (Blender's own list), **Favorites** (files added with
  *Add to Favorites*; the list is kept in `%LOCALAPPDATA%\InstantActionsBlender\favorites.json`) and **Saved Views**
  (viewport positions stored in the .blend file, with a *Save View* button). The active item is highlighted. With
  unsaved changes Blender asks before it opens another file.
* **Python Errors** — counts Python errors (tracebacks) in Blender and shows the number as a badge; a press opens the
  system console (Windows) and the Info log and resets the counter.
* **Render Status** — shows whether a render is running, finished or failed; a press renders the image, or shows the
  render while one is running. Without the add-on it sends F12.
* **Undo** — actions run through the add-on make an undo step, so `Ctrl+Z` undoes them and Blender asks to save on quit.
* **State colours** — green for "on" and finished, orange for running, red for errors and Auto Keying, with a dot under
  the symbol so that the state does not depend on the colour alone. The colours have a contrast of at least 3:1 on the
  light and the dark ring.
* **Script** — every `.py` file of the scripts folder (add-on preferences; default
  `<Blender user scripts>\instant_actions_scripts`, files starting with `_` are skipped) and every text block whose name
  ends with `.py` becomes an action.
* **Blender Operator** — any operator by idname with optional properties, for example `mesh.primitive_cube_add` with
  `size=2, location=(0, 0, 1)` (Blender: right-click a button → Copy Python Command). Properties accept literal values
  only; nothing is evaluated as code.

## Debugging
* Logi plugin log: `%LOCALAPPDATA%\Logi\LogiPluginService\Logs\plugin_logs\InstantActionsBlender.log`.
* Blender prints `Instant Actions: …` lines to the system console (Window → Toggle System Console).

## Security
The add-on listens on `127.0.0.1` only; every request must carry the token from the discovery file in the user's
profile. Scripts run only from your scripts folder and from text blocks of the open file.

## Repository layout
```
LogiPlugin/                     Logi Options+ plugin (Logi Actions SDK, C#, .NET 10), MIT
BlenderAddon/instant_actions/   Blender add-on / extension (Python, Blender 3.6+), GPL-3.0-or-later
```

The add-on is GPL-3.0-or-later because Blender add-ons use Blender's GPL Python API; the Logi plugin is MIT.

## Trademarks
This is an independent project, not affiliated with or endorsed by the Blender Foundation or Logitech.
Blender and the Blender logo are trademarks of the Blender Foundation; the logo is used unmodified in the plugin icon
to show that the plugin works with Blender. This project is not affiliated with or endorsed by the Blender Foundation. Logitech, Logi, MX, Options+ and Actions Ring are
trademarks of Logitech.
