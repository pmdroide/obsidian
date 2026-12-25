# Command line

`Engine.exe` can run a scene without anyone at the keyboard, print what happened and return pass or fail. It lives in
`Engine/bin/Debug/net10.0-windows/`. `Engine.exe --help` lists every option; a mistyped one is refused.

PowerShell does not wait for a windowed program. Use a shell that does (Git Bash), or `.\Engine.exe ... | Out-Host`.

## Running a scene

```
Engine.exe --scene Scenes/SmokeTest.obsc --play --seconds 10 --shot end.png
```

A run has a scene and at least one of `--shot`, `--record`, `--bench` or `--until-done`.

- With `--play`, every frame is 1/60 s of game time and the run goes as fast as the computer allows. `--seconds 10`
  is 600 frames. Runs repeat in time step and random seed, not bit for bit: structure analysis runs on worker threads.
- `--realtime` makes game time follow the clock. Network runs (`--net-test`) do that by themselves.
- `--seed N` seeds `ScriptRandom` (1 by default).

## What it prints

The engine's log from the moment the scene starts loading (`--quiet` hides it, `--log run.log` writes it to a file),
then one line:

| Exit | Meaning | Last line |
|---|---|---|
| 0 | Passed, or ran without errors | `RESULT PASS cleared 4 rooms (98.2 s)` |
| 1 | A script said fail, or there were errors | `RESULT FAIL 2 errors, first: Script 'dungeon-room' Update failed: ...` |
| 2 | Time ran out | `RESULT TIMEOUT after 300 s` |

Errors are: a script that threw or does not exist, a map that does not compile, a missing model or prefab, and a
structure that cannot be built. `--allow-errors` keeps exit code 0 when only those were counted. The picture is written
on failure too.

## A script that ends the run

`GameFlow.EndRun(passed, message)` takes the picture, prints the result and closes. In the game and in Anvil it only
logs. `--until-done` ignores the frame count and waits for it; `--timeout` (300 game seconds by default) limits the
wait, and four times that in real time stops a scene that hangs.

```csharp
using Microsoft.Xna.Framework;

namespace Engine.Scripting;

/// <summary>Walks north for up to 20 seconds; passes when it has covered 5 metres.</summary>
public sealed class WalkCheckScript : ScriptBehaviour
{
    public const string ScriptId = "walk-check";
    private float _start, _time;

    public override void Start() => _start = GameObject.Position.Y;

    public override void Update()
    {
        _time += DeltaTime;
        Translate(Vector3.UnitY * DeltaTime, local: false);
        if (GameObject.Position.Y - _start >= 5f) global::Engine.Logic.GameFlow.EndRun(true, $"walked 5 m in {_time:0.0} s");
        else if (_time > 20f) global::Engine.Logic.GameFlow.EndRun(false, "did not get 5 m");
    }
}
```

Register it in `Engine/Scripting/ScriptRegistry.cs`
(`Register<WalkCheckScript>(WalkCheckScript.ScriptId, "Walk Check");`), put it on a gameobject, build, and run:

```
Engine.exe --scene Scenes/MyTest.obsc --play --until-done --shot end.png
```

The Punch Dungeon's bot ends its runs this way (`Punch_Dungeon.md`).

## Recording a video

```
Engine.exe --scene Scenes/PunchDungeon.obsc --play --record fight.mp4 --record-from 4 --record-seconds 20
```

30 pictures a second of game time, so a slow computer gives the same video, only later. An `.mp4` needs ffmpeg
(`OBSIDIAN_FFMPEG`, or `ffmpeg.exe` on `PATH`) and has the game's sound; without ffmpeg the engine writes raw frames
and a `.wav` and prints the command that joins them. A name that does not end in `.mp4` gets raw RGBA only. With
`--realtime`, or without `--play`, the pictures follow the clock and there is no sound.

## Maps

`Engine.exe --map Maps/x.omap` prints a map's errors and playability issues; `--plan`, `--walk` and `--edit` draw it,
test a route and change it — see `../Agent/Map_Authoring.md`. Exit code 1 on an error.

## Building models

`Engine.exe --model pistol --preview pistol.png --import` — see `Model_Editor.md` and `Docs/Agent/Model_Authoring.md`.
