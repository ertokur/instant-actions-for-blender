namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;
    using System.Net;
    using System.Net.Sockets;
    using System.Runtime.InteropServices;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;

    // Finds running Blenders with the Instant Actions add-on (discovery files), keeps the list of your
    // script actions up to date and forwards "run" requests.
    //
    // Cost when idle:
    //   * no Blender with the add-on -> one directory listing every PollInterval, no sockets;
    //   * Blender running            -> one tiny "ping" per Blender per PollInterval; the script list is
    //                                   only downloaded when the add-on reports a new revision.
    internal sealed partial class BlenderBridge : IDisposable
    {
        private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);
        private const Int32 ConnectTimeoutMs = 300;
        private const Int32 IoTimeoutMs = 1500;

        private static readonly TimeSpan PackageScanInterval = TimeSpan.FromSeconds(30);

        private static readonly String LocalAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        private readonly String _instancesDir = Path.Combine(LocalAppData, "InstantActionsBlender", "instances");

        // Blender from the Microsoft Store is an MSIX package: Windows redirects its writes to
        // %LOCALAPPDATA% into %LOCALAPPDATA%\Packages\<package>\LocalCache\Local.
        private String[] _packageInstanceDirs = Array.Empty<String>();
        private DateTime _lastPackageScan = DateTime.MinValue;

        private readonly String _cacheFile;
        private readonly Object _lock = new Object();
        private readonly Dictionary<Int32, BlenderInstance> _instances = new Dictionary<Int32, BlenderInstance>();

        // Last known script actions (persisted), so assigned actions survive while Blender is closed.
        private List<ScriptAction> _actions = new List<ScriptAction>();

        private Timer _timer;
        private Int32 _polling;
        private Int32 _lastForegroundPid;
        private Int32 _lastFileCount = -1;

        public event Action ActionsChanged;

        public BlenderBridge(String pluginDataDirectory)
        {
            Directory.CreateDirectory(pluginDataDirectory);
            this._cacheFile = Path.Combine(pluginDataDirectory, "scripts-cache.json");
            this.LoadCache();
        }

        public void Start()
        {
            PluginLog.Info($"Watching for Blender in {this._instancesDir} (and Microsoft Store package folders)");
            this._timer = new Timer(_ => this.Poll(), null, TimeSpan.Zero, PollInterval);
            this.StartStatusLoop();
        }

        public void Dispose()
        {
            this._timer?.Dispose();
            this._timer = null;
            this.StopStatusLoop();
        }

        public IReadOnlyList<ScriptAction> GetActions()
        {
            lock (this._lock)
            {
                return this._actions.ToList();
            }
        }

        public Boolean TryGetAction(String id, out ScriptAction action)
        {
            lock (this._lock)
            {
                action = this._actions.FirstOrDefault(a => a.Id == id);
                return action != null;
            }
        }

        // ------------------------------------------------------------------ polling

        private void Poll()
        {
            if (Interlocked.Exchange(ref this._polling, 1) == 1)
            {
                return;
            }

            try
            {
                var files = this.GetDiscoveryFiles();

                Boolean knownInstances;
                lock (this._lock)
                {
                    knownInstances = this._instances.Count > 0;
                }

                if (files.Length != this._lastFileCount)
                {
                    this._lastFileCount = files.Length;
                    PluginLog.Info($"Discovery files: {files.Length}");
                }

                if (files.Length == 0 && !knownInstances)
                {
                    return; // no Blender with the add-on: nothing else to do
                }

                var alive = new HashSet<Int32>();
                var changed = false;

                foreach (var file in files)
                {
                    if (!Int32.TryParse(Path.GetFileNameWithoutExtension(file), out var pid))
                    {
                        continue;
                    }

                    if (!IsBlenderProcessAlive(pid))
                    {
                        TryDelete(file); // stale file of a crashed Blender
                        continue;
                    }

                    var instance = this.GetOrReadInstance(pid, file);
                    if (instance == null)
                    {
                        continue;
                    }

                    alive.Add(pid);
                    changed |= this.RefreshInstance(instance);
                }

                lock (this._lock)
                {
                    foreach (var pid in this._instances.Keys.Where(p => !alive.Contains(p)).ToList())
                    {
                        this._instances.Remove(pid);
                    }
                }

                var foreground = GetForegroundProcessId();
                if (alive.Contains(foreground))
                {
                    this._lastForegroundPid = foreground;
                }

                if (changed)
                {
                    this.SaveCache();
                    this.ActionsChanged?.Invoke();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Polling Blender instances failed");
            }
            finally
            {
                Interlocked.Exchange(ref this._polling, 0);
            }
        }

        private String[] GetDiscoveryFiles()
        {
            if (DateTime.UtcNow - this._lastPackageScan > PackageScanInterval)
            {
                this._lastPackageScan = DateTime.UtcNow;
                try
                {
                    var packages = Path.Combine(LocalAppData, "Packages");
                    this._packageInstanceDirs = Directory.Exists(packages)
                        ? Directory.GetDirectories(packages, "*Blender*")
                            .Select(d => Path.Combine(d, "LocalCache", "Local", "InstantActionsBlender", "instances"))
                            .ToArray()
                        : Array.Empty<String>();
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
                {
                    this._packageInstanceDirs = Array.Empty<String>();
                }
            }

            return new[] { this._instancesDir }
                .Concat(this._packageInstanceDirs)
                .Where(Directory.Exists)
                .SelectMany(d => Directory.GetFiles(d, "*.json"))
                .ToArray();
        }

        private BlenderInstance GetOrReadInstance(Int32 pid, String file)
        {
            var writeTime = File.GetLastWriteTimeUtc(file);

            lock (this._lock)
            {
                if (this._instances.TryGetValue(pid, out var known) && known.FileTime == writeTime)
                {
                    return known;
                }
            }

            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                var root = doc.RootElement;
                var instance = new BlenderInstance
                {
                    Pid = pid,
                    Port = root.GetProperty("port").GetInt32(),
                    Token = root.GetProperty("token").GetString(),
                    Project = root.TryGetProperty("project", out var p) ? p.GetString() : pid.ToString(),
                    Version = root.TryGetProperty("blender", out var v) ? BlenderVersion.Parse(v.GetString()) : null,
                    FileTime = writeTime,
                };

                lock (this._lock)
                {
                    if (this._instances.TryGetValue(pid, out var previous) && previous.Port == instance.Port)
                    {
                        // Same session, only the open file changed: keep the sync state.
                        instance.Revision = previous.Revision;
                        instance.LastEventSeq = previous.LastEventSeq;
                        instance.FoldersRevision = previous.FoldersRevision;
                    }

                    this._instances[pid] = instance;
                }

                PluginLog.Info($"Found Blender {instance.Version} '{instance.Project}' (pid {pid}, port {instance.Port})");
                return instance;
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Cannot read discovery file {file}");
                return null;
            }
        }

        // Returns true when the script action list changed.
        private Boolean RefreshInstance(BlenderInstance instance)
        {
            var pong = Request(instance, new Dictionary<String, Object> { ["cmd"] = "ping" });
            if (pong == null || !IsOk(pong.Value))
            {
                return false;
            }

            var revision = pong.Value.TryGetProperty("revision", out var r) ? r.GetInt64() : -1;
            if (revision == instance.Revision)
            {
                return false;
            }

            var list = Request(instance, new Dictionary<String, Object> { ["cmd"] = "list" });
            if (list == null || !IsOk(list.Value))
            {
                return false;
            }

            var actions = list.Value.GetProperty("actions").Deserialize<List<ScriptAction>>() ?? new List<ScriptAction>();
            instance.Revision = list.Value.TryGetProperty("revision", out var lr) ? lr.GetInt64() : revision;

            lock (this._lock)
            {
                // Keep actions of other files/sessions too (assigned buttons stay valid), newest first.
                var merged = actions.Concat(this._actions.Where(a => actions.All(n => n.Id != a.Id)))
                    .OrderBy(a => a.Group, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var differs = merged.Count != this._actions.Count || merged.Where((a, i) => !a.SameAs(this._actions[i])).Any();
                this._actions = merged;
                if (differs)
                {
                    PluginLog.Info($"Blender script actions: {merged.Count}");
                }

                return differs;
            }
        }

        private BlenderInstance PickTarget()
        {
            var foreground = GetForegroundProcessId();

            lock (this._lock)
            {
                if (this._instances.TryGetValue(foreground, out var fg))
                {
                    this._lastForegroundPid = foreground;
                    return fg;
                }

                return this._instances.TryGetValue(this._lastForegroundPid, out var last)
                    ? last
                    : this._instances.Values.FirstOrDefault();
            }
        }

        // ------------------------------------------------------------------ transport

        private static JsonElement? Request(BlenderInstance instance, Dictionary<String, Object> payload)
        {
            try
            {
                payload["token"] = instance.Token;

                using var client = new TcpClient();
                if (!client.ConnectAsync(IPAddress.Loopback, instance.Port).Wait(ConnectTimeoutMs))
                {
                    return null;
                }

                client.SendTimeout = IoTimeoutMs;
                client.ReceiveTimeout = IoTimeoutMs;
                client.NoDelay = true;

                using var stream = client.GetStream();
                var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload) + "\n");
                stream.Write(bytes, 0, bytes.Length);

                using var reader = new StreamReader(stream, new UTF8Encoding(false));
                var line = reader.ReadLine();
                if (String.IsNullOrEmpty(line))
                {
                    return null;
                }

                using var doc = JsonDocument.Parse(line);
                return doc.RootElement.Clone();
            }
            catch (Exception ex) when (ex is IOException || ex is SocketException || ex is AggregateException || ex is JsonException)
            {
                return null;
            }
        }

        private static Boolean IsOk(JsonElement response) =>
            response.TryGetProperty("ok", out var ok) && ok.ValueKind == JsonValueKind.True;

        // ------------------------------------------------------------------ cache

        private void LoadCache()
        {
            try
            {
                if (File.Exists(this._cacheFile))
                {
                    this._actions = JsonSerializer.Deserialize<List<ScriptAction>>(File.ReadAllText(this._cacheFile)) ?? new List<ScriptAction>();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Cannot read the script action cache");
            }
        }

        private void SaveCache()
        {
            try
            {
                String json;
                lock (this._lock)
                {
                    json = JsonSerializer.Serialize(this._actions, new JsonSerializerOptions { WriteIndented = true });
                }

                File.WriteAllText(this._cacheFile, json);
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Cannot write the script action cache");
            }
        }

        // ------------------------------------------------------------------ helpers

        internal static Boolean IsBlenderProcess(Process process) =>
            process.ProcessName.Equals("blender", StringComparison.OrdinalIgnoreCase);

        private static Boolean IsBlenderProcessAlive(Int32 pid)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                // Guard against PID reuse by an unrelated process.
                return !process.HasExited && IsBlenderProcess(process);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static void TryDelete(String file)
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        internal static Int32 GetForegroundProcessId()
        {
            if (!OperatingSystem.IsWindows())
            {
                return 0;
            }

            var hwnd = NativeMethods.GetForegroundWindow();
            if (hwnd == IntPtr.Zero)
            {
                return 0;
            }

            NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
            return (Int32)pid;
        }

        private sealed class BlenderInstance
        {
            public Int32 Pid;
            public Int32 Port;
            public String Token;
            public String Project;
            public BlenderVersion? Version;
            public DateTime FileTime;
            public Int64 Revision = -1;
            public Int64 LastEventSeq = -1; // -1: not synced yet (old events are skipped, not replayed)
            public Int64 FoldersRevision = -1;
        }

        private static class NativeMethods
        {
            [DllImport("user32.dll")]
            public static extern IntPtr GetForegroundWindow();

            [DllImport("user32.dll")]
            public static extern UInt32 GetWindowThreadProcessId(IntPtr hWnd, out UInt32 processId);
        }
    }
}
