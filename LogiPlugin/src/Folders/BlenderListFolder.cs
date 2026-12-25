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
                return item.Name;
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
                ? IconRenderer.Render(this.Icon, IconRenderer.Active, imageSize)
                : IconRenderer.Render(this.InactiveIcon, IconRenderer.Normal, imageSize);
        }

        public override void RunCommand(String actionParameter)
        {
            if (this._items.TryGetValue(actionParameter, out var item))
            {
                _ = this.Bridge?.TryRunFolderItemAsync(this.ItemKind, item.Name);
            }
        }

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
            this._items = items.GroupBy(i => Key(i.Name)).ToDictionary(g => g.Key, g => g.First());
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
}
