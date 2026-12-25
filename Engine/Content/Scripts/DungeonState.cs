using Engine.Entities;
using Engine.Logic;
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>Something on the floor the player can use with E: a chest or an item.</summary>
public interface IDungeonUsable
{
    Vector3 Where { get; }
    float Reach { get; }
    string Prompt { get; }
    /// <summary>The item to show on the card, or null.</summary>
    Item Card { get; }
    void Use();
}

/// <summary>What one run of the Bone City carries between its scripts: inventory, ammo, score and HUD messages.</summary>
public static class DungeonState
{
    public const int BagSize = 12;

    public static readonly Item[] Guns = new Item[2];
    public static int Active;
    public static Item Melee;
    public static readonly List<Item> Bag = new();
    private static readonly int[] Ammo = new int[5];
    public static int Score, Multiplier = 1, Pops, Kills, Rooms, Seed;
    public static float Seconds, LastDefeat = -100f;
    public static Item Best;
    public static DungeonLoot Loot = new(1);
    public static string Message = "", RoomName = "", Prompt = "";
    public static float MessageSeconds;
    public static int Version;
    public static readonly List<IDungeonUsable> Usables = new();
    /// <summary>The usable thing nearest the player, or null.</summary>
    public static IDungeonUsable Focus;
    /// <summary>The boss's armour, 0 to 1; negative while there is no boss.</summary>
    public static float BossHealth = -1f;
    /// <summary>Set by the game when the run is over; the HUD shows the summary.</summary>
    public static bool Won;
    /// <summary>True while the force being dealt comes from a melee weapon or a fist (melee kills always drop ammo).</summary>
    public static bool MeleeHit;
    /// <summary>A fixed seed for the next run (the bot's checks); 0 picks one.</summary>
    public static int NextSeed;

    public static Item Gun => Guns[Active];
    /// <summary>The force multiplier of things that drop now: +6 % for every room cleared.</summary>
    public static float Level => 1f + 0.06f * Rooms;

    public static void Reset()
    {
        // ScriptRandom, so that a command-line run with --seed repeats its loot.
        Seed = NextSeed != 0 ? NextSeed : ScriptRandom.Range(1, 1_000_000);
        Loot = new DungeonLoot(Seed);
        Guns[0] = DungeonItems.NewGun("pistol");
        Guns[1] = null;
        Active = 0;
        Melee = DungeonItems.NewMelee("fists");
        Bag.Clear();
        Array.Clear(Ammo);
        Ammo[(int)AmmoType.Light] = 120;
        Ammo[(int)AmmoType.Shells] = 18;
        Ammo[(int)AmmoType.Heavy] = 60;
        Ammo[(int)AmmoType.Bombs] = 4;
        Score = Pops = Kills = Rooms = 0;
        Multiplier = 1;
        Seconds = 0f;
        LastDefeat = -100f;
        Best = null;
        Message = RoomName = Prompt = "";
        MessageSeconds = 0f;
        MeleeHit = false;
        Focus = null;
        BossHealth = -1f;
        Won = false;
        Version++;
    }

    public static int Rounds(AmmoType type) => Ammo[(int)type];

    public static void AddAmmo(AmmoType type, int count)
    {
        if (type == AmmoType.Endless) return;
        Ammo[(int)type] = Math.Clamp(Ammo[(int)type] + count, 0, DungeonItems.MaxAmmo(type));
        Version++;
    }

    public static void Show(string message, float seconds = 2.2f)
    {
        Message = message ?? "";
        MessageSeconds = seconds;
        Version++;
    }

    /// <summary>
    /// Takes an item off the floor: a gun into the empty slot (or instead of the gun in hand), a melee weapon instead of
    /// the one carried, an attachment into the bag. False when the bag is full. <paramref name="dropped"/> is what
    /// falls out of the hand, or null.
    /// </summary>
    public static bool Take(Item item, out Item dropped)
    {
        dropped = null;
        Note(item);
        switch (item.Kind)
        {
            case ItemKind.Attachment:
                if (Bag.Count >= BagSize) return false;
                Bag.Add(item);
                break;
            case ItemKind.Melee:
                dropped = Melee is { Key: not "fists" } ? Melee : null;
                Melee = item;
                break;
            default:
                int slot = Guns[0] == null ? 0 : Guns[1] == null ? 1 : Active;
                dropped = Guns[slot];
                Guns[slot] = item;
                Active = slot;
                break;
        }
        Version++;
        return true;
    }

    /// <summary>Puts a bag attachment on a gun; what was in the slot goes back to the bag. Returns why not, or null.</summary>
    public static string Fit(Item gun, Item attachment)
    {
        if (gun == null) return "no gun";
        string refused = gun.Refuses(attachment);
        if (refused != null) return refused;
        Item old = gun.FittedIn(attachment.Attachment.Slot);
        Bag.Remove(attachment);
        if (old != null) { gun.Fitted.Remove(old); Bag.Add(old); }
        gun.Fitted.Add(attachment);
        TrimRounds(gun);
        Version++;
        return null;
    }

    public static bool Unfit(Item gun, Item attachment)
    {
        if (gun == null || Bag.Count >= BagSize || !gun.Fitted.Remove(attachment)) return false;
        Bag.Add(attachment);
        TrimRounds(gun);
        Version++;
        return true;
    }

    private static void TrimRounds(Item gun)
    {
        if (gun.Rounds >= 0) gun.Rounds = Math.Min(gun.Rounds, DungeonItems.Compute(gun).Magazine);
    }

    /// <summary>Remembers the best weapon seen, for the summary.</summary>
    public static void Note(Item item)
    {
        if (item == null || item.Kind == ItemKind.Attachment) return;
        if (Best == null || item.Rarity > Best.Rarity) Best = item;
    }

    public static void Award(int points, float now)
    {
        Multiplier = now - LastDefeat <= 4f ? Math.Min(4, Multiplier + 1) : 1;
        LastDefeat = now;
        Score += points * Multiplier;
        Version++;
    }

    /// <summary>The enemies of the scene that still fight.</summary>
    public static IEnumerable<PunchEnemyScript> Enemies()
    {
        var entities = GameFlow.SceneLogic?.BasicEntities;
        if (entities == null) yield break;
        // A copy: callers hurt what they walk over, and a death can add or remove gameobjects.
        foreach (BasicEntity entity in entities.ToArray())
        {
            var enemy = ScriptBehaviour.FindScript<PunchEnemyScript>(entity);
            if (enemy != null && enemy.State != PunchEnemyScript.EnemyState.Defeated) yield return enemy;
        }
    }
}
