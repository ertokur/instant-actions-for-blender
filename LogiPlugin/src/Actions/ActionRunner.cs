namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Threading.Tasks;

    // Runs catalog actions: through the Instant Actions add-on when it is reachable, otherwise as the
    // default keyboard shortcut of the running Blender version. Shared by the buttons and the dials.
    //
    // Interactive actions (menus, pies, modal tools) use the shortcut while Blender is in front, so they
    // open at the mouse cursor like a key press would.
    internal sealed class ActionRunner
    {
        private static readonly TimeSpan HintInterval = TimeSpan.FromSeconds(5);

        private readonly InstantActionsBlenderPlugin _plugin;
        private BlenderVersion _version = BlenderVersion.Default;
        private DateTime _lastHint = DateTime.MinValue;

        public ActionRunner(InstantActionsBlenderPlugin plugin) => this._plugin = plugin;

        // Shortcuts (and so the grey icons) differ between Blender versions.
        public event Action VersionChanged;

        public BlenderVersion Version => this._version;

        public void RefreshVersion()
        {
            var version = this._plugin.Bridge.CurrentBlenderVersion();
            if (!version.Equals(this._version))
            {
                this._version = version;
                this.VersionChanged?.Invoke();
            }
        }

        // False when nothing was done.
        public async Task<Boolean> RunAsync(CatalogAction action)
        {
            try
            {
                var bridge = this._plugin.Bridge;
                this.RefreshVersion();

                var shortcut = action.ShortcutFor(this._version);
                var inFront = bridge.IsBlenderInFront();

                if (action.Interactive && inFront && shortcut != null)
                {
                    return this.SendShortcut(action, shortcut);
                }

                var result = await bridge.TryRunActionAsync(action.Id);
                if (result == true)
                {
                    return true;
                }

                // null: no add-on (or the add-on does not know this action) -> shortcut.
                // false: the add-on could not run it here; the shortcut may still work for the area
                // under the mouse cursor, so try it while Blender is in front.
                if (result == null || inFront)
                {
                    return this.SendShortcut(action, shortcut);
                }

                this.ShowHint(action.Name);
                return false;
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Running '{action.Id}' failed");
                return false;
            }
        }

        // Tells the user why nothing happened (a system notification), at most every few seconds.
        public void ShowHint(String title)
        {
            var now = DateTime.UtcNow;
            if (now - this._lastHint < HintInterval)
            {
                return;
            }

            this._lastHint = now;
            var text = this._plugin.Bridge.Status.Connected
                ? "This action is not available in Blender right now (for example in this mode or editor)."
                : "Install the Instant Actions add-on in Blender to use this action.";
            this._plugin.NativeApi?.GetNativeGui()?.ShowBalloonTip(this._plugin.Localize(title), this._plugin.Localize(text), BalloonTipIcon.Info);
        }

        private Boolean SendShortcut(CatalogAction action, String shortcut)
        {
            if (shortcut == null)
            {
                PluginLog.Info($"'{action.Name}' has no default shortcut in Blender {this._version} and did not run through the add-on.");
                this.ShowHint(action.Name);
                return false;
            }

            if (!Shortcut.TryParse(shortcut, out var key, out var modifiers))
            {
                PluginLog.Warning($"Cannot parse shortcut '{shortcut}' of '{action.Id}'");
                return false;
            }

            PluginLog.Verbose($"Sending {shortcut} for '{action.Id}' (Blender {this._version})");
            this._plugin.ClientApplication.SendKeyboardShortcut(key, modifiers);
            return true;
        }
    }
}
