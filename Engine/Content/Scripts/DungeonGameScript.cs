using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Engine.Scripting;

/// <summary>
/// The run of the Bone City (PunchDungeon), on the manager gameobject: the multiplier running out, starting again after
/// dying (Enter, R or gamepad A), and the way out: a portal opens when the boss chest has been opened, walking into it
/// wins, and the HUD shows the summary.
/// </summary>
public sealed class DungeonGameScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-game";
    private const int RingPieces = 28;
    private const float Radius = 1.35f;

    [Tooltip("The chest whose opening opens the way out")]
    public string LastChest = "Boss Chest";
    [Tooltip("Centre of the portal")]
    public Vector3 Portal = new(0f, 108f, 1.45f);

    private readonly List<BasicEntity> _ring = new();
    private float _clock, _deadFor, _wonFor, _openFor = -1f;

    public override void Start()
    {
        _ring.Clear();
        _clock = _deadFor = _wonFor = 0f;
        _openFor = -1f;
    }

    public override void Stop()
    {
        DestroyAllSpawned();
        _ring.Clear();
    }

    public override void Update()
    {
        float dt = DeltaTime;
        _clock += dt;
        if (DungeonState.Multiplier > 1 && DungeonState.Seconds - DungeonState.LastDefeat > 4f)
        {
            DungeonState.Multiplier = 1;
            DungeonState.Version++;
        }

        var player = FindScript<DungeonPlayerScript>(FindGameObject("Player"));
        if (player == null) return;
        bool again = GameInput.WasPressed(Keys.Enter) || GameInput.WasPressed(Buttons.A);
        if (player.IsDead)
        {
            _deadFor += dt;
            if (_deadFor > 1f && (again || GameInput.WasPressed(Keys.R))) GameFlow.ReloadScene();
            return;
        }
        if (DungeonState.Won)
        {
            _wonFor += dt;
            if (_wonFor > 1f && (again || GameInput.WasPressed(Keys.R))) GameFlow.ReloadScene();
            return;
        }

        if (_openFor < 0f)
        {
            if (FindScript<DungeonChestScript>(FindGameObject(LastChest)) is not { Opened: true }) return;
            Open();
        }
        _openFor += dt;
        Animate();
        Vector3 to = player.Position - Portal;
        if (_openFor > 1f && new Vector2(to.X, to.Y).Length() < 1f)
        {
            DungeonState.Won = true;
            DungeonState.Version++;
            PlaySound("Audio/Dungeon/chime4.wav", 1f);
            Log($"BOT won time={DungeonState.Seconds:0} score={DungeonState.Score} pops={DungeonState.Pops} kills={DungeonState.Kills}");
        }
    }

    private void Open()
    {
        _openFor = 0f;
        for (int i = 0; i < RingPieces; i++)
        {
            BasicEntity part = Spawn("Cube", Portal, "Portal Ring");
            part?.AddComponent(new MaterialComponent
            {
                MaterialType = MaterialEffect.MaterialTypes.Emissive, Red = 0.15f, Green = 0.6f, Blue = 1f,
                Roughness = 0.5f, EmissiveStrength = 3f, CastShadows = false,
            });
            _ring.Add(part);
        }
        DungeonState.Show("THE WAY OUT IS OPEN", 3f);
        PlaySound("Audio/Dungeon/chime3.wav", 0.9f);
    }

    // The ring of the PunchTest intro's portal: turning pieces facing the way the player comes.
    private void Animate()
    {
        float radius = Radius * Math.Clamp(_openFor / 0.7f, 0.01f, 1f);
        for (int i = 0; i < _ring.Count; i++)
        {
            BasicEntity part = _ring[i];
            if (part == null) continue;
            float angle = _clock * 1.6f + i * MathHelper.TwoPi / _ring.Count;
            var tangent = new Vector3(-MathF.Sin(angle), 0f, MathF.Cos(angle));
            Matrix rotation = Matrix.Identity;
            rotation.Right = tangent;
            rotation.Up = Vector3.UnitY;
            rotation.Backward = Vector3.Cross(tangent, Vector3.UnitY);
            part.Position = Portal + new Vector3(MathF.Cos(angle), 0f, MathF.Sin(angle)) * radius;
            part.RotationMatrix = rotation;
            part.Scale = new Vector3(radius * MathHelper.Pi / _ring.Count * 0.8f, 0.06f, 0.1f * (1f + 0.35f * MathF.Sin(i * 2.3f + _clock * 6f)));
        }
    }
}
