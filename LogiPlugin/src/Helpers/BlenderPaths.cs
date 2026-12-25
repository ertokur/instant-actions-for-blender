namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.IO;

    internal static class BlenderPaths
    {
        // Folder of the add-on's discovery files and favorites (features.data_dir in the add-on):
        // %LOCALAPPDATA%\InstantActionsBlender on Windows, ~/Library/Application Support/InstantActionsBlender on macOS.
        public static String Data { get; } = Path.Combine(
            OperatingSystem.IsMacOS()
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
                : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "InstantActionsBlender");
    }
}
