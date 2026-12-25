namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Linq;

    using Microsoft.Win32;

    // Links the plugin to Blender so a Blender-specific Actions Ring profile can be configured.
    public class BlenderApplication : ClientApplication
    {
        private ClientApplicationStatus? _status;

        protected override String[] GetProcessNames() => new[] { "blender" };

        protected override String GetBundleName() => "org.blenderfoundation.blender";

        // Options+ only offers an application profile for applications reported as installed.
        public override ClientApplicationStatus GetApplicationStatus()
        {
            // On macOS a Blender outside the usual folders is found only while it runs, so keep looking.
            if (this._status == null || (OperatingSystem.IsMacOS() && this._status != ClientApplicationStatus.Installed))
            {
                this._status = IsBlenderInstalled() ? ClientApplicationStatus.Installed : ClientApplicationStatus.NotInstalled;
                PluginLog.Info($"Blender application status: {this._status}");
            }

            return this._status.Value;
        }

        private static Boolean IsBlenderInstalled() =>
            OperatingSystem.IsMacOS() ? IsBlenderInstalledOnMac() : OperatingSystem.IsWindows() && IsBlenderInstalledOnWindows();

        // /Applications or ~/Applications (the blender.org .dmg), Steam's default folder, or a Blender that is running.
        private static Boolean IsBlenderInstalledOnMac()
        {
            var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return new[]
                {
                    "/Applications/Blender.app",
                    Path.Combine(home, "Applications", "Blender.app"),
                    Path.Combine(home, "Library", "Application Support", "Steam", "steamapps", "common", "Blender", "Blender.app"),
                }.Any(Directory.Exists)
                || Process.GetProcessesByName("Blender").Length > 0;
        }

        [System.Runtime.Versioning.SupportedOSPlatform("windows")]
        private static Boolean IsBlenderInstalledOnWindows()
        {
            try
            {
                // Installer (blender.org .msi), Steam (app 365670) and other installers register an uninstall entry.
                foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
                {
                    using var uninstall = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (uninstall != null && uninstall.GetSubKeyNames().Any(name =>
                    {
                        using var key = uninstall.OpenSubKey(name);
                        return key?.GetValue("DisplayName") is String display
                               && display.StartsWith("Blender", StringComparison.OrdinalIgnoreCase);
                    }))
                    {
                        return true;
                    }
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warning(ex, "Cannot read installed applications from the registry");
            }

            // Microsoft Store: app execution alias; blender.org installer / portable unpacked to Program Files;
            // Steam default location.
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            if (File.Exists(Path.Combine(localAppData, "Microsoft", "WindowsApps", "blender-launcher.exe")))
            {
                return true;
            }

            var foundation = Path.Combine(programFiles, "Blender Foundation");
            if (Directory.Exists(foundation)
                && Directory.EnumerateDirectories(foundation).Any(d => File.Exists(Path.Combine(d, "blender.exe"))))
            {
                return true;
            }

            return File.Exists(Path.Combine(programFilesX86, "Steam", "steamapps", "common", "Blender", "blender.exe"));
        }
    }
}
