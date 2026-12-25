using AngleSharp.Dom;
using Engine.Logic;
using Engine.Recources;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Vista;

namespace Engine.Scripting;

/// <summary>
/// The Bone City's HUD and inventory (Content/UI/DungeonHud.xml + .css), on the manager gameobject: health, potion,
/// both guns, score, room, boss bar, the card of the item underfoot compared with what is carried, and the summary.
/// Tab opens the inventory, which pauses the game.
/// </summary>
public sealed class DungeonHudScript : ScriptBehaviour
{
    public const string ScriptId = "dungeon-hud";
    private const int Rows = 27;

    [Tooltip("Opens the inventory at this many seconds, for screenshots (0 = never)")]
    public float ShowInventoryAt;

    public override bool UpdateWhilePaused => true;

    private readonly record struct Row(string Text, string Colour, Item Gun, Item Item, bool Head)
    {
        public string Icon { get; init; }
        /// <summary>The gun that attachments from the bag go on.</summary>
        public bool Target { get; init; }
    }

    private UIManager _ui;
    private readonly List<Row> _rows = new();
    private bool _open, _closing, _shownOnce;
    private int _selected, _gun;
    private float _clock, _walked;

    public override void Start()
    {
        _open = _closing = _shownOnce = false;
        _selected = 0;
        _clock = _walked = 0f;
        _ui = GameUI.Open("UI/DungeonHud");
    }

    public override void Stop()
    {
        if (_open || _closing) GameFlow.Paused = false;
        _open = _closing = false;
        if (_ui != null) GameUI.Close(_ui);
        _ui = null;
    }

