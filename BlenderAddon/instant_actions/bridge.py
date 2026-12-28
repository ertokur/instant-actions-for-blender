# SPDX-License-Identifier: GPL-3.0-or-later
"""Local bridge to the Instant Actions Logi Options+ plugin.

Protocol: one JSON object per line over TCP on 127.0.0.1 (OS-chosen port); every request carries
the per-session token from the discovery file. Requests are read on a background thread and
executed on Blender's main thread (bpy is not thread-safe) through a bpy.app.timers pump.

  ping                      -> revision (of the script action list)
  list                      -> actions [{id, name, group}] (your scripts)
  status {since}            -> status {checked, mode, file, blender, errors, render, values}, events,
                               eventSeq, foldersRevision, revision
  folders                   -> scenes / collections / cameras / workspaces / recent / favorites / views
                               [{name, active, id?}], revision
  run {id}                  -> executed (catalog action or script); ok=false + "unknown" if not an action
  run {op, props, invoke}   -> executed (any operator by idname)
  run {folder, name}        -> executed (a folder item: its id if it has one, else its name;
                               views: "add" saves the current view)
  dial {name, ticks}        -> executed (proportional / lens / views, see features.DIALS)
"""

import atexit
import collections
import hmac
import json
import os
import queue
import secrets
import socket
import threading
import time

import bpy
from bpy.app.handlers import persistent

from . import actions, features, scripts

PUMP_INTERVAL = 0.03
REQUEST_TIMEOUT = 1.2

_lock = threading.Lock()
_requests = queue.Queue()
_events = collections.deque(maxlen=64)
_state = {
    "server": None,
    "thread": None,
    "port": 0,
    "token": "",
    "file": "",
    "event_seq": 0,
    "stopping": False,
}


# --------------------------------------------------------------------------- discovery


def instances_dir():
    return os.path.join(features.data_dir(), "instances")


def _project_name():
    path = bpy.data.filepath
    return os.path.splitext(os.path.basename(path))[0] if path else "Untitled"


def _write_discovery():
    if not _state["port"]:
        return
    folder = instances_dir()
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, "%d.json" % os.getpid())
    data = {
        "pid": os.getpid(),
        "port": _state["port"],
        "token": _state["token"],
        "project": _project_name(),
        "blender": bpy.app.version_string,
    }
    temp = path + ".tmp"
    with open(temp, "w", encoding="utf-8") as f:
        json.dump(data, f)
    os.replace(temp, path)
    _state["file"] = path


def _remove_discovery():
    path = _state.get("file")
    if path:
        try:
            os.remove(path)
        except OSError:
            pass
        _state["file"] = ""


# --------------------------------------------------------------------------- events (haptics)


def raise_event(name):
    with _lock:
        _state["event_seq"] += 1
        _events.append((_state["event_seq"], name))


@persistent
def _on_render_complete(*_args):
    raise_event("renderComplete")


@persistent
def _on_render_cancel(*_args):
    raise_event("renderCancelled")


@persistent
def _on_save_post(*_args):
    raise_event("fileSaved")
    bpy.app.timers.register(_refresh_discovery, first_interval=0.1)


@persistent
def _on_load_post(*_args):
    bpy.app.timers.register(_refresh_discovery, first_interval=0.1)


@persistent
def _on_bake_complete(*_args):
    raise_event("bakeComplete")


def _refresh_discovery():
    try:
        _write_discovery()
    except OSError:
        pass
    return None


_HANDLERS = (
    ("render_complete", _on_render_complete),
    ("render_cancel", _on_render_cancel),
    ("save_post", _on_save_post),
    ("load_post", _on_load_post),
    ("object_bake_complete", _on_bake_complete),
) + features.HANDLERS


def _add_handlers():
    for name, func in _HANDLERS:
        handlers = getattr(bpy.app.handlers, name, None)
        if handlers is not None and func not in handlers:
            handlers.append(func)


def _remove_handlers():
    for name, func in _HANDLERS:
        handlers = getattr(bpy.app.handlers, name, None)
        if handlers is not None and func in handlers:
            handlers.remove(func)


# --------------------------------------------------------------------------- request handling (main thread)


def _scripts_revision(items):
    return hash(tuple((i[0], i[1], i[2]) for i in items)) & 0x7FFFFFFF


