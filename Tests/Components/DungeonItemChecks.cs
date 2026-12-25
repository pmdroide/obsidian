using Engine.Scripting;

/// <summary>The Bone City's weapon data and loot rules (<c>--dungeon</c>): no graphics needed.</summary>
internal static class DungeonItemChecks
{
    public static void Run()
    {
        Tables();
        Rolls();
        Bag();
        Fairness();
        Stats();
        Inventory();
        Console.WriteLine("Dungeon item checks passed.");
    }

    private static void Tables()
    {
        foreach (int[] row in DungeonItems.ChestChances)
            Check(row.Length == 5 && row.Sum() == 100, "every chest row adds up to 100");
        Check(DungeonItems.Guns.Length == 12, "twelve guns");
        Check(DungeonItems.Melees.Length == 7, "six melee weapons and the fists");
        Check(DungeonItems.Attachments.Length == 15, "fifteen attachments");
        foreach (GunDef gun in DungeonItems.Guns)
        {
            Check(gun.Model == "dg_" + gun.Key, $"{gun.Key} has a model key");
            Check(DungeonSockets.All.ContainsKey(gun.Key), $"{gun.Key} has its five sockets");
            Check(!string.IsNullOrEmpty(gun.Sound), $"{gun.Key} has a sound");
        }
        foreach (AttachmentSlot slot in Enum.GetValues<AttachmentSlot>())
            Check(DungeonItems.Attachments.Count(a => a.Slot == slot) == 3, $"three {slot} attachments");
    }

    private static void Rolls()
    {
        var loot = new DungeonLoot(1234);
        foreach (ChestTier tier in Enum.GetValues<ChestTier>())
        {
            var counts = new int[5];
            const int Total = 20000;
            for (int i = 0; i < Total; i++) counts[(int)loot.RollRarity(tier)]++;
            for (int r = 0; r < 5; r++)
                Check(Math.Abs(counts[r] * 100.0 / Total - DungeonItems.ChestChances[(int)tier][r]) <= 1.5,
                    $"{tier} rolls {(Rarity)r} as often as the table says");
        }
    }

    private static void Bag()
    {
        var loot = new DungeonLoot(7);
        int classes = DungeonItems.Guns.Select(g => g.Class).Distinct().Count() + 1;
        for (int round = 0; round < 20; round++)
        {
            var seen = new HashSet<string>();
            for (int i = 0; i < classes; i++) Check(seen.Add(loot.NextClass()), "no class repeats before all have come");
        }
    }

    private static void Fairness()
    {
        for (int seed = 1; seed <= 300; seed++)
        {
            var loot = new DungeonLoot(seed);
            List<Item> opened = loot.Open(ChestTier.Wood, 1f);
            Item first = opened[0];
            Check(first.Kind == ItemKind.Gun && first.Gun.Class != "Sidearm", "the first chest holds a real gun");
            int dry = 0;
            bool good = opened.Any(i => i.Rarity >= Rarity.Rare);
            for (int i = 0; i < 30; i++)
            {
                dry = good ? 0 : dry + 1;
                List<Item> items = loot.Open(ChestTier.Wood, 1f);
                if (dry >= 2) Check(items[0].Rarity >= Rarity.Rare, "a third poor chest in a row is at least Rare");
                good = items.Any(i => i.Rarity >= Rarity.Rare);
                foreach (Item item in items.Where(i => i.Kind == ItemKind.Gun))
                {
                    Check(item.Fitted.Count <= item.Slots, "no more attachments than slots");
                    Check(item.Fitted.Select(a => a.Attachment.Slot).Distinct().Count() == item.Fitted.Count, "one per slot");
                    Check(item.Gun.Shotgun || item.Fitted.All(a => !a.Attachment.ShotgunsOnly), "a choke only on shotguns");
                    Check(item.Perk != Perk.None == (item.Rarity == Rarity.Legendary), "perks on legendary guns only");
                }
            }
        }
    }

