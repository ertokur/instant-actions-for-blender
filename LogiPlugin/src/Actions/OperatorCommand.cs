namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;

    // Any Blender operator by its idname, with optional properties (literal values only), for example
    // "mesh.primitive_cube_add" with "size=2, location=(0, 0, 1)". Needs the Instant Actions add-on.
    public class OperatorCommand : ActionEditorCommand
    {
        private const String OperatorControl = "operator";
        private const String PropertiesControl = "properties";
        private const String NameControl = "name";
        private const String InvokeControl = "invoke";

        public OperatorCommand()
            : base()
        {
            this.DisplayName = "Blender Operator";
            this.GroupName = "Instant Actions";
            this.Description = "Runs any Blender operator by its idname (Blender: right-click a button > Copy Python Command). Needs the Instant Actions add-on.";

            this.ActionEditor.AddControlEx(new ActionEditorTextbox(NameControl, "Button name", "Shown on the Actions Ring (optional)"));
            this.ActionEditor.AddControlEx(
                new ActionEditorTextbox(OperatorControl, "Operator", "Operator idname, e.g. mesh.primitive_cube_add")
                    .SetRequired()
                    .SetPlaceholder("mesh.primitive_cube_add"));
            this.ActionEditor.AddControlEx(
                new ActionEditorTextbox(PropertiesControl, "Properties", "Optional name=value pairs, e.g. size=2, location=(0, 0, 1)")
                    .SetPlaceholder("size=2"));
            this.ActionEditor.AddControlEx(new ActionEditorCheckbox(InvokeControl, "Interactive (invoke)", "Show the operator's dialog or start it with the mouse, like a menu click"));
        }

        private BlenderBridge Bridge => (this.Plugin as InstantActionsBlenderPlugin)?.Bridge;

        protected override String GetCommandDisplayName(ActionEditorActionParameters actionParameters)
        {
            if (actionParameters.TryGetString(NameControl, out var name) && !String.IsNullOrWhiteSpace(name))
            {
                return name;
            }

            return actionParameters.TryGetString(OperatorControl, out var op) && !String.IsNullOrWhiteSpace(op) ? op : this.DisplayName;
        }

        protected override BitmapImage GetCommandImage(ActionEditorActionParameters actionParameters, Int32 imageWidth, Int32 imageHeight)
        {
            var size = imageWidth >= 116 ? PluginImageSize.Width116 : imageWidth >= 90 ? PluginImageSize.Width90 : PluginImageSize.Width60;
            return IconRenderer.Render("terminal-2", this.Bridge?.Status.Connected == true ? IconRenderer.Normal : IconRenderer.Dim, size);
        }

        protected override Boolean RunCommand(ActionEditorActionParameters actionParameters)
        {
            if (!actionParameters.TryGetString(OperatorControl, out var op) || String.IsNullOrWhiteSpace(op))
            {
                return false;
            }

            actionParameters.TryGetString(PropertiesControl, out var props);
            var invoke = actionParameters.GetBoolean(InvokeControl, false);
            var bridge = this.Bridge;
            if (bridge == null)
            {
                return false;
            }

            _ = RunAsync(bridge, op.Trim(), props, invoke);
            return true;
        }

        private static async System.Threading.Tasks.Task RunAsync(BlenderBridge bridge, String op, String props, Boolean invoke)
        {
            var result = await bridge.TryRunOperatorAsync(op, props, invoke);
            if (result == null)
            {
                PluginLog.Warning($"Cannot run operator '{op}': no Blender with the Instant Actions add-on is running.");
            }
        }
    }
}
