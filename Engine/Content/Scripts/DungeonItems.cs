namespace Engine.Scripting;

/// <summary>
/// Data and rules of the Bone City's weapons (no engine objects, so it can be checked without graphics, see
/// Tests/Components/DungeonItemChecks.cs). Force is what a limb takes before it comes off (head 4, arm 8, leg 10,
/// torso 14 on a plain skeleton).
/// </summary>
public enum Rarity { Common, Uncommon, Rare, Epic, Legendary }

public enum ItemKind { Gun, Melee, Attachment }

public enum AmmoType { Endless, Light, Shells, Heavy, Bombs }

public enum AttachmentSlot { Muzzle, Optic, Magazine, Under, Stock }

public enum Perk { None, Splinter, Marrow, Rattle, LastWord }

public enum ChestTier { Wood, Iron, Gold, Boss }

public sealed record GunDef(string Key, string Name, string Class, float Force, int Pellets, float Rate, int Magazine,
    float Reload, float Spread, float Range, AmmoType Ammo)
{
    public bool Automatic { get; init; }
    public int Burst { get; init; } = 1;
    /// <summary>Enemies a bullet goes through (1 = stops at the first).</summary>
    public int Pierce { get; init; } = 1;
    public float SpinUp { get; init; }
    /// <summary>Walking speed while firing (1 = full).</summary>
    public float MoveFactor { get; init; } = 1f;
    /// <summary>Above 0 the shot is a projectile that explodes with this radius (m).</summary>
    public float Blast { get; init; }
    public float ProjectileSpeed { get; init; }
    public bool Arcs { get; init; }
    public float Kick { get; init; } = 0.06f;
    public string Sound { get; init; }
    public string Model => "dg_" + Key;
    public bool Shotgun => Class == "Shotgun";
}

public sealed record MeleeDef(string Key, string Name, float Force, float Rate, float Reach, float Arc)
{
    /// <summary>Extra force on arms and legs (the axe).</summary>
    public float LimbBonus { get; init; }
    /// <summary>Power against Destructible walls; 0 leaves them alone.</summary>
    public float StructurePower { get; init; }
    public string Model => Key == "fists" ? null : "dg_" + Key;
}

public sealed record AttachmentDef(string Key, string Name, AttachmentSlot Slot, string Text)
{
    public bool ShotgunsOnly { get; init; }
    public string Model => "dg_" + Key;
}

/// <summary>One thing in the world or in the inventory.</summary>
public sealed class Item
{
    public ItemKind Kind;
    public string Key;
    public Rarity Rarity;
    /// <summary>Force multiplier for the depth it dropped at (1 = first room, +0.06 a room).</summary>
    public float Level = 1f;
    public Perk Perk;
    public readonly List<Item> Fitted = new();
    /// <summary>Rounds in a gun's magazine; -1 = full (never fired).</summary>
    public int Rounds = -1;

    public GunDef Gun => Kind == ItemKind.Gun ? DungeonItems.Gun(Key) : null;
    public MeleeDef Melee => Kind == ItemKind.Melee ? DungeonItems.Melee(Key) : null;
    public AttachmentDef Attachment => Kind == ItemKind.Attachment ? DungeonItems.Attachment(Key) : null;
    public string Name => Gun?.Name ?? Melee?.Name ?? Attachment?.Name ?? Key;
    public string Model => Gun?.Model ?? Melee?.Model ?? Attachment?.Model;
    public int Slots => DungeonItems.Slots[(int)Rarity];
    public Item FittedIn(AttachmentSlot slot) => Fitted.FirstOrDefault(a => a.Attachment.Slot == slot);

    /// <summary>Why <paramref name="attachment"/> cannot go on this gun, or null when it can.</summary>
    public string Refuses(Item attachment)
    {
        if (Kind != ItemKind.Gun || attachment?.Kind != ItemKind.Attachment) return "not an attachment";
        if (attachment.Attachment.ShotgunsOnly && !Gun.Shotgun) return "shotguns only";
        if (FittedIn(attachment.Attachment.Slot) == null && Fitted.Count >= Slots) return "no free slot";
        return null;
    }
}

/// <summary>What a gun does with its rarity, level and attachments applied.</summary>
public sealed class GunStats
{
    public float Force, Rate, Reload, Spread, SpreadGrowth, PelletCone, Range, HeadBonus, MoveBonus, Kick, MeleeBonus, CameraReach;
    public float GrenadeCooldown;       // 0 = no grenade tube
    public int Pellets, Magazine;

    /// <summary>A rough worth, for comparing two guns (damage per second at full aim, with magazine and range).</summary>
    public float Worth => Force * Pellets * Rate * (1f + HeadBonus * 0.3f) * MathF.Sqrt(Magazine / (Magazine + Rate * Reload * 0.5f))
                          * (0.7f + 0.3f * MathF.Min(Range / 30f, 1.5f));
}

