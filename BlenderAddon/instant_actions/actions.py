# SPDX-License-Identifier: GPL-3.0-or-later
"""The standard actions of the Logi plugin catalog (ids match BlenderCatalog.cs), run through bpy.

Everything here runs on Blender's main thread (see bridge.py). Ids that are not in ACTIONS are
answered with "unknown", and the Logi plugin then sends the default keyboard shortcut instead
(for example the editor switches, which act on the area under the mouse cursor).
"""

import ast
import math
import os
import re

import bpy


class ActionError(Exception):
    pass


# --------------------------------------------------------------------------- context helpers


def _windows():
    wm = bpy.context.window_manager
    result = []
    if bpy.context.window is not None:
        result.append(bpy.context.window)
    if wm is not None:
        result += [w for w in wm.windows if w not in result]
    return result


def window_ctx():
    wins = _windows()
    if not wins:
        raise ActionError("Blender has no window (background mode)")
    win = wins[0]
    return {"window": win, "screen": win.screen}


def view3d_ctx(required=True):
    """Window/area/region of the largest 3D Viewport (the active window first)."""
    for win in _windows():
        areas = [a for a in win.screen.areas if a.type == "VIEW_3D"]
        if areas:
            area = max(areas, key=lambda a: a.width * a.height)
            ctx = {"window": win, "screen": win.screen, "area": area}
            region = next((r for r in area.regions if r.type == "WINDOW"), None)
            if region is not None:
                ctx["region"] = region
            return ctx
    if required:
        raise ActionError("No 3D Viewport is open")
    return None


def space3d():
    ctx = view3d_ctx(required=False)
    return ctx["area"].spaces.active if ctx else None


def call(idname, where="view3d", invoke=False, **props):
    """Runs bpy.ops.<idname> with a proper context. True when it did something."""
    if invoke and bpy.app.background:
        # Menus, pies and modal tools need a real window with input events (they crash without one).
        raise ActionError("%s needs the Blender window (not available in background mode)" % idname)
    module, name = idname.split(".", 1)
    op = getattr(getattr(bpy.ops, module), name)
    ctx = view3d_ctx() if where == "view3d" else window_ctx() if where == "window" else {}
    mode = "INVOKE_DEFAULT" if invoke else "EXEC_DEFAULT"
    with bpy.context.temp_override(**ctx):
        if not op.poll(mode):
            raise ActionError("%s is not available in the current mode" % idname)
        result = op(mode, **props)
    return "CANCELLED" not in result


def menu(name, where="view3d"):
    return call("wm.call_menu", where, invoke=True, name=name)


def pie(name):
    return call("wm.call_menu_pie", "view3d", invoke=True, name=name)


def version_at_least(major, minor):
    return tuple(bpy.app.version[:2]) >= (major, minor)


def mode():
    return bpy.context.mode  # OBJECT, EDIT_MESH, SCULPT, PAINT_WEIGHT, ...


def edit_mesh():
    return mode() == "EDIT_MESH"


def tool_settings():
    return bpy.context.scene.tool_settings


def toggle(owner, attribute):
    if owner is None:
        raise ActionError("Nothing to toggle here")
    setattr(owner, attribute, not getattr(owner, attribute))
    return True


# --------------------------------------------------------------------------- composite actions


def set_mode(target):
    obj = bpy.context.view_layer.objects.active
    if obj is None:
        raise ActionError("No active object")
    return call("object.mode_set", "view3d", mode=target)


def select_mesh_mode(kind):
    obj = bpy.context.view_layer.objects.active
    if obj is not None and obj.type == "MESH" and not edit_mesh():
        call("object.mode_set", "view3d", mode="EDIT")
    wanted = tuple(k == kind for k in ("VERT", "EDGE", "FACE"))
    if edit_mesh() and tuple(bpy.context.tool_settings.mesh_select_mode) == wanted:
        return True  # already there: Blender cancels the operator, which is not a failure
    return call("mesh.select_mode", "view3d", type=kind)


def by_mode(object_op, mesh_op, **props):
    def run():
        if edit_mesh():
            return call(mesh_op, "view3d", **props)
        return call(object_op, "view3d", **props)
    return run