def _folders():
    window = actions.window_ctx()["window"] if actions._windows() else None
    scene = window.scene if window else bpy.context.scene
    workspace = window.workspace if window else bpy.context.workspace

    def layer_collections(layer, out):
        for child in layer.children:
            out.append({"name": child.collection.name, "active": not child.hide_viewport and not child.exclude})
            layer_collections(child, out)
        return out

    view_layer = bpy.context.view_layer if window is None else window.view_layer
    result = {
        "scenes": [{"name": s.name, "active": s == scene} for s in bpy.data.scenes],
        "collections": layer_collections(view_layer.layer_collection, []) if view_layer else [],
        "cameras": [{"name": o.name, "active": o == scene.camera} for o in scene.objects if o.type == "CAMERA"],
        "workspaces": [{"name": w.name, "active": w == workspace} for w in bpy.data.workspaces],
    }
    result.update(features.folders())
    return result


def _folders_revision(folders):
    return hash(json.dumps(folders, sort_keys=True)) & 0x7FFFFFFF


def _find_layer_collection(layer, name):
    for child in layer.children:
        if child.collection.name == name:
            return child
        found = _find_layer_collection(child, name)
        if found is not None:
            return found
    return None


def _run_folder(kind, name):
    handled = features.run_folder(kind, name)
    if handled is not None:
        return handled
    window = actions.window_ctx()["window"] if actions._windows() else None
    scene = window.scene if window else bpy.context.scene
    view_layer = window.view_layer if window else bpy.context.view_layer
    if kind == "scene":
        target = bpy.data.scenes.get(name)
        if target is None or window is None:
            return False
        window.scene = target
        return True
    if kind == "workspace":
        workspace = bpy.data.workspaces.get(name)
        if workspace is None or window is None:
            return False
        window.workspace = workspace
        return True
    if kind == "collection":
        layer = _find_layer_collection(view_layer.layer_collection, name)
        if layer is None:
            return False
        if layer.exclude:
            layer.exclude = False
            layer.hide_viewport = False
        else:
            layer.hide_viewport = not layer.hide_viewport
        return True
    if kind == "camera":
        obj = scene.objects.get(name)
        if obj is None or obj.type != "CAMERA":
            return False
        scene.camera = obj
        space = actions.space3d()
        if space is not None:
            space.region_3d.view_perspective = "CAMERA"
        return True
    return False


def _handle(request):
    cmd = request.get("cmd")

    if cmd == "ping":
        return {"ok": True, "revision": _scripts_revision(scripts.collect()), "blender": bpy.app.version_string}

    if cmd == "list":
        items = scripts.collect()
        return {
            "ok": True,
            "revision": _scripts_revision(items),
            "actions": [{"id": i[0], "name": i[1], "group": i[2]} for i in items],
        }

    if cmd == "status":
        since = int(request.get("since") or 0)
        with _lock:
            seq = _state["event_seq"]
            events = [{"seq": s, "name": n} for s, n in _events if s > since]
        return {
            "ok": True,
            "status": {
                "checked": actions.checked_ids(),
                "mode": bpy.context.mode,
                "file": _project_name(),
                "blender": bpy.app.version_string,
                "errors": features.error_count(),
                "render": features.render_state(),
                "values": features.values(),
            },
            "events": events,
            "eventSeq": seq,
            "foldersRevision": _folders_revision(_folders()),
            "revision": _scripts_revision(scripts.collect()),
        }

    if cmd == "folders":
        folders = _folders()
        folders.update({"ok": True, "revision": _folders_revision(folders)})
        return folders

    if cmd == "dial":
        try:
            executed = features.turn_dial(request.get("name", ""), request.get("ticks", 0))
            if executed is None:
                return {"ok": False, "error": "unknown"}
            return {"ok": True, "executed": bool(executed)}
        except Exception as ex:
            return {"ok": True, "executed": False, "error": str(ex)}

    if cmd == "run":
        try:
            if request.get("op"):
                executed = actions.run_operator(request["op"], request.get("props", ""), bool(request.get("invoke")))
                if executed and not request.get("invoke"):
                    actions.push_undo(request["op"])
            elif request.get("folder"):
                executed = _run_folder(request["folder"], request.get("name", ""))
                if executed and request["folder"] in ("collection", "camera") or (executed and request.get("name") == "add"):
                    actions.push_undo(request["folder"])
            else:
                action_id = request.get("id", "")
                script = scripts.find(action_id) if action_id.startswith(("script.", "text.")) else None
                if script is not None:
                    scripts.run(script[3])
                    actions.push_undo(script[1])
                    executed = True
                else:
                    executed = actions.run(action_id)
                    if executed is None:
                        return {"ok": False, "error": "unknown"}
            if not executed:
                raise_event("actionFailed")
            return {"ok": True, "executed": bool(executed)}
        except Exception as ex:  # report to the plugin and as a haptic event, never break the pump
            print("Instant Actions: %s" % ex)
            raise_event("actionFailed")
            return {"ok": True, "executed": False, "error": str(ex)}

    return {"ok": False, "error": "unknown command"}