public static class DungeonItems
{
    public static readonly string[] RarityNames = { "Common", "Uncommon", "Rare", "Epic", "Legendary" };
    public static readonly string[] RarityColours = { "#C9C2B4", "#5BD66A", "#3FA2FF", "#FF5BC8", "#FFB52E" };
    public static readonly float[] ForceByRarity = { 1f, 1.15f, 1.35f, 1.6f, 2f };
    public static readonly float[] EffectByRarity = { 1f, 1.15f, 1.3f, 1.5f, 1.8f };
    public static readonly int[] Slots = { 1, 2, 3, 4, 5 };
    public static readonly int[] MinFitted = { 0, 0, 1, 2, 3 };
    public static readonly int[] MaxFitted = { 0, 1, 1, 2, 3 };
    public static int MaxAmmo(AmmoType type) => type switch
    {
        AmmoType.Light => 240, AmmoType.Shells => 36, AmmoType.Heavy => 160, AmmoType.Bombs => 12, _ => 0,
    };

    private const string S = "Audio/Dungeon/";

    public static readonly GunDef[] Guns =
    {
        new("pistol", "Pistol", "Sidearm", 5, 1, 4, 12, 1.1f, 1.5f, 25, AmmoType.Endless) { Sound = S + "sidearm.wav" },
        new("revolver", "Revolver", "Sidearm", 11, 1, 2, 6, 1.8f, 1, 28, AmmoType.Endless) { Kick = 0.16f, Sound = S + "revolver.wav" },
        new("smg", "SMG", "SMG", 2.6f, 1, 14, 32, 1.5f, 5, 18, AmmoType.Light) { Automatic = true, Kick = 0.025f, Sound = S + "smg.wav" },
        new("rifle", "Rifle", "Rifle", 4.2f, 1, 9, 30, 1.8f, 2.5f, 32, AmmoType.Light) { Automatic = true, Kick = 0.04f, Sound = S + "rifle.wav" },
        new("burst", "Burst Rifle", "Rifle", 5, 1, 7.5f, 24, 1.8f, 1.5f, 34, AmmoType.Light) { Burst = 3, Sound = S + "rifle.wav" },
        new("shotgun", "Shotgun", "Shotgun", 2, 9, 1.1f, 6, 2.4f, 7, 14, AmmoType.Shells) { Kick = 0.2f, Sound = S + "shotgun.wav" },
        new("autoshotgun", "Auto Shotgun", "Shotgun", 1.6f, 7, 3, 10, 2.6f, 9, 12, AmmoType.Shells) { Automatic = true, Kick = 0.12f, Sound = S + "shotgun.wav" },
        new("sniper", "Sniper", "Precision", 26, 1, 0.8f, 5, 2.4f, 0.2f, 60, AmmoType.Heavy) { Pierce = 3, Kick = 0.25f, Sound = S + "sniper.wav" },
        new("lmg", "Light Machine Gun", "Heavy", 4.6f, 1, 10, 80, 3.6f, 4, 34, AmmoType.Heavy) { Automatic = true, MoveFactor = 0.75f, Sound = S + "lmg.wav" },
        new("minigun", "Minigun", "Heavy", 2.8f, 1, 22, 150, 4.2f, 6, 26, AmmoType.Heavy) { Automatic = true, SpinUp = 0.7f, MoveFactor = 0.55f, Kick = 0.02f, Sound = S + "smg.wav" },
        new("grenadelauncher", "Grenade Launcher", "Explosive", 18, 1, 1.2f, 4, 2.8f, 1, 24, AmmoType.Bombs) { Blast = 2.5f, ProjectileSpeed = 16, Arcs = true, Kick = 0.15f, Sound = S + "launcher.wav" },
        new("rocketlauncher", "Rocket Launcher", "Explosive", 34, 1, 0.6f, 1, 2.2f, 0.5f, 40, AmmoType.Bombs) { Blast = 3.5f, ProjectileSpeed = 24, Kick = 0.3f, Sound = S + "launcher.wav" },
    };

    public static readonly MeleeDef[] Melees =
    {
        new("fists", "Fists", 4, 3, 1.9f, 40) { StructurePower = 3 },
        new("knife", "Knife", 5, 4, 1.7f, 50),
        new("sword", "Sword", 8, 2, 2.2f, 110),
        new("axe", "Axe", 13, 1.3f, 2.1f, 80) { LimbBonus = 0.3f },
        new("spear", "Spear", 9, 2, 3.1f, 20),
        new("hammer", "Hammer", 18, 0.9f, 2.2f, 60) { StructurePower = 6 },
        new("scythe", "Scythe", 10, 1.4f, 2.5f, 180),
    };

