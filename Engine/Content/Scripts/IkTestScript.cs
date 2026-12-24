using System;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>Moves things in the IK sample: a walker back and forth over the ground under it, or a ball in a circle.</summary>
public sealed class IkTestScript : ScriptBehaviour
{
    public const string ScriptId = "ik-test";

    [SerializeField, Tooltip("Walk back and forth this far along X, standing on the ground. 0 = circle instead.")]
    private float _walk;
    [SerializeField, Tooltip("Walking speed in m/s.")]
    private float _speed = 1f;
    [SerializeField, Tooltip("Radius of the circle.")]
    private float _radius = 0.25f;

    private Vector3 _start;
    private float _time;

    public override void Start()
    {
        _start = GameObject.Position;
        _time = 0;
    }

    public override void Update()
    {
        _time += DeltaTime;
        if (_walk == 0)
        {
            // Up and across, in front of whoever reaches for it.
            GameObject.Position = _start + new Vector3(MathF.Cos(_time * 2), 0, MathF.Sin(_time * 2)) * _radius;
            return;
        }
        float there = _time * _speed % (2 * MathF.Abs(_walk));
        bool back = there > MathF.Abs(_walk);
        float x = _start.X + (back ? 2 * MathF.Abs(_walk) - there : there) * MathF.Sign(_walk);
        float z = GameObject.Position.Z;
        if (Raycast(new Vector3(x, _start.Y, z + 0.6f), -Vector3.UnitZ, 3f, out var ground))
            z = MathHelper.Lerp(z, ground.Point.Z, MathF.Min(1, DeltaTime * 8));
        GameObject.Position = new Vector3(x, _start.Y, z);
        // Models face -Y: a quarter turn faces them along X.
        GameObject.RotationMatrix = Matrix.CreateRotationZ(back == _walk > 0 ? -MathHelper.PiOver2 : MathHelper.PiOver2);
    }
}
