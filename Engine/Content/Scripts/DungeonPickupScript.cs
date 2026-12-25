using Engine.Components;
using Engine.Entities;
using Engine.Logic;
using Engine.Recources;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>
/// The items lying in the Bone City, on the game manager: each turns slowly over the floor with a glowing column in its
/// rarity's colour. E takes the nearest; what it replaces in the hand is dropped.
/// </summary>
public sealed class DungeonPickupScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-pickup";
    private const float FlightSeconds = 0.5f, Hover = 0.6f;

    public static DungeonPickupScript Current { get; private set; }

    public sealed class Pickup : IDungeonUsable
    {
        internal DungeonPickupScript Owner;
        public Item Item { get; internal set; }
        internal BasicEntity Model, Column;
        internal Vector3 From, To;
        internal float Age;

        public Vector3 Where => To + new Vector3(0f, 0f, 1f);
        public float Reach => Age >= FlightSeconds ? 1.7f : 0f;
        public string Prompt => Item.Kind == ItemKind.Attachment && DungeonState.Bag.Count >= DungeonState.BagSize
            ? "Bag full" : "E  Take";
        public Item Card => Item;
        public void Use() => Owner.Take(this);
    }

    private readonly List<Pickup> _pickups = new();
    public IReadOnlyList<Pickup> Pickups => _pickups;

    public override void Start()
    {
        Current = this;
        _pickups.Clear();
        DungeonState.Usables.RemoveAll(u => u is Pickup);
    }

    public override void Stop()
    {
        DungeonState.Usables.RemoveAll(u => u is Pickup);
        if (Current == this) Current = null;
    }

    public static Vector3 Colour(Rarity rarity)
    {
        string hex = DungeonItems.RarityColours[(int)rarity];
        return new Vector3(Convert.ToInt32(hex.Substring(1, 2), 16), Convert.ToInt32(hex.Substring(3, 2), 16),
            Convert.ToInt32(hex.Substring(5, 2), 16)) / 255f;
    }

    /// <summary>Puts an item on the floor at <paramref name="to"/>, hopping there from <paramref name="from"/>.</summary>
    public void Drop(Item item, Vector3 from, Vector3 to)
    {
        if (item?.Model == null) return;
        BasicEntity model = Spawn(item.Model, from, item.Name);
        BasicEntity column = Spawn("Cube", to, "Item Column");
        if (model == null || column == null) return;
        Vector3 colour = Colour(item.Rarity);
        column.AddComponent(new MaterialComponent
        {
            MaterialType = MaterialEffect.MaterialTypes.Emissive, Red = colour.X, Green = colour.Y, Blue = colour.Z,
            EmissiveStrength = 1.6f, CastShadows = false,
        });
        float height = 0.7f + 0.25f * (int)item.Rarity;
        column.Scale = new Vector3(0.035f, 0.035f, height);
        column.WorldTransform.Hidden = true;
        model.Scale = new Vector3(item.Kind == ItemKind.Attachment ? 2f : 1.1f);
        var pickup = new Pickup { Owner = this, Item = item, Model = model, Column = column, From = from, To = to };
        _pickups.Add(pickup);
        DungeonState.Usables.Add(pickup);
    }

    public void Take(Pickup pickup)
    {
        if (!_pickups.Contains(pickup)) return;
        if (!DungeonState.Take(pickup.Item, out Item dropped)) { DungeonState.Show("BAG FULL", 1.5f); return; }
        PlaySound("Audio/Dungeon/pickup.wav", 0.8f);
        Destroy(pickup.Model);
        Destroy(pickup.Column);
        _pickups.Remove(pickup);
        DungeonState.Usables.Remove(pickup);
        DungeonState.Focus = null;
        if (dropped != null) Drop(dropped, pickup.Where, pickup.To);
    }

    public override void Update()
    {
        if (GameFlow.Paused) return;
        float dt = DeltaTime;
        foreach (Pickup pickup in _pickups)
        {
            pickup.Age += dt;
            float u = Math.Min(1f, pickup.Age / FlightSeconds);
            Vector3 position = Vector3.Lerp(pickup.From, pickup.To + new Vector3(0f, 0f, Hover), u);
            position.Z += 4f * u * (1f - u);
            if (u >= 1f) position.Z += MathF.Sin(pickup.Age * 2.5f) * 0.06f;
            pickup.Model.Position = position;
            pickup.Model.RotationMatrix = Matrix.CreateRotationZ(pickup.Age * 1.5f);
            if (u < 1f) continue;
            pickup.Column.WorldTransform.Hidden = false;
            pickup.Column.Position = pickup.To + new Vector3(0f, 0f, pickup.Column.Scale.Z);
        }
    }
}