    public static readonly AttachmentDef[] Attachments =
    {
        new("compensator", "Compensator", AttachmentSlot.Muzzle, "Spread growth -35 %"),
        new("choke", "Choke", AttachmentSlot.Muzzle, "Pellet cone -40 %") { ShotgunsOnly = true },
        new("longbarrel", "Long Barrel", AttachmentSlot.Muzzle, "Range +40 %, force +10 %"),
        new("reddot", "Red Dot", AttachmentSlot.Optic, "Spread -25 %"),
        new("scope", "Scope", AttachmentSlot.Optic, "Range +50 %, see 4 m further"),
        new("skullsight", "Skull Sight", AttachmentSlot.Optic, "Force to heads +30 %"),
        new("extended", "Extended Mag", AttachmentSlot.Magazine, "+50 % rounds"),
        new("quickmag", "Quick Mag", AttachmentSlot.Magazine, "Reload -35 %"),
        new("drum", "Drum", AttachmentSlot.Magazine, "+120 % rounds, reload +30 %"),
        new("foregrip", "Foregrip", AttachmentSlot.Under, "Spread growth -40 %"),
        new("bayonet", "Bayonet", AttachmentSlot.Under, "+5 melee force"),
        new("grenadetube", "Grenade Tube", AttachmentSlot.Under, "G fires a grenade every 10 s"),
        new("lightstock", "Light Stock", AttachmentSlot.Stock, "+10 % walking speed"),
        new("heavystock", "Heavy Stock", AttachmentSlot.Stock, "Kick and spread growth -30 %"),
        new("springstock", "Spring Stock", AttachmentSlot.Stock, "+12 % shots per second"),
    };

    public static GunDef Gun(string key) => Guns.FirstOrDefault(g => g.Key == key);
    public static MeleeDef Melee(string key) => Melees.FirstOrDefault(m => m.Key == key);
    public static AttachmentDef Attachment(string key) => Attachments.FirstOrDefault(a => a.Key == key);

    public static Item NewGun(string key, Rarity rarity = Rarity.Common, float level = 1f) =>
        new() { Kind = ItemKind.Gun, Key = key, Rarity = rarity, Level = level };
    public static Item NewMelee(string key, Rarity rarity = Rarity.Common, float level = 1f) =>
        new() { Kind = ItemKind.Melee, Key = key, Rarity = rarity, Level = level };
    public static Item NewAttachment(string key, Rarity rarity = Rarity.Common) =>
        new() { Kind = ItemKind.Attachment, Key = key, Rarity = rarity };

    /// <summary>A melee weapon's force with rarity and level.</summary>
    public static float MeleeForce(Item item) => item.Melee.Force * ForceByRarity[(int)item.Rarity] * item.Level;

    public static GunStats Compute(Item item)
    {
        GunDef gun = item.Gun;
        var s = new GunStats
        {
            Force = gun.Force * ForceByRarity[(int)item.Rarity] * item.Level,
            Pellets = gun.Pellets, Rate = gun.Rate, Magazine = gun.Magazine, Reload = gun.Reload, Spread = gun.Spread,
            SpreadGrowth = 1f, PelletCone = gun.Shotgun ? gun.Spread : 0f, Range = gun.Range, Kick = gun.Kick,
        };
        float magazine = 1f;
        foreach (Item fitted in item.Fitted)
        {
            float m = EffectByRarity[(int)fitted.Rarity];
            switch (fitted.Key)
            {
                case "compensator": s.SpreadGrowth *= 1f - 0.35f * m; break;
                case "choke": if (gun.Shotgun) { s.PelletCone *= 1f - 0.4f * m; s.Spread *= 1f - 0.4f * m; } break;
                case "longbarrel": s.Range *= 1f + 0.4f * m; s.Force *= 1f + 0.1f * m; break;
                case "reddot": s.Spread *= 1f - 0.25f * m; break;
                case "scope": s.Range *= 1f + 0.5f * m; s.CameraReach += 4f * m; break;
                case "skullsight": s.HeadBonus += 0.3f * m; break;
                case "extended": magazine += 0.5f * m; break;
                case "quickmag": s.Reload *= 1f - 0.35f * m; break;
                case "drum": magazine += 1.2f * m; s.Reload *= 1.3f; break;
                case "foregrip": s.SpreadGrowth *= 1f - 0.4f * m; break;
                case "bayonet": s.MeleeBonus += 5f * m; break;
                case "grenadetube": s.GrenadeCooldown = 10f / m; break;
                case "lightstock": s.MoveBonus += 0.1f * m; break;
                case "heavystock": s.Kick *= 1f - 0.3f * m; s.SpreadGrowth *= 1f - 0.3f * m; break;
                case "springstock": s.Rate *= 1f + 0.12f * m; break;
            }
        }
        s.Magazine = Math.Max(1, (int)MathF.Round(gun.Magazine * magazine));
        return s;
    }

