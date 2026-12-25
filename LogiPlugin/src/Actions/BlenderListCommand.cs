namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Linq;

    // The lists of the add-on (recent files, favorites, saved views, cameras, workspaces) as numbered buttons:
    // "Recent File 1" shows and opens the first recent file. Options+ does not offer plugin folders for the
    // Actions Ring, so there the lists are built from these buttons.
    public class BlenderListCommand : PluginDynamicCommand
    {
        private const Int32 SlotCount = 8;
        private const String SaveView = "views.add";

        private static readonly SlotList[] Lists =
        {
            new SlotList("recent", "recent", "Recent Files", "Recent File", "history", "Open a .blend file you worked on recently."),
            new SlotList("favorites", "favorites", "Favorites", "Favorite", "star", "Open your favorite .blend files (add them with Add to Favorites)."),
            new SlotList("views", "views", "Saved Views", "View", "bookmark", "Jump to a saved viewport position or save the current one (stored in the .blend file)."),
            new SlotList("cameras", "camera", "Cameras", "Camera", "camera", "Make a camera the active scene camera and look through it."),
            new SlotList("workspaces", "workspace", "Workspaces", "Workspace", "layout-dashboard", "Switch the workspace (Layout, Modeling, Shading...)."),
        };

        private Boolean _wasConnected;

        public BlenderListCommand()
            : base()
        {
            this.DisplayName = "Blender List";
            this.GroupName = "Lists";

            foreach (var list in Lists)
            {
                for (var slot = 1; slot <= SlotCount; slot++)
                {
                    this.AddParameter($"{list.Kind}.{slot}", $"{list.Item} {slot}", list.Group).Description =
                        list.Description + " Needs the Instant Actions add-on.";
                }
            }

            this.AddParameter(SaveView, "Save View", "Saved Views").Description = Lists[2].Description + " Needs the Instant Actions add-on.";
        }

        private InstantActionsBlenderPlugin Owner => this.Plugin as InstantActionsBlenderPlugin;

        private BlenderBridge Bridge => this.Owner?.Bridge;

        protected override Boolean OnLoad()
        {
            if (this.Bridge != null)
            {
                this.Bridge.FoldersChanged += this.OnChanged;
                this.Bridge.StatusChanged += this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged += this.OnLanguageChanged;
            return true;
        }

        protected override Boolean OnUnload()
        {
            if (this.Bridge != null)
            {
                this.Bridge.FoldersChanged -= this.OnChanged;
                this.Bridge.StatusChanged -= this.OnStatusChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        protected override void RunCommand(String actionParameter)
        {
            if (actionParameter == SaveView)
            {
                if (this.Bridge?.Status.Connected == true)
                {
                    _ = this.Bridge.TryRunFolderItemAsync("views", "add");
                }
                else
                {
                    this.Owner?.Runner.ShowHint("Save View");
                }
            }
            else if (this.TryGetItem(actionParameter, out var list, out _, out var item) && item != null)
            {
                _ = this.Bridge?.TryRunFolderItemAsync(list.RunKind, item.Id);
            }
            else if (this.Bridge?.Status.Connected != true)
            {
                this.Owner?.Runner.ShowHint(list?.Group ?? this.DisplayName);
            }
        }

        protected override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (actionParameter == SaveView)
            {
                return this.Plugin.Localize("Save View");
            }

            if (!this.TryGetItem(actionParameter, out var list, out var slot, out var item))
            {
                return base.GetCommandDisplayName(actionParameter, imageSize);
            }

            var name = this.Plugin.Localize(list.Item);
            return item == null ? $"{name} {slot}" : list.Kind == "views" ? $"{name} {item.Name}" : item.Name;
        }

        protected override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            var connected = this.Bridge?.Status.Connected == true;
            if (!this.TryGetItem(actionParameter, out var list, out _, out var item))
            {
                return connected
                    ? base.GetCommandImage(actionParameter, imageSize)
                    : IconRenderer.Render("bookmark-plus", IconRenderer.Dim, imageSize) ?? base.GetCommandImage(actionParameter, imageSize);
            }

            var color = item == null ? IconRenderer.Dim : item.Active ? IconRenderer.Active : IconRenderer.Normal;
            return color == IconRenderer.Normal
                ? base.GetCommandImage(actionParameter, imageSize)
                : IconRenderer.Render(list.Icon, color, imageSize) ?? base.GetCommandImage(actionParameter, imageSize);
        }

        // False when the parameter is not a slot; item is null for an empty slot.
        private Boolean TryGetItem(String actionParameter, out SlotList list, out Int32 slot, out FolderItem item)
        {
            item = null;
            slot = 0;
            var parts = (actionParameter ?? "").Split('.');
            list = Lists.FirstOrDefault(l => l.Kind == parts[0]);
            if (list == null || parts.Length != 2 || !Int32.TryParse(parts[1], out slot))
            {
                return false;
            }

            if (this.Bridge?.Status.Connected == true)
            {
                item = this.Bridge.GetFolder(list.Kind).ElementAtOrDefault(slot - 1);
            }

            return true;
        }

        private void OnChanged() => this.ActionImageChanged();

        private void OnStatusChanged()
        {
            var connected = this.Bridge?.Status.Connected == true;
            if (connected != this._wasConnected)
            {
                this._wasConnected = connected;
                this.ActionImageChanged();
            }
        }

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.ActionImageChanged();

        // Kind: the bridge list; RunKind: the folder kind of the run request.
        private sealed record SlotList(String Kind, String RunKind, String Group, String Item, String Icon, String Description);
    }
}
