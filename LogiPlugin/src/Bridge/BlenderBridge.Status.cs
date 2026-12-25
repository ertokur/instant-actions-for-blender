namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    // Live Blender state reported by the add-on.
    internal sealed class BlenderStatus
    {
        public static BlenderStatus Disconnected { get; } = new BlenderStatus();

        public Boolean Connected { get; init; }

        public String Mode { get; init; } = "";

        public String File { get; init; } = "";

        public IReadOnlySet<String> Checked { get; init; } = new HashSet<String>();

        // Python errors (tracebacks) since the counter was last reset.
        public Int32 Errors { get; init; }

        // idle | rendering | done | failed
        public String Render { get; init; } = "idle";

        // Values shown next to the dials ("proportional", "lens", "views", "frame").
        public IReadOnlyDictionary<String, String> Values { get; init; } = new Dictionary<String, String>();

        public Boolean IsChecked(String actionId) => actionId != null && this.Checked.Contains(actionId);

        public Boolean SameAs(BlenderStatus other) =>
            other != null && this.Connected == other.Connected && this.Mode == other.Mode && this.File == other.File
            && this.Checked.SetEquals(other.Checked) && this.Errors == other.Errors && this.Render == other.Render
            && this.Values.Count == other.Values.Count && this.Values.All(v => other.Values.TryGetValue(v.Key, out var o) && o == v.Value);
    }

    // Id: what a press sends back (a file path for recent and favorite files); the name otherwise.
    internal sealed record FolderItem(String Name, Boolean Active, String Id);

    // Status polling, Blender events (haptics), folder contents and synchronous runs.
    // Polls ~3x per second while Blender is in front and ~1x per second otherwise; nothing at all while
    // no Blender with the add-on is running.
    internal sealed partial class BlenderBridge
    {
        public static readonly String[] FolderKinds = { "scenes", "collections", "cameras", "workspaces", "recent", "favorites", "views" };

        private Timer _statusTimer;
        private Int32 _statusBusy;
        private Int32 _statusTick;
        private BlenderVersion? _lastProcessVersion;
        private Dictionary<String, IReadOnlyList<FolderItem>> _folders = new Dictionary<String, IReadOnlyList<FolderItem>>();

        public BlenderStatus Status { get; private set; } = BlenderStatus.Disconnected;

        public event Action StatusChanged;

        public event Action<String> BlenderEvent;

        public event Action FoldersChanged;

        public IReadOnlyList<FolderItem> GetFolder(String kind)
        {
            lock (this._lock)
            {
                return this._folders.TryGetValue(kind, out var items) ? items : Array.Empty<FolderItem>();
            }
        }

        // Runs a catalog action or a script through the add-on. True: executed; false: Blender could
        // not run it here (wrong mode, nothing selected...); null: no add-on reachable or unknown id.
        public Task<Boolean?> TryRunActionAsync(String actionId) =>
            this.RunAsync(new Dictionary<String, Object> { ["cmd"] = "run", ["id"] = actionId });

        public Task<Boolean?> TryRunOperatorAsync(String idname, String properties, Boolean invoke) =>
            this.RunAsync(new Dictionary<String, Object> { ["cmd"] = "run", ["op"] = idname, ["props"] = properties ?? "", ["invoke"] = invoke });

        // kind: scene | collection | camera | workspace | recent | favorites | views; name: the item's id
        public Task<Boolean?> TryRunFolderItemAsync(String kind, String name) =>
            this.RunAsync(new Dictionary<String, Object> { ["cmd"] = "run", ["folder"] = kind, ["name"] = name });

        // A dial whose value only Blender can change (see features.DIALS in the add-on).
        public Task<Boolean?> TryTurnDialAsync(String name, Int32 ticks) =>
            this.RunAsync(new Dictionary<String, Object> { ["cmd"] = "dial", ["name"] = name, ["ticks"] = ticks });

        public Boolean IsBlenderInFront()
        {
            var pid = GetForegroundProcessId();
            if (pid <= 0)
            {
                return false;
            }

            try
            {
                using var process = Process.GetProcessById(pid);
                return IsBlenderProcess(process);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                return false;
            }
        }

        // Version of the Blender the keys go to: the connected one, else the Blender process in front
        // (or the last one seen), read from blender.exe.
        public BlenderVersion CurrentBlenderVersion()
        {
            var target = this.PickTarget();
            if (target?.Version is BlenderVersion connected)
            {
                return connected;
            }

            var foreground = VersionOfBlenderProcess(GetForegroundProcessId());
            if (foreground != null)
            {
                this._lastProcessVersion = foreground;
                return foreground.Value;
            }

            if (this._lastProcessVersion == null)
            {
                foreach (var process in Process.GetProcessesByName("blender"))
                {
                    using (process)
                    {
                        var version = VersionOfBlenderProcess(process.Id);
                        if (version != null)
                        {
                            this._lastProcessVersion = version;
                            break;
                        }
                    }
                }
            }

            return this._lastProcessVersion ?? BlenderVersion.Default;
        }

        private void StartStatusLoop()
        {
            this._statusTimer = new Timer(_ => this.StatusTick(force: false), null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(300));
        }

        private void StopStatusLoop()
        {
            this._statusTimer?.Dispose();
            this._statusTimer = null;
        }

        private async Task<Boolean?> RunAsync(Dictionary<String, Object> payload)
        {
            var result = await Task.Run<Boolean?>(() =>
            {
                var target = this.PickTarget();
                if (target == null)
                {
                    return null;
                }

                var response = Request(target, payload);
                if (response == null || !IsOk(response.Value))
                {
                    return null;
                }

                if (response.Value.TryGetProperty("error", out var error))
                {
                    PluginLog.Info($"Blender: {error.GetString()}");
                }

                return response.Value.TryGetProperty("executed", out var executed) && executed.ValueKind == JsonValueKind.True;
            });

            this.KickStatus();
            return result;
        }

        // Refresh the buttons right after a press instead of waiting for the next poll.
        private void KickStatus() => ThreadPool.QueueUserWorkItem(_ =>
        {
            Thread.Sleep(150);
            this.StatusTick(force: true);
        });

        private void StatusTick(Boolean force)
        {
            if (Interlocked.Exchange(ref this._statusBusy, 1) == 1)
            {
                return;
            }

            try
            {
                var target = this.PickTarget();
                if (target == null)
                {
                    this.Publish(BlenderStatus.Disconnected);
                    return;
                }

                var inFront = GetForegroundProcessId() == target.Pid;
                if (!force && !inFront && ++this._statusTick % 3 != 0)
                {
                    return;
                }

                var response = Request(target, new Dictionary<String, Object>
                {
                    ["cmd"] = "status",
                    ["since"] = Math.Max(0, target.LastEventSeq),
                });

                if (response == null || !IsOk(response.Value))
                {
                    return;
                }

                var root = response.Value;
                this.HandleEvents(target, root);
                this.HandleFolders(target, root);
                this.Publish(ParseStatus(root));
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Status poll failed");
            }
            finally
            {
                Interlocked.Exchange(ref this._statusBusy, 0);
            }
        }

        private void HandleEvents(BlenderInstance target, JsonElement root)
        {
            var seq = root.TryGetProperty("eventSeq", out var s) ? s.GetInt64() : 0;
            if (target.LastEventSeq < 0)
            {
                target.LastEventSeq = seq; // first contact: do not replay old events
                return;
            }

            if (root.TryGetProperty("events", out var events) && events.ValueKind == JsonValueKind.Array)
            {
                foreach (var e in events.EnumerateArray())
                {
                    if (e.GetProperty("seq").GetInt64() > target.LastEventSeq)
                    {
                        var name = e.GetProperty("name").GetString();
                        PluginLog.Info($"Blender event: {name}");
                        this.BlenderEvent?.Invoke(name);
                    }
                }
            }

            target.LastEventSeq = Math.Max(target.LastEventSeq, seq);
        }

        private void HandleFolders(BlenderInstance target, JsonElement root)
        {
            var revision = root.TryGetProperty("foldersRevision", out var r) ? r.GetInt64() : -1;
            if (revision == target.FoldersRevision)
            {
                return;
            }

            var response = Request(target, new Dictionary<String, Object> { ["cmd"] = "folders" });
            if (response == null || !IsOk(response.Value))
            {
                return;
            }

            var folders = new Dictionary<String, IReadOnlyList<FolderItem>>();
            foreach (var kind in FolderKinds)
            {
                var items = new List<FolderItem>();
                if (response.Value.TryGetProperty(kind, out var array) && array.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in array.EnumerateArray())
                    {
                        var name = item.GetProperty("name").GetString();
                        items.Add(new FolderItem(
                            name,
                            item.TryGetProperty("active", out var a) && a.ValueKind == JsonValueKind.True,
                            item.TryGetProperty("id", out var id) ? id.GetString() : name));
                    }
                }

                folders[kind] = items;
            }

            target.FoldersRevision = response.Value.TryGetProperty("revision", out var fr) ? fr.GetInt64() : revision;
            lock (this._lock)
            {
                this._folders = folders;
            }

            this.FoldersChanged?.Invoke();
        }

        private static BlenderStatus ParseStatus(JsonElement root)
        {
            if (!root.TryGetProperty("status", out var status) || status.ValueKind != JsonValueKind.Object)
            {
                return new BlenderStatus { Connected = true };
            }

            var checkedIds = new HashSet<String>();
            if (status.TryGetProperty("checked", out var list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (var id in list.EnumerateArray())
                {
                    checkedIds.Add(id.GetString());
                }
            }

            var values = new Dictionary<String, String>();
            if (status.TryGetProperty("values", out var v) && v.ValueKind == JsonValueKind.Object)
            {
                foreach (var property in v.EnumerateObject())
                {
                    values[property.Name] = property.Value.GetString();
                }
            }

            return new BlenderStatus
            {
                Connected = true,
                Mode = status.TryGetProperty("mode", out var mode) ? mode.GetString() : "",
                File = status.TryGetProperty("file", out var file) ? file.GetString() : "",
                Checked = checkedIds,
                Errors = status.TryGetProperty("errors", out var errors) && errors.ValueKind == JsonValueKind.Number ? errors.GetInt32() : 0,
                Render = status.TryGetProperty("render", out var render) ? render.GetString() : "idle",
                Values = values,
            };
        }

        private void Publish(BlenderStatus status)
        {
            if (status.SameAs(this.Status))
            {
                return;
            }

            var wasConnected = this.Status.Connected;
            this.Status = status;
            if (wasConnected && !status.Connected)
            {
                lock (this._lock)
                {
                    this._folders = new Dictionary<String, IReadOnlyList<FolderItem>>();
                }

                this.FoldersChanged?.Invoke();
            }

            this.StatusChanged?.Invoke();
        }

        private static BlenderVersion? VersionOfBlenderProcess(Int32 pid)
        {
            if (pid <= 0)
            {
                return null;
            }

            try
            {
                using var process = Process.GetProcessById(pid);
                if (!IsBlenderProcess(process))
                {
                    return null;
                }

                var path = process.MainModule?.FileName;
                return path == null ? null : BlenderVersion.FromExecutable(path);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception)
            {
                return null;
            }
        }
    }
}