    public override void Update()
    {
        if (_ui == null) return;
        var player = FindScript<DungeonPlayerScript>(FindGameObject("Player"));
        if (player == null) return;
        _clock += DeltaTime;

        // One frame after closing, so the pause menu does not see the key that closed it.
        if (_closing) { _closing = false; GameFlow.Paused = false; return; }
        if (_open) Inventory(player);
        else if (GameFlow.Paused) return;
        else if (!player.IsDead && !DungeonState.Won && (GameInput.WasPressed(Keys.Tab) || GameInput.WasPressed(Buttons.Back)
                 || (ShowInventoryAt > 0f && !_shownOnce && _clock > ShowInventoryAt)))
        {
            _open = _shownOnce = true;
            _gun = DungeonState.Active;
            _selected = 0;
            GameFlow.Paused = true;
            _ui.SetClass("#inventory", "visible", true);
            Fill();
        }
        Hud(player);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  HUD
    ////////////////////////////////////////////////////////////////////////////////

    private void Width(string selector, float pixels) => Style(selector, $"width: {(int)Math.Max(0f, pixels)}px");

    private void Style(string selector, string style)
    {
        IElement element = _ui.Query(selector);
        if (element == null || element.GetAttribute("style") == style) return;
        element.SetAttribute("style", style);
        _ui.Invalidate(element);
    }

    private void Icon(string selector, Item item)
    {
        IElement element = _ui.Query(selector);
        string source = item == null ? "" : $"Icons/{item.Key}.png";
        if (element != null && element.GetAttribute("src") != source) element.SetAttribute("src", source);
    }

    private void Hud(DungeonPlayerScript player)
    {
        Width("#health-fill", player.Health * 3f);
        _ui.SetText("#health-text", ((int)MathF.Ceiling(player.Health)).ToString());
        _ui.SetClass("#health", "low", player.Health <= 30f);
        _ui.SetText("#potion", player.PotionLeft > 0f ? $"Potion in {MathF.Ceiling(player.PotionLeft):0}s" : "Potion ready (Q)");
        _ui.SetText("#dash", player.DashLeft > 0f ? "Dash ..." : "Dash ready");
        Style("#flash", $"opacity: {(player.HurtFlash * 0.7f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)}");

        var weapon = FindScript<DungeonWeaponScript>(player.GameObject);
        for (int i = 0; i < 2; i++)
        {
            Item gun = DungeonState.Guns[i];
            _ui.SetClass($"#gun-{i}", "active", i == DungeonState.Active);
            _ui.SetText($"#gun-{i} .gun-name", gun == null ? $"{i + 1}  -" : $"{i + 1}  {gun.Name}");
            Style($"#gun-{i} .gun-name", "color: " + (gun == null ? "#777777" : Colour(gun)));
            Icon($"#gun-{i} .gun-icon", gun);
            _ui.SetText($"#gun-{i} .gun-rounds", gun == null ? "" : RoundsText(gun));
        }
        Item melee = DungeonState.Melee;
        _ui.SetText("#melee", $"Melee: {melee.Name}" + (weapon?.GrenadeLeft > 0f ? $"   ·   Grenade in {MathF.Ceiling(weapon.GrenadeLeft):0}s" : ""));
        Style("#melee", "color: " + Colour(melee));
        Icon("#melee-icon", melee);
        _ui.SetClass("#reload-back", "visible", weapon?.Reloading == true);
        Width("#reload-fill", (weapon?.ReloadFraction ?? 0f) * 540f);

        _ui.SetText("#score", DungeonState.Score.ToString());
        _ui.SetText("#multiplier", DungeonState.Multiplier > 1 ? $"x{DungeonState.Multiplier}" : "");
        _ui.SetText("#room", DungeonState.RoomName);
        _ui.SetText("#pops", $"{DungeonState.Pops} limbs  ·  {DungeonState.Kills} skeletons");
        _ui.SetClass("#boss", "visible", DungeonState.BossHealth > 0f);
        Width("#boss-fill", DungeonState.BossHealth * 640f);

        bool message = DungeonState.MessageSeconds > 0f;
        if (message) _ui.SetText("#message", DungeonState.Message);
        _ui.SetClass("#message", "visible", message);

        IDungeonUsable focus = _open || DungeonState.Won ? null : DungeonState.Focus;
        _ui.SetText("#prompt", focus?.Prompt ?? "");
        Card(focus?.Card);

        _ui.SetClass("#summary", "visible", DungeonState.Won);
        if (!DungeonState.Won) return;
        var time = TimeSpan.FromSeconds(DungeonState.Seconds);
        _ui.SetText("#sum-0", $"Score {DungeonState.Score}");
        _ui.SetText("#sum-1", $"Time {(int)time.TotalMinutes}:{time.Seconds:00}");
        _ui.SetText("#sum-2", $"{DungeonState.Kills} skeletons, {DungeonState.Pops} limbs");
        _ui.SetText("#sum-3", DungeonState.Best is { } best ? $"Best find: {DungeonItems.RarityNames[(int)best.Rarity]} {best.Name}" : "");
        _ui.SetText("#sum-4", $"Seed {DungeonState.Seed}");
    }

    private static string Colour(Item item) => DungeonItems.RarityColours[(int)item.Rarity];

    private static string RoundsText(Item gun)
    {
        int size = DungeonItems.Compute(gun).Magazine;
        int loaded = gun.Rounds < 0 ? size : gun.Rounds;
        return gun.Gun.Ammo == AmmoType.Endless ? $"{loaded} / -" : $"{loaded} / {DungeonState.Rounds(gun.Gun.Ammo)}";
    }

    private void Card(Item item)
    {
        _ui.SetClass("#card", "visible", item != null);
        if (item == null) return;
        _ui.SetText("#card-name", item.Name);
        Icon("#card-icon", item);
        Style("#card-name", "color: " + Colour(item));
        string rarity = DungeonItems.RarityNames[(int)item.Rarity];
        var lines = new List<(string Text, int Better)>();
        string against = "";
        if (item.Kind == ItemKind.Gun)
        {
            _ui.SetText("#card-kind", $"{rarity} {item.Gun.Class.ToLowerInvariant()}" + (item.Perk != Perk.None ? $"  ·  {item.Perk}" : "") + $"  ·  {item.Fitted.Count}/{item.Slots} fitted");
            GunStats s = DungeonItems.Compute(item);
            Item held = DungeonState.Gun;
            GunStats o = held == null ? null : DungeonItems.Compute(held);
            lines.Add(Line("Damage", s.Force * s.Pellets, o?.Force * o?.Pellets, "0.#"));
            lines.Add(Line("Shots a second", s.Rate, o?.Rate, "0.#"));
            lines.Add(Line("Magazine", s.Magazine, o?.Magazine, "0"));
            lines.Add(Line("Reload (s)", s.Reload, o?.Reload, "0.0", lowerIsBetter: true));
            lines.Add(Line("Range (m)", s.Range, o?.Range, "0"));
            if (held != null) against = "compared with your " + held.Name;
        }
        else if (item.Kind == ItemKind.Melee)
        {
            _ui.SetText("#card-kind", $"{rarity} melee weapon");
            Item held = DungeonState.Melee;
            lines.Add(Line("Damage", DungeonItems.MeleeForce(item), DungeonItems.MeleeForce(held), "0.#"));
            lines.Add(Line("Swings a second", item.Melee.Rate, held.Melee.Rate, "0.#"));
            lines.Add(Line("Reach (m)", item.Melee.Reach, held.Melee.Reach, "0.0"));
            against = "compared with your " + held.Name;
        }
        else
        {
            _ui.SetText("#card-kind", $"{rarity} {item.Attachment.Slot.ToString().ToLowerInvariant()}");
            lines.Add((item.Attachment.Text, 0));
            against = "Tab to fit it to a gun";
        }
        for (int i = 0; i < 5; i++)
        {
            (string text, int better) = i < lines.Count ? lines[i] : ("", 0);
            _ui.SetText($"#line-{i}", text);
            _ui.SetClass($"#line-{i}", "better", better > 0);
            _ui.SetClass($"#line-{i}", "worse", better < 0);
        }
        _ui.SetText("#card-against", against);
    }

    private static (string, int) Line(string name, float value, float? other, string format, bool lowerIsBetter = false)
    {
        string text = $"{name}: {value.ToString(format)}";
        if (other is not { } o || Math.Abs(value - o) < 0.05f) return (text, 0);
        bool better = value > o != lowerIsBetter;
        return ($"{text}   ({(value > o ? "+" : "")}{(value - o).ToString(format)})", better ? 1 : -1);
    }

    ////////////////////////////////////////////////////////////////////////////////
    //  INVENTORY
    ////////////////////////////////////////////////////////////////////////////////

    // The left column lists the guns with what is on them and the melee weapon; the right one is the bag as tiles.
    private void Fill()
    {
        _rows.Clear();
        for (int i = 0; i < 2; i++)
        {
            Item gun = DungeonState.Guns[i];
            _rows.Add(new Row(gun == null ? $"{i + 1}  no gun" : $"{i + 1}  {gun.Name}\n{DungeonItems.RarityNames[(int)gun.Rarity]}  ·  {gun.Fitted.Count}/{gun.Slots} fitted",
                gun == null ? "#777777" : Colour(gun), gun, null, true) { Icon = gun?.Key, Target = i == _gun });
            foreach (Item fitted in gun?.Fitted ?? new())
                _rows.Add(new Row($"{fitted.Name}  -  {fitted.Attachment.Text}", Colour(fitted), gun, fitted, false) { Icon = fitted.Key });
        }
        Item melee = DungeonState.Melee;
        _rows.Add(new Row($"{melee.Name}\n{DungeonItems.RarityNames[(int)melee.Rarity]} melee", Colour(melee), null, null, true) { Icon = melee.Key });
        int left = _rows.Count;
        foreach (Item item in DungeonState.Bag)
            _rows.Add(new Row(item.Name, Colour(item), null, item, false) { Icon = item.Key });

        _selected = Math.Clamp(_selected, 0, Math.Min(_rows.Count, Rows) - 1);
        _ui.SetText("#inv-bag", $"BAG  {DungeonState.Bag.Count}/{DungeonState.BagSize}");
        int y = 0;
        for (int i = 0; i < Rows; i++)
        {
            bool shown = i < _rows.Count;
            _ui.SetClass($"#row-{i}", "shown", shown);
            if (!shown) continue;
            Row row = _rows[i];
            bool tile = i >= left;
            _ui.SetClass($"#row-{i}", "head", row.Head);
            _ui.SetClass($"#row-{i}", "tile", tile);
            _ui.SetClass($"#row-{i}", "target", row.Target);
            _ui.SetClass($"#row-{i}", "selected", i == _selected);
            _ui.SetText($"#row-{i} .label", row.Text);
            Style($"#row-{i} .label", "color: " + row.Colour);
            _ui.Query($"#row-{i} .art")?.SetAttribute("src", row.Icon == null ? "" : $"Icons/{row.Icon}.png");
            if (tile)
                Style($"#row-{i}", $"left: {700 + (i - left) % 3 * 156}px; top: {40 + (i - left) / 3 * 126}px");
            else
            {
                Style($"#row-{i}", $"left: {(row.Head ? 0 : 40)}px; top: {y}px");
                y += row.Head ? 90 : 44;
            }
        }
    }

    private void Inventory(DungeonPlayerScript player)
    {
        if (GameInput.WasPressed(Keys.Tab) || GameInput.WasPressed(Keys.Escape) || GameInput.MenuBack || GameInput.WasPressed(Buttons.Back))
        {
            _open = false;
            _closing = true;
            _ui.SetClass("#inventory", "visible", false);
            _ui.SetText("#inv-note", "");
            return;
        }
        // Shown for a recording or a screenshot: the selection walks down the list by itself.
        if (ShowInventoryAt > 0f && (_clock - _walked) > 0.45f)
        {
            _walked = _clock;
            _selected = (_selected + 1) % Math.Max(1, Math.Min(_rows.Count, Rows));
            Fill();
        }
        if (GameInput.WasPressed(Keys.D1)) { _gun = 0; Fill(); }
        if (GameInput.WasPressed(Keys.D2)) { _gun = 1; Fill(); }

        int count = Math.Min(_rows.Count, Rows), move = GameInput.MenuUp ? -1 : GameInput.MenuDown ? 1 : 0;
        if (move != 0) { _selected = (_selected + move + count) % count; Fill(); }
        int hovered = -1;
        if (_ui.ElementAt(GameInput.MousePosition)?.DomNode?.Closest(".row") is { } row)
            int.TryParse(row.Id.AsSpan(4), out hovered);
        if (hovered >= 0 && GameInput.MouseMoved && hovered != _selected) { _selected = hovered; Fill(); }
        if (_selected >= _rows.Count) return;
        Row chosen = _rows[_selected];

        if ((GameInput.MouseClicked && hovered >= 0) || GameInput.MenuConfirm) Use(chosen);
        else if (GameInput.WasPressed(Keys.X) || GameInput.MouseRightClicked || GameInput.WasPressed(Buttons.X)) Drop(chosen, player);
    }

    private void Use(Row row)
    {
        string note = "";
        if (row.Item == null)
        {
            // A gun's row chooses it.
            if (row.Gun != null) _gun = Array.IndexOf(DungeonState.Guns, row.Gun);
        }
        else if (row.Gun != null)
            note = DungeonState.Unfit(row.Gun, row.Item) ? "" : "The bag is full";
        else if (DungeonState.Fit(DungeonState.Guns[_gun], row.Item) is { } refused)
            note = "Cannot fit it: " + refused;
        _ui.SetText("#inv-note", note);
        PlaySound("Audio/Dungeon/pickup.wav", 0.5f);
        Fill();
    }

    private void Drop(Row row, DungeonPlayerScript player)
    {
        if (row.Item == null || row.Gun != null || !DungeonState.Bag.Remove(row.Item)) return;
        DungeonPickupScript.Current?.Drop(row.Item, player.Position, player.Feet + player.Facing * 1.2f);
        DungeonState.Version++;
        Fill();
    }
}
