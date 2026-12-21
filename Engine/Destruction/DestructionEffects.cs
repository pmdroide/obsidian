using System;
using System.Collections.Generic;
using Engine.Recources;
using Microsoft.Xna.Framework;

namespace Engine.Destruction
{
    /// <summary>
    /// Cosmetic side of destruction (plan 8.5): sounds with a voice limit, dust clouds with a cap, and the
    /// "something shook here" events a camera listens to. Nothing here changes what stands or falls. Every
    /// call is scaled by the structure's <c>EffectsScale</c> (0 = off).
    /// </summary>
    public sealed class DestructionEffects
    {
        public const int MaxVoices = 6, MaxClouds = 12;
        public const float CloudMergeDistance = 2f;

        public static readonly string[] Crumble = { "Audio/Destruction/crumble1.wav", "Audio/Destruction/crumble2.wav", "Audio/Destruction/crumble3.wav" };
        public static readonly string[] WoodCrack = { "Audio/Destruction/wood_crack1.wav", "Audio/Destruction/wood_crack2.wav" };
        public static readonly string[] Creak = { "Audio/Destruction/creak1.wav", "Audio/Destruction/creak2.wav" };
        public static readonly string[] Rumble = { "Audio/Destruction/collapse_rumble.wav" };
        public static readonly string[] Thud = { "Audio/Destruction/rubble_thud1.wav", "Audio/Destruction/rubble_thud2.wav", "Audio/Destruction/rubble_thud3.wav" };

        private readonly DestructibleSystem _system;
        private readonly Random _random = new(5);
        private readonly List<float> _voiceTimes = new();
        private readonly List<(Vector3 Point, float Until)> _clouds = new();
        private float _time;

        internal DestructionEffects(DestructibleSystem system) => _system = system;

        /// <summary>The world shook at a point: how strongly (0..1), for how long, and out to what distance (metres).</summary>
        public event Action<Vector3, float, float, float> Shaken;

        /// <summary>A building began to give way close to the listener: for a field-of-view kick.</summary>
        public event Action<Vector3, float> Thumped;

        /// <summary>Seconds of play time seen by the effects.</summary>
        internal float Now => _time;

        internal void Update(float dt)
        {
            _time += dt;
            _clouds.RemoveAll(c => c.Until <= _time);
            _voiceTimes.RemoveAll(t => _time - t > 0.5f);
        }

        internal void Reset()
        {
            _clouds.Clear();
            _voiceTimes.Clear();
        }

        internal void Shake(Vector3 point, float strength, float seconds, float range, float scale)
        {
            strength *= scale;
            if (strength <= 0.01f) return;
            Shaken?.Invoke(point, Math.Clamp(strength, 0f, 1f), seconds, range);
        }

        internal void Thump(Vector3 point, float strength, float scale)
        {
            if (strength * scale > 0.01f) Thumped?.Invoke(point, strength * scale);
        }

        /// <summary>Plays one of <paramref name="clips"/> at a point unless six sounds started in the last half second.</summary>
        internal void Sound(string[] clips, Vector3 point, float volume, float scale, float maxDistance = 60f, float pitch = 1f)
        {
            volume *= scale;
            if (volume <= 0.02f || clips.Length == 0 || _voiceTimes.Count >= MaxVoices) return;
            _voiceTimes.Add(_time);
            string clip = clips[_random.Next(clips.Length)];
            Audio.Instance?.PlaySound3D(clip, point, Math.Clamp(volume, 0f, 1f), false, 8f, maxDistance, contentRelativePath: true,
                configure: channel => channel.Pitch = pitch);
        }

        /// <summary>A long-lived cloud. Clouds closer than 2 m to a live one are skipped and there are at most 12.</summary>
        internal bool Cloud(Vector3 point, float size, Color color, float amount, float seconds, float scale)
        {
            amount *= scale;
            if (amount <= 0.02f || _clouds.Count >= MaxClouds) return false;
            foreach (var cloud in _clouds)
                if (Vector3.DistanceSquared(cloud.Point, point) < CloudMergeDistance * CloudMergeDistance) return false;
            _clouds.Add((point, _time + seconds));
            _system.Dust(point, Vector3.UnitZ * 0.3f, size, color, amount);
            return true;
        }

        public int LiveClouds => _clouds.Count;
        public int RecentVoices => _voiceTimes.Count;

        /// <summary>The camera shake at a listener: full inside a third of the range, nothing beyond it.</summary>
        public static float Falloff(float strength, float distance, float range)
        {
            if (!(range > 0) || distance >= range) return 0f;
            float t = 1f - Math.Max(0f, distance - range / 3f) / (range * 2f / 3f);
            return strength * Math.Clamp(t, 0f, 1f);
        }
    }
}
