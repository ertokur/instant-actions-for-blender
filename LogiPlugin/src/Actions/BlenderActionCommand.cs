namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;

    // The standard Blender actions (BlenderCatalog), one parameter per action. They run through the
    // Instant Actions add-on when it is reachable (live state on the buttons), otherwise as Blender's
    // default shortcut (see ActionRunner).
    public class BlenderActionCommand : PluginDynamicCommand
    {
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

        private ActionRunner Runner => (this.Plugin as InstantActionsBlenderPlugin)?.Runner;

        protected override Boolean OnLoad()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.StatusChanged += this.OnStatusChanged;
                this.Runner.RefreshVersion();
                this.Runner.VersionChanged += this.OnVersionChanged;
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
                this.Runner.VersionChanged -= this.OnVersionChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        protected override void RunCommand(String actionParameter)
        {
            if (BlenderCatalog.TryGet(actionParameter, out var action))
            {
                _ = this.Runner?.RunAsync(action);
            }
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (!BlenderCatalog.TryGet(actionParameter, out var action))
            {
                return actionParameter;
            }

            var status = this.Bridge?.Status ?? BlenderStatus.Disconnected;
            return action.State switch
            {
                StateKind.Play when status.IsChecked(action.Id) => this.Plugin.Localize("Pause"),
                StateKind.Errors when status.Connected => $"{this.Plugin.Localize("Errors")}: {status.Errors}",
                StateKind.RenderStatus when status.Render == "rendering" => this.Plugin.Localize("Rendering..."),
                StateKind.RenderStatus when status.Render == "done" => this.Plugin.Localize("Render Done"),
                StateKind.RenderStatus when status.Render == "failed" => this.Plugin.Localize("Render Failed"),
                _ => this.Plugin.Localize(action.Name),
            };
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
            var badge = 0;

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
                case StateKind.RenderStatus when status.Render == "rendering":
                    icon = "progress";
                    color = IconRenderer.Warning;
                    break;
                case StateKind.RenderStatus when status.Render == "done":
                    icon = "circle-check";
                    color = IconRenderer.Success;
                    break;
                case StateKind.RenderStatus when status.Render == "failed":
                    icon = "circle-x";
                    color = IconRenderer.Danger;
                    break;
                case StateKind.Errors when status.Errors > 0:
                    color = IconRenderer.Danger;
                    badge = status.Errors;
                    break;
            }

            // Grey when it can neither reach the add-on nor fall back to a shortcut.
            if (!status.Connected && action.NeedsAddon(this.Runner?.Version ?? BlenderVersion.Default))
            {
                color = IconRenderer.Dim;
            }

            // Without a state to show, Options+ draws the symbol from package/actionsymbols itself,
            // in the colours of its current theme, like the standard actions.
            return color == IconRenderer.Normal
                ? base.GetCommandImage(actionParameter, imageSize)
                : IconRenderer.Render(icon, color, imageSize, badge) ?? base.GetCommandImage(actionParameter, imageSize);
        }

        private void OnVersionChanged() => this.ActionImageChanged();

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.ActionImageChanged();

        private void OnStatusChanged()
        {
            foreach (var action in BlenderCatalog.All)
            {
                if (action.State != StateKind.None || action.NeedsAddon(this.Runner?.Version ?? BlenderVersion.Default))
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
