using Engine.Animation;
using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Recources;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// The opening of the PunchTest scene: plays the "PunchIntro" cutscene (camera, subtitles, fades and sounds are in the
/// .cutscene file) and acts out what the camera sees. Its Message events drive it: "PortalOpen", "Jump" (a stand-in
/// flies out of the portal and arrives at the player at the time of "Land"), "Land", "PortalClose" and "HideActor"
/// (just before the camera moves into the player's head). Put it on the "Game Manager" gameobject. The player and the
/// game wait while a cutscene plays; restarting with R skips the intro.
/// </summary>
public sealed class PunchIntroScript : ScriptBehaviour
{
    public const string ScriptId = "punch-intro";

    [Tooltip("Cutscene name in Content/Cutscenes (empty = no intro)")]
    public string Cutscene = "PunchIntro";
    [Tooltip("Centre of the portal; it faces +Y, towards where the player lands")]
    public Vector3 PortalPosition = new(0f, -11.7f, 13.5f);
    [Tooltip("Where the feet of the jumping player come down")]
    public Vector3 LandingPosition = new(0f, -9f, 12f);
    [Tooltip("Radius of the portal (m)")]
    public float PortalRadius = 1.35f;
    [Tooltip("How high the jump rises above a straight line (m)")]
    public float JumpHeight = 0.7f;

    private const int RingPieces = 28, InnerPieces = 18, Sparks = 24;
    private const float OpenSeconds = 0.7f, CloseSeconds = 0.5f;
    // The Y Bot faces -Y as imported.
    private const float ActorYaw = MathHelper.Pi;
    // The frame of the walk clip the jump pose is built on: legs together, arms down.
    private const float StandPose = 0f;

    // The jump, as degrees each bone turns about its own X, Y and Z on top of that frame (there is no jump clip).
    private static readonly (string Bone, Vector3 Degrees)[] Leap =
    {
        ("Spine", new(12f, 0f, 0f)),
        ("LeftUpLeg", new(-75f, 0f, 0f)), ("LeftLeg", new(95f, 0f, 0f)),
        ("RightUpLeg", new(-25f, 0f, 0f)), ("RightLeg", new(80f, 0f, 0f)),
        ("LeftArm", new(-60f, 0f, 0f)), ("RightArm", new(-60f, 0f, 0f)),
        ("LeftForeArm", new(0f, 0f, 30f)), ("RightForeArm", new(0f, 0f, -30f)),
    };
    // Knees taking the weight as it lands.
    private static readonly (string Bone, Vector3 Degrees)[] Landing =
    {
        ("Spine", new(20f, 0f, 0f)),
        ("LeftUpLeg", new(-55f, 0f, 0f)), ("LeftLeg", new(90f, 0f, 0f)),
        ("RightUpLeg", new(-55f, 0f, 0f)), ("RightLeg", new(90f, 0f, 0f)),
    };

    private readonly List<BasicEntity> _ring = new(), _inner = new(), _sparks = new();
    private BasicEntity _disc, _actor;
    private AnimatorComponent _animator;
    private Cutscene _playing;
    private bool _started;
    private float _openTime = -1f, _closeTime = -1f, _jumpTime = -1f, _landTime = -1f;

    public override void Start()
    {
        _started = false;
        _playing = null;
        _openTime = _closeTime = _jumpTime = _landTime = -1f;
        Cutscenes.EventFired += OnMessage;
    }

    public override void Stop()
    {
        Cutscenes.EventFired -= OnMessage;
        Clear();
    }

    public override void Update()
    {
        // Started from the first Update, not from Start: every script has read the game camera by then.
        if (!_started)
        {
            _started = true;
            if (PunchState.SkipIntro) { PunchState.SkipIntro = false; return; }
            if (string.IsNullOrWhiteSpace(Cutscene) || !Cutscenes.Play(Cutscene)) return;
            _playing = Cutscenes.Current;
            return;
        }
        if (_playing == null) return;
        if (Cutscenes.Current != _playing)
        {
            _playing = null;
            Clear();
            return;
        }
        float now = Cutscenes.Time;
        AnimatePortal(now);
        AnimateActor(now);
    }

