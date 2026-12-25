using Microsoft.Xna.Framework;
using System.Text.Json.Serialization;

namespace Engine.Components;

/// <summary>
/// For a character on a Dynamic body with Freeze Rotation: keeps contacts from throwing it into the air (a fast
/// capsule meeting a low edge rides up it at several metres a second) and says whether it stands on ground.
/// <see cref="Physics.ScenePhysics"/> does the work around the physics step.
/// </summary>
public sealed class CharacterControllerComponent : GameComponent
{
    public const string TypeId = "character-controller";

    /// <summary>Upward speed contacts may add in a step, in m/s, besides what walking up a slope needs. Speed
    /// set before the step (a jump, a launch pad, an explosion) stays.</summary>
    public float MaxContactRise { get; set; } = 1f;
    /// <summary>How far below the collider the ground is looked for, in metres.</summary>
    public float GroundProbe { get; set; } = 0.15f;

    /// <summary>Whether there is ground (not steeper than 60 degrees) under the collider, as of the last step.</summary>
    [JsonIgnore] public bool IsGrounded { get; internal set; }
    /// <summary>The normal of that ground; up when not grounded.</summary>
    [JsonIgnore] public Vector3 GroundNormal { get; internal set; } = Vector3.UnitZ;

    // The upward speed the last step ended with, and how much of it contacts had added.
    internal float EndRise, ContactRise;
}
