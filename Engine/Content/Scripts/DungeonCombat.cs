using Engine.Components;
using Engine.Entities;
using Engine.Physics;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>Hurting enemies without a ray of one's own: melee arcs and blasts.</summary>
public static class DungeonCombat
{
    /// <summary>Where a standing enemy's body parts are, as heights above its feet (m, at scale 1).</summary>
    public static Vector3 PartPoint(PunchEnemyScript enemy, BodyRegion region)
    {
        BasicEntity entity = enemy.GameObject;
        var ragdoll = entity.GetComponent<RagdollComponent>()?.Ragdoll;
        var dismember = entity.GetComponent<DismemberComponent>();
        if (ragdoll != null && dismember != null)
            for (int i = 0; i < ragdoll.Rig.Parts.Count(); i++)
                if (ragdoll.IsPartAlive(i) && dismember.RegionOf(i) == region) return ragdoll.PartPosition(i);
        return Centre(entity);
    }

    /// <summary>The middle of an enemy's body, wherever it stands or lies.</summary>
    public static Vector3 Centre(BasicEntity entity)
    {
        var ragdoll = entity.GetComponent<RagdollComponent>();
        if (ragdoll is { IsActive: true, Ragdoll: { } body }) return body.PartPosition(0);
        return entity.Position + new Vector3(0f, 0f, 1f * entity.Scale.Z);
    }

    /// <summary>
    /// A hit on <paramref name="enemy"/> made without a ray: the ragdoll part nearest <paramref name="point"/> takes
    /// the force.
    /// </summary>
    public static bool Hit(PunchEnemyScript enemy, Vector3 point, Vector3 direction, float force)
    {
        var hit = new RaycastHit { GameObject = enemy.GameObject, Point = point, Normal = -direction };
        return enemy.TakeShot(hit, direction, force);
    }

    /// <summary>
    /// A blast: structures break and props fly (<see cref="ScriptBehaviour.Explode"/>, which does not hurt characters),
    /// then every enemy in range takes the force, down to 30 % of it at the edge, and the player a quarter.
    /// </summary>
    public static void Blast(ScriptBehaviour from, Vector3 point, float radius, float force, DungeonPlayerScript player)
    {
        from.Explode(point, radius * 0.75f, Math.Clamp(force * 0.4f, 6f, 14f));
        foreach (PunchEnemyScript enemy in DungeonState.Enemies())
        {
            Vector3 centre = Centre(enemy.GameObject);
            Vector3 offset = centre - point;
            float distance = offset.Length();
            if (distance > radius) continue;
            Vector3 direction = distance > 1e-3f ? offset / distance : Vector3.UnitZ;
            Hit(enemy, centre - direction * 0.2f, direction, force * MathHelper.Lerp(1f, 0.3f, distance / radius));
        }
        if (player != null)
        {
            float distance = Vector3.Distance(player.Position, point);
            if (distance <= radius) player.Hurt(force * MathHelper.Lerp(1f, 0.3f, distance / radius) * 0.25f, point);
        }
        DungeonBarrelScript.Blasted(point, radius);
        DungeonEffectsScript.Current?.Explosion(point, radius);
    }
}
