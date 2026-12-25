# SPDX-License-Identifier: GPL-3.0-or-later
"""Folders, counters and dials of the Logi plugin that go beyond single actions.

  * recent files (Blender's own list), favorite files (kept by this add-on), saved views (stored in the scene);
  * the number of Python errors (tracebacks written to the console by any script or add-on);
  * the state of the last render (rendering / done / failed);
  * dials whose value only Blender can change (proportional size, viewport lens, saved views).

Everything except the stderr hook runs on Blender's main thread (see bridge.py).
"""

import json
import math
import os
import sys
import threading

import bpy
from bpy.app.handlers import persistent

from . import actions

MAX_RECENT = 16
MAX_VIEWS = 10
VIEWS_KEY = "instant_actions_views"

_lock = threading.Lock()
_errors = {"count": 0}
_render = {"state": "idle"}  # idle | rendering | done | failed


def data_dir():
    """Folder of this add-on's own files (also used for the discovery files)."""
    if sys.platform == "darwin":
        base = os.path.join(os.path.expanduser("~"), "Library", "Application Support")
    else:
        base = os.environ.get("LOCALAPPDATA") or os.path.join(os.path.expanduser("~"), ".local", "share")
    return os.path.join(base, "InstantActionsBlender")


_file_cache = {}


def _read_cached(path, parse):
    """parse(path) again only when the file changed (the status is polled several times per second)."""
    try:
        stamp = os.stat(path).st_mtime_ns
    except OSError:
        return parse(None)
    cached = _file_cache.get(path)
    if cached is None or cached[0] != stamp:
        cached = (stamp, parse(path))
        _file_cache[path] = cached
    return cached[1]


def _same_file(a, b):
    return bool(a) and bool(b) and os.path.normcase(os.path.abspath(a)) == os.path.normcase(os.path.abspath(b))


# --------------------------------------------------------------------------- recent files


def recent_files():
    def parse(path):
        try:
            with open(path, encoding="utf-8") as f:
                files = [line.strip() for line in f if line.strip()]
        except (OSError, TypeError):
            return []
        return [p for p in files if os.path.isfile(p)][:MAX_RECENT]
    return _read_cached(os.path.join(bpy.utils.user_resource("CONFIG"), "recent-files.txt"), parse)


def open_file(path):
    """Opens a .blend file. With unsaved changes Blender asks first (invoke), like File > Open Recent."""
    if not os.path.isfile(path):
        raise actions.ActionError("File not found: %s" % path)
    if _same_file(path, bpy.data.filepath) and not bpy.data.is_dirty:
        return True
    return actions.call("wm.open_mainfile", "window", invoke=True, filepath=path, display_file_selector=False)


# --------------------------------------------------------------------------- favorite files


def _favorites_path():
    return os.path.join(data_dir(), "favorites.json")


def favorite_files():
    def parse(path):
        try:
            with open(path, encoding="utf-8") as f:
                files = json.load(f)
        except (OSError, ValueError, TypeError):
            return []
        return [p for p in files if isinstance(p, str)] if isinstance(files, list) else []
    return list(_read_cached(_favorites_path(), parse))


def toggle_favorite():
    """Adds the open .blend file to the favorites, or removes it."""
    current = bpy.data.filepath
    if not current:
        raise actions.ActionError("Save the file first")
    files = favorite_files()
    kept = [p for p in files if not _same_file(p, current)]
    if len(kept) == len(files):
        kept.append(current)
    os.makedirs(data_dir(), exist_ok=True)
    temp = _favorites_path() + ".tmp"
    with open(temp, "w", encoding="utf-8") as f:
        json.dump(kept, f, indent=1)
    os.replace(temp, _favorites_path())
    return True


def is_favorite():
    return any(_same_file(p, bpy.data.filepath) for p in favorite_files())


# --------------------------------------------------------------------------- saved views


def _views(scene=None):
    scene = scene or bpy.context.scene
    views = scene.get(VIEWS_KEY)
    return list(views) if views else []


def save_view():
    space = actions.space3d()
    if space is None:
        raise actions.ActionError("No 3D Viewport is open")
    rv3d = space.region_3d
    view = {
        "location": list(rv3d.view_location),
        "rotation": list(rv3d.view_rotation),
        "distance": rv3d.view_distance,
        "perspective": "ORTHO" if rv3d.view_perspective == "ORTHO" else "PERSP",
    }
    views = [dict(v) for v in _views()]
    views.append(view)
    bpy.context.scene[VIEWS_KEY] = views[-MAX_VIEWS:]
    return True


def recall_view(index):
    views = _views()
    if not 0 <= index < len(views):
        raise actions.ActionError("There is no view %d" % (index + 1))
    space = actions.space3d()
    if space is None:
        raise actions.ActionError("No 3D Viewport is open")
    view, rv3d = views[index], space.region_3d
    rv3d.view_perspective = view.get("perspective", "PERSP")
    rv3d.view_location = view["location"]
    rv3d.view_rotation = view["rotation"]
    rv3d.view_distance = view["distance"]
    _views_state["current"] = index
    return True