def delete():
    if edit_mesh():
        return menu("VIEW3D_MT_edit_mesh_delete")
    return call("object.delete", "view3d", use_global=False, confirm=False)


def duplicate(linked):
    if edit_mesh():
        return call("mesh.duplicate_move", "view3d", invoke=True)
    return call("object.duplicate_move_linked" if linked else "object.duplicate_move", "view3d", invoke=True)


def shade(smooth):
    if edit_mesh():
        return call("mesh.faces_shade_smooth" if smooth else "mesh.faces_shade_flat", "view3d")
    return call("object.shade_smooth" if smooth else "object.shade_flat", "view3d")


def proportional_toggle():
    ts = tool_settings()
    if mode() == "OBJECT":
        return toggle(ts, "use_proportional_edit_objects")
    return toggle(ts, "use_proportional_edit")


def set_tool(tool_id):
    return call("wm.tool_set_by_id", "view3d", name=tool_id)


def set_shading(kind):
    space = space3d()
    if space is None:
        raise ActionError("No 3D Viewport is open")
    space.shading.type = kind
    return True


def toggle_region(attribute):
    return toggle(space3d(), attribute)


def toggle_overlays():
    space = space3d()
    return toggle(space.overlay if space else None, "show_overlays")


def eevee_engine_id():
    for candidate in ("BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"):
        try:
            items = bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items
            if candidate in items.keys():
                return candidate
        except Exception:
            pass
    return "BLENDER_EEVEE_NEXT" if (4, 2) <= tuple(bpy.app.version[:2]) < (5, 0) else "BLENDER_EEVEE"


def set_engine(kind):
    render = bpy.context.scene.render
    candidates = {"EEVEE": ["BLENDER_EEVEE_NEXT", "BLENDER_EEVEE"], "CYCLES": ["CYCLES"],
                  "WORKBENCH": ["BLENDER_WORKBENCH"]}[kind]
    for engine in candidates:
        try:
            render.engine = engine
            return True
        except TypeError:
            continue
    raise ActionError("Render engine %s is not available" % kind)


def insert_keyframe():
    if version_at_least(4, 1):
        return call("anim.keyframe_insert", "view3d")
    return call("anim.keyframe_insert_menu", "view3d", invoke=True)


def save():
    if not bpy.data.filepath:
        return call("wm.save_as_mainfile", "window", invoke=True)
    return call("wm.save_mainfile", "window")


def save_incremental():
    if not bpy.data.filepath:
        return call("wm.save_as_mainfile", "window", invoke=True)
    if "incremental" in bpy.ops.wm.save_mainfile.get_rna_type().properties.keys():
        return call("wm.save_mainfile", "window", incremental=True)
    # Blender 3.6 has no incremental save operator: name.blend -> name1.blend, name1 -> name2, ...
    base, ext = os.path.splitext(bpy.data.filepath)
    match = re.match(r"^(.*?)(\d+)$", base)
    stem, number, width = (match.group(1), int(match.group(2)), len(match.group(2))) if match else (base, 0, 1)
    while True:
        number += 1
        path = "%s%0*d%s" % (stem, width, number, ext)
        if not os.path.exists(path):
            break
    return call("wm.save_as_mainfile", "window", filepath=path)


def reload_scripts():
    # Reloading also reloads this add-on: answer first, reload a moment later.
    bpy.app.timers.register(lambda: (bpy.ops.script.reload(), None)[1], first_interval=0.3)
    return True


def add_menu():
    return menu("VIEW3D_MT_mesh_add" if edit_mesh() else "VIEW3D_MT_add")


# --------------------------------------------------------------------------- the catalog

def link_to_collection():
    if hasattr(bpy.types, "OBJECT_MT_link_to_collection"):
        return menu("OBJECT_MT_link_to_collection")  # Blender 5.0+
    return call("object.link_to_collection", "view3d", invoke=True)


def orbit(idname, **props):
    """view_orbit/view_roll are cancelled in camera view; the keys leave camera view first, so do the same."""
    space = space3d()
    rv3d = space.region_3d if space else None
    if rv3d is not None and rv3d.view_perspective == "CAMERA" and not space.lock_camera:
        rv3d.view_perspective = "PERSP"
    return call(idname, "view3d", **props)


def subdivision(level):
    return call("object.subdivision_set", "view3d", level=level, relative=False)