_reply_lock = threading.Lock()


def pump():
    """Executes queued requests on the main thread. Registered as a bpy.app.timers function."""
    deadline = time.monotonic() + 0.02
    while True:
        try:
            request, reply = _requests.get_nowait()
        except queue.Empty:
            break
        with _reply_lock:
            if reply["abandoned"]:
                continue  # the client gave up waiting (and may have sent the shortcut instead)
            reply["started"] = True
        try:
            reply["response"] = _handle(request)
        except Exception as ex:
            reply["response"] = {"ok": False, "error": str(ex)}
        reply["done"].set()
        if time.monotonic() > deadline:
            break
    return None if _state["stopping"] else PUMP_INTERVAL


# --------------------------------------------------------------------------- server (background thread)


def _serve(server):
    while not _state["stopping"]:
        try:
            conn, _addr = server.accept()
        except OSError:
            break
        threading.Thread(target=_connection, args=(conn,), daemon=True).start()


def _connection(conn):
    with conn:
        try:
            conn.settimeout(2.0)
            data = b""
            while b"\n" not in data and len(data) < 65536:
                chunk = conn.recv(4096)
                if not chunk:
                    break
                data += chunk
            request = json.loads(data.split(b"\n", 1)[0].decode("utf-8"))
            if not hmac.compare_digest(str(request.get("token", "")), _state["token"]):
                response = {"ok": False, "error": "bad token"}
            else:
                reply = {"done": threading.Event(), "response": None, "started": False, "abandoned": False}
                _requests.put((request, reply))
                if reply["done"].wait(REQUEST_TIMEOUT):
                    response = reply["response"]
                else:
                    with _reply_lock:
                        started = reply["started"]
                        reply["abandoned"] = not started
                    # Started: a slow action (a heavy modifier, say) is still running, so do not let the
                    # client run it a second time. Not started: Blender is blocked; it is dropped.
                    response = {"ok": True, "executed": True, "slow": True} if started else {"ok": False, "error": "busy"}
            conn.sendall((json.dumps(response) + "\n").encode("utf-8"))
        except (OSError, ValueError):
            pass


def _announce():
    try:
        _write_discovery()
    except OSError as ex:
        print("Instant Actions: cannot write discovery file: %s" % ex)


def start():
    if _state["server"] is not None:
        return
    _state["stopping"] = False
    server = socket.socket(socket.AF_INET, socket.SOCK_STREAM)
    server.bind(("127.0.0.1", 0))
    server.listen(8)
    _state["server"] = server
    _state["port"] = server.getsockname()[1]
    _state["token"] = secrets.token_hex(16)
    thread = threading.Thread(target=_serve, args=(server,), name="InstantActionsBridge", daemon=True)
    _state["thread"] = thread
    thread.start()

    _add_handlers()
    features.install_error_counter()
    if not bpy.app.timers.is_registered(pump):
        bpy.app.timers.register(pump, first_interval=PUMP_INTERVAL, persistent=True)
    # While Blender enables an add-on, bpy.data is not available yet: announce it from the main loop.
    if not bpy.app.timers.is_registered(_announce):
        bpy.app.timers.register(_announce, first_interval=0.0, persistent=True)
    print("Instant Actions: listening on 127.0.0.1:%d" % _state["port"])


def stop():
    _state["stopping"] = True
    _remove_handlers()
    features.remove_error_counter()
    if bpy.app.timers.is_registered(pump):
        bpy.app.timers.unregister(pump)
    if bpy.app.timers.is_registered(_announce):
        bpy.app.timers.unregister(_announce)
    _remove_discovery()
    server = _state["server"]
    _state["server"] = None
    _state["port"] = 0
    if server is not None:
        try:
            server.close()
        except OSError:
            pass
    # Unblock anyone still waiting.
    while True:
        try:
            _request, reply = _requests.get_nowait()
        except queue.Empty:
            break
        reply["response"] = {"ok": False, "error": "stopping"}
        reply["done"].set()


def is_running():
    return _state["server"] is not None


def describe():
    if not is_running():
        return "Not connected (server stopped)"
    return "Listening on 127.0.0.1:%d for the Instant Actions Logi plugin" % _state["port"]


atexit.register(_remove_discovery)