    private void OnMessage(string message)
    {
        if (_playing == null && Cutscenes.Current?.Name != Cutscene) return;
        switch (message)
        {
            case "PortalOpen": BuildPortal(); _openTime = Cutscenes.Time; break;
            case "Jump": SpawnActor(); _jumpTime = Cutscenes.Time; _landTime = EventTime("Land", _jumpTime + 0.9f); break;
            case "PortalClose": _closeTime = Cutscenes.Time; break;
            case "HideActor": Destroy(_actor); _actor = null; break;
        }
    }

    private static float EventTime(string message, float fallback) =>
        Cutscenes.Current?.Events.FirstOrDefault(e => e.Kind == CutsceneEventKind.Message && e.Text == message)?.Time ?? fallback;

    ////////////////////////////////////////////////////////////////////////////////
    //  PORTAL
    ////////////////////////////////////////////////////////////////////////////////

    private void BuildPortal()
    {
        if (_disc != null) return;
        _disc = Part("IsoSphere", new Vector3(0.12f, 0.2f, 0.75f), 1f, "Portal Disc");
        for (int i = 0; i < RingPieces; i++) _ring.Add(Part("Cube", new Vector3(0.15f, 0.6f, 1f), 3f, "Portal Ring"));
        for (int i = 0; i < InnerPieces; i++) _inner.Add(Part("Cube", new Vector3(0.65f, 0.2f, 1f), 2.5f, "Portal Ring"));
        for (int i = 0; i < Sparks; i++) _sparks.Add(Part("Cube", new Vector3(0.55f, 0.8f, 1f), 3f, "Portal Spark"));
        AnimatePortal(Cutscenes.Time);
    }

    private BasicEntity Part(string model, Vector3 color, float glow, string name)
    {
        BasicEntity part = Spawn(model, PortalPosition, name);
        part?.AddComponent(new MaterialComponent
        {
            MaterialType = MaterialEffect.MaterialTypes.Emissive, Red = color.X, Green = color.Y, Blue = color.Z,
            Roughness = 0.5f, EmissiveStrength = glow, CastShadows = false,
        });
        return part;
    }

    private void AnimatePortal(float now)
    {
        if (_disc == null) return;
        float open = Math.Clamp((now - _openTime) / OpenSeconds, 0f, 1f);
        // Overshoots a little as it snaps open.
        float size = 1f + 2.70158f * MathF.Pow(open - 1f, 3f) + 1.70158f * MathF.Pow(open - 1f, 2f);
        if (_closeTime >= 0f) size *= 1f - Math.Clamp((now - _closeTime) / CloseSeconds, 0f, 1f);
        float radius = Math.Max(0.001f, PortalRadius * size);
        bool gone = size <= 0.01f;

        float pulse = 1f + MathF.Sin(now * 9f) * 0.02f;
        Place(_disc, PortalPosition, Vector3.UnitX, new Vector3(radius * 0.9f * pulse, 0.02f, radius * 0.9f * pulse), gone);
        Ring(_ring, radius, now * 1.6f, 0.1f, gone);
        Ring(_inner, radius * 0.78f, -now * 2.6f, 0.05f, gone);
        for (int i = 0; i < _sparks.Count; i++)
        {
            // Each spark spirals from outside the ring into the middle, over and over.
            float t = (now * 0.9f + i * 0.618f) % 1f;
            float angle = i * 2.39996f + t * 4f;
            float r = radius * (1.45f - 1.25f * t);
            var at = PortalPosition + new Vector3(MathF.Cos(angle) * r, MathF.Sin(i * 1.7f) * 0.25f, MathF.Sin(angle) * r);
            float s = 0.045f * (1f - t * 0.6f) * size;
            Place(_sparks[i], at, Vector3.UnitX, new Vector3(Math.Max(0.001f, s)), gone);
        }
    }

