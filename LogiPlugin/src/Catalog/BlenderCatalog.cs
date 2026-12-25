namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    // How a button reflects live Blender state (needs the Blender add-on).
    internal enum StateKind
    {
        None,
        Checked, // highlighted while on (mode, tool, toggle, shading, engine)
        Play,    // turns into Pause while the animation plays
        Record,  // red while on (Auto Keying)
        Errors,  // number of Python errors, as a badge
        RenderStatus, // rendering / done / failed
    }

    // One standard Blender action.
    //  * Id: also the action id of the Blender add-on (BlenderAddon/instant_actions/actions.py), which
    //    runs it through the Python API (works in the background, buttons show live state).
    //  * Keys: Blender's default shortcut, per version ("Up;5.0=Down", "-" = none, see Shortcut).
    //    Taken from the default keymaps of Blender 3.6 - 5.3. Used when the add-on is not installed.
    //  * Interactive: menus, pies and modal tools that follow the mouse. While Blender is in front
    //    they are started with the shortcut (natural position), otherwise through the add-on.
    //    Not set where the same key does something else in another mode (Ctrl+B is Bevel in Edit
    //    Mode, Alt+S is Clear Scale in Object Mode...): there the add-on goes first.
    internal sealed record CatalogAction(
        String Id,
        String Name,
        String Group,
        String Icon,
        String Keys,
        StateKind State = StateKind.None,
        Boolean Interactive = false,
        Boolean AddonOnly = false)
    {
        public String ShortcutFor(BlenderVersion version) => Shortcut.ForVersion(this.Keys, version);

        public Boolean NeedsAddon(BlenderVersion version) => this.AddonOnly || this.ShortcutFor(version) == null;

        // Actions without a default shortcut in any Blender version are listed apart from the others.
        public Boolean AddonOnlyEverywhere => this.AddonOnly || this.Keys.Split(';').All(k => (k.Contains('=') ? k[(k.IndexOf('=') + 1)..] : k) == "-");

        public String DisplayGroup => this.AddonOnlyEverywhere ? $"{this.Group} (Blender add-on)" : this.Group;
    }

    internal static class BlenderCatalog
    {
        private const String File = "File";
        private const String Edit = "Edit";
        private const String Modes = "Modes";
        private const String Objects = "Objects";
        private const String Transform = "Transform & Snapping";
        private const String View = "View";
        private const String Shading = "Shading";
        private const String Mesh = "Mesh Editing";
        private const String Animation = "Animation";
        private const String Render = "Render";
        private const String Windows = "Windows";

        public static IReadOnlyList<CatalogAction> All { get; } = new[]
        {
            // --- File ---
            new CatalogAction("file.save", "Save", File, "device-floppy", "Ctrl+S"),
            new CatalogAction("file.save_as", "Save As", File, "file-export", "Ctrl+Shift+S", Interactive: true),
            new CatalogAction("file.save_incremental", "Save Incremental", File, "file-plus", "-;4.0=Ctrl+Alt+S"),
            new CatalogAction("file.open", "Open", File, "folder-open", "Ctrl+O", Interactive: true),
            new CatalogAction("file.open_recent", "Open Recent", File, "history", "Ctrl+Shift+O", Interactive: true),
            new CatalogAction("file.new", "New File", File, "file", "Ctrl+N", Interactive: true),
            new CatalogAction("file.import_fbx", "Import FBX", File, "file-import", "-"),
            new CatalogAction("file.import_gltf", "Import glTF", File, "file-import", "-"),
            new CatalogAction("file.import_obj", "Import OBJ", File, "file-import", "-"),
            new CatalogAction("file.export_fbx", "Export FBX", File, "file-export", "-"),
            new CatalogAction("file.export_gltf", "Export glTF", File, "file-export", "-"),
            new CatalogAction("file.export_obj", "Export OBJ", File, "file-export", "-"),
            new CatalogAction("file.append", "Append", File, "link-plus", "-"),

            new CatalogAction("file.context_menu", "File Context Menu", File, "menu-2", "F4", Interactive: true),
            new CatalogAction("file.revert", "Revert", File, "restore", "-"),
            new CatalogAction("file.toggle_favorite", "Add to Favorites", File, "star", "-", StateKind.Checked),

            // --- Edit ---
            new CatalogAction("edit.undo", "Undo", Edit, "arrow-back-up", "Ctrl+Z"),
            new CatalogAction("edit.redo", "Redo", Edit, "arrow-forward-up", "Ctrl+Shift+Z"),
            new CatalogAction("edit.undo_history", "Undo History", Edit, "history-toggle", "-"),
            new CatalogAction("edit.repeat_last", "Repeat Last", Edit, "repeat", "Shift+R"),
            new CatalogAction("edit.adjust_last", "Adjust Last Operation", Edit, "adjustments-horizontal", "F9", Interactive: true),
            new CatalogAction("edit.search", "Search", Edit, "search", "F3", Interactive: true),
            new CatalogAction("edit.quick_favorites", "Quick Favorites", Edit, "star", "Q", Interactive: true),
            new CatalogAction("edit.rename", "Rename Active", Edit, "pencil", "F2", Interactive: true),

            // --- Modes ---
            new CatalogAction("mode.toggle_edit", "Object / Edit", Modes, "edit", "Tab", StateKind.Checked),
            new CatalogAction("mode.pie", "Mode Pie", Modes, "chart-pie", "Ctrl+Tab", Interactive: true),
            new CatalogAction("mode.object", "Object Mode", Modes, "cube", "-", StateKind.Checked),
            new CatalogAction("mode.edit", "Edit Mode", Modes, "vector-triangle", "-", StateKind.Checked),
            new CatalogAction("mode.sculpt", "Sculpt Mode", Modes, "brush", "-", StateKind.Checked),
            new CatalogAction("mode.weight_paint", "Weight Paint", Modes, "droplet", "-", StateKind.Checked),
            new CatalogAction("mode.texture_paint", "Texture Paint", Modes, "palette", "-", StateKind.Checked),
            new CatalogAction("mesh.select_vertex", "Vertex Select", Modes, "point", "1", StateKind.Checked),
            new CatalogAction("mesh.select_edge", "Edge Select", Modes, "line", "2", StateKind.Checked),
            new CatalogAction("mesh.select_face", "Face Select", Modes, "square", "3", StateKind.Checked),

            // --- Objects ---
            new CatalogAction("obj.select_all", "Select All", Objects, "select-all", "A"),
            new CatalogAction("obj.select_none", "Select None", Objects, "square-off", "Alt+A"),
            new CatalogAction("obj.select_invert", "Invert Selection", Objects, "arrows-exchange", "Ctrl+I"),
            new CatalogAction("obj.select_tool", "Select Box Tool", Objects, "pointer", "W", StateKind.Checked),
            new CatalogAction("obj.duplicate", "Duplicate", Objects, "copy-plus", "Shift+D", Interactive: true),
            new CatalogAction("obj.duplicate_linked", "Duplicate Linked", Objects, "link", "Alt+D", Interactive: true),
            new CatalogAction("obj.delete", "Delete", Objects, "trash", "Delete"),
            new CatalogAction("obj.hide", "Hide Selected", Objects, "eye-off", "H"),
            new CatalogAction("obj.unhide", "Reveal Hidden", Objects, "eye", "Alt+H"),
            new CatalogAction("obj.hide_unselected", "Hide Unselected", Objects, "eye-check", "Shift+H"),
            new CatalogAction("obj.join", "Join", Objects, "arrows-join", "Ctrl+J"),
            new CatalogAction("obj.parent", "Set Parent", Objects, "hierarchy", "Ctrl+P", Interactive: true),
            new CatalogAction("obj.clear_parent", "Clear Parent", Objects, "hierarchy-off", "Alt+P", Interactive: true),
            new CatalogAction("obj.move_to_collection", "Move to Collection", Objects, "folder-symlink", "M", Interactive: true),
            new CatalogAction("obj.apply_menu", "Apply Menu", Objects, "checks", "Ctrl+A", Interactive: true),
            new CatalogAction("obj.add_menu", "Add Menu", Objects, "square-plus", "Shift+A", Interactive: true),
            new CatalogAction("obj.shade_smooth", "Shade Smooth", Objects, "circle", "-"),
            new CatalogAction("obj.shade_flat", "Shade Flat", Objects, "hexagon", "-"),
            new CatalogAction("obj.origin_geometry", "Origin to Geometry", Objects, "focus-centered", "-"),
            new CatalogAction("add.cube", "Add Cube", Objects, "cube-plus", "-"),
            new CatalogAction("add.camera", "Add Camera", Objects, "camera-plus", "-"),
            new CatalogAction("add.light", "Add Light", Objects, "bulb", "-"),

            new CatalogAction("obj.select_grouped", "Select Grouped", Objects, "users-group", "Shift+G"),
            new CatalogAction("obj.select_linked_menu", "Select Linked", Objects, "link", "Shift+L"),
            new CatalogAction("obj.select_more", "Select More", Objects, "circle-plus", "Ctrl+NumPlus"),
            new CatalogAction("obj.select_less", "Select Less", Objects, "circle-minus", "Ctrl+NumMinus"),
            new CatalogAction("obj.select_parent", "Select Parent", Objects, "arrow-bar-to-up", "["),
            new CatalogAction("obj.select_child", "Select Child", Objects, "arrow-bar-to-down", "]"),
            new CatalogAction("obj.make_links", "Make Links", Objects, "link-plus", "Ctrl+L"),
            new CatalogAction("obj.link_to_collection", "Link to Collection", Objects, "folder-plus", "Shift+M", Interactive: true),
            new CatalogAction("obj.new_collection", "New Collection", Objects, "folder-plus", "Ctrl+G"),
            new CatalogAction("obj.mirror", "Mirror", Objects, "flip-horizontal", "Ctrl+M", Interactive: true),
            new CatalogAction("obj.subdiv_1", "Subdivision Level 1", Objects, "grid-dots", "Ctrl+1"),
            new CatalogAction("obj.subdiv_2", "Subdivision Level 2", Objects, "grid-dots", "Ctrl+2"),
            new CatalogAction("obj.subdiv_3", "Subdivision Level 3", Objects, "grid-dots", "Ctrl+3"),
            new CatalogAction("obj.transfer_mode", "Transfer Mode", Objects, "transfer", "Alt+Q", Interactive: true),

            // --- Transform and snapping ---
            new CatalogAction("tr.move", "Move", Transform, "arrows-move", "G", Interactive: true),
            new CatalogAction("tr.rotate", "Rotate", Transform, "rotate-clockwise", "R", Interactive: true),
            new CatalogAction("tr.scale", "Scale", Transform, "arrows-diagonal", "S", Interactive: true),
            new CatalogAction("tr.clear_location", "Clear Location", Transform, "map-pin-off", "Alt+G"),
            new CatalogAction("tr.clear_rotation", "Clear Rotation", Transform, "rotate-2", "Alt+R"),
            new CatalogAction("tr.clear_scale", "Clear Scale", Transform, "zoom-reset", "Alt+S"),
            new CatalogAction("tool.move", "Move Tool", Transform, "arrows-move", "-", StateKind.Checked),
            new CatalogAction("tool.rotate", "Rotate Tool", Transform, "rotate-clockwise", "-", StateKind.Checked),
            new CatalogAction("tool.scale", "Scale Tool", Transform, "arrows-diagonal", "-", StateKind.Checked),
            new CatalogAction("tool.transform", "Transform Tool", Transform, "transform", "-", StateKind.Checked),
            new CatalogAction("tool.toolbar_popup", "Toolbar Popup", Transform, "tools", "Shift+Space", Interactive: true),
            new CatalogAction("snap.toggle", "Snapping", Transform, "magnet", "Shift+Tab", StateKind.Checked),
            new CatalogAction("snap.panel", "Snapping Panel", Transform, "magnet-off", "Ctrl+Shift+Tab", Interactive: true),
            new CatalogAction("snap.pie", "Snap Pie", Transform, "crosshair", "Shift+S", Interactive: true),
            new CatalogAction("prop.toggle", "Proportional Editing", Transform, "circle-dot", "O", StateKind.Checked),
            new CatalogAction("pivot.pie", "Pivot Point Pie", Transform, "focus-2", ".", Interactive: true),
            new CatalogAction("orient.pie", "Orientation Pie", Transform, "compass", ",", Interactive: true),

            new CatalogAction("tr.affect_origins", "Affect Only Origins", Transform, "focus-2", "Ctrl+.", StateKind.Checked),
            new CatalogAction("cursor.to_selected", "Cursor to Selected", Transform, "current-location", "-"),
            new CatalogAction("cursor.to_origin", "Cursor to World Origin", Transform, "target", "-"),
            new CatalogAction("tr.selection_to_cursor", "Selection to Cursor", Transform, "target-arrow", "-"),
            new CatalogAction("prop.falloff_pie", "Proportional Falloff Pie", Transform, "chart-donut", "Shift+O", Interactive: true),
            new CatalogAction("prop.connected", "Proportional Connected Only", Transform, "circles-relation", "Alt+O", StateKind.Checked),
            new CatalogAction("tool.fallback_pie", "Tool Fallback Pie", Transform, "chart-pie-4", "Alt+W", Interactive: true),

            // --- View ---
            new CatalogAction("view.front", "Front", View, "arrow-big-up", "Num1"),
            new CatalogAction("view.back", "Back", View, "arrow-big-down", "Ctrl+Num1"),
            new CatalogAction("view.right", "Right", View, "arrow-big-left", "Num3"),
            new CatalogAction("view.left", "Left", View, "arrow-big-right", "Ctrl+Num3"),
            new CatalogAction("view.top", "Top", View, "arrow-big-down-lines", "Num7"),
            new CatalogAction("view.bottom", "Bottom", View, "arrow-big-up-lines", "Ctrl+Num7"),
            new CatalogAction("view.persp", "Perspective / Ortho", View, "perspective", "Num5", StateKind.Checked),
            new CatalogAction("view.camera", "Camera View", View, "camera", "Num0", StateKind.Checked),
            new CatalogAction("view.camera_to_view", "Align Camera to View", View, "camera-check", "Ctrl+Alt+Num0"),
            new CatalogAction("view.selected", "Frame Selected", View, "focus-centered", "Num."),
            new CatalogAction("view.all", "Frame All", View, "zoom-scan", "Home"),
            new CatalogAction("view.local", "Local View", View, "focus", "Num/", StateKind.Checked),
            new CatalogAction("view.pie", "View Pie", View, "chart-pie-2", "`", Interactive: true),
            new CatalogAction("view.navigate", "Walk / Fly", View, "walk", "Shift+`", Interactive: true),
            new CatalogAction("view.maximize", "Maximize Area", View, "arrows-maximize", "Ctrl+Space"),
            new CatalogAction("view.fullscreen_area", "Fullscreen Area", View, "maximize", "Ctrl+Alt+Space"),
            new CatalogAction("view.toolbar", "Toolbar", View, "layout-sidebar", "T", StateKind.Checked),
            new CatalogAction("view.sidebar", "Sidebar", View, "layout-sidebar-right", "N", StateKind.Checked),
            new CatalogAction("view.gizmos", "Gizmos", View, "axis-x", "Ctrl+`", StateKind.Checked),
            new CatalogAction("view.overlays", "Overlays", View, "stack-2", "Shift+Alt+Z", StateKind.Checked),
            new CatalogAction("view.xray", "X-Ray", View, "box-model", "Alt+Z", StateKind.Checked),

            new CatalogAction("view.orbit_left", "Orbit Left", View, "arrow-rotary-left", "Num4"),
            new CatalogAction("view.orbit_right", "Orbit Right", View, "arrow-rotary-right", "Num6"),
            new CatalogAction("view.orbit_up", "Orbit Up", View, "arrow-rotary-first-right", "Num8"),
            new CatalogAction("view.orbit_down", "Orbit Down", View, "arrow-rotary-last-right", "Num2"),
            new CatalogAction("view.orbit_180", "Orbit 180°", View, "rotate-360", "Num9"),
            new CatalogAction("view.roll_left", "Roll Left", View, "rotate", "Shift+Num4"),
            new CatalogAction("view.roll_right", "Roll Right", View, "rotate-clockwise-2", "Shift+Num6"),
            new CatalogAction("view.pan_left", "Pan Left", View, "arrow-left", "Ctrl+Num4"),
            new CatalogAction("view.pan_right", "Pan Right", View, "arrow-right", "Ctrl+Num6"),
            new CatalogAction("view.pan_up", "Pan Up", View, "arrow-up", "Ctrl+Num8"),
            new CatalogAction("view.pan_down", "Pan Down", View, "arrow-down", "Ctrl+Num2"),
            new CatalogAction("view.zoom_in", "Zoom In", View, "zoom-in", "Ctrl+="),
            new CatalogAction("view.zoom_out", "Zoom Out", View, "zoom-out", "Ctrl+Minus"),
            new CatalogAction("view.zoom_border", "Zoom Border", View, "zoom-in-area", "Shift+B", Interactive: true),
            new CatalogAction("view.clip_border", "Clipping Region", View, "crop", "Alt+B", Interactive: true),
            new CatalogAction("view.render_border", "Render Region", View, "frame", "Ctrl+B"),
            new CatalogAction("view.clear_render_border", "Clear Render Region", View, "frame-off", "Ctrl+Alt+B"),
            new CatalogAction("view.object_as_camera", "Active Object as Camera", View, "camera-up", "Ctrl+Num0"),
            new CatalogAction("view.local_remove", "Remove from Local View", View, "focus-auto", "Alt+Num/"),
            new CatalogAction("view.quad", "Quad View", View, "layout-grid", "Ctrl+Alt+Q"),

            // --- Shading ---
            new CatalogAction("shade.pie", "Shading Pie", Shading, "chart-pie-3", "Z", Interactive: true),
            new CatalogAction("shade.toggle_wireframe", "Toggle Wireframe", Shading, "box-model-2", "Shift+Z"),
            new CatalogAction("shade.wireframe", "Wireframe", Shading, "box-model-2", "-", StateKind.Checked),
            new CatalogAction("shade.solid", "Solid", Shading, "cube", "-", StateKind.Checked),
            new CatalogAction("shade.material", "Material Preview", Shading, "sphere", "-", StateKind.Checked),
            new CatalogAction("shade.rendered", "Rendered", Shading, "sun", "-", StateKind.Checked),

            // --- Mesh editing ---
            new CatalogAction("mesh.extrude", "Extrude", Mesh, "arrow-bar-up", "E", Interactive: true),
            new CatalogAction("mesh.inset", "Inset Faces", Mesh, "box-padding", "I", Interactive: true),
            new CatalogAction("mesh.bevel", "Bevel", Mesh, "border-radius", "Ctrl+B", Interactive: true),
            new CatalogAction("mesh.loopcut", "Loop Cut", Mesh, "slice", "Ctrl+R", Interactive: true),
            new CatalogAction("mesh.knife", "Knife", Mesh, "blade", "K", Interactive: true),
            new CatalogAction("mesh.fill", "Fill (Make Edge/Face)", Mesh, "square-plus", "F"),
            new CatalogAction("mesh.merge", "Merge", Mesh, "arrows-join-2", "M", Interactive: true),
            new CatalogAction("mesh.separate", "Separate", Mesh, "arrows-split", "P", Interactive: true),
            new CatalogAction("mesh.split", "Split", Mesh, "cut", "Y"),
            new CatalogAction("mesh.rip", "Rip", Mesh, "scissors", "V", Interactive: true),
            new CatalogAction("mesh.dissolve", "Dissolve", Mesh, "eraser", "Ctrl+X"),
            new CatalogAction("mesh.recalc_normals", "Recalculate Normals", Mesh, "arrows-up", "Shift+N"),
            new CatalogAction("mesh.select_linked", "Select Linked", Mesh, "link", "Ctrl+L"),
            new CatalogAction("mesh.subdivide", "Subdivide", Mesh, "grid-3x3", "-"),

            new CatalogAction("mesh.menu_edges", "Edge Menu", Mesh, "line", "Ctrl+E", Interactive: true),
            new CatalogAction("mesh.menu_faces", "Face Menu", Mesh, "square", "Ctrl+F", Interactive: true),
            new CatalogAction("mesh.menu_vertices", "Vertex Menu", Mesh, "point", "Ctrl+V"),
            new CatalogAction("mesh.menu_split", "Split Menu", Mesh, "arrows-split-2", "Alt+M", Interactive: true),
            new CatalogAction("mesh.menu_normals", "Normals Menu", Mesh, "arrows-up", "Alt+N", Interactive: true),
            new CatalogAction("mesh.menu_extrude", "Extrude Menu", Mesh, "arrow-bar-up", "Alt+E", Interactive: true),
            new CatalogAction("mesh.select_similar", "Select Similar", Mesh, "copy-check", "Shift+G"),
            new CatalogAction("mesh.uv_unwrap_menu", "UV Unwrap Menu", Mesh, "map", "U", Interactive: true),
            new CatalogAction("mesh.connect_path", "Connect Vertex Path", Mesh, "line-dashed", "J"),
            new CatalogAction("mesh.vertex_slide", "Vertex Slide", Mesh, "arrows-horizontal", "Shift+V", Interactive: true),
            new CatalogAction("mesh.edge_crease", "Edge Crease", Mesh, "wave-saw-tool", "Shift+E", Interactive: true),
            new CatalogAction("mesh.shrink_fatten", "Shrink / Fatten", Mesh, "arrows-diagonal-minimize", "Alt+S"),
            new CatalogAction("mesh.to_sphere", "To Sphere", Mesh, "sphere", "Shift+Alt+S", Interactive: true),
            new CatalogAction("mesh.shear", "Shear", Mesh, "italic", "Ctrl+Shift+Alt+S", Interactive: true),
            new CatalogAction("mesh.bend", "Bend", Mesh, "vector-spline", "Shift+W", Interactive: true),
            new CatalogAction("mesh.triangulate", "Triangulate Faces", Mesh, "triangle", "Ctrl+T"),
            new CatalogAction("mesh.tris_to_quads", "Tris to Quads", Mesh, "square-rotated", "Alt+J"),
            new CatalogAction("mesh.offset_edge_loops", "Offset Edge Loops", Mesh, "slice", "Ctrl+Shift+R", Interactive: true),
            new CatalogAction("mesh.bevel_vertices", "Vertex Bevel", Mesh, "border-radius", "Ctrl+Shift+B", Interactive: true),
            new CatalogAction("mesh.select_mirror", "Select Mirror", Mesh, "flip-vertical", "Ctrl+Shift+M"),
            new CatalogAction("mesh.merge_distance", "Merge by Distance", Mesh, "arrows-minimize", "-"),
            new CatalogAction("mesh.mark_seam", "Mark Seam", Mesh, "needle-thread", "-"),
            new CatalogAction("mesh.mark_sharp", "Mark Sharp", Mesh, "triangle-inverted", "-"),
            new CatalogAction("mesh.flip_normals", "Flip Normals", Mesh, "arrows-down-up", "-"),
            new CatalogAction("mesh.smooth_vertices", "Smooth Vertices", Mesh, "wave-sine", "-"),
            new CatalogAction("mesh.bridge_loops", "Bridge Edge Loops", Mesh, "building-bridge", "-"),

            // --- Animation ---
            new CatalogAction("anim.play", "Play / Pause", Animation, "player-play", "Space", StateKind.Play),
            new CatalogAction("anim.play_reverse", "Play Reverse", Animation, "player-track-prev", "Ctrl+Shift+Space"),
            new CatalogAction("anim.start", "Jump to Start", Animation, "player-skip-back", "Shift+Left"),
            new CatalogAction("anim.end", "Jump to End", Animation, "player-skip-forward", "Shift+Right"),
            new CatalogAction("anim.prev_frame", "Previous Frame", Animation, "chevron-left", "Left"),
            new CatalogAction("anim.next_frame", "Next Frame", Animation, "chevron-right", "Right"),
            new CatalogAction("anim.prev_key", "Previous Keyframe", Animation, "chevrons-left", "Down;5.0=Up"),
            new CatalogAction("anim.next_key", "Next Keyframe", Animation, "chevrons-right", "Up;5.0=Down"),
            new CatalogAction("anim.insert_key", "Insert Keyframe", Animation, "key", "I"),
            new CatalogAction("anim.insert_key_menu", "Keyframe Menu", Animation, "list", "I;4.1=K", Interactive: true),
            new CatalogAction("anim.delete_key", "Delete Keyframe", Animation, "key-off", "Alt+I", Interactive: true),
            new CatalogAction("anim.auto_key", "Auto Keying", Animation, "record-mail", "-", StateKind.Record),

            new CatalogAction("anim.keying_set", "Keying Set Menu", Animation, "keyframes", "Ctrl+Shift+Alt+I;4.1=Shift+K"),
            new CatalogAction("anim.stop", "Stop Playback", Animation, "player-stop", "-"),
            new CatalogAction("anim.preview_range", "Preview Range", Animation, "brackets-contain", "-", StateKind.Checked),
            new CatalogAction("anim.clear_preview_range", "Clear Preview Range", Animation, "brackets-contain-end", "-"),
            new CatalogAction("anim.set_start", "Set Start Frame", Animation, "arrow-bar-to-left", "-"),
            new CatalogAction("anim.set_end", "Set End Frame", Animation, "arrow-bar-to-right", "-"),
            new CatalogAction("anim.marker_add", "Add Marker", Animation, "bookmark-plus", "-"),
            new CatalogAction("anim.marker_next", "Next Marker", Animation, "bookmark", "-"),
            new CatalogAction("anim.marker_prev", "Previous Marker", Animation, "bookmarks", "-"),

            // --- Render ---
            new CatalogAction("render.image", "Render Image", Render, "photo", "F12"),
            new CatalogAction("render.animation", "Render Animation", Render, "movie", "Ctrl+F12"),
            new CatalogAction("render.view", "View Render", Render, "app-window", "F11"),
            new CatalogAction("render.cancel", "Cancel Render", Render, "player-stop", "Esc"),
            new CatalogAction("render.viewport_image", "Viewport Render Image", Render, "camera-selfie", "-"),
            new CatalogAction("render.viewport_animation", "Viewport Render Animation", Render, "video", "-"),
            new CatalogAction("engine.eevee", "EEVEE", Render, "bolt", "-", StateKind.Checked),
            new CatalogAction("engine.cycles", "Cycles", Render, "sparkles", "-", StateKind.Checked),
            new CatalogAction("engine.workbench", "Workbench", Render, "tools", "-", StateKind.Checked),

            new CatalogAction("render.play", "Play Rendered Animation", Render, "player-play", "Ctrl+F11"),
            new CatalogAction("render.status", "Render Status", Render, "photo", "F12", StateKind.RenderStatus),
            new CatalogAction("info.errors", "Python Errors", Windows, "bug", "-", StateKind.Errors),

            // --- Windows and editors ---
            new CatalogAction("ws.next", "Next Workspace", Windows, "layout-columns", "Ctrl+PageDown"),
            new CatalogAction("ws.prev", "Previous Workspace", Windows, "layout-rows", "Ctrl+PageUp"),
            new CatalogAction("win.preferences", "Preferences", Windows, "settings", "-;4.0=Ctrl+,"),
            new CatalogAction("editor.3d", "3D Viewport", Windows, "box", "Shift+F5"),
            new CatalogAction("editor.node", "Node Editor", Windows, "schema", "Shift+F3"),
            new CatalogAction("editor.outliner", "Outliner", Windows, "list-tree", "Shift+F9"),
            new CatalogAction("editor.properties", "Properties", Windows, "adjustments", "Shift+F7"),
            new CatalogAction("editor.console", "Python Console", Windows, "terminal-2", "Shift+F4"),
            new CatalogAction("editor.text", "Text Editor", Windows, "file-code", "Shift+F11"),
            new CatalogAction("editor.dopesheet", "Dope Sheet", Windows, "timeline", "Shift+F12"),
            new CatalogAction("win.system_console", "System Console", Windows, "terminal", "-"),
            new CatalogAction("win.screenshot", "Screenshot", Windows, "screenshot", "-"),
            new CatalogAction("win.reload_scripts", "Reload Scripts", Windows, "refresh", "-"),
            new CatalogAction("editor.graph", "Graph Editor", Windows, "chart-line", "Shift+F6"),
            new CatalogAction("editor.image", "Image Editor", Windows, "photo-edit", "Shift+F10"),
            new CatalogAction("editor.sequencer", "Video Sequencer", Windows, "movie", "Shift+F8"),
            new CatalogAction("editor.file", "File Browser", Windows, "folders", "Shift+F1"),
            new CatalogAction("editor.clip", "Movie Clip Editor", Windows, "video", "Shift+F2"),
            new CatalogAction("win.batch_rename", "Batch Rename", Windows, "forms", "Ctrl+F2", Interactive: true),
            new CatalogAction("win.quit", "Quit Blender", Windows, "power", "Ctrl+Q", Interactive: true),
        };

        private static readonly Dictionary<String, CatalogAction> ById = All.ToDictionary(a => a.Id);

        public static Boolean TryGet(String id, out CatalogAction action) => ById.TryGetValue(id ?? "", out action);
    }
}