    private static void Stats()
    {
        foreach (GunDef gun in DungeonItems.Guns)
        {
            GunStats s = DungeonItems.Compute(DungeonItems.NewGun(gun.Key));
            Check(s.Force == gun.Force && s.Rate == gun.Rate && s.Magazine == gun.Magazine && s.Reload == gun.Reload &&
                  s.Spread == gun.Spread && s.Range == gun.Range && s.Pellets == gun.Pellets, $"a bare {gun.Key} is the table");
        }
        GunStats With(string gunKey, string attachment, Rarity rarity = Rarity.Common)
        {
            Item gun = DungeonItems.NewGun(gunKey);
            gun.Fitted.Add(DungeonItems.NewAttachment(attachment, rarity));
            return DungeonItems.Compute(gun);
        }
        GunStats rifle = DungeonItems.Compute(DungeonItems.NewGun("rifle"));
        GunStats shotgun = DungeonItems.Compute(DungeonItems.NewGun("shotgun"));
        Check(Near(With("rifle", "compensator").SpreadGrowth, 0.65f), "compensator");
        Check(Near(With("shotgun", "choke").PelletCone, shotgun.PelletCone * 0.6f), "choke");
        Check(Near(With("rifle", "longbarrel").Range, rifle.Range * 1.4f) && Near(With("rifle", "longbarrel").Force, rifle.Force * 1.1f), "long barrel");
        Check(Near(With("rifle", "reddot").Spread, rifle.Spread * 0.75f), "red dot");
        Check(Near(With("rifle", "scope").Range, rifle.Range * 1.5f) && Near(With("rifle", "scope").CameraReach, 4f), "scope");
        Check(Near(With("rifle", "skullsight").HeadBonus, 0.3f), "skull sight");
        Check(With("rifle", "extended").Magazine == 45, "extended magazine");
        Check(Near(With("rifle", "quickmag").Reload, rifle.Reload * 0.65f), "quick magazine");
        Check(With("rifle", "drum").Magazine == 66 && Near(With("rifle", "drum").Reload, rifle.Reload * 1.3f), "drum");
        Check(Near(With("rifle", "foregrip").SpreadGrowth, 0.6f), "foregrip");
        Check(Near(With("rifle", "bayonet").MeleeBonus, 5f), "bayonet");
        Check(Near(With("rifle", "grenadetube").GrenadeCooldown, 10f), "grenade tube");
        Check(Near(With("rifle", "lightstock").MoveBonus, 0.1f), "light stock");
        Check(Near(With("rifle", "heavystock").Kick, rifle.Kick * 0.7f) && Near(With("rifle", "heavystock").SpreadGrowth, 0.7f), "heavy stock");
        Check(Near(With("rifle", "springstock").Rate, rifle.Rate * 1.12f), "spring stock");
        Check(Near(With("rifle", "reddot", Rarity.Legendary).Spread, rifle.Spread * (1f - 0.25f * 1.8f)), "rarity scales the effect");
        Check(Near(DungeonItems.Compute(DungeonItems.NewGun("rifle", Rarity.Epic, 1.12f)).Force, rifle.Force * 1.6f * 1.12f),
            "rarity and depth scale the force");
    }

    private static void Inventory()
    {
        DungeonState.NextSeed = 5;
        DungeonState.Reset();
        DungeonState.NextSeed = 0;
        Item smg = DungeonItems.NewGun("smg"), rifle = DungeonItems.NewGun("rifle");
        Check(DungeonState.Take(smg, out Item dropped) && dropped == null && DungeonState.Gun == smg, "the second gun fills the empty slot");
        Check(DungeonState.Take(rifle, out dropped) && dropped == smg && DungeonState.Gun == rifle, "a third replaces the gun in hand");
        Item dot = DungeonItems.NewAttachment("reddot"), scope = DungeonItems.NewAttachment("scope"), grip = DungeonItems.NewAttachment("foregrip");
        DungeonState.Take(dot, out _);
        DungeonState.Take(scope, out _);
        DungeonState.Take(grip, out _);
        Check(DungeonState.Fit(rifle, dot) == null && !DungeonState.Bag.Contains(dot), "fit takes it out of the bag");
        Check(DungeonState.Fit(rifle, scope) == null && DungeonState.Bag.Contains(dot), "the same slot swaps them");
        Check(DungeonState.Fit(rifle, grip) == "no free slot", "a common gun has one slot");
        Check(DungeonState.Unfit(rifle, scope) && DungeonState.Bag.Contains(scope), "unfit puts it back");
        while (DungeonState.Bag.Count < DungeonState.BagSize) DungeonState.Bag.Add(DungeonItems.NewAttachment("reddot"));
        Check(!DungeonState.Take(DungeonItems.NewAttachment("reddot"), out _), "a full bag takes nothing");
        DungeonState.AddAmmo(AmmoType.Shells, 999);
        Check(DungeonState.Rounds(AmmoType.Shells) == 36, "ammo stops at its maximum");
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-3f;

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new Exception("FAIL: " + what);
    }
}
