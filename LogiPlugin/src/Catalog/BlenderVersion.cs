namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Diagnostics;

    // Version of a running Blender, used to pick the right default shortcuts.
    internal readonly record struct BlenderVersion(Int32 Major, Int32 Minor)
    {
        // Used when the version cannot be determined: the newest keymap.
        public static BlenderVersion Default { get; } = new BlenderVersion(5, 3);

        public Boolean IsAtLeast(Int32 major, Int32 minor) => this.Major > major || (this.Major == major && this.Minor >= minor);

        public Boolean IsAtLeast(BlenderVersion other) => this.IsAtLeast(other.Major, other.Minor);

        public override String ToString() => $"{this.Major}.{this.Minor}";

        // "5.3.1", "3.6", "4.5.3 LTS" -> 5.3 / 3.6 / 4.5
        public static BlenderVersion? Parse(String text)
        {
            if (String.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            var parts = text.Trim().Split('.', ' ', '-');
            return parts.Length >= 2 && Int32.TryParse(parts[0], out var major) && Int32.TryParse(parts[1], out var minor)
                ? new BlenderVersion(major, minor)
                : null;
        }

        // blender.exe carries the version in its file version resource ("3.6", "5.3.1"); on macOS
        // Blender.app/Contents/MacOS/Blender has it in Contents/Info.plist (CFBundleShortVersionString).
        public static BlenderVersion? FromExecutable(String exePath)
        {
            try
            {
                if (OperatingSystem.IsMacOS())
                {
                    var plist = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(exePath) ?? "", "..", "Info.plist");
                    var match = System.Text.RegularExpressions.Regex.Match(
                        System.IO.File.Exists(plist) ? System.IO.File.ReadAllText(plist) : "",
                        @"<key>CFBundleShortVersionString</key>\s*<string>([^<]+)</string>");
                    return match.Success ? Parse(match.Groups[1].Value) : null;
                }

                var info = FileVersionInfo.GetVersionInfo(exePath);
                return Parse(info.ProductVersion) ?? Parse(info.FileVersion);
            }
            catch (Exception ex) when (ex is System.IO.IOException || ex is ArgumentException || ex is UnauthorizedAccessException)
            {
                return null;
            }
        }
    }
}