def clear_preview_range():
    scene = bpy.context.scene
    scene.use_preview_range = False
    scene.frame_preview_start, scene.frame_preview_end = scene.frame_start, scene.frame_end
    return True


def set_frame_bound(start):
    scene = bpy.context.scene
    frame = scene.frame_current
    if start:
        scene.frame_start = frame
        scene.frame_end = max(scene.frame_end, frame)
    else:
        scene.frame_end = frame
        scene.frame_start = min(scene.frame_start, frame)
    return True


def add_marker():
    scene = bpy.context.scene
    scene.timeline_markers.new("F_%02d" % scene.frame_current, frame=scene.frame_current)
    return True


V = "view3d"
W = "window"

ACTIONS = {
    # File
    "file.save": save,
    "file.save_as": lambda: call("wm.save_as_mainfile", W, invoke=True),
    "file.save_incremental": save_incremental,
    "file.open": lambda: call("wm.open_mainfile", W, invoke=True),
    "file.open_recent": lambda: menu("TOPBAR_MT_file_open_recent", W),
    "file.new": lambda: menu("TOPBAR_MT_file_new", W),
    "file.import_fbx": lambda: call("import_scene.fbx", W, invoke=True),
    "file.import_gltf": lambda: call("import_scene.gltf", W, invoke=True),
    "file.import_obj": lambda: call("wm.obj_import", W, invoke=True),
    "file.export_fbx": lambda: call("export_scene.fbx", W, invoke=True),
    "file.export_gltf": lambda: call("export_scene.gltf", W, invoke=True),
    "file.export_obj": lambda: call("wm.obj_export", W, invoke=True),
    "file.append": lambda: call("wm.append", W, invoke=True),

    # Edit
    "edit.undo": lambda: call("ed.undo", W),
    "edit.redo": lambda: call("ed.redo", W),
    "edit.undo_history": lambda: call("ed.undo_history", W, invoke=True),
    "edit.repeat_last": lambda: call("screen.repeat_last", V),
    "edit.adjust_last": lambda: call("screen.redo_last", V, invoke=True),
    "edit.search": lambda: call("wm.search_menu", V, invoke=True),
    "edit.quick_favorites": lambda: menu("SCREEN_MT_user_menu"),
    "edit.rename": lambda: call("wm.call_panel", V, invoke=True, name="TOPBAR_PT_name", keep_open=False),

    # Modes
    "mode.toggle_edit": lambda: call("object.mode_set", V, mode="EDIT", toggle=True),
    "mode.pie": lambda: call("view3d.object_mode_pie_or_toggle", V, invoke=True),
    "mode.object": lambda: set_mode("OBJECT"),
    "mode.edit": lambda: set_mode("EDIT"),
    "mode.sculpt": lambda: set_mode("SCULPT"),
    "mode.weight_paint": lambda: set_mode("WEIGHT_PAINT"),
    "mode.texture_paint": lambda: set_mode("TEXTURE_PAINT"),
    "mesh.select_vertex": lambda: select_mesh_mode("VERT"),
    "mesh.select_edge": lambda: select_mesh_mode("EDGE"),
    "mesh.select_face": lambda: select_mesh_mode("FACE"),

    # Objects
    "obj.select_all": by_mode("object.select_all", "mesh.select_all", action="SELECT"),
    "obj.select_none": by_mode("object.select_all", "mesh.select_all", action="DESELECT"),
    "obj.select_invert": by_mode("object.select_all", "mesh.select_all", action="INVERT"),
    "obj.select_tool": lambda: set_tool("builtin.select_box"),
    "obj.duplicate": lambda: duplicate(False),
    "obj.duplicate_linked": lambda: duplicate(True),
    "obj.delete": delete,
    "obj.hide": by_mode("object.hide_view_set", "mesh.hide", unselected=False),
    "obj.unhide": by_mode("object.hide_view_clear", "mesh.reveal"),
    "obj.hide_unselected": by_mode("object.hide_view_set", "mesh.hide", unselected=True),
    "obj.join": lambda: call("object.join", V),
    "obj.parent": lambda: call("object.parent_set", V, invoke=True),
    "obj.clear_parent": lambda: call("object.parent_clear", V, invoke=True),
    "obj.move_to_collection": lambda: call("object.move_to_collection", V, invoke=True),
    "obj.apply_menu": lambda: menu("VIEW3D_MT_object_apply"),
    "obj.add_menu": add_menu,
    "obj.shade_smooth": lambda: shade(True),
    "obj.shade_flat": lambda: shade(False),
    "obj.origin_geometry": lambda: call("object.origin_set", V, type="ORIGIN_GEOMETRY"),
    "add.cube": lambda: call("mesh.primitive_cube_add", V),
    "add.camera": lambda: call("object.camera_add", V),
    "add.light": lambda: call("object.light_add", V, type="POINT"),

    # Transform and snapping
    "tr.move": lambda: call("transform.translate", V, invoke=True),
    "tr.rotate": lambda: call("transform.rotate", V, invoke=True),
    "tr.scale": lambda: call("transform.resize", V, invoke=True),
    "tr.clear_location": lambda: call("object.location_clear", V, clear_delta=False),
    "tr.clear_rotation": lambda: call("object.rotation_clear", V, clear_delta=False),
    "tr.clear_scale": lambda: call("object.scale_clear", V, clear_delta=False),
    "tool.move": lambda: set_tool("builtin.move"),
    "tool.rotate": lambda: set_tool("builtin.rotate"),
    "tool.scale": lambda: set_tool("builtin.scale"),
    "tool.transform": lambda: set_tool("builtin.transform"),
    "tool.toolbar_popup": lambda: call("wm.toolbar", V, invoke=True),
    "snap.toggle": lambda: toggle(tool_settings(), "use_snap"),
    "snap.panel": lambda: call("wm.call_panel", V, invoke=True, name="VIEW3D_PT_snapping", keep_open=True),
    "snap.pie": lambda: pie("VIEW3D_MT_snap_pie"),
    "prop.toggle": proportional_toggle,
    "pivot.pie": lambda: pie("VIEW3D_MT_pivot_pie"),
    "orient.pie": lambda: pie("VIEW3D_MT_orientations_pie"),

    # View
    "view.front": lambda: call("view3d.view_axis", V, type="FRONT"),
    "view.back": lambda: call("view3d.view_axis", V, type="BACK"),
    "view.right": lambda: call("view3d.view_axis", V, type="RIGHT"),
    "view.left": lambda: call("view3d.view_axis", V, type="LEFT"),
    "view.top": lambda: call("view3d.view_axis", V, type="TOP"),
    "view.bottom": lambda: call("view3d.view_axis", V, type="BOTTOM"),
    "view.persp": lambda: call("view3d.view_persportho", V),
    "view.camera": lambda: call("view3d.view_camera", V),
    "view.camera_to_view": lambda: call("view3d.camera_to_view", V),
    "view.selected": lambda: call("view3d.view_selected", V),
    "view.all": lambda: call("view3d.view_all", V, center=False),
    "view.local": lambda: call("view3d.localview", V),
    "view.pie": lambda: pie("VIEW3D_MT_view_pie"),
    "view.navigate": lambda: call("view3d.navigate", V, invoke=True),
    "view.maximize": lambda: call("screen.screen_full_area", V),
    "view.fullscreen_area": lambda: call("screen.screen_full_area", V, use_hide_panels=True),
    "view.toolbar": lambda: toggle_region("show_region_toolbar"),
    "view.sidebar": lambda: toggle_region("show_region_ui"),
    "view.gizmos": lambda: toggle_region("show_gizmo"),
    "view.overlays": toggle_overlays,
    "view.xray": lambda: call("view3d.toggle_xray", V),

    # Shading
    "shade.pie": lambda: pie("VIEW3D_MT_shading_pie"),
    "shade.toggle_wireframe": lambda: call("view3d.toggle_shading", V, type="WIREFRAME"),
    "shade.wireframe": lambda: set_shading("WIREFRAME"),
    "shade.solid": lambda: set_shading("SOLID"),
    "shade.material": lambda: set_shading("MATERIAL"),
    "shade.rendered": lambda: set_shading("RENDERED"),

    # Mesh editing
    "mesh.extrude": lambda: call("view3d.edit_mesh_extrude_move_normal", V, invoke=True),
    "mesh.inset": lambda: call("mesh.inset", V, invoke=True),
    "mesh.bevel": lambda: call("mesh.bevel", V, invoke=True, affect="EDGES"),
    "mesh.loopcut": lambda: call("mesh.loopcut_slide", V, invoke=True),
    "mesh.knife": lambda: call("mesh.knife_tool", V, invoke=True),
    "mesh.fill": lambda: call("mesh.edge_face_add", V),
    "mesh.merge": lambda: menu("VIEW3D_MT_edit_mesh_merge"),
    "mesh.separate": lambda: call("mesh.separate", V, invoke=True),
    "mesh.split": lambda: call("mesh.split", V),
    "mesh.rip": lambda: call("mesh.rip_move", V, invoke=True),
    "mesh.dissolve": lambda: call("mesh.dissolve_mode", V),
    "mesh.recalc_normals": lambda: call("mesh.normals_make_consistent", V, inside=False),
    "mesh.select_linked": lambda: call("mesh.select_linked", V),
    "mesh.subdivide": lambda: call("mesh.subdivide", V),

    # Animation
    "anim.play": lambda: call("screen.animation_play", W),
    "anim.play_reverse": lambda: call("screen.animation_play", W, reverse=True),
    "anim.start": lambda: call("screen.frame_jump", W, end=False),
    "anim.end": lambda: call("screen.frame_jump", W, end=True),
    "anim.prev_frame": lambda: call("screen.frame_offset", W, delta=-1),
    "anim.next_frame": lambda: call("screen.frame_offset", W, delta=1),
    "anim.prev_key": lambda: call("screen.keyframe_jump", W, next=False),
    "anim.next_key": lambda: call("screen.keyframe_jump", W, next=True),
    "anim.insert_key": insert_keyframe,
    "anim.insert_key_menu": lambda: call("anim.keyframe_insert_menu", V, invoke=True, always_prompt=True)
    if version_at_least(4, 1) else call("anim.keyframe_insert_menu", V, invoke=True),
    "anim.delete_key": lambda: call("anim.keyframe_delete_v3d", V, invoke=True),
    "anim.auto_key": lambda: toggle(tool_settings(), "use_keyframe_insert_auto"),

    # Render
    "render.image": lambda: call("render.render", W, invoke=True, use_viewport=True),
    "render.animation": lambda: call("render.render", W, invoke=True, animation=True, use_viewport=True),
    "render.view": lambda: call("render.view_show", W, invoke=True),
    "render.viewport_image": lambda: call("render.opengl", V, invoke=True),
    "render.viewport_animation": lambda: call("render.opengl", V, invoke=True, animation=True),
    "engine.eevee": lambda: set_engine("EEVEE"),
    "engine.cycles": lambda: set_engine("CYCLES"),
    "engine.workbench": lambda: set_engine("WORKBENCH"),

    # Windows
    "ws.next": lambda: call("screen.workspace_cycle", W, direction="NEXT"),
    "ws.prev": lambda: call("screen.workspace_cycle", W, direction="PREV"),
    "win.preferences": lambda: call("screen.userpref_show", W, invoke=True),
    "win.system_console": lambda: call("wm.console_toggle", W),
    "win.screenshot": lambda: call("screen.screenshot", W, invoke=True),
    "win.reload_scripts": reload_scripts,

    # 2026-12-25 batch
    "obj.select_grouped": lambda: call("object.select_grouped", V, invoke=True),
    "obj.select_linked_menu": lambda: call("object.select_linked", V, invoke=True),
    "obj.select_more": lambda: by_mode("object.select_more", "mesh.select_more")(),
    "obj.select_less": lambda: by_mode("object.select_less", "mesh.select_less")(),
    "obj.select_parent": lambda: call("object.select_hierarchy", V, direction="PARENT", extend=False),
    "obj.select_child": lambda: call("object.select_hierarchy", V, direction="CHILD", extend=False),
    "obj.make_links": lambda: menu("VIEW3D_MT_make_links"),
    "obj.link_to_collection": lambda: link_to_collection(),
    "obj.new_collection": lambda: call("collection.create", V),
    "obj.mirror": lambda: call("transform.mirror", V, invoke=True),
    "obj.subdiv_1": lambda: subdivision(1),
    "obj.subdiv_2": lambda: subdivision(2),
    "obj.subdiv_3": lambda: subdivision(3),
    "obj.transfer_mode": lambda: call("object.transfer_mode", V, invoke=True),
    "tr.affect_origins": lambda: toggle(tool_settings(), "use_transform_data_origin"),
    "cursor.to_selected": lambda: call("view3d.snap_cursor_to_selected", V),
    "cursor.to_origin": lambda: call("view3d.snap_cursor_to_center", V),
    "tr.selection_to_cursor": lambda: call("view3d.snap_selected_to_cursor", V, use_offset=False),
    "prop.falloff_pie": lambda: pie("VIEW3D_MT_proportional_editing_falloff_pie"),
    "prop.connected": lambda: toggle(tool_settings(), "use_proportional_connected"),
    "tool.fallback_pie": lambda: call("wm.toolbar_fallback_pie", V, invoke=True),
    "mesh.menu_edges": lambda: menu("VIEW3D_MT_edit_mesh_edges"),
    "mesh.menu_faces": lambda: menu("VIEW3D_MT_edit_mesh_faces"),
    "mesh.menu_vertices": lambda: menu("VIEW3D_MT_edit_mesh_vertices"),
    "mesh.menu_split": lambda: menu("VIEW3D_MT_edit_mesh_split"),
    "mesh.menu_normals": lambda: menu("VIEW3D_MT_edit_mesh_normals"),
    "mesh.menu_extrude": lambda: menu("VIEW3D_MT_edit_mesh_extrude"),
    "mesh.select_similar": lambda: menu("VIEW3D_MT_edit_mesh_select_similar"),
    "mesh.uv_unwrap_menu": lambda: menu("VIEW3D_MT_uv_map"),
    "mesh.connect_path": lambda: call("mesh.vert_connect_path", V),
    "mesh.vertex_slide": lambda: call("transform.vert_slide", V, invoke=True),
    "mesh.edge_crease": lambda: call("transform.edge_crease", V, invoke=True),
    "mesh.shrink_fatten": lambda: call("transform.shrink_fatten", V, invoke=True),
    "mesh.to_sphere": lambda: call("transform.tosphere", V, invoke=True),
    "mesh.shear": lambda: call("transform.shear", V, invoke=True),
    "mesh.bend": lambda: call("transform.bend", V, invoke=True),
    "mesh.triangulate": lambda: call("mesh.quads_convert_to_tris", V, quad_method="BEAUTY", ngon_method="BEAUTY"),
    "mesh.tris_to_quads": lambda: call("mesh.tris_convert_to_quads", V),
    "mesh.offset_edge_loops": lambda: call("mesh.offset_edge_loops_slide", V, invoke=True),
    "mesh.bevel_vertices": lambda: call("mesh.bevel", V, invoke=True, affect="VERTICES"),
    "mesh.select_mirror": lambda: call("mesh.select_mirror", V),
    "mesh.merge_distance": lambda: call("mesh.remove_doubles", V),
    "mesh.mark_seam": lambda: call("mesh.mark_seam", V, clear=False),
    "mesh.mark_sharp": lambda: call("mesh.mark_sharp", V),
    "mesh.flip_normals": lambda: call("mesh.flip_normals", V),
    "mesh.smooth_vertices": lambda: call("mesh.vertices_smooth", V),
    "mesh.bridge_loops": lambda: call("mesh.bridge_edge_loops", V),
    "view.orbit_left": lambda: orbit("view3d.view_orbit", type="ORBITLEFT"),
    "view.orbit_right": lambda: orbit("view3d.view_orbit", type="ORBITRIGHT"),
    "view.orbit_up": lambda: orbit("view3d.view_orbit", type="ORBITUP"),
    "view.orbit_down": lambda: orbit("view3d.view_orbit", type="ORBITDOWN"),
    "view.orbit_180": lambda: orbit("view3d.view_orbit", type="ORBITRIGHT", angle=math.pi),
    "view.roll_left": lambda: orbit("view3d.view_roll", type="LEFT"),
    "view.roll_right": lambda: orbit("view3d.view_roll", type="RIGHT"),
    "view.pan_left": lambda: call("view3d.view_pan", V, type="PANLEFT"),
    "view.pan_right": lambda: call("view3d.view_pan", V, type="PANRIGHT"),
    "view.pan_up": lambda: call("view3d.view_pan", V, type="PANUP"),
    "view.pan_down": lambda: call("view3d.view_pan", V, type="PANDOWN"),
    "view.zoom_in": lambda: call("view3d.zoom", V, delta=1),
    "view.zoom_out": lambda: call("view3d.zoom", V, delta=-1),
    "view.zoom_border": lambda: call("view3d.zoom_border", V, invoke=True),
    "view.clip_border": lambda: call("view3d.clip_border", V, invoke=True),
    "view.render_border": lambda: call("view3d.render_border", V, invoke=True),
    "view.clear_render_border": lambda: call("view3d.clear_render_border", V),
    "view.object_as_camera": lambda: call("view3d.object_as_camera", V),
    "view.local_remove": lambda: call("view3d.localview_remove_from", V),
    "view.quad": lambda: call("screen.region_quadview", V),
    "anim.keying_set": lambda: call("anim.keying_set_active_set", V, invoke=True),
    "anim.stop": lambda: call("screen.animation_cancel", W, restore_frame=True),
    "anim.preview_range": lambda: toggle(bpy.context.scene, "use_preview_range"),
    "anim.clear_preview_range": lambda: clear_preview_range(),
    "anim.set_start": lambda: set_frame_bound(start=True),
    "anim.set_end": lambda: set_frame_bound(start=False),
    "anim.marker_add": lambda: add_marker(),
    "anim.marker_next": lambda: call("screen.marker_jump", W, next=True),
    "anim.marker_prev": lambda: call("screen.marker_jump", W, next=False),
    "render.play": lambda: call("render.play_rendered_anim", W),
    "win.batch_rename": lambda: call("wm.batch_rename", W, invoke=True),
    "file.context_menu": lambda: menu("TOPBAR_MT_file_context_menu", W),
    "file.revert": lambda: call("wm.revert_mainfile", W, invoke=True),
    "win.quit": lambda: call("wm.quit_blender", W, invoke=True),
}


