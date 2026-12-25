using System;
using Microsoft.Xna.Framework;

namespace Engine.Maps
{
    /// <summary>The patch of ground a camera sees, for drawing on a map plan.</summary>
    public static class CameraFrame
    {
        public const float Aspect = 16f / 9f;

        /// <summary>
        /// The four corners (top left, top right, bottom right, bottom left) of what a camera with this height, tilt and
        /// vertical field of view sees on the plane z = <paramref name="level"/> when the middle of the picture is at
        /// <paramref name="centre"/>. Null when it looks level or upwards, so there is no closed patch.
        /// </summary>
        public static Vector2[] Corners(Vector3 position, Vector3 forward, float fieldOfView, float level, Vector2 centre)
        {
            if (forward.LengthSquared() < 1e-6f) return null;
            forward.Normalize();
            float height = position.Z - level;
            if (height <= 0.1f || forward.Z >= -0.01f) return null;
            Vector3 right = Vector3.Cross(forward, Vector3.UnitZ);
            right = right.LengthSquared() < 1e-6f ? Vector3.UnitX : Vector3.Normalize(right);
            Vector3 up = Vector3.Cross(right, forward);
            float tall = MathF.Tan(fieldOfView / 2), wide = tall * Aspect;

            // Offsets from where the camera stands, then moved so the middle ray lands on the centre.
            Vector2 middle = new Vector2(forward.X, forward.Y) * (height / -forward.Z);
            var corners = new Vector2[4];
            (float x, float y)[] picture = { (-1, 1), (1, 1), (1, -1), (-1, -1) };
            for (int i = 0; i < 4; i++)
            {
                Vector3 ray = forward + right * (picture[i].x * wide) + up * (picture[i].y * tall);
                if (ray.Z >= -0.01f) return null;
                corners[i] = centre + new Vector2(ray.X, ray.Y) * (height / -ray.Z) - middle;
            }
            return corners;
        }
    }
}
