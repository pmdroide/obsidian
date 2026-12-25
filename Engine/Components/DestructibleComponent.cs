using System.Text.Json.Serialization;
using Engine.Destruction;
using Engine.Entities;
using Engine.Physics;
using Engine.Voxels;
using Microsoft.Xna.Framework;

namespace Engine.Components;

/// <summary>Where a <see cref="DestructibleComponent"/> gets its voxels from.</summary>
public enum DestructibleSource
{
    /// <summary>A <c>.structure</c> file in <c>Content/Structures</c>.</summary>
    StructureFile,
    /// <summary>The gameobject's own closed mesh, filled with voxels of one material.</summary>
    FromModel,
}

/// <summary>What holds a destructible structure up.</summary>
public enum DestructibleAnchor
{
    /// <summary>The bottom layer stands on the ground; whatever stops being connected to it falls.</summary>
    Bottom,
    /// <summary>Nothing: a loose object that falls (and breaks) as soon as Play starts.</summary>
    None,
}

public enum DamageOutcome { Broke, TooWeak, Missed, Unbreakable, NotReady }

/// <summary>What one <see cref="DestructibleComponent.TryDamage"/> did. <paramref name="Block"/> and
/// <paramref name="PowerNeeded"/> (the least that would have broken a voxel at that place and radius) are set for
/// <see cref="DamageOutcome.TooWeak"/>.</summary>
public readonly record struct DamageResult(int Removed, DamageOutcome Result, VoxelBlock Block = VoxelBlock.Air,
    float PowerNeeded = 0);

/// <summary>
/// Turns a gameobject into a building of small voxels (0.2 m by default) that can be smashed. Punches, blasts and
/// falling chunks remove voxels (<see cref="Damage(Vector3, float, float, Vector3)"/>); whatever is cut off falls as a
/// solid piece that breaks again when it lands; and unless <see cref="Collapse"/> is off a building also gives way when
/// what holds it up is overloaded: knock out a pillar and the rest takes the extra weight, creaks, and comes down.
/// The structure is built and drawn while editing too; only Play changes it and Stop restores it. The gameobject's
/// own model and collider are replaced, its scale is ignored (From Model applies it while filling), and it is moved
/// and rotated as a whole, never scaled. See Docs/markdown/Destructible_Structures.md.
/// </summary>
public sealed class DestructibleComponent : GameComponent
{
    public const string TypeId = "destructible";

    [JsonConverter(typeof(JsonStringEnumConverter))]
    public DestructibleSource Source { get; set; } = DestructibleSource.StructureFile;
    /// <summary>Name of the file in Content/Structures (without ".structure").</summary>
    public string Structure { get; set; } = "";
    /// <summary>From Model: what the filled mesh is made of.</summary>
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public VoxelBlock Material { get; set; } = VoxelBlock.Concrete;
    /// <summary>From Model: voxel edge length in metres (0.1 to 0.5).</summary>
    public float VoxelSize { get; set; } = 0.2f;
    [JsonConverter(typeof(JsonStringEnumConverter))]
    public DestructibleAnchor Anchor { get; set; } = DestructibleAnchor.Bottom;
    /// <summary>Off = only connectivity counts (what is cut off falls), like Teardown; on = weight and strength matter too.</summary>
    public bool Collapse { get; set; } = true;
    /// <summary>Scales crush and hang strength: the level designer's main dial. Above 1 stands more, below 1 less.</summary>
    public float StrengthScale { get; set; } = 1f;
    /// <summary>Scales the power needed to break a voxel; 0 = it can't be damaged.</summary>
    public float ToughnessScale { get; set; } = 1f;
    /// <summary>Scales the dust thrown when voxels break (0..5).</summary>
    public float DustAmount { get; set; } = 1f;
    /// <summary>Scales the shake, sounds and big dust clouds of this structure (0 = none, 1 = normal). Never changes what falls.</summary>
    public float EffectsScale { get; set; } = 1f;

    public float ClampedVoxelSize => float.IsFinite(VoxelSize) ? Math.Clamp(VoxelSize, VoxelGrid.MinVoxelSize, VoxelGrid.MaxVoxelSize) : 0.2f;
    public float ClampedStrengthScale => float.IsFinite(StrengthScale) ? Math.Clamp(StrengthScale, 0.05f, 100f) : 1f;
    public float ClampedToughnessScale => float.IsFinite(ToughnessScale) ? Math.Clamp(ToughnessScale, 0f, 100f) : 1f;
    public float ClampedEffectsScale => float.IsFinite(EffectsScale) ? Math.Clamp(EffectsScale, 0f, 2f) : 1f;
    public float ClampedDustAmount => float.IsFinite(DustAmount) ? Math.Clamp(DustAmount, 0f, 5f) : 1f;

    /// <summary>Voxels were removed: where (world) and how much material, in cubic metres.</summary>
    public event Action<Vector3, float> Damaged;
    /// <summary>Something is giving way: where (world) and how heavy the part that falls is, in kg.</summary>
    public event Action<Vector3, float> Collapsing;

    /// <summary>The built structure, or null while there is none (a missing file, the component is off).</summary>
    [JsonIgnore] internal DestructibleStructure Runtime { get; set; }
    [JsonIgnore] internal BasicEntity Owner { get; set; }

    /// <summary>Voxels left in the standing structure (0 when there is none).</summary>
    [JsonIgnore] public int VoxelCount => Runtime?.VoxelCount ?? 0;
    /// <summary>Falling or resting pieces cut off from it.</summary>
    [JsonIgnore] public int PieceCount => Runtime?.PieceCount ?? 0;
    /// <summary>Voxels left in the standing structure divided by the voxels it was built with, 0 to 1.</summary>
    [JsonIgnore] public float Health => Runtime?.Health ?? 0f;
    /// <summary>The worst load divided by strength anywhere right now (below 1 stands; 0 until the first check).
    /// It is a load, not health: see <see cref="Health"/>.</summary>
    [JsonIgnore] public float Integrity => Runtime?.Integrity ?? 0f;
    /// <summary>Why the structure could not be built, or null.</summary>
    [JsonIgnore] public string Error => Runtime?.Error;

    /// <summary>
    /// Removes the voxels within <paramref name="radius"/> metres of a world point that <paramref name="power"/> can
    /// break (power falls off towards the edge). Works on the standing structure and on its fallen pieces. Returns how
    /// many voxels went. Only while playing.
    /// </summary>
    public int Damage(Vector3 point, float radius, float power, Vector3 direction) =>
        TryDamage(point, radius, power, direction).Removed;

    /// <summary>Same as <see cref="Damage(Vector3, float, float, Vector3)"/>, and says why nothing broke.</summary>
    public DamageResult TryDamage(Vector3 point, float radius, float power, Vector3 direction) =>
        Runtime?.Damage(point, radius, power, direction) ?? new DamageResult(0, DamageOutcome.NotReady);

    /// <summary>Same, at a ray hit (also works when the hit is a piece that fell off).</summary>
    public int Damage(RaycastHit hit, float radius, float power, Vector3 direction) =>
        Damage(hit.Point, radius, power, direction);

    internal void RaiseDamaged(Vector3 point, float volume) => Damaged?.Invoke(point, volume);
    internal void RaiseCollapsing(Vector3 point, float mass) => Collapsing?.Invoke(point, mass);

    public override void OnStop()
    {
        // The structure itself is the scene system's: Stop makes it start over (see DestructibleSystem).
        Runtime?.OnPlayStopped();
    }

    public override void OnRemoved(BasicEntity owner)
    {
        Runtime?.Dispose();
        Runtime = null;
    }
}
