namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Text.Json.Serialization;

    // One of your script actions as reported by the Blender add-on ("list" command).
    internal sealed class ScriptAction
    {
        [JsonPropertyName("id")]
        public String Id { get; set; }

        [JsonPropertyName("name")]
        public String Name { get; set; }

        [JsonPropertyName("group")]
        public String Group { get; set; }

        public Boolean SameAs(ScriptAction other) =>
            other != null && this.Id == other.Id && this.Name == other.Name && this.Group == other.Group;
    }
}
