using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// A chest: the body carries this script, the lid is the gameobject "&lt;name&gt; Lid" with its pivot on the hinge. E within
/// 2 m turns the lid and the items hop out in front. A locked chest opens once its room is cleared.
/// </summary>
public sealed class DungeonChestScript : ScriptBehaviour, IDungeonUsable
{
    public const string ScriptId = "dungeon-chest";
    private const float OpenSeconds = 0.35f, OpenAngle = 1.9f;

    public ChestTier Tier = ChestTier.Wood;
    public bool Locked;

    public bool Opened { get; private set; }
    public Vector3 Where => Position + new Vector3(0f, 0f, 0.8f);
    public float Reach => Opened ? 0f : 2.2f;
    public string Prompt => Locked ? "Locked" : GetComponent<InteractableComponent>()?.Prompt ?? "E  Open";
    public Item Card => null;

    private BasicEntity _lid;
    private Matrix _closed;
    private float _opening = -1f;

    public override void Start()
    {
        Opened = false;
        _opening = -1f;
        _lid = FindGameObject(GameObject.Name + " Lid");
        _closed = _lid?.RotationMatrix ?? Matrix.Identity;
        DungeonState.Usables.Add(this);
    }

    public override void Stop() => DungeonState.Usables.Remove(this);

    public void Unlock()
    {
        Locked = false;
        DungeonState.Version++;
    }

    public void Use()
    {
        if (Opened) return;
        if (Locked) { DungeonState.Show("LOCKED  -  clear the fight first", 1.5f); return; }
        Opened = true;
        _opening = 0f;
        DungeonState.Version++;
        List<Item> items = DungeonState.Loot.Open(Tier, DungeonState.Level);
        Rarity best = items.Max(i => i.Rarity);
        PlaySound("Audio/Dungeon/chest.wav", 0.9f);
        PlaySound($"Audio/Dungeon/chime{(int)best}.wav", 0.8f);
        DungeonEffectsScript.Current?.Sparks(Position + new Vector3(0f, 0f, 0.8f), 14 + 10 * (int)best);
        // In front of the chest, side by side.
        Vector3 front = Vector3.TransformNormal(-Vector3.UnitY, GameObject.RotationMatrix);
        Vector3 side = Vector3.TransformNormal(Vector3.UnitX, GameObject.RotationMatrix);
        for (int i = 0; i < items.Count; i++)
        {
            Vector3 to = Position + front * (1.3f + 0.25f * (i % 2)) + side * ((i - (items.Count - 1) * 0.5f) * 1.2f);
            DungeonState.Note(items[i]);
            DungeonPickupScript.Current?.Drop(items[i], Position + new Vector3(0f, 0f, 0.8f), to);
        }
        Log($"BOT chest={GameObject.Name} " + string.Join(", ", items.Select(i => $"{i.Rarity} {i.Name}")));
    }

    public override void Update()
    {
        if (_opening < 0f || _lid == null || GameFlow.Paused) return;
        _opening = Math.Min(OpenSeconds, _opening + DeltaTime);
        float u = _opening / OpenSeconds;
        _lid.RotationMatrix = Matrix.CreateRotationX(-OpenAngle * (1f - (1f - u) * (1f - u))) * _closed;
    }
}