    private void Ring(List<BasicEntity> pieces, float radius, float turn, float thickness, bool gone)
    {
        for (int i = 0; i < pieces.Count; i++)
        {
            float angle = turn + i * MathHelper.TwoPi / pieces.Count;
            var at = PortalPosition + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * radius;
            var tangent = new Vector3(-MathF.Sin(angle), 0f, MathF.Cos(angle));
            float length = radius * MathHelper.Pi / pieces.Count * 0.8f;
            float wobble = 1f + 0.35f * MathF.Sin(i * 2.3f + turn * 4f);
            Place(pieces[i], at, tangent, new Vector3(length, thickness * 0.6f, thickness * wobble), gone);
        }
    }

    // Local X along `along` (in the portal's plane), local Y out of the portal.
    private static void Place(BasicEntity part, Vector3 position, Vector3 along, Vector3 scale, bool hidden)
    {
        if (part == null) return;
        Matrix rotation = Matrix.Identity;
        rotation.Right = along;
        rotation.Up = Vector3.UnitY;
        rotation.Backward = Vector3.Cross(along, Vector3.UnitY);
        part.Position = position;
        part.RotationMatrix = rotation;
        part.Scale = scale;
        part.WorldTransform.Hidden = hidden;
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  THE JUMP
    ////////////////////////////////////////////////////////////////////////////////

    private void SpawnActor()
    {
        if (_actor != null) return;
        _actor = Spawn("PlayerYBot", PortalPosition, "Intro Player");
        if (_actor == null) return;
        _actor.AddComponent(new MaterialComponent { Red = 0.31f, Green = 0.64f, Blue = 1f, Roughness = 0.45f });
        _animator = new AnimatorComponent { ClipSource = "GameObjects/Player/Walking", Speed = 0f, InPlace = true };
        _actor.AddComponent(_animator);
        AnimateActor(Cutscenes.Time);
    }

    private void AnimateActor(float now)
    {
        if (_actor == null) return;
        float flight = Math.Max(0.1f, _landTime - _jumpTime);
        float u = Math.Clamp((now - _jumpTime) / flight, 0f, 1f);
        var from = new Vector3(PortalPosition.X, PortalPosition.Y, PortalPosition.Z - 0.9f);
        Vector3 position = Vector3.Lerp(from, LandingPosition, u);
        position.Z += JumpHeight * 4f * u * (1f - u);

        float lean, crouch = 0f;
        _animator.Time = StandPose;
        if (u < 1f)
        {
            // Dives out head first, swings its feet down for the landing; tucked in the middle of the flight.
            lean = MathHelper.ToRadians(MathHelper.Lerp(45f, -5f, u * u));
            Pose(Leap, Math.Clamp(MathF.Sin(MathF.PI * u) * 1.3f, 0f, 1f));
        }
        else
        {
            float down = Math.Clamp(1f - (now - _landTime) / 0.55f, 0f, 1f);
            lean = MathHelper.ToRadians(12f * down * down);
            // How far the bent legs lift the feet: lower the body by as much.
            crouch = 0.3f * down * down;
            Pose(Landing, down * down);
        }
        position.Z -= crouch;
        _actor.Position = position;
        // Lean about the model's own left-right axis, then turn to face +Y.
        _actor.RotationMatrix = Matrix.CreateRotationX(lean) * Matrix.CreateRotationZ(ActorYaw);
    }

    private void Pose((string Bone, Vector3 Degrees)[] pose, float amount)
    {
        SkinningData skeleton = SkinningData.From(_actor.Model);
        if (skeleton == null) return;
        _actor.BonePose.Clear();
        for (int i = 0; i < skeleton.BoneCount; i++)
        {
            string name = skeleton.BoneNames[i];
            name = name.Substring(name.LastIndexOf(':') + 1);
            foreach (var (bone, degrees) in pose)
            {
                if (bone != name) continue;
                Vector3 turn = degrees * (MathHelper.Pi / 180f) * amount;
                _actor.BonePose.Set(skeleton, i, Quaternion.CreateFromYawPitchRoll(turn.Y, turn.X, turn.Z));
                break;
            }
        }
    }

    private void Clear()
    {
        DestroyAllSpawned();
        _ring.Clear();
        _inner.Clear();
        _sparks.Clear();
        _disc = null;
        _actor = null;
        _animator = null;
    }
}
