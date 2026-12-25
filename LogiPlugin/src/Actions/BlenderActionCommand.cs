namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;

    // The standard Blender actions (BlenderCatalog), one parameter per action.
    //
    // Hybrid execution:
    //  * Instant Actions add-on reachable -> the action runs through Blender's Python API (works while
    //    Blender is in the background, buttons show live state);
    //  * otherwise -> the default keyboard shortcut of the running Blender version is sent.
    // Interactive actions (menus, pies, modal tools) use the shortcut while Blender is in front, so they
    // open at the mouse cursor like a key press would.
    public class BlenderActionCommand : PluginDynamicCommand
    {
        private static readonly TimeSpan HintInterval = TimeSpan.FromSeconds(5);

        private BlenderVersion _version = BlenderVersion.Default;
        private DateTime _lastHint = DateTime.MinValue;

        public BlenderActionCommand()
            : base()
        {
            this.DisplayName = "Blender Action";
            this.GroupName = "Instant Actions";

            foreach (var action in BlenderCatalog.All)
            {
                var parameter = this.AddParameter(action.Id, action.Name, action.DisplayGroup);
                parameter.Description = Describe(action);
            }
        }

        private BlenderBridge Bridge => (this.Plugin as InstantActionsBlenderPlugin)?.Bridge;

        protected override Boolean OnLoad()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.StatusChanged += this.OnStatusChanged;
                this._version = bridge.CurrentBlenderVersion();
            }

            this.Plugin.Localization.LanguageChanged += this.OnLanguageChanged;
            return true;
        }

        protected override Boolean OnUnload()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.StatusChanged -= this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        protected override void RunCommand(String actionParameter)
        {
            if (BlenderCatalog.TryGet(actionParameter, out var action))
            {
                _ = this.RunAsync(action);
            }
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (!BlenderCatalog.TryGet(actionParameter, out var action))
            {
                return actionParameter;
            }

            return action.State == StateKind.Play && this.Bridge?.Status.IsChecked(action.Id) == true ? this.Plugin.Localize("Pause") : this.Plugin.Localize(action.Name);
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (!BlenderCatalog.TryGet(actionParameter, out var action))
            {
                return base.GetCommandImage(actionParameter, imageSize);
            }

            var status = this.Bridge?.Status ?? BlenderStatus.Disconnected;
            var icon = action.Icon;
            var color = IconRenderer.Normal;
            var on = status.IsChecked(action.Id);

            switch (action.State)
            {
                case StateKind.Play when on:
                    icon = "player-pause";
                    color = IconRenderer.Active;
                    break;
                case StateKind.Record when on:
                    color = IconRenderer.Danger;
                    break;
                case StateKind.Checked when on:
                    color = IconRenderer.Active;
                    break;
            }

            // Grey when it can neither reach the add-on nor fall back to a shortcut.
            if (!status.Connected && action.NeedsAddon(this._version))
            {
                color = IconRenderer.Dim;
            }

            // Without a state to show, Options+ draws the symbol from package/actionsymbols itself,
            // in the colours of its current theme, like the standard actions.
            return color == IconRenderer.Normal
                ? base.GetCommandImage(actionParameter, imageSize)
                : IconRenderer.Render(icon, color, imageSize) ?? base.GetCommandImage(actionParameter, imageSize);
        }

        private async Task RunAsync(CatalogAction action)
        {
            try
            {
                var bridge = this.Bridge;
                if (bridge == null)
                {
                    return;
                }

                var version = bridge.CurrentBlenderVersion();
                if (!version.Equals(this._version))
                {
                    this._version = version;
                    this.ActionImageChanged(); // shortcuts (and so the grey icons) differ between versions
                }

                var shortcut = action.ShortcutFor(this._version);
                var inFront = bridge.IsBlenderInFront();

                if (action.Interactive && inFront && shortcut != null)
                {
                    this.SendShortcut(action, shortcut);
                    return;
                }

                var result = await bridge.TryRunActionAsync(action.Id);
                if (result == true)
                {
                    return;
                }

                // null: no add-on (or the add-on does not know this action) -> shortcut.
                // false: the add-on could not run it here; the shortcut may still work for the area
                // under the mouse cursor, so try it while Blender is in front.
                if (result == null || inFront)
                {
                    this.SendShortcut(action, shortcut);
                }
                else
                {
                    this.ShowHint(action);
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, $"Running '{action.Id}' failed");
            }
        }

        private void SendShortcut(CatalogAction action, String shortcut)
        {
            if (shortcut == null)
            {
                PluginLog.Info($"'{action.Name}' has no default shortcut in Blender {this._version} and did not run through the add-on.");
                this.ShowHint(action);
                return;
            }

            if (!Shortcut.TryParse(shortcut, out var key, out var modifiers))
            {
                PluginLog.Warning($"Cannot parse shortcut '{shortcut}' of '{action.Id}'");
                return;
            }

            PluginLog.Verbose($"Sending {shortcut} for '{action.Id}' (Blender {this._version})");
            this.Plugin.ClientApplication.SendKeyboardShortcut(key, modifiers);
        }

        // Tells the user why nothing happened (a Windows notification).
        private void ShowHint(CatalogAction action)
        {
            var now = DateTime.UtcNow;
            if (now - this._lastHint < HintInterval)
            {
                return;
            }

            this._lastHint = now;
            var text = this.Bridge?.Status.Connected == true
                ? "This action is not available in Blender right now (for example in this mode or editor)."
                : "Install the Instant Actions add-on in Blender to use this action.";
            this.NativeApi?.GetNativeGui()?.ShowBalloonTip(this.Plugin.Localize(action.Name), this.Plugin.Localize(text), BalloonTipIcon.Info);
        }

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.ActionImageChanged();

        private void OnStatusChanged()
        {
            foreach (var action in BlenderCatalog.All)
            {
                if (action.State != StateKind.None || action.NeedsAddon(this._version))
                {
                    this.ActionImageChanged(action.Id);
                }
            }
        }

        private static String Describe(CatalogAction action)
        {
            var parts = new List<String>();
            var oldest = Shortcut.ForVersion(action.Keys, new BlenderVersion(3, 6));
            var newest = Shortcut.ForVersion(action.Keys, BlenderVersion.Default);

            if (oldest == newest)
            {
                parts.Add(oldest == null ? "No default shortcut: needs the Instant Actions add-on." : $"Shortcut: {oldest}.");
            }
            else
            {
                // "Up;5.0=Down" -> "Blender 3.6: Up, 5.0+: Down"
                var segments = action.Keys.Split(';');
                var text = new List<String> { $"Blender 3.6: {(segments[0] == "-" ? "add-on only" : segments[0])}" };
                for (var i = 1; i < segments.Length; i++)
                {
                    var eq = segments[i].IndexOf('=');
                    text.Add($"{segments[i][..eq]}+: {segments[i][(eq + 1)..]}");
                }

                parts.Add(String.Join(", ", text) + ".");
            }

            if (action.State != StateKind.None)
            {
                parts.Add("With the add-on the button shows the current state.");
            }

            return String.Join(" ", parts);
        }
    }
}
