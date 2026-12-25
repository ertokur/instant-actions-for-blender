# SPDX-License-Identifier: GPL-3.0-or-later
"""Instant Actions for Blender: connects Blender to the Instant Actions Logi Options+ plugin.

The add-on serves 127.0.0.1 on an OS-chosen port (per-session token) and writes a discovery file
%LOCALAPPDATA%\\InstantActionsBlender\\instances\\<pid>.json (macOS:
~/Library/Application Support/InstantActionsBlender/instances). The Logi plugin then runs Blender
actions through the Python API (also while Blender is in the background), shows live state on the
buttons, gets haptic events and lists scenes, collections, cameras, workspaces and your scripts.

Works as a legacy add-on (Blender 3.6+, bl_info) and as an extension (Blender 4.2+, manifest).
"""

bl_info = {
    "name": "Instant Actions",
    "author": "Erbol Tokur",
    "version": (1, 0, 0),
    "blender": (3, 6, 0),
    "location": "Logitech Actions Ring (Logi Options+)",
    "description": "Blender actions on the Logitech Actions Ring (needs the Instant Actions Logi Options+ plugin)",
    "category": "System",
}

import bpy

from . import bridge, scripts


class InstantActionsPreferences(bpy.types.AddonPreferences):
    bl_idname = __package__

    scripts_dir: bpy.props.StringProperty(
        name="Scripts Folder",
        description="Python files in this folder appear as actions in Logi Options+ (Instant Actions > Script)",
        subtype="DIR_PATH",
        default="",
    )

    def draw(self, context):
        layout = self.layout
        col = layout.column()
        status = bridge.describe()
        col.label(text=status, icon="LINKED" if bridge.is_running() else "UNLINKED")
        col.prop(self, "scripts_dir")
        col.label(text="Empty: " + scripts.default_dir(), icon="INFO")
        col.label(text="Text blocks whose name ends with .py are listed as actions too.", icon="TEXT")
        row = col.row()
        row.operator("instant_actions.restart", icon="FILE_REFRESH")
        row.operator("instant_actions.open_scripts_dir", icon="FILEBROWSER")


class INSTANT_ACTIONS_OT_restart(bpy.types.Operator):
    bl_idname = "instant_actions.restart"
    bl_label = "Restart Connection"
    bl_description = "Restart the local server used by the Logi Options+ plugin"

    def execute(self, context):
        bridge.stop()
        bridge.start()
        self.report({"INFO"}, bridge.describe())
        return {"FINISHED"}


class INSTANT_ACTIONS_OT_open_scripts_dir(bpy.types.Operator):
    bl_idname = "instant_actions.open_scripts_dir"
    bl_label = "Open Scripts Folder"
    bl_description = "Open the folder whose Python files appear as actions"

    def execute(self, context):
        path = scripts.scripts_dir(create=True)
        bpy.ops.wm.path_open(filepath=path)
        return {"FINISHED"}


_classes = (InstantActionsPreferences, INSTANT_ACTIONS_OT_restart, INSTANT_ACTIONS_OT_open_scripts_dir)


def register():
    for cls in _classes:
        bpy.utils.register_class(cls)
    bridge.start()


def unregister():
    bridge.stop()
    for cls in reversed(_classes):
        bpy.utils.unregister_class(cls)
