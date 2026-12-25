namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;

    // Plugin-level logic: owns the bridge to the running Blender instances and the haptic events.
    public class InstantActionsBlenderPlugin : Plugin
    {
        // Hybrid: actions fall back to Blender's default keyboard shortcuts when the add-on is not installed.
        public override Boolean UsesApplicationApiOnly => false;

        // Application plugin: linked to Blender (see BlenderApplication / applicationPatterns).
        public override Boolean HasNoApplication => false;

        // Haptic events for MX Master 4 (waveforms: package/events/extra/eventMapping.yaml, changeable in Options+).
        private static readonly (String Name, String DisplayName, String Description)[] HapticEvents =
        {
            ("renderComplete", "Render finished", "Blender finished rendering an image or animation"),
            ("renderCancelled", "Render cancelled", "A render was cancelled or failed"),
            ("bakeComplete", "Bake finished", "Blender finished baking"),
            ("fileSaved", "File saved", "The .blend file was saved"),
            ("actionFailed", "Action failed", "An action from the Actions Ring could not run in Blender"),
        };

        private readonly Object _bridgeLock = new Object();
        private ActionRunner _runner;
        private BlenderBridge _bridge;

        // Created lazily: commands may be loaded before or after Plugin.Load().
        internal BlenderBridge Bridge
        {
            get
            {
                lock (this._bridgeLock)
                {
                    return this._bridge ??= new BlenderBridge(this.GetPluginDataDirectory());
                }
            }
        }

        internal ActionRunner Runner
        {
            get
            {
                lock (this._bridgeLock)
                {
                    return this._runner ??= new ActionRunner(this);
                }
            }
        }

        public InstantActionsBlenderPlugin()
        {
            PluginLog.Init(this.Log);
        }

        public override void Load()
        {
            foreach (var (name, displayName, description) in HapticEvents)
            {
                this.PluginEvents.AddEvent(name, this.Localize(displayName), this.Localize(description));
            }

            this.Bridge.BlenderEvent += this.OnBlenderEvent;
            this.Bridge.Start();
        }

        public override void Unload()
        {
            lock (this._bridgeLock)
            {
                if (this._bridge != null)
                {
                    this._bridge.BlenderEvent -= this.OnBlenderEvent;
                    this._bridge.Dispose();
                    this._bridge = null;
                }
            }
        }

        private void OnBlenderEvent(String name)
        {
            foreach (var (eventName, _, _) in HapticEvents)
            {
                if (eventName == name)
                {
                    this.PluginEvents.RaiseEvent(name);
                    return;
                }
            }
        }
    }
}
