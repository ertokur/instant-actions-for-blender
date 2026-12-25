namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;

    // Your own Python scripts as actions (the add-on's scripts folder and .py text blocks of the open
    // file), one parameter each. Needs the Instant Actions add-on.
    public class ScriptActionCommand : PluginDynamicCommand
    {
        private readonly Object _rebuildLock = new Object();

        public ScriptActionCommand()
            : base()
        {
            this.DisplayName = "Script";
            this.GroupName = "Instant Actions";
        }

        private BlenderBridge Bridge => (this.Plugin as InstantActionsBlenderPlugin)?.Bridge;

        protected override Boolean OnLoad()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.ActionsChanged += this.RebuildParameters;
                bridge.StatusChanged += this.OnStatusChanged;
            }

            this.RebuildParameters();
            return true;
        }

        protected override Boolean OnUnload()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.ActionsChanged -= this.RebuildParameters;
                bridge.StatusChanged -= this.OnStatusChanged;
            }

            return true;
        }

        protected override void RunCommand(String actionParameter) => _ = this.Bridge?.TryRunActionAsync(actionParameter);

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            var bridge = this.Bridge;
            return bridge != null && bridge.TryGetAction(actionParameter, out var action) ? action.Name : actionParameter;
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var connected = this.Bridge?.Status.Connected == true;
            var icon = actionParameter != null && actionParameter.StartsWith("text.", StringComparison.Ordinal) ? "file-code" : "code";
            return IconRenderer.Render(icon, connected ? IconRenderer.Normal : IconRenderer.Dim, imageSize);
        }

        private void OnStatusChanged()
        {
            foreach (var parameter in this.GetParameters())
            {
                this.ActionImageChanged(parameter.Name);
            }
        }

        private void RebuildParameters()
        {
            var bridge = this.Bridge;
            if (bridge == null)
            {
                return;
            }

            lock (this._rebuildLock)
            {
                this.RemoveAllParameters();
                foreach (var action in bridge.GetActions())
                {
                    this.AddParameter(action.Id, action.Name, String.IsNullOrEmpty(action.Group) ? this.Plugin.Localize("Scripts") : action.Group);
                }

                this.ParametersChanged();
                PluginLog.Info($"Published {this.GetParameters().Length} Blender script actions to Logi Options+");
            }
        }
    }
}