def _features():
    from . import features  # features imports this module
    return features


ACTIONS.update({
    "file.toggle_favorite": lambda: _features().toggle_favorite(),
    "info.errors": lambda: _features().show_errors(),
    "render.status": lambda: _features().render_status_action(),
})


# Actions that do not change the file (or make their own undo step), so they get none from push_undo.
_NO_UNDO = ("edit.undo", "edit.redo", "edit.undo_history", "edit.repeat_last", "edit.adjust_last", "edit.search",
            "edit.quick_favorites", "file.", "view.", "ws.", "win.", "editor.", "render.", "info.", "shade.", "tool.",
            "mode.pie", "snap.pie", "snap.panel", "pivot.pie", "orient.pie", "prop.falloff_pie", "tool.fallback_pie",
            "tool.toolbar_popup", "anim.play", "anim.stop", "anim.start", "anim.end", "anim.prev_", "anim.next_",
            "anim.marker_next", "anim.marker_prev", "obj.add_menu", "obj.apply_menu")


def push_undo(label):
    """Operators called from Python make no undo step and leave the file "unchanged": Ctrl+Z would skip
    the action and Blender would close without asking to save. One undo step fixes both."""
    try:
        ctx = window_ctx()
        with bpy.context.temp_override(**ctx):
            bpy.ops.ed.undo_push(message="Instant Actions: %s" % label)
    except Exception:
        pass


