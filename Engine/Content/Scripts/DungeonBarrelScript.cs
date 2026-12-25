using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>An explosive barrel: 8 force or more sets it off after 0.15 s (24 force within 3 m), and barrels set each other off.</summary>
public sealed class DungeonBarrelScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-barrel";

    private const float Needed = 8f, Fuse = 0.15f, BlastForce = 24f, BlastRadius = 3f;
    private static readonly List<DungeonBarrelScript> Barrels = new();

    private float _taken, _fuse = -1f;

    public override void Start()
    {
        _taken = 0f;
        _fuse = -1f;
        Barrels.Add(this);
    }

    public override void Stop() => Barrels.Remove(this);

    public void TakeForce(float force)
    {
        _taken += force;
        if (_taken >= Needed && _fuse < 0f) _fuse = Fuse;
    }

    /// <summary>Every barrel within a blast takes its force.</summary>
    public static void Blasted(Vector3 point, float radius)
    {
        foreach (DungeonBarrelScript barrel in Barrels)
            if (Vector3.Distance(barrel.GameObject.Position, point) <= radius + 0.5f) barrel.TakeForce(BlastForce);
    }

    public override void Update()
    {
        if (_fuse < 0f || (_fuse -= DeltaTime) > 0f) return;
        _fuse = -1f;
        Barrels.Remove(this);
        Vector3 at = Position + new Vector3(0f, 0f, 0.6f);
        GameObject.WorldTransform.Hidden = true;
        // Out of the world: the blast's rays and pushes must not meet the barrel that made it.
        Position = new Vector3(Position.X, Position.Y, -60f);
        DungeonState.MeleeHit = false;
        DungeonCombat.Blast(this, at, BlastRadius, BlastForce, ScriptBehaviour.FindScript<DungeonPlayerScript>(FindGameObject("Player")));
    }
}
