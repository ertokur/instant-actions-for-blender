namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Security.Cryptography;
    using System.Text;

    // A folder listing items of the open Blender file (from the Instant Actions add-on). The active
    // item is highlighted; pressing an item activates it (see the subclasses).
    public abstract class BlenderListFolder : PluginDynamicFolder
    {
        private const String NoneKey = "none";
        private Dictionary<String, FolderItem> _items = new Dictionary<String, FolderItem>();

        protected BlenderListFolder(String displayName, String description)
        {
            this.DisplayName = displayName;
            this.GroupName = "Instant Actions";
            this.Description = description + " Needs the Instant Actions add-on.";

            // By default a folder is offered only for devices with displays, which leaves out the Actions Ring.
            this.SupportedDevices = DeviceType.All;
        }

        // "scenes" | "collections" | "cameras" | "workspaces" (bridge folder kind)
        protected abstract String Kind { get; }

        // "scene" | "collection" | "camera" | "workspace" (run request)
        protected abstract String ItemKind { get; }

        protected abstract String Icon { get; }

        protected virtual String InactiveIcon => this.Icon;

        private BlenderBridge Bridge => (this.Plugin as InstantActionsBlenderPlugin)?.Bridge;

        public override Boolean Load()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.FoldersChanged += this.OnFoldersChanged;
            }

            this.Plugin.Localization.LanguageChanged += this.OnLanguageChanged;
            this.Rebuild();
            return true;
        }

        public override Boolean Unload()
        {
            var bridge = this.Bridge;
            if (bridge != null)
            {
                bridge.FoldersChanged -= this.OnFoldersChanged;
            }

            this.Plugin.Localization.LanguageChanged -= this.OnLanguageChanged;
            return true;
        }

        public override PluginDynamicFolderNavigation GetNavigationArea(DeviceType deviceType) => PluginDynamicFolderNavigation.ButtonArea;

        public override String GetButtonDisplayName(PluginImageSize imageSize) => this.Plugin.Localize(this.DisplayName);

        public override BitmapImage GetButtonImage(PluginImageSize imageSize) => IconRenderer.Render(this.Icon, IconRenderer.Normal, imageSize);

        public override IEnumerable<String> GetButtonPressActionNames(DeviceType deviceType) =>
            this._items.Count > 0
                ? this._items.Keys.Select(this.CreateCommandName)
                : new[] { this.CreateCommandName(NoneKey) };

        public override String GetCommandDisplayName(String actionParameter, PluginImageSize imageSize)
        {
            if (this._items.TryGetValue(actionParameter, out var item))
            {
                return this.LabelOf(item);
            }

            return this.Plugin.Localize(this.Bridge?.Status.Connected == true ? "Nothing here" : "Add-on needed");
        }

        public override BitmapImage GetCommandImage(String actionParameter, PluginImageSize imageSize)
        {
            if (!this._items.TryGetValue(actionParameter, out var item))
            {
                return IconRenderer.Render("plug-x", IconRenderer.Dim, imageSize);
            }

            return item.Active
                ? IconRenderer.Render(this.IconOf(item), IconRenderer.Active, imageSize)
                : IconRenderer.Render(item.Id == AddKey ? this.IconOf(item) : this.InactiveIcon, IconRenderer.Normal, imageSize);
        }

        public override void RunCommand(String actionParameter)
        {
            if (this._items.TryGetValue(actionParameter, out var item))
            {
                _ = this.Bridge?.TryRunFolderItemAsync(this.ItemKind, item.Id);
            }
        }

        // Buttons after the listed items (Save View).
        private protected virtual IEnumerable<FolderItem> ExtraItems => Array.Empty<FolderItem>();

        private protected virtual String LabelOf(FolderItem item) => item.Name;

        private protected virtual String IconOf(FolderItem item) => this.Icon;

        protected const String AddKey = "add";

        private void OnLanguageChanged(Object sender, LanguageChangedEventArgs e) => this.OnFoldersChanged();

        private void OnFoldersChanged()
        {
            this.Rebuild();
            this.ButtonActionNamesChanged();
            foreach (var key in this._items.Keys)
            {
                this.CommandImageChanged(key);
            }
        }

        private void Rebuild()
        {
            var items = this.Bridge?.GetFolder(this.Kind) ?? Array.Empty<FolderItem>();
            var extra = this.Bridge?.Status.Connected == true ? this.ExtraItems : Array.Empty<FolderItem>();
            this._items = items.Concat(extra).GroupBy(i => Key(i.Id)).ToDictionary(g => g.Key, g => g.First());
        }

        // Names may contain characters Options+ uses in action names, so buttons are keyed by a hash.
        private static String Key(String name) =>
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name)), 0, 6).ToLowerInvariant();
    }

    public class ScenesFolder : BlenderListFolder
    {
        public ScenesFolder()
            : base("Scenes", "Switch the scene of the Blender window.")
        {
        }

        protected override String Kind => "scenes";

        protected override String ItemKind => "scene";

        protected override String Icon => "movie";
    }

    public class CollectionsFolder : BlenderListFolder
    {
        public CollectionsFolder()
            : base("Collections", "Show or hide collections in the viewport.")
        {
        }

        protected override String Kind => "collections";

        protected override String ItemKind => "collection";

        protected override String Icon => "folder";

        protected override String InactiveIcon => "folder-off";
    }

    public class CamerasFolder : BlenderListFolder
    {
        public CamerasFolder()
            : base("Cameras", "Make a camera the active scene camera and look through it.")
        {
        }

        protected override String Kind => "cameras";

        protected override String ItemKind => "camera";

        protected override String Icon => "camera";
    }

    public class WorkspacesFolder : BlenderListFolder
    {
        public WorkspacesFolder()
            : base("Workspaces", "Switch the workspace (Layout, Modeling, Shading...).")
        {
        }

        protected override String Kind => "workspaces";

        protected override String ItemKind => "workspace";

        protected override String Icon => "layout-dashboard";
    }

    // Blender's own list of recently opened .blend files. With unsaved changes Blender asks first.
    public class RecentFilesFolder : BlenderListFolder
    {
        public RecentFilesFolder()
            : base("Recent Files", "Open a .blend file you worked on recently.")
        {
        }

        protected override String Kind => "recent";

        protected override String ItemKind => "recent";

        protected override String Icon => "history";
    }

    // Files added with the Add to Favorites action.
    public class FavoritesFolder : BlenderListFolder
    {
        public FavoritesFolder()
            : base("Favorites", "Open your favorite .blend files (add them with Add to Favorites).")
        {
        }

        protected override String Kind => "favorites";

        protected override String ItemKind => "favorites";

        protected override String Icon => "star";
    }

    // Viewport positions saved in the scene, plus a button that saves the current view.
    public class SavedViewsFolder : BlenderListFolder
    {
        private static readonly FolderItem Add = new FolderItem("Save View", false, AddKey);

        public SavedViewsFolder()
            : base("Saved Views", "Jump to a saved viewport position or save the current one (stored in the .blend file).")
        {
        }

        protected override String Kind => "views";

        protected override String ItemKind => "views";

        protected override String Icon => "bookmark";

        private protected override IEnumerable<FolderItem> ExtraItems => new[] { Add };

        private protected override String LabelOf(FolderItem item) =>
            item.Id == AddKey ? this.Plugin.Localize(item.Name) : $"{this.Plugin.Localize("View")} {item.Name}";

        private protected override String IconOf(FolderItem item) => item.Id == AddKey ? "bookmark-plus" : this.Icon;
    }
}