def run(action_id):
    handler = ACTIONS.get(action_id)
    if handler is None:
        return None  # unknown: the Logi plugin sends the keyboard shortcut
    executed = bool(handler())
    if executed and not action_id.startswith(_NO_UNDO):
        push_undo(action_id)
    return executed


# --------------------------------------------------------------------------- operator by idname

_IDNAME = re.compile(r"^[a-z0-9_]+\.[a-z0-9_]+$")


def parse_props(text):
    """'size=2, location=(0, 0, 1)' -> dict, literals only (no code is evaluated)."""
    text = (text or "").strip()
    if not text:
        return {}
    tree = ast.parse("f(%s)" % text, mode="eval")
    call_node = tree.body
    if not isinstance(call_node, ast.Call) or call_node.args:
        raise ActionError("Properties must be name=value pairs")
    return {kw.arg: ast.literal_eval(kw.value) for kw in call_node.keywords}


def run_operator(idname, props_text, invoke):
    idname = (idname or "").strip()
    if idname.startswith("bpy.ops."):
        idname = idname[len("bpy.ops."):]
    idname = idname.split("(", 1)[0]
    if not _IDNAME.match(idname):
        raise ActionError("'%s' is not an operator idname (example: mesh.primitive_cube_add)" % idname)
    props = parse_props(props_text)
    where = "view3d" if view3d_ctx(required=False) else "window" if _windows() else "none"
    return call(idname, where, invoke=invoke, **props)