_views_state = {"current": -1}


def views_folder():
    current = _views_state["current"]
    return [{"name": str(i + 1), "id": str(i), "active": i == current} for i in range(len(_views()))]


# --------------------------------------------------------------------------- folders (see bridge.folders)


def folders():
    current = bpy.data.filepath
    return {
        "recent": [{"name": os.path.basename(p), "id": p, "active": _same_file(p, current)} for p in recent_files()],
        "favorites": [{"name": os.path.basename(p), "id": p, "active": _same_file(p, current)} for p in favorite_files()],
        "views": views_folder(),
    }


def run_folder(kind, item):
    if kind in ("recent", "favorites"):
        return open_file(item)
    if kind == "views":
        return save_view() if item == "add" else recall_view(int(item))
    return None


# --------------------------------------------------------------------------- Python errors


class _ErrorCounter:
    """Wraps sys.stderr: counts the tracebacks that scripts and add-ons print, passes everything on."""

    def __init__(self, stream):
        self.stream = stream
        self._line = ""

    def write(self, text):
        try:
            with _lock:
                self._line += text
                lines = self._line.split("\n")
                self._line = lines.pop()
                _errors["count"] += sum(1 for line in lines if line.startswith("Traceback (most recent call last)"))
        except Exception:
            pass
        return self.stream.write(text)

    def flush(self):
        return self.stream.flush()

    def __getattr__(self, name):
        return getattr(self.stream, name)


def error_count():
    with _lock:
        return _errors["count"]


def count_error():
    """An error of Instant Actions itself (a failed request) counts too."""
    with _lock:
        _errors["count"] += 1


def show_errors():
    """Opens the Info log and the system console where possible, and resets the counter."""
    with _lock:
        _errors["count"] = 0
    if sys.platform == "win32":
        try:
            actions.call("wm.console_toggle", "window")
        except Exception:
            pass
    return actions.call("screen.info_log_show", "window", invoke=True)


def install_error_counter():
    if not isinstance(sys.stderr, _ErrorCounter) and sys.stderr is not None:
        sys.stderr = _ErrorCounter(sys.stderr)


def remove_error_counter():
    if isinstance(sys.stderr, _ErrorCounter):
        sys.stderr = sys.stderr.stream


# --------------------------------------------------------------------------- render state


@persistent
def _on_render_init(*_args):
    _render["state"] = "rendering"


@persistent
def _on_render_complete(*_args):
    _render["state"] = "done"


@persistent
def _on_render_cancel(*_args):
    _render["state"] = "failed"


HANDLERS = (
    ("render_init", _on_render_init),
    ("render_complete", _on_render_complete),
    ("render_cancel", _on_render_cancel),
)


def render_state():
    return _render["state"]


def render_status_action():
    """The Render Status button: renders an image, or shows the render while one is running."""
    if _render["state"] == "rendering":
        return actions.call("render.view_show", "window", invoke=True)
    return actions.call("render.render", "window", invoke=True)


# --------------------------------------------------------------------------- dials


def _proportional(ticks):
    ts = bpy.context.scene.tool_settings
    if not hasattr(ts, "proportional_size"):
        raise actions.ActionError("Proportional size is not available in this Blender version")
    ts.proportional_size = max(0.001, min(1000.0, ts.proportional_size * math.pow(1.1, ticks)))
    return True


def _lens(ticks):
    space = actions.space3d()
    if space is None:
        raise actions.ActionError("No 3D Viewport is open")
    space.lens = max(1.0, min(250.0, space.lens + 5 * ticks))
    return True


def _view_dial(ticks):
    count = len(_views())
    if count == 0:
        raise actions.ActionError("No saved views")
    current = _views_state["current"]
    target = 0 if current < 0 else max(0, min(count - 1, current + ticks))
    return recall_view(target)


DIALS = {"proportional": _proportional, "lens": _lens, "views": _view_dial}


def turn_dial(name, ticks):
    dial = DIALS.get(name)
    if dial is None:
        return None
    return dial(int(ticks))


def values():
    """Values shown next to the dials."""
    result = {}
    try:
        scene = bpy.context.scene
        ts = scene.tool_settings
        if hasattr(ts, "proportional_size"):
            result["proportional"] = "%.2f" % ts.proportional_size
        result["frame"] = str(scene.frame_current)
        space = actions.space3d()
        if space is not None:
            result["lens"] = "%d mm" % round(space.lens)
        current = _views_state["current"]
        if 0 <= current < len(_views(scene)):
            result["views"] = str(current + 1)
    except Exception:
        pass
    return result
