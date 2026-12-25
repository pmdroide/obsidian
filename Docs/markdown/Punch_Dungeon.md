# Punch Dungeon (Bone City)

A top-down action scene that joins the punching, dismemberment and demolition of `PunchTest` with chests, weapon
rarity and a boss. Scene: `Scenes/PunchDungeon.obsc` (in the scene list, after `PunchDemolition`).

## Playing

Walk north through the gate street, the market, the bridge and the tower plaza to the town hall. Entering a fight
closes its gates. Open the boss chest and walk into the portal to win.

| Input | Does |
| --- | --- |
| WASD, mouse | Move, aim |
| Left click / right click | Fire / melee (hold for a heavy attack) |
| Space | Dash |
| R, Q, E | Reload, potion, use or take |
| F, 1 / 2, G | Pick up and throw, choose a gun, grenade (with a Grenade Tube) |
| Tab | Inventory (pauses): fit, take off and drop attachments |

The boss wears armour; after it breaks, only a head shot finishes it.

## Parts

| File | Does |
| --- | --- |
| `Content/Scripts/DungeonItems.cs` | 12 guns, 7 melee weapons, 15 attachments, rarity and loot (no engine objects) |
| `Dungeon{Player,Weapon,Room,Chest,Pickup,Boss,Barrel,Effects,Game,Hud}Script.cs` | The game |
| `Content/Scripts/DungeonBotScript.cs` | Plays it for checks: fields `Trial`, `Demolish`, `Gun`, `Arsenal`, `QuitWhenDone` |
| `Content/UI/DungeonHud.xml` + `.css` | HUD, item card, inventory, summary |
| `Content/Maps/BoneCity.omap` | The city |

## Regenerating

```
python Tools/Scripts/generate_bone_city_map.py
python Tools/Scripts/generate_punch_dungeon_scene.py
python Tools/Scripts/generate_dungeon_icons.py
```

Models come from `generate_dungeon_items.py`, `generate_dungeon_hero.py` and `generate_dungeon_props.py`. The icons
are drawn from the weapon models, so run the icon script after changing one.

## Checking it

```
python Tools/Scripts/generate_punch_dungeon_scene.py --bot city run.obsc --quit
Engine.exe --scene <full path>/run.obsc --play --shot end.png --frames 60000
dotnet run --project Tests/Components/Components.csproj -- --dungeon
```

The bot logs `BOT PASS` or `BOT FAIL` in `%LOCALAPPDATA%\Anvil\Logs\anvil-bridge.log`. Other rooms:
`--bot market|bridge|plaza|hall|tower|bank`.

## Recording a clip

`Engine.exe --scene <scene> --play --record out.raw --record-from 3 --record-seconds 10` writes raw RGBA frames at
30 a second, without sound. Turn them into a video with ffmpeg:

```
ffmpeg -f rawvideo -pix_fmt rgba -s 1280x720 -r 30 -i out.raw -c:v libx264 -pix_fmt yuv420p -movflags +faststart out.mp4
```