# --------------------------------------------------------------------------- live state


def _active_tool_id():
    try:
        ctx = view3d_ctx(required=False)
        if ctx is None:
            return ""
        with bpy.context.temp_override(**ctx):
            tool = bpy.context.workspace.tools.from_space_view3d_mode(bpy.context.mode, create=False)
            return tool.idname if tool else ""
    except Exception:
        return ""


def checked_ids():
    """Ids of catalog actions whose button should be highlighted."""
    checked = []
    add = checked.append
    try:
        scene = bpy.context.scene
        ts = scene.tool_settings
        current = mode()

        if current.startswith("EDIT"):
            add("mode.toggle_edit")
            add("mode.edit")
        for action_id, value in (("mode.object", "OBJECT"), ("mode.sculpt", "SCULPT"),
                                 ("mode.weight_paint", "PAINT_WEIGHT"), ("mode.texture_paint", "PAINT_TEXTURE")):
            if current == value:
                add(action_id)
        if current == "EDIT_MESH":
            for action_id, flag in zip(("mesh.select_vertex", "mesh.select_edge", "mesh.select_face"), ts.mesh_select_mode):
                if flag:
                    add(action_id)

        if ts.use_snap:
            add("snap.toggle")
        if ts.use_transform_data_origin:
            add("tr.affect_origins")
        if ts.use_proportional_connected:
            add("prop.connected")
        if scene.use_preview_range:
            add("anim.preview_range")
        if (ts.use_proportional_edit_objects if current == "OBJECT" else ts.use_proportional_edit):
            add("prop.toggle")
        if ts.use_keyframe_insert_auto:
            add("anim.auto_key")
        if _features().is_favorite():
            add("file.toggle_favorite")

        tool = _active_tool_id()
        for action_id, tool_id in (("tool.move", "builtin.move"), ("tool.rotate", "builtin.rotate"),
                                   ("tool.scale", "builtin.scale"), ("tool.transform", "builtin.transform")):
            if tool == tool_id:
                add(action_id)
        if tool.startswith("builtin.select"):
            add("obj.select_tool")

        engine = scene.render.engine
        if engine in ("BLENDER_EEVEE", "BLENDER_EEVEE_NEXT"):
            add("engine.eevee")
        elif engine == "CYCLES":
            add("engine.cycles")
        elif engine == "BLENDER_WORKBENCH":
            add("engine.workbench")

        screen = bpy.context.screen or (bpy.context.window_manager.windows[0].screen
                                        if bpy.context.window_manager and bpy.context.window_manager.windows else None)
        if screen is not None and screen.is_animation_playing:
            add("anim.play")

        space = space3d()
        if space is not None:
            rv3d = space.region_3d
            # view_perspective is updated at once (is_perspective only on redraw).
            if rv3d.view_perspective == "PERSP":
                add("view.persp")
            if rv3d.view_perspective == "CAMERA":
                add("view.camera")
            if space.local_view is not None:
                add("view.local")
            if space.show_region_toolbar:
                add("view.toolbar")
            if space.show_region_ui:
                add("view.sidebar")
            if space.show_gizmo:
                add("view.gizmos")
            if space.overlay.show_overlays:
                add("view.overlays")
            shading = space.shading
            if (shading.show_xray_wireframe if shading.type == "WIREFRAME" else shading.show_xray):
                add("view.xray")
            add({"WIREFRAME": "shade.wireframe", "SOLID": "shade.solid", "MATERIAL": "shade.material",
                 "RENDERED": "shade.rendered"}.get(shading.type, "shade.solid"))
    except Exception:
        pass
    return checked
