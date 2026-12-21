using Engine.Logic;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

public abstract partial class ScriptBehaviour
{
    ////////////////////////////////////////////////////////////////////////////////
    //  INPUT ACTIONS
    //  Named actions from Anvil > Window > Input Actions (Content/System/InputActions.json),
    //  each bound to keys, mouse and gamepad controls, so scripts never name a key:
    //    if (WasActionPressed("Jump")) Jump();
    //    Vector2 move = GetVector("Move");          // W/A/S/D or the left stick, +Y forward
    //    _yaw -= GetVector("Look").X;               // mouse drag, arrows or the right stick, in degrees
    //  Names are case-insensitive; an unknown name logs once and never fires.
    //  Raw keys and buttons stay available through GameInput.
    ////////////////////////////////////////////////////////////////////////////////

    /// <summary>The action itself: state, prompts (<c>BindingText()</c>), input buffering and rebinding.</summary>
    public InputAction GetAction(string name) => InputActions.Get(name);

    /// <summary>The action is held this frame (a stick or trigger pushed at least halfway).</summary>
    public bool IsActionDown(string name) => InputActions.Get(name).IsPressed;

    /// <summary>The action went down this frame.</summary>
    public bool WasActionPressed(string name) => InputActions.Get(name).WasPressed;

    /// <summary>The action came up this frame.</summary>
    public bool WasActionReleased(string name) => InputActions.Get(name).WasReleased;

    /// <summary>An Axis action's value, e.g. -1..1 from Q/E or a stick axis (a Button gives 0..1).</summary>
    public float GetAxis(string name) => InputActions.Get(name).Value;

    /// <summary>A Vector2 action's value, e.g. movement (length up to 1) or look deltas.</summary>
    public Vector2 GetVector(string name) => InputActions.Get(name).Vector;

    /// <summary>
    /// First-person mouse look: hides the cursor and keeps it centred while true (see <see cref="GameInput.MouseCaptured"/>).
    /// Read the turn from <see cref="MouseLookDelta"/>. Ends by itself on pause, focus loss, Stop and scene changes.
    /// </summary>
    public bool MouseCaptured { get => GameInput.MouseCaptured; set => GameInput.MouseCaptured = value; }

    /// <summary>Mouse turn this frame in pixels while the mouse is captured (+Y is up), else zero.</summary>
    public Vector2 MouseLookDelta => GameInput.IsMouseCaptureActive ? GameInput.MouseDelta * new Vector2(1, -1) : Vector2.Zero;

    /// <summary>The binding to show for an action on the device the player is using: "E" or "X", "W/A/S/D".</summary>
    public string BindingText(string actionName) => InputActions.Get(actionName).BindingText();
}
