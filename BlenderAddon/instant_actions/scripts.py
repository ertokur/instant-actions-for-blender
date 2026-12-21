# SPDX-License-Identifier: GPL-3.0-or-later
"""User scripts as actions: .py files of the scripts folder and .py text blocks of the open file."""

import os
import re

import bpy

_SAFE = re.compile(r"[^A-Za-z0-9_.-]+")


def default_dir():
    return os.path.join(bpy.utils.user_resource("SCRIPTS"), "instant_actions_scripts")


def scripts_dir(create=False):
    path = ""
    try:
        addon = bpy.context.preferences.addons.get(__package__)
        if addon is not None and addon.preferences is not None:
            path = bpy.path.abspath(addon.preferences.scripts_dir or "")
    except Exception:
        path = ""
    if not path:
        path = default_dir()
    if create:
        os.makedirs(path, exist_ok=True)
    return path


def _key(name):
    return _SAFE.sub("_", name).strip("_") or "script"


def collect():
    """Returns [(id, name, group, source)] where source is ('file', path) or ('text', text name)."""
    result = []
    seen = set()

    folder = scripts_dir()
    if os.path.isdir(folder):
        for entry in sorted(os.listdir(folder), key=str.lower):
            path = os.path.join(folder, entry)
            if entry.lower().endswith(".py") and os.path.isfile(path) and not entry.startswith("_"):
                action_id = "script." + _key(entry[:-3])
                if action_id not in seen:
                    seen.add(action_id)
                    result.append((action_id, entry[:-3], "Scripts", ("file", path)))

    for text in sorted(bpy.data.texts, key=lambda t: t.name.lower()):
        if text.name.lower().endswith(".py"):
            action_id = "text." + _key(text.name[:-3])
            if action_id not in seen:
                seen.add(action_id)
                result.append((action_id, text.name[:-3], "Text Blocks", ("text", text.name)))

    return result


def find(action_id):
    for item in collect():
        if item[0] == action_id:
            return item
    return None


def run(source):
    kind, ref = source
    if kind == "file":
        with open(ref, "r", encoding="utf-8") as f:
            code = f.read()
        filename = ref
    else:
        text = bpy.data.texts.get(ref)
        if text is None:
            raise LookupError("Text block '%s' not found" % ref)
        code = text.as_string()
        filename = ref
    namespace = {"__name__": "__main__", "__file__": filename, "bpy": bpy}
    exec(compile(code, filename, "exec"), namespace)