    // Chest chances in percent, Common to Legendary.
    public static readonly int[][] ChestChances =
    {
        new[] { 60, 28, 10, 2, 0 }, new[] { 35, 35, 20, 8, 2 }, new[] { 0, 30, 40, 22, 8 }, new[] { 0, 0, 45, 38, 17 },
    };
}

/// <summary>
/// The loot of one run: a seeded Random, weapons from a shuffled bag of classes (none repeats until all were seen),
/// the first chest always holding a gun that is not a sidearm, and two chests in a row without Rare or better making
/// the next at least Rare.
/// </summary>
public sealed class DungeonLoot
{
    private readonly Random _random;
    private readonly List<string> _bag = new();
    private int _dry, _chests;

    /// <summary>Off in the checks that compare raw chances.</summary>
    public bool Fairness = true;

    public DungeonLoot(int seed) => _random = new Random(seed);

    public Rarity RollRarity(ChestTier tier)
    {
        int[] chances = DungeonItems.ChestChances[(int)tier];
        int roll = _random.Next(100);
        for (int i = 0; i < chances.Length; i++)
        {
            roll -= chances[i];
            if (roll < 0) return (Rarity)i;
        }
        return Rarity.Legendary;
    }

    // Weapon classes: each gun class and each melee weapon is one entry of the bag.
    private static IEnumerable<string> Classes() =>
        DungeonItems.Guns.Select(g => g.Class).Distinct().Concat(new[] { "Melee" });

    public string NextClass()
    {
        if (_bag.Count == 0)
        {
            _bag.AddRange(Classes());
            for (int i = _bag.Count - 1; i > 0; i--)
            {
                int j = _random.Next(i + 1);
                (_bag[i], _bag[j]) = (_bag[j], _bag[i]);
            }
        }
        string next = _bag[0];
        _bag.RemoveAt(0);
        return next;
    }

    public Item RollWeapon(Rarity rarity, float level, string weaponClass = null)
    {
        weaponClass ??= NextClass();
        Item item;
        if (weaponClass == "Melee")
        {
            var melees = DungeonItems.Melees.Where(m => m.Key != "fists").ToArray();
            item = DungeonItems.NewMelee(melees[_random.Next(melees.Length)].Key, rarity, level);
        }
        else
        {
            var guns = DungeonItems.Guns.Where(g => g.Class == weaponClass).ToArray();
            item = DungeonItems.NewGun(guns[_random.Next(guns.Length)].Key, rarity, level);
            int fitted = _random.Next(DungeonItems.MinFitted[(int)rarity], DungeonItems.MaxFitted[(int)rarity] + 1);
            for (int tries = 0; item.Fitted.Count < fitted && tries < 40; tries++)
            {
                Item attachment = RollAttachment(rarity);
                if (item.Refuses(attachment) == null && item.FittedIn(attachment.Attachment.Slot) == null) item.Fitted.Add(attachment);
            }
            if (rarity == Rarity.Legendary) item.Perk = (Perk)(1 + _random.Next(4));
        }
        return item;
    }

    public Item RollAttachment(Rarity rarity) =>
        DungeonItems.NewAttachment(DungeonItems.Attachments[_random.Next(DungeonItems.Attachments.Length)].Key, rarity);

    /// <summary>What a chest holds: weapons first, then attachments.</summary>
    public List<Item> Open(ChestTier tier, float level)
    {
        int weapons = tier == ChestTier.Boss ? 2 : 1;
        int attachments = tier switch
        {
            ChestTier.Wood => _random.Next(2), ChestTier.Iron => 1, _ => 2,
        };
        bool first = Fairness && _chests++ == 0;
        bool pity = Fairness && _dry >= 2;
        var items = new List<Item>();
        bool good = false;
        for (int i = 0; i < weapons; i++)
        {
            Rarity rarity = RollRarity(tier);
            if (pity && rarity < Rarity.Rare) rarity = Rarity.Rare;
            string weaponClass = null;
            if (first && i == 0)
            {
                // A real gun: draw until the bag gives a class that is one, and leave the rest of the bag as it was.
                var skipped = new List<string>();
                weaponClass = NextClass();
                while (weaponClass is "Sidearm" or "Melee") { skipped.Add(weaponClass); weaponClass = NextClass(); }
                _bag.AddRange(skipped);
            }
            Item item = RollWeapon(rarity, level, weaponClass);
            good |= item.Rarity >= Rarity.Rare;
            items.Add(item);
        }
        for (int i = 0; i < attachments; i++)
        {
            Rarity rarity = RollRarity(tier);
            good |= rarity >= Rarity.Rare;
            items.Add(RollAttachment(rarity));
        }
        _dry = good ? 0 : _dry + 1;
        return items;
    }
}
