# Steam multiplayer (peer to peer)

`Scenes/MultiplayerTest.obsc` is a small arena for testing peer-to-peer play through Steam. Each
player is an animated character (the Y Bot) tinted with the player's colour, or a capsule with a visor when that model
is not available. One player hosts a Steam
lobby and the others join it. There is no dedicated server: every player sends their own character's
position directly to every other player.

**Status (2026-12-23):** tested between two Steam accounts on two PCs on the same network. The scripted test passed,
and play by hand was reported working. It has not been tried across two separate internet connections. Details:
[test results](../Research/SteamP2P/RESULTS.md).

## Run the sample

You need **two Steam accounts, each signed in to its own Steam client**. Normally that means two
PCs, because Steam runs one client per Windows session. Both copies of the engine must use the same
App ID (default `480`, Valve's Spacewar test app).

1. Start Steam and sign in.
2. Open the scene: in Anvil, open `Scenes/MultiplayerTest.obsc` and press **Play**. In the standalone
   game, pick **MultiplayerTest** from Main Menu > Scenes. It is last in the scene list.
3. Connect to Steam. Steam is off by default. Use **Anvil > Window > Steam > Connect**, or press **C**
   (gamepad: **View**) in the scene. Both turn Steam on in `Content/System/SteamSettings.json`, so it connects on the
   next launch too.
4. On the first PC, press **H** (D-pad up) to host a lobby.
5. On the second PC, press **J** (D-pad down) to find the lobby and join it. You can also press **I** on the host
   to invite a friend through the Steam overlay. Accepting the invite joins the lobby.

The panel in the top-right shows the Steam account, the lobby state and the player list: each
player's colour, name, ping (or connection state) and who is hosting. Without Steam, the local
character still moves, so the scene also works offline.

| Keyboard / mouse | Gamepad (Xbox, ROG Ally) | Action |
| --- | --- | --- |
| W A S D | Left stick | Move, relative to the camera |
| Shift | RT (hold) | Run |
| S | Left stick pulled back | Walk backwards, keeping your facing |
| F (hold) | Y (hold) | Dance |
| Q | X | Dash |
| E | B | Push the nearest player (within 2 m, once a second) |
| Space | A | Jump |
| Hold right mouse + move | Right stick | Orbit the camera |
| H | D-pad up | Host a lobby (up to 4 players) |
| J | D-pad down | Find a lobby and join it |
| I | D-pad right | Invite friends (Steam overlay) |
| L | D-pad left | Leave the lobby |
| C | View | Connect to Steam |

The on-screen hints follow the device used last. On a ROG Ally, set the control mode to Gamepad in Armoury Crate;
in Desktop mode the sticks act as a mouse.

Notes:

- On App 480 every Steamworks developer shares the same lobby list. The sample tags its lobbies
  with `obsidian_game = obsidian-players-v3`, and **J** only finds lobbies with that tag.
- The Steam overlay (**I**) may not appear inside the Anvil viewport. In that case, invite from the
  standalone game, or use **J**.
- A standalone game in a lobby keeps running when its window is in the background, and ignores the keyboard, mouse
  and gamepad there. Outside a lobby it pauses as before.
- Players don't collide with each other or with the walls. Movement is clamped to the arena.
- Names with characters outside Latin-1 show as `?`, because the UI fonts only include those characters.

## How it works

```
 PC A (host)                          PC B
 ┌──────────────────┐   Steam lobby   ┌──────────────────┐
 │ SteamP2PSession  │◄───members─────►│ SteamP2PSession  │
 │  own player  ────┼──state 20/s────►│  remote player   │
 │  remote player  ◄┼────state 20/s───┼─ own player      │
 └──────────────────┘  Steam relays   └──────────────────┘
```

- **Lobby = who is playing.** `SteamMatchmaking` creates and joins the lobby. Peers join and leave
  when the lobby's member list changes.
- **Messages go directly between peers.** `SteamNetworkingMessages` sends them through Valve's relay
  network, so there are no ports to open and no IP addresses to share. Sessions are accepted only
  from lobby members.
- **Each player owns their character.** About 20 times a second, the script sends an unreliable
  named `player/transform` state to every peer through `NetworkSession`: position (Vector3),
  yaw (float) and a state byte (idle, walk, run, walk back, dance), little endian. The scripting layer adds protocol framing and wrap-safe sequencing.
  Older packets that arrive late are dropped by sequence number. A remote player appears
  when its first state arrives, eases towards the newest state, and snaps after a jump of more than 4 m.
- **Animations are played on each PC** from those states; bones and clip times are never sent.
- **Dash** is a reliable `player/action` message (played once, not replayed to late joiners).
- **Push** is a server RPC (`player/push`). The host checks range (2 m) and cooldown (1 s) with the positions it
  knows, then tells everyone (`player/pushed`). Only the pushed player's PC moves that player.
- **Colours come from the Steam ID.** So every peer shows each player in the same colour.

## Code

| File | Role |
| --- | --- |
| `Engine/Networking/` | Scripting session, Steam transport adapter, messages/RPCs, host-written variables and bounded serialization. |
| `Engine/Steam/SteamP2PSession.cs` | Low-level Steam lobby host/find/join/leave/invite, peer events, bounded send/receive, ping per peer. |
| `Engine/Content/Scripts/MultiplayerTestScript.cs` | The sample: movement and camera, spawning and animating players, the scripted test, HUD. |
| `Engine/Content/Scripts/MultiplayerActions.cs` | The player protocol: state, dash, host-checked push. |
| `Engine/Content/Scripts/MultiplayerTestProbe.cs` | The measurements of the two-player test. |
| `Engine/Networking/NetworkTestOptions.cs` | The `--net-test` options. |
| `Engine/Content/UI/MultiplayerTest.xml` / `.css` | The HUD (Vista). |
| `Engine/Content/Scenes/MultiplayerTest.obsc` | The arena. The Main Camera runs the **Multiplayer Test** script. |
| `Engine/Content/GameObjects/Default/capsule.obj` | The capsule mesh, model key `Capsule` (Z up, radius 0.5, height 2, centred on its origin). |

### Using SteamP2PSession in your own script

For new gameplay scripts, prefer `ScriptBehaviour.CreateNetwork` and the
[networking scripting API](Networking_Scripting.md). The sample now uses that
API and is polled/cleaned up by its script. The lower-level example below is
still available for callers that need direct Steam packet control; use one
lobby controller rather than mixing both APIs in the same play session.

```csharp
SteamP2PSession session;

public override void Update()
{
    bool online = SteamService.Current?.Status is { IsConnected: true, IsLoggedOn: true };
    if (online && session == null)
    {
        session = new SteamP2PSession("my-game-v1"); // lobby tag: searches only match this
        session.PeerJoined += id => Log($"{session.NameOf(id)} joined");
        session.PeerLeft += id => Log($"{session.NameOf(id)} left");
    }
    if (session == null) return;
    session.Receive((sender, buffer, length) => { /* copy what you keep; the buffer is reused */ });
    session.Broadcast(packet, packetLength, reliable: false);
}

public override void Stop() => session?.Dispose(); // leaves the lobby
```

- Create the session on the game thread (any script) once Steam is connected and logged on.
  Dispose it if Steam disconnects. Lobby results and peer events arrive from the callback pump
  in `SteamService.Update`, which runs every frame before scripts.
- `Host(maxMembers)`, `FindAndJoin()`, `Join(lobbyId)`, `Leave()` and `InviteFriends()` change
  the lobby. Read `State`, `Status` (a one-line description for a HUD), `Peers`, `IsOwner` and `OwnerId`.
- `Send` and `Broadcast` take `reliable`. Use unreliable for state you send every frame, and
  reliable for events that must arrive once and in order. Keep messages under about 1 KB.
- Accepting a Steam invite, or choosing **Join Game** in the friends list while the game runs,
  joins that lobby automatically. Launching the game from an invite (`+connect_lobby`) isn't handled yet.

### Spawning gameobjects from scripts

The sample creates the players with two `ScriptBehaviour` helpers that other scripts can use too:

- `Spawn(modelKey, position, name)` adds a gameobject from a model key such as `"Capsule"`, `"Cube"`
  or `"IsoSphere"`. Add components with `entity.AddComponent(...)`, for example a `MaterialComponent`
  to colour it.
- `Destroy(entity)` removes a gameobject that this script spawned.

Spawned gameobjects only exist for the Play session. They are removed when the script stops
(including when Play stops in Anvil), and saving the scene leaves them out.

## Test on two PCs

### Package

Publish a self-contained build outside the repository and copy the same folder to both PCs. Each needs only Steam and a
DirectX 11 GPU. Publishing leaves out `steam_appid.txt`, so copy it in, and turn Steam on in the package's own settings:

```powershell
$out = "C:\Dev\ObsidianP2P"
dotnet publish Engine\Engine.csproj -c Release -r win-x64 --self-contained true -o $out -p:VlcWindowsX86Enabled=false -p:SatelliteResourceLanguages=en
Copy-Item Engine\thirdparty\steam\steam_appid.txt $out
'{ "Enabled": true, "AppId": 480 }' | Set-Content -Encoding ascii "$out\Content\System\SteamSettings.json"
```

The `.bat` files are not part of the publish output. Each starts with `@echo off` and `cd /d "%~dp0"`, then runs:

| File | Command |
| --- | --- |
| `manual.bat` | `start "" Engine.exe` |
| `host.bat` | `Engine.exe --scene Scenes/MultiplayerTest.obsc --play --size 1280x720 --shot host.png --frames 1000000 --net-test host --net-seconds 45 --net-report host.json` |
| `join.bat` | the same as `host.bat`, with `join` in place of `host` |

### By hand

Run `manual.bat` on both PCs, choose **Scenes > MultiplayerTest**, then host on one and join on the other. Worth
checking: both screens show the same animations and pushes; the other player keeps moving while your window is in the
background for 15 s; leaving and joining again; and the host leaving, which ends the session for the others.

### Scripted

`--net-test host|join [--net-seconds 45] [--net-report report.json]` plays the scene by itself: the host hosts, the
client keeps searching, both walk, run, walk back, dance and dash, the client pushes, then both quit. It needs
`--scene Scenes/MultiplayerTest.obsc --play --shot file.png`, because `--scene` is ignored without `--shot`; the large
`--frames` keeps the screenshot from ending the run early.

Run `host.bat`, then `join.bat` on the other PC within 3 minutes. Each writes a JSON report with the connect time,
ping, message loss, round trips, the states seen and the list of failures; the exit code is 1 when it failed. Steam IDs
are cut to four digits. `--shot` keeps the window running in the background, so this does not test that by hand case.

### Problems

| Symptom | Check |
| --- | --- |
| "Unable to connect" | Steam is running and signed in, `steam_appid.txt` is beside the exe, the folder is writable, and Steam and the game are both non-administrator. |
| "No open lobby found" | Both PCs are online with App 480, the host is still in its lobby, and both use the same build. |
| Stuck on "Connecting" or "no data yet" | Look for `session with ... failed` in `%LOCALAPPDATA%\Anvil\Logs\anvil-bridge.log` on both PCs. |
| Sticks move the mouse (ROG Ally) | Set the control mode to Gamepad in Armoury Crate. |

## Shipping

The sample uses App 480. A real game needs its own App ID (Anvil > Window > Steam) and should be
launched through Steam. See `Engine/thirdparty/steam/README.md`.
