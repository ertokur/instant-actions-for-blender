namespace Loupedeck.InstantActionsBlenderPlugin
{
    using System;
    using System.Collections.Generic;
    using System.Linq;

    // One dial action. Exactly one way to turn it is set:
    //  * Decrease / Increase: catalog actions run once per tick;
    //  * Cycle:   catalog actions the dial steps through;
    //  * ApiDial: a value only the add-on can change (features.DIALS in the add-on).
    // ValueKey: the value of the Blender status shown next to the dial.
    internal sealed record Dial(
        String Id,
        String Name,
        String Icon,
        String Description,
        String Decrease = null,
        String Increase = null,
        IReadOnlyList<String> Cycle = null,
        String ApiDial = null,
        String ValueKey = null);

    internal static class DialCatalog
    {
        public static IReadOnlyList<Dial> All { get; } = new[]
        {
            new Dial("dial.undo_redo", "Undo / Redo", "arrow-back-up", "Turn left to undo, right to redo.", "edit.undo", "edit.redo"),
            new Dial("dial.frame", "Frame", "chevron-right", "Step through the frames of the timeline.", "anim.prev_frame", "anim.next_frame", ValueKey: "frame"),
            new Dial("dial.keyframe", "Keyframes", "keyframes", "Jump to the previous or next keyframe.", "anim.prev_key", "anim.next_key", ValueKey: "frame"),
            new Dial("dial.zoom", "Zoom", "zoom-in", "Zoom the 3D Viewport out and in.", "view.zoom_out", "view.zoom_in"),
            new Dial("dial.orbit", "Orbit", "rotate-360", "Orbit the 3D Viewport left and right.", "view.orbit_left", "view.orbit_right"),
            new Dial("dial.orbit_vertical", "Orbit Up / Down", "arrows-down-up", "Orbit the 3D Viewport down and up.", "view.orbit_down", "view.orbit_up"),
            new Dial("dial.roll", "Roll", "rotate-clockwise-2", "Roll the 3D Viewport.", "view.roll_left", "view.roll_right"),
            new Dial("dial.tool", "Transform Tool", "arrows-move", "Switch between the Move, Rotate and Scale tools.", Cycle: new[] { "tool.move", "tool.rotate", "tool.scale" }),
            new Dial("dial.select_mode", "Select Mode", "vector-triangle", "Switch between vertex, edge and face select (Edit Mode).", Cycle: new[] { "mesh.select_vertex", "mesh.select_edge", "mesh.select_face" }),
            new Dial("dial.shading", "Viewport Shading", "sun", "Step through Wireframe, Solid, Material Preview and Rendered.", Cycle: new[] { "shade.wireframe", "shade.solid", "shade.material", "shade.rendered" }),
            new Dial("dial.view_angle", "View Angle", "perspective", "Step through the front, right, back, left, top and bottom views.", Cycle: new[] { "view.front", "view.right", "view.back", "view.left", "view.top", "view.bottom" }),
            new Dial("dial.proportional", "Proportional Size", "chart-donut", "Change the size of proportional editing. Needs the Instant Actions add-on.", ApiDial: "proportional", ValueKey: "proportional"),
            new Dial("dial.lens", "Viewport Lens", "brand-speedtest", "Change the focal length of the 3D Viewport. Needs the Instant Actions add-on.", ApiDial: "lens", ValueKey: "lens"),
            new Dial("dial.views", "Saved Views", "bookmark", "Step through the saved views of the scene. Needs the Instant Actions add-on.", ApiDial: "views", ValueKey: "views"),
        };

        private static readonly Dictionary<String, Dial> ById = All.ToDictionary(d => d.Id);

        public static Boolean TryGet(String id, out Dial dial) => ById.TryGetValue(id ?? "", out dial);
    }
}
